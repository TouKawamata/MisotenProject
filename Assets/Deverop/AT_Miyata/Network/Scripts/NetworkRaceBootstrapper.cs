using System;
using System.Reflection;
using UnityEngine;

// オンライン対戦の部品をまとめた「NetworkRaceRig」プレハブの本体。ゲームシーン（MainScenes/GameScene など）に置くだけで動く。
// ・シーンの物（RaceManager・Player・CPU・スタートの演出）は起動時に自分で探す（Inspectorで結ばない。GameSceneが変わっても移しやすいように）。
// ・RaceManagerのInitialize（GameLifetimeScopeのAwake。実行順-5000）より前に参加者を決める必要があるので、実行順を-6000にしている。
// ・オンラインのとき（Entryでサーバーにつながり、Slotを割り当てられている）：CPUを止めて、相手（RemoteRacer。ここで作る）だけを参加させ、
//   自分のグリッド番号を自分のSlotにする（Slot0はグリッド0、Slot1はグリッド1。相手は空いている方に入るので、2台のPCで並びがそろう）。
//   スタートの演出はNetworkRaceStartGate（同じオブジェクト）に差し替え、元の演出はその中から再生する。
// ・オンラインでないとき：何もしない（CPUとの通常のレースのまま）。
// ゴールの順位：相手の画面上の位置は通信の分だけ遅れているので、自分の画面だけでは僅差の順位を決められない。
//   ・ゴールしたら、ゴールした瞬間のサーバーの時刻を送り、サーバーが順位を確定するまでRaceManagerにゴールの通知（演出・記録）を待たせる。
//   ・確定したら、相手のゴールのタイムを自分のPCの時間に直してRaceManagerへ渡す（順位はタイム順に並ぶので、確定した順位と同じになる）。
//   ・順位の表示（RankImageView）は、ゴールの手前（Hide Rank Distance）から確定するまで隠す（表示が入れ替わって見えないように）。
// プレイヤー同士のやりとり（段階2）：効果は、いつも当てられた側のPCが自分のPlayerにかける。
//   ・ブーストの体当たり：相手のPCで決まった当たりが届いたら、自分のPlayerのReceiveBoostHitを呼ぶ（シールド・無敵などは今のコードが判断する）。
//   ・妨害弾：NetworkRemoteJammerに任せる。
//   ・シールドで防いだ：相手のPCで、相手（自分の姿）のシールドが砕ける演出を出すよう知らせる。
[DefaultExecutionOrder(-6000)]
public class NetworkRaceBootstrapper : MonoBehaviour
{
    [Tooltip("相手の見た目に使うレーサーのPrefab（CPURacer.prefab）。計算の部品は起動時に外す")]
    [SerializeField] private GameObject _remoteVisualPrefab;

    [Header("送信")]
    [Tooltip("自分の状態を1秒に何回送るか")]
    [SerializeField] private float _sendRate = 30f;

    [Header("ゴールの順位")]
    [Tooltip("ゴールまでの残りがこの距離（m）になったら、順位の表示を隠す。順位が確定したら出し直す")]
    [SerializeField] private float _hideRankDistance = 50f;

    [Tooltip("ゴールしてから、サーバーの確定をこの秒数待っても来なければ、自分の画面の順位で進める（サーバーが落ちたときなど）")]
    [SerializeField] private float _confirmTimeout = 2f;

    [Header("やりとり（段階2）")]
    [Tooltip("相手の撃った妨害弾を自分のPCに作るときの設定。未設定なら、PlayerのJammer Launcherと同じものを使う")]
    [SerializeField] private JammerProfile _jammerProfile;

    [Tooltip("ブーストの体当たりの結果の予測に使う設定。未設定なら、Playerと同じものを使う")]
    [SerializeField] private BoostHitProfile _boostHitProfile;

    [SerializeField] private bool _showDebugLogs = true;

    private RaceManager _raceManager;
    private PlayerManager _playerManager;
    private RemoteRacer _remoteRacer;
    private NetworkSession _session;
    private int _localSlot;
    private int _remoteSlot;
    private float _sendTimer;
    private bool _isSubscribed;
    private NetworkRemoteJammer _remoteJammer;
    private RankImageView[] _rankViews = new RankImageView[0];

    private bool _isFinishSent;
    private double _localFinishServerTime;
    private float _finishSentRealtime;
    private bool _isPlayerFinishAnnounced;

    // RaceManagerへ渡した、相手のゴールのサーバーの時刻（同じ値を何度も渡さないため）。
    private double _appliedRemoteFinishServerTime = double.NaN;

    public bool IsOnline => _session != null;

    private void Awake()
    {
        NetworkSession session = NetworkSession.Current;
        if (session == null || !session.IsJoined)
        {
            Log("オンラインではないため、通常のレースにします");
            return;
        }

        _raceManager = FindAnyObjectByType<RaceManager>();
        _playerManager = _raceManager != null ? _raceManager.PlayerManager : null;
        if (_raceManager == null || _playerManager == null)
        {
            Debug.LogError("NetworkRaceBootstrapper: シーンに RaceManager が無いか、RaceManager の Player Manager が未設定です。通常のレースにします", this);
            return;
        }

        _session = session;
        _localSlot = session.LocalSlot;
        _remoteSlot = _localSlot == 0 ? 1 : 0;

        if (_remoteVisualPrefab == null)
        {
            Debug.LogWarning("NetworkRaceBootstrapper: Remote Visual Prefab が未設定のため、相手が見えません（接触・体当たりの判定もなし）", this);
        }

        _remoteRacer = RemoteRacer.Create(_remoteVisualPrefab);
        _remoteRacer.SetSlot(_remoteSlot);

        // CPUはオンラインでは走らせない（段階3でサーバーが動かすまで）。
        foreach (GameObject cpu in _raceManager.CpuRacers)
        {
            if (cpu != null)
            {
                cpu.SetActive(false);
            }
        }

        _raceManager.OverrideParticipants(_localSlot, new[] { _remoteRacer.gameObject });
        ReplaceIntro();

        if (_boostHitProfile == null)
        {
            _boostHitProfile = ReadPrivateField<BoostHitProfile>(_playerManager, typeof(RacerManagerBase), "_boostHitProfile");
        }

        if (_boostHitProfile == null)
        {
            Debug.LogWarning("NetworkRaceBootstrapper: Boost Hit Profile が見つからないため、相手にブーストを当てられません", this);
        }

        _remoteRacer.SetBoostHitProfile(_boostHitProfile);
        Log($"オンライン：自分は{NetworkSession.GetPlayerName(_localSlot)}（グリッド{_localSlot}）、相手は{NetworkSession.GetPlayerName(_remoteSlot)}");
    }

    // スタートの演出をNetworkRaceStartGateに差し替える（2人の準備がそろってから元の演出を再生する）。
    private void ReplaceIntro()
    {
        var startGate = GetComponent<NetworkRaceStartGate>();
        if (startGate == null)
        {
            Debug.LogError("NetworkRaceBootstrapper: 同じオブジェクトに NetworkRaceStartGate が無いため、2人のスタートがそろいません", this);
            return;
        }

        // Entryからの画面トランジションは、2人そろうまで真っ黒のままにする（明けるのは読み込みの0.2秒後なので、Awakeのうちに止める）。
        startGate.HoldScreen();

        if (_raceManager.Intro == startGate)
        {
            return;
        }

        startGate.SetInnerIntro(_raceManager.Intro);
        _raceManager.OverrideIntro(startGate);
    }

    private void Start()
    {
        if (_session == null)
        {
            return;
        }

        _raceManager.RacerFinished += OnRacerFinished;
        _raceManager.SetPlayerFinishGate(CanAnnouncePlayerFinish);
        _session.ResultsChanged += OnResultsChanged;
        _session.BoostHitReceived += OnBoostHitReceived;
        _session.RacerEventReceived += OnRacerEventReceived;
        _playerManager.ShieldBlocked += OnPlayerShieldBlocked;
        _isSubscribed = true;

        if (_jammerProfile == null && _playerManager.JammerLauncher != null)
        {
            _jammerProfile = ReadPrivateField<JammerProfile>(_playerManager.JammerLauncher, typeof(JammerLauncher), "_profile");
        }

        _remoteJammer = new NetworkRemoteJammer(_session, _raceManager, _playerManager, _remoteRacer, _jammerProfile, Log);

        _rankViews = FindObjectsByType<RankImageView>(FindObjectsInactive.Include, FindObjectsSortMode.None);
    }

    private void OnDestroy()
    {
        if (!_isSubscribed)
        {
            return;
        }

        if (_raceManager != null)
        {
            _raceManager.RacerFinished -= OnRacerFinished;
            _raceManager.SetPlayerFinishGate(null);
        }

        if (_playerManager != null)
        {
            _playerManager.ShieldBlocked -= OnPlayerShieldBlocked;
        }

        // NetworkSessionはシーンをまたいで残るので、必ず外す。
        if (_session != null)
        {
            _session.ResultsChanged -= OnResultsChanged;
            _session.BoostHitReceived -= OnBoostHitReceived;
            _session.RacerEventReceived -= OnRacerEventReceived;
        }

        _remoteJammer?.Dispose();
        _remoteJammer = null;
    }

    private void LateUpdate()
    {
        if (_session == null || NetworkSession.Current != _session)
        {
            return;
        }

        SendStateIfNeeded();
        UpdateRankVisibility();
        _remoteJammer?.Tick();
    }

    // カウントダウン中・ゴール後も送る（相手の画面で、グリッドに並んだ姿・止まるまでの姿も見えるように）。
    private void SendStateIfNeeded()
    {
        _sendTimer += Time.unscaledDeltaTime;
        float interval = _sendRate > 0f ? 1f / _sendRate : 0f;
        if (_sendTimer < interval)
        {
            return;
        }

        _sendTimer = interval > 0f ? _sendTimer % interval : 0f;
        Transform player = _playerManager.Transform;
        _session.SendLocalState(player.position, player.rotation, _playerManager.Velocity, _playerManager.IsBoosting, _playerManager.IsShielding, _playerManager.IsStunned);
    }

    // ゴールの手前から、自分のゴールが通知される（順位が確定する）まで隠す。
    private void UpdateRankVisibility()
    {
        IReadOnlyRacerData data = _raceManager.PlayerData;
        bool isHidden = false;
        if (data != null && !_isPlayerFinishAnnounced && _raceManager.GoalDistance > 0f)
        {
            isHidden = data.IsFinished || _raceManager.GoalDistance - data.DistanceOnCourse <= _hideRankDistance;
        }

        foreach (RankImageView view in _rankViews)
        {
            if (view != null)
            {
                view.SetSuppressed(isHidden);
            }
        }
    }

    // RaceManagerが、Playerのゴールを通知してよいか毎フレーム聞いてくる（ゴールしたフレームから）。
    private bool CanAnnouncePlayerFinish()
    {
        if (!_isFinishSent)
        {
            SendPlayerFinish();
        }

        if (NetworkSession.Current != _session || !_session.IsRunning)
        {
            Log("サーバーとつながっていないため、自分の画面の順位で進めます");
            return true;
        }

        if (_session.GetConfirmedRank(_localSlot) == 0)
        {
            if (Time.unscaledTime - _finishSentRealtime < _confirmTimeout)
            {
                return false;
            }

            Debug.LogWarning($"NetworkRaceBootstrapper: {_confirmTimeout}秒待っても順位が確定しないため、自分の画面の順位で進めます", this);
            return true;
        }

        ApplyRemoteFinish();
        return true;
    }

    // ゴールしたフレームのうちに送る（RaceManagerのTickの中から呼ばれる）。サーバーの時刻は、ゴールした瞬間に合わせる。
    private void SendPlayerFinish()
    {
        IReadOnlyRacerData data = _raceManager.PlayerData;
        _localFinishServerTime = _session.ServerTime - (_raceManager.ElapsedTime - data.FinishTime);
        _finishSentRealtime = Time.unscaledTime;
        _isFinishSent = true;
        _session.SendFinish(_localFinishServerTime, data.FinishTime);
        Log($"ゴールを送りました（{data.FinishTime:F2}秒、サーバーの時刻 {_localFinishServerTime:F3}）。順位の確定を待ちます");
    }

    private void OnResultsChanged()
    {
        ApplyRemoteFinish();
    }

    // 相手のゴールを、自分のPCの時間（GOからの秒数）に直してRaceManagerへ渡す。
    // 自分がゴール済みなら、自分のタイム＋サーバーの時刻の差（順位の比較が正確になる）。まだなら、今の経過時間から逆算する。
    private void ApplyRemoteFinish()
    {
        double remoteFinishServerTime = _session.GetFinishServerTime(_remoteSlot);
        if (double.IsNaN(remoteFinishServerTime) || remoteFinishServerTime == _appliedRemoteFinishServerTime)
        {
            return;
        }

        IReadOnlyRacerData player = _raceManager.PlayerData;
        float localTime;
        if (_isFinishSent)
        {
            localTime = player.FinishTime + (float)(remoteFinishServerTime - _localFinishServerTime);

            // 同じ時刻のときなど、確定した順位と前後が逆にならないようにする。
            int localRank = _session.GetConfirmedRank(_localSlot);
            int remoteRank = _session.GetConfirmedRank(_remoteSlot);
            if (localRank != 0 && remoteRank != 0)
            {
                if (remoteRank < localRank && localTime >= player.FinishTime)
                {
                    localTime = player.FinishTime - 0.001f;
                }
                else if (remoteRank > localRank && localTime <= player.FinishTime)
                {
                    localTime = player.FinishTime + 0.001f;
                }
            }
        }
        else
        {
            localTime = _raceManager.ElapsedTime - (float)(_session.ServerTime - remoteFinishServerTime);
        }

        _appliedRemoteFinishServerTime = remoteFinishServerTime;
        _raceManager.ConfirmRacerFinish(_remoteRacer.gameObject, localTime);
    }

    // 相手のPCで、相手のブーストが自分に当たったと決まった。効果は自分のPlayerが今のコードのまま判断してかける。
    private void OnBoostHitReceived(int slot, NetworkBoostHit hit)
    {
        if (slot != _remoteSlot)
        {
            return;
        }

        IBoostHitReceiver receiver = _playerManager;
        EBoostHitResult result = receiver.ReceiveBoostHit(new BoostHitInfo(hit.PushDirection, hit.Closeness, hit.HitShell, hit.AttackerForwardSpeed));
        if (result != hit.PredictedResult)
        {
            Log($"相手のブーストを受けた：{result}（相手のPCの予測は {hit.PredictedResult}。届くまでの間に状態が変わったため、相手の画面とずれています）");
        }
        else
        {
            Log($"相手のブーストを受けた：{result}");
        }
    }

    private void OnRacerEventReceived(int slot, ENetworkRacerEvent racerEvent)
    {
        if (slot != _remoteSlot)
        {
            return;
        }

        if (racerEvent == ENetworkRacerEvent.ShieldBlocked)
        {
            _remoteRacer.PlayShieldBlocked();
        }
    }

    private void OnPlayerShieldBlocked()
    {
        if (NetworkSession.Current == _session)
        {
            _session.SendRacerEvent(ENetworkRacerEvent.ShieldBlocked);
        }
    }

    // 他の人のスクリプトを変えずに、Playerと同じ設定のアセットを読むため（Inspectorで設定していないときだけ）。
    private static T ReadPrivateField<T>(object target, Type declaringType, string fieldName) where T : class
    {
        FieldInfo field = declaringType.GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        if (field == null)
        {
            Debug.LogWarning($"NetworkRaceBootstrapper: {declaringType.Name}.{fieldName} が見つかりません（名前が変わったかもしれません）。Inspectorで設定してください");
            return null;
        }

        return field.GetValue(target) as T;
    }

    private void OnRacerFinished(IReadOnlyRacerData data)
    {
        if (!data.IsPlayer)
        {
            return;
        }

        _isPlayerFinishAnnounced = true;
        Log($"自分のゴールを通知：{data.CurrentRank}位（サーバーの確定：{_session.GetConfirmedRank(_localSlot)}位）");
    }

    private void Log(string message)
    {
        if (_showDebugLogs)
        {
            Debug.Log($"NetworkRaceBootstrapper: {message}", this);
        }
    }
}
