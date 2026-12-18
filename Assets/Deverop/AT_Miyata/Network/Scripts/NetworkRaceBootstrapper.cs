using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

// オンライン対戦の部品をまとめた「NetworkRaceRig」プレハブの本体。ゲームシーン（MainScenes/GameScene など）に置くだけで動く。
// ・シーンの物（RaceManager・Player・CPU・スタートの演出）は起動時に自分で探す（Inspectorで結ばない。GameSceneが変わっても移しやすいように）。
// ・RaceManagerのInitialize（GameLifetimeScopeのAwake。実行順-5000）より前に参加者を決める必要があるので、実行順を-6000にしている。
// ・レーサーは担当の機械を決める（段階3）：プレイヤーはそれぞれのPC、CPUはサーバー。担当しないレーサーは代役（RemoteRacer）にする。
//   番号（NetworkRacerIds）：プレイヤーはSlot（0・1）、CPUはRaceManagerのCPUの並び順に2から。グリッドも番号の順（どの機械でも同じ並び）。
// ・プレイヤーのPC（Entryでサーバーにつながり、Slotを割り当てられている）：
//   自分のPlayer＋相手の代役＋CPUの代役（見た目はシーンのCPUを写す）で走る。シーンのCPUは止める。
//   スタートの演出はNetworkRaceStartGate（同じオブジェクト）に差し替え、元の演出はその中から再生する。
// ・サーバー：要らない物（Player・カメラ・UIなど）を止め、2人の代役＋本物のCPUで走る（RaceManagerはPlayerなし）。
//   CPUの状態を全員へ送り、CPUのゴールをNetworkSessionに記録する。
// ・相手が来なかったとき（サーバーが Opponent Wait 秒待って、来た人だけで始めた。2026-12-07）：来なかった人の枠は、人数の上限で外していたCPU
//   （予備のCPU）が走る＝オフラインと同じ8人。サーバーはその形でゲームシーンを読み込み直す（ServerSceneParticipantMask）。
//   プレイヤーのPCは、スタートの時刻と一緒に届く参加者（RaceParticipantMask）を見て、相手の代役を予備のCPUの代役に付け替える。
//   予備のCPUの番号は、ふつうのCPUの続き（FirstCpu＋ふつうのCPUの数＋来なかった枠の順番）。予備のCPUが無いシーンでは、空いた枠の代役を止める。
// ・サーバーが自分の入っていないレースをしている（遅れて来た）とき：その回はオフライン（何もしない）。
// ・CPUなし（プレイヤー2人だけの1v1。サーバーの設定で決まる。2026-12-12）：どの機械でもシーンのCPUを全部止め、CPUの代役も作らない。
//   相手が来るまでサーバーがずっと待つので、来なかった枠は出ない。
// ・オンラインでないとき：何もしない（CPUとの通常のレースのまま）。
// ゴールの順位：代役の画面上の位置は通信の分だけ遅れているので、自分の画面だけでは僅差の順位を決められない。
//   ・ゴールしたら、ゴールした瞬間のサーバーの時刻を送り、サーバーが順位を確定するまでRaceManagerにゴールの通知（演出・記録）を待たせる。
//   ・ほかのレーサーのゴールは、自分のPCの時間に直してRaceManagerへ渡す（順位はタイム順に並ぶので、確定した順位と同じになる）。
//   ・順位の表示（RankImageView）は、ゴールの手前（Hide Rank Distance）から確定するまで隠す（表示が入れ替わって見えないように）。
// レーサー同士のやりとり：効果は、いつも当てられたレーサーの担当の機械がかける。
//   ・ブーストの体当たり：ほかの機械で決まった当たりが届いたら、担当のレーサーのReceiveBoostHitを呼ぶ（シールド・無敵などは今のコードが判断する）。
//   ・妨害弾：NetworkRemoteJammerに任せる。爆弾：NetworkBombSyncに任せる。
//   ・シールドで防いだ：ほかの機械で、そのレーサーの代役のシールドが砕ける演出を出すよう知らせる。
//   ・妨害弾を撃ち始めた：ほかの機械で、そのレーサーの代役の体の攻撃モーションを再生するよう知らせる。
[DefaultExecutionOrder(-6000)]
public class NetworkRaceBootstrapper : MonoBehaviour
{
    // オンラインで走る全員の最大数（2人＋CPU）。順位の数字の画像（UI_number1〜8）が8までなので、オフライン（Player＋CPU 7体）と同じ8人にする（2026-12-07）。
    // 超えた分は、RaceManagerのCPUの並びの後ろから走らせない（どの機械でも同じCPUが外れる）。
    private const int MaxOnlineRacers = 8;

    [Tooltip("プレイヤーの代役の見た目に使うレーサーのPrefab（CPURacer.prefab）。計算の部品は起動時に外す。CPUの代役は、シーンのCPUの見た目を写す")]
    [SerializeField] private GameObject _remoteVisualPrefab;

    [Header("送信")]
    [Tooltip("担当のレーサーの状態を1秒に何回送るか")]
    [SerializeField] private float _sendRate = 30f;

    [Header("ゴールの順位")]
    [Tooltip("ゴールまでの残りがこの距離（m）になったら、順位の表示を隠す。順位が確定したら出し直す")]
    [SerializeField] private float _hideRankDistance = 50f;

    [Tooltip("ゴールしてから、サーバーの確定をこの秒数待っても来なければ、自分の画面の順位で進める（サーバーが落ちたときなど）")]
    [SerializeField] private float _confirmTimeout = 2f;

    [Header("やりとり")]
    [Tooltip("ほかの機械の撃った妨害弾をこの機械に作るときの設定。未設定なら、発射台と同じものを使う")]
    [SerializeField] private JammerProfile _jammerProfile;

    [Tooltip("ブーストの体当たりの結果の予測に使う設定（プレイヤーの代役）。未設定なら、Playerと同じものを使う")]
    [SerializeField] private BoostHitProfile _boostHitProfile;

    [SerializeField] private bool _showDebugLogs = true;

    private RaceManager _raceManager;
    private PlayerManager _playerManager;
    private NetworkSession _session;
    private NetworkRacerTable _table;
    private bool _isServer;
    private int _localSlot = -1;
    private float _sendTimer;
    private bool _isSubscribed;
    private NetworkRemoteJammer _remoteJammer;
    private NetworkBombSync _bombSync;
    private RankImageView[] _rankViews = new RankImageView[0];

    // プレイヤーのPC：相手の代役・予備のCPU・ふつうのCPUの数（相手が来なかったときに付け替えるため）。
    private RemoteRacer _opponentProxy;
    private readonly List<GameObject> _spareCpus = new List<GameObject>();
    private int _regularCpuCount;
    private bool _isParticipantsApplied;

    // シールドの受け口（外すため）。
    private readonly List<(RacerManagerBase Racer, Action Handler)> _shieldHandlers = new List<(RacerManagerBase, Action)>();

    // 妨害弾を撃ち始めた受け口（外すため）。
    private readonly List<(JammerLauncher Launcher, Action Handler)> _fireHandlers = new List<(JammerLauncher, Action)>();

    // サーバー：状態を送るCPU（番号とレーサー）。送るときの入れ物は使い回す。
    private readonly List<int> _cpuIds = new List<int>();
    private readonly List<RacerManagerBase> _cpuRacers = new List<RacerManagerBase>();
    private readonly List<NetworkRacerSnapshot> _cpuStates = new List<NetworkRacerSnapshot>();

    private bool _isFinishSent;
    private double _localFinishServerTime;
    private float _finishSentRealtime;
    private bool _isPlayerFinishAnnounced;

    // RaceManagerへ渡した、ほかのレーサーのゴールのサーバーの時刻と順位（同じ値を何度も渡さないため）。
    private readonly double[] _appliedFinishServerTimes = new double[NetworkRacerIds.Max];
    private readonly int[] _appliedRanks = new int[NetworkRacerIds.Max];

    public bool IsOnline => _session != null;

    private void Awake()
    {
        for (int i = 0; i < NetworkRacerIds.Max; i++)
        {
            _appliedFinishServerTimes[i] = double.NaN;
        }

        NetworkSession session = NetworkSession.Current;
        bool isClient = session != null && session.IsJoined;
        bool isServer = session != null && session.IsServer;
        if (!isClient && !isServer)
        {
            Log("オンラインではないため、通常のレースにします");
            return;
        }

        if (isClient && session.IsExcludedFromRace)
        {
            Log("サーバーは自分の入っていないレースをしているため、この回はオフライン（通常のレース）にします");
            return;
        }

        _raceManager = FindAnyObjectByType<RaceManager>();
        _playerManager = _raceManager != null ? _raceManager.PlayerManager : null;
        if (_raceManager == null || (isClient && _playerManager == null))
        {
            Debug.LogError("NetworkRaceBootstrapper: シーンに RaceManager が無いか、RaceManager の Player Manager が未設定です。通常のレースにします", this);
            return;
        }

        _session = session;
        _isServer = isServer;
        _table = new NetworkRacerTable(_raceManager);

        if (_remoteVisualPrefab == null)
        {
            Debug.LogWarning("NetworkRaceBootstrapper: Remote Visual Prefab が未設定のため、プレイヤーの代役が見えません（接触・体当たりの判定もなし）", this);
        }

        if (_boostHitProfile == null && _playerManager != null)
        {
            _boostHitProfile = ReadPrivateField<BoostHitProfile>(_playerManager, typeof(RacerManagerBase), "_boostHitProfile");
        }

        if (_isServer)
        {
            SetUpServer();
        }
        else
        {
            SetUpClient();
        }
    }

    // プレイヤーのPC：自分のPlayer＋相手の代役＋CPUの代役。
    private void SetUpClient()
    {
        _localSlot = _session.LocalSlot;
        _table.AddOwned(_localSlot, _playerManager);

        var others = new List<GameObject>();
        int remoteSlot = _localSlot == 0 ? 1 : 0;
        _opponentProxy = CreatePlayerProxy(remoteSlot);
        others.Add(_opponentProxy.gameObject);

        List<GameObject> cpus = CollectCpus(_spareCpus);
        _regularCpuCount = cpus.Count;
        for (int i = 0; i < cpus.Count; i++)
        {
            GameObject cpu = cpus[i];
            cpu.SetActive(false);
            int racerId = NetworkRacerIds.FirstCpu + i;
            RemoteRacer proxy = RemoteRacer.Create(cpu, racerId, NetworkSession.GetRacerName(racerId));
            proxy.SetBoostHitProfile(ReadCpuBoostHitProfile(cpu));
            _table.AddProxy(proxy);
            others.Add(proxy.gameObject);
        }

        // 数えなかったCPU（IRacerが無い・人数を超えた）も止める。
        foreach (GameObject cpu in _raceManager.CpuRacers)
        {
            if (cpu != null)
            {
                cpu.SetActive(false);
            }
        }

        _raceManager.OverrideParticipants(_localSlot, others.ToArray());
        ReplaceIntro(-1);
        Log($"オンライン：自分は{NetworkSession.GetPlayerName(_localSlot)}（グリッド{_localSlot}）、相手は{NetworkSession.GetPlayerName(remoteSlot)}、CPUの代役 {cpus.Count}体");
    }

    // サーバー：要らない物を止め、2人の代役＋本物のCPU。来なかった人の枠（ServerSceneParticipantMaskに無いSlot）は予備のCPU。
    private void SetUpServer()
    {
        List<string> stopped = NetworkServerScene.Strip(gameObject.scene);
        Log($"サーバー：CPUのレースに要らない物を止めました（{stopped.Count}個）：{string.Join("、", stopped)}");

        var spares = new List<GameObject>();
        List<GameObject> cpus = CollectCpus(spares);
        byte participantMask = _session.ServerSceneParticipantMask;

        // グリッドの順：Slot 0・1（プレイヤーの代役か予備のCPU）、ふつうのCPU。番号：ふつうのCPUが2から、予備のCPUはその続き。
        var participants = new List<GameObject>();
        var usedSpares = new List<GameObject>();
        int playerProxyCount = 0;
        for (int slot = 0; slot < NetworkSession.MaxPlayers; slot++)
        {
            if (NetworkSession.IsInMask(participantMask, slot))
            {
                participants.Add(CreatePlayerProxy(slot).gameObject);
                playerProxyCount++;
                continue;
            }

            if (usedSpares.Count < spares.Count)
            {
                GameObject spare = spares[usedSpares.Count];
                usedSpares.Add(spare);
                participants.Add(spare);
                Log($"{NetworkSession.GetPlayerName(slot)} は来なかったため、その枠を {spare.name} が走ります");
                continue;
            }

            // 予備のCPUが無い：代役は置くが止めておく（その枠は空く）。
            RemoteRacer empty = CreatePlayerProxy(slot);
            empty.gameObject.SetActive(false);
            participants.Add(empty.gameObject);
            Debug.LogWarning($"NetworkRaceBootstrapper: {NetworkSession.GetPlayerName(slot)} は来なかったが、代わりに走らせる予備のCPUがありません", this);
        }

        var ownedCpus = new List<GameObject>(cpus);
        ownedCpus.AddRange(usedSpares);
        for (int i = 0; i < ownedCpus.Count; i++)
        {
            int racerId = NetworkRacerIds.FirstCpu + i;
            RacerManagerBase cpu = ownedCpus[i].GetComponent<RacerManagerBase>();
            if (cpu != null)
            {
                _table.AddOwned(racerId, cpu);
                _cpuIds.Add(racerId);
                _cpuRacers.Add(cpu);
                _cpuStates.Add(default);
            }
            else
            {
                Debug.LogWarning($"NetworkRaceBootstrapper: {ownedCpus[i].name} に RacerManagerBase が無いため、状態を送れません", ownedCpus[i]);
            }
        }

        participants.AddRange(cpus);

        // 使わないCPU（IRacerが無い・人数を超えた予備）は止める。
        foreach (GameObject cpu in _raceManager.CpuRacers)
        {
            if (cpu != null && !ownedCpus.Contains(cpu))
            {
                cpu.SetActive(false);
            }
        }

        _raceManager.OverrideParticipants(-1, participants.ToArray());
        ReplaceIntro(ownedCpus.Count);
        Log($"サーバー：プレイヤーの代役 {playerProxyCount}体、CPU {ownedCpus.Count}体で走らせます");
    }

    private RemoteRacer CreatePlayerProxy(int slot)
    {
        RemoteRacer proxy = RemoteRacer.Create(_remoteVisualPrefab, slot, NetworkSession.GetPlayerName(slot));
        if (_boostHitProfile == null)
        {
            Debug.LogWarning("NetworkRaceBootstrapper: Boost Hit Profile が見つからないため、プレイヤーの代役にブーストを当てられません", this);
        }

        proxy.SetBoostHitProfile(_boostHitProfile);
        _table.AddProxy(proxy);
        return proxy;
    }

    // 番号を付けるCPU：RaceManagerのCPUの並び順で、IRacerを持つもの（RaceManagerと同じ数え方。どの機械でも同じ並び）。
    // 全員でMaxOnlineRacers人までにする。超えた分はsparesに入れる（相手が来なかったとき、その枠を走る予備のCPU）。
    // CPUなし（1v1）なら、どちらも空（呼んだ側が、シーンのCPUを全部止める）。
    private List<GameObject> CollectCpus(List<GameObject> spares)
    {
        if (_session.IsNoCpu)
        {
            Log("CPUなし（プレイヤー2人だけの1v1）のため、シーンのCPUは走らせません");
            return new List<GameObject>();
        }

        int maxCpus = Mathf.Min(MaxOnlineRacers, NetworkRacerIds.Max) - NetworkSession.MaxPlayers;
        var cpus = new List<GameObject>();
        foreach (GameObject cpu in _raceManager.CpuRacers)
        {
            if (cpu == null || cpu.GetComponent<IRacer>() == null)
            {
                continue;
            }

            if (cpus.Count >= maxCpus)
            {
                if (NetworkRacerIds.FirstCpu + cpus.Count + spares.Count < NetworkRacerIds.Max)
                {
                    spares.Add(cpu);
                }

                Log($"{cpu.name} は、2人そろったときは走らせません（全員で{MaxOnlineRacers}人まで。CPUは{maxCpus}体）。相手が来なかったときは、その枠を走ります");
                continue;
            }

            cpus.Add(cpu);
        }

        return cpus;
    }

    private BoostHitProfile ReadCpuBoostHitProfile(GameObject cpu)
    {
        RacerManagerBase racer = cpu.GetComponent<RacerManagerBase>();
        BoostHitProfile profile = racer != null ? ReadPrivateField<BoostHitProfile>(racer, typeof(RacerManagerBase), "_boostHitProfile") : null;
        return profile != null ? profile : _boostHitProfile;
    }

    // スタートの演出をNetworkRaceStartGateに差し替える。serverCpuCountが0以上ならサーバー（演出は再生しない）。
    private void ReplaceIntro(int serverCpuCount)
    {
        var startGate = GetComponent<NetworkRaceStartGate>();
        if (startGate == null)
        {
            Debug.LogError("NetworkRaceBootstrapper: 同じオブジェクトに NetworkRaceStartGate が無いため、スタートがそろいません", this);
            if (serverCpuCount >= 0)
            {
                _session.SetServerSceneReady(serverCpuCount);
            }

            return;
        }

        if (serverCpuCount >= 0)
        {
            startGate.SetServerMode(serverCpuCount);
        }
        else
        {
            // Entryからの画面トランジションは、2人そろうまで真っ黒のままにする（明けるのは読み込みの0.2秒後なので、Awakeのうちに止める）。
            startGate.HoldScreen();
        }

        if (_raceManager.Intro == startGate)
        {
            return;
        }

        if (serverCpuCount < 0)
        {
            startGate.SetInnerIntro(_raceManager.Intro);
        }

        _raceManager.OverrideIntro(startGate);
    }

    private void Start()
    {
        if (_session == null)
        {
            return;
        }

        _raceManager.RacerFinished += OnRacerFinished;
        _session.ResultsChanged += OnResultsChanged;
        _session.BoostHitReceived += OnBoostHitReceived;
        _session.RacerEventReceived += OnRacerEventReceived;
        _isSubscribed = true;

        if (!_isServer)
        {
            _raceManager.SetPlayerFinishGate(CanAnnouncePlayerFinish);
            _rankViews = FindObjectsByType<RankImageView>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        }

        foreach (KeyValuePair<int, RacerManagerBase> pair in _table.Owned)
        {
            int racerId = pair.Key;
            Action handler = () => SendRacerEvent(racerId, ENetworkRacerEvent.ShieldBlocked);
            pair.Value.ShieldBlocked += handler;
            _shieldHandlers.Add((pair.Value, handler));

            JammerLauncher launcher = pair.Value.JammerLauncher;
            if (launcher != null)
            {
                Action fireHandler = () => SendRacerEvent(racerId, ENetworkRacerEvent.JammerFireStarted);
                launcher.FireStarted += fireHandler;
                _fireHandlers.Add((launcher, fireHandler));
            }
        }

        _remoteJammer = new NetworkRemoteJammer(_session, _raceManager, _table, _jammerProfile, Log);
        _bombSync = new NetworkBombSync(_session, Log);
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
            if (!_isServer)
            {
                _raceManager.SetPlayerFinishGate(null);
            }
        }

        foreach ((RacerManagerBase racer, Action handler) in _shieldHandlers)
        {
            if (racer != null)
            {
                racer.ShieldBlocked -= handler;
            }
        }

        _shieldHandlers.Clear();

        foreach ((JammerLauncher launcher, Action handler) in _fireHandlers)
        {
            if (launcher != null)
            {
                launcher.FireStarted -= handler;
            }
        }

        _fireHandlers.Clear();

        // NetworkSessionはシーンをまたいで残るので、必ず外す。
        if (_session != null)
        {
            _session.ResultsChanged -= OnResultsChanged;
            _session.BoostHitReceived -= OnBoostHitReceived;
            _session.RacerEventReceived -= OnRacerEventReceived;
        }

        _remoteJammer?.Dispose();
        _remoteJammer = null;
        _bombSync?.Dispose();
        _bombSync = null;
    }

    private void LateUpdate()
    {
        if (_session == null || NetworkSession.Current != _session)
        {
            return;
        }

        ApplyParticipantsIfNeeded();
        SendStateIfNeeded();
        ApplyOtherFinishes();
        if (!_isServer)
        {
            UpdateRankVisibility();
        }

        _remoteJammer?.Tick();
        _bombSync?.Tick();
    }

    // プレイヤーのPC：スタートの時刻と一緒に参加者が届いたら、相手が来なかったときは相手の代役を予備のCPUの代役に付け替える。
    private void ApplyParticipantsIfNeeded()
    {
        if (_isServer || _isParticipantsApplied || !_session.HasRaceStartTime || _opponentProxy == null)
        {
            return;
        }

        _isParticipantsApplied = true;
        int remoteSlot = _opponentProxy.RacerId;
        if (NetworkSession.IsInMask(_session.RaceParticipantMask, remoteSlot))
        {
            return;
        }

        // 来なかった枠は相手の1つだけなので、予備のCPUの1体目（サーバーと同じ決め方）。
        if (_spareCpus.Count == 0)
        {
            _opponentProxy.gameObject.SetActive(false);
            Log($"{NetworkSession.GetPlayerName(remoteSlot)} は来ませんでした（代わりに走る予備のCPUが無いため、その枠は空きます）");
            return;
        }

        int spareId = NetworkRacerIds.FirstCpu + _regularCpuCount;
        _opponentProxy.ChangeRacerId(spareId, NetworkSession.GetRacerName(spareId));
        _opponentProxy.SetBoostHitProfile(ReadCpuBoostHitProfile(_spareCpus[0]));
        _table.RemapProxy(_opponentProxy, remoteSlot);
        Log($"{NetworkSession.GetPlayerName(remoteSlot)} は来なかったため、その枠を {_spareCpus[0].name}（{NetworkSession.GetRacerName(spareId)}）が走ります");
    }

    // カウントダウン中・ゴール後も送る（ほかの画面で、グリッドに並んだ姿・止まるまでの姿も見えるように）。
    private void SendStateIfNeeded()
    {
        _sendTimer += Time.unscaledDeltaTime;
        float interval = _sendRate > 0f ? 1f / _sendRate : 0f;
        if (_sendTimer < interval)
        {
            return;
        }

        _sendTimer = interval > 0f ? _sendTimer % interval : 0f;
        if (!_isServer)
        {
            Transform player = _playerManager.Transform;
            _session.SendLocalState(player.position, player.rotation, _playerManager.Velocity, _playerManager.IsBoosting, _playerManager.IsShielding, _playerManager.IsStunned);
            return;
        }

        for (int i = 0; i < _cpuRacers.Count; i++)
        {
            RacerManagerBase cpu = _cpuRacers[i];
            if (cpu == null)
            {
                continue;
            }

            Transform cpuTransform = cpu.Transform;
            _cpuStates[i] = new NetworkRacerSnapshot
            {
                Position = cpuTransform.position,
                Rotation = cpuTransform.rotation,
                Velocity = cpu.Velocity,
                IsBoosting = cpu.IsBoosting,
                IsShielding = cpu.IsShielding,
                IsStunned = cpu.IsStunned,
            };
        }

        _session.SendCpuStates(_cpuIds, _cpuStates);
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

        ApplyOtherFinishes();
        return true;
    }

    // ゴールしたフレームのうちに送る（RaceManagerのTickの中から呼ばれる）。サーバーの時刻は、ゴールした瞬間に合わせる。
    private void SendPlayerFinish()
    {
        IReadOnlyRacerData data = _raceManager.PlayerData;
        _localFinishServerTime = ToFinishServerTime(data.FinishTime);
        _finishSentRealtime = Time.unscaledTime;
        _isFinishSent = true;
        _session.SendFinish(_localFinishServerTime, data.FinishTime);
        Log($"ゴールを送りました（{data.FinishTime:F2}秒、サーバーの時刻 {_localFinishServerTime:F3}）。順位の確定を待ちます");
    }

    // GOからの秒数（この機械）を、サーバーの時刻に直す。
    private double ToFinishServerTime(float finishTime)
    {
        return _session.ServerTime - (_raceManager.ElapsedTime - finishTime);
    }

    private void OnResultsChanged()
    {
        ApplyOtherFinishes();
    }

    // 代役のゴール（サーバーに記録・確定したもの）を、この機械の時間（GOからの秒数）に直してRaceManagerへ渡す。
    // 自分がゴール済みなら、自分のタイム＋サーバーの時刻の差（順位の比較が正確になる）。まだなら、今の経過時間から逆算する。
    private void ApplyOtherFinishes()
    {
        if (_table == null)
        {
            return;
        }

        foreach (KeyValuePair<int, RemoteRacer> pair in _table.Proxies)
        {
            int racerId = pair.Key;
            double finishServerTime = _session.GetFinishServerTime(racerId);
            int rank = _session.GetConfirmedRank(racerId);
            if (double.IsNaN(finishServerTime) || pair.Value == null)
            {
                continue;
            }

            if (finishServerTime == _appliedFinishServerTimes[racerId] && rank == _appliedRanks[racerId])
            {
                continue;
            }

            float localTime = ToLocalFinishTime(racerId, finishServerTime);
            _appliedFinishServerTimes[racerId] = finishServerTime;
            _appliedRanks[racerId] = rank;
            _raceManager.ConfirmRacerFinish(pair.Value.gameObject, localTime);
        }
    }

    private float ToLocalFinishTime(int racerId, double finishServerTime)
    {
        IReadOnlyRacerData player = _raceManager.PlayerData;
        if (!_isFinishSent || player == null)
        {
            return _raceManager.ElapsedTime - (float)(_session.ServerTime - finishServerTime);
        }

        float localTime = player.FinishTime + (float)(finishServerTime - _localFinishServerTime);

        // 同じ時刻のときなど、確定した順位と自分との前後が逆にならないようにする。
        int localRank = _session.GetConfirmedRank(_localSlot);
        int otherRank = _session.GetConfirmedRank(racerId);
        if (localRank != 0 && otherRank != 0)
        {
            if (otherRank < localRank && localTime >= player.FinishTime)
            {
                localTime = player.FinishTime - 0.001f * (localRank - otherRank);
            }
            else if (otherRank > localRank && localTime <= player.FinishTime)
            {
                localTime = player.FinishTime + 0.001f * (otherRank - localRank);
            }
        }

        return localTime;
    }

    // ほかの機械で、担当のレーサーにブーストが当たったと決まった。効果は担当のレーサーが今のコードのまま判断してかける。
    private void OnBoostHitReceived(NetworkBoostHit hit)
    {
        if (!_table.TryGetOwned(hit.TargetId, out RacerManagerBase target))
        {
            return;
        }

        IBoostHitReceiver receiver = target;
        EBoostHitResult result = receiver.ReceiveBoostHit(new BoostHitInfo(hit.PushDirection, hit.Closeness, hit.HitShell, hit.AttackerForwardSpeed));
        string attacker = NetworkRacerIds.IsValid(hit.AttackerId) ? NetworkSession.GetRacerName(hit.AttackerId) : "CPU";
        string targetName = NetworkSession.GetRacerName(hit.TargetId);
        if (result != hit.PredictedResult)
        {
            Log($"{attacker} のブーストを {targetName} が受けた：{result}（当てた機械の予測は {hit.PredictedResult}。届くまでの間に状態が変わったため、画面がずれています）");
        }
        else
        {
            Log($"{attacker} のブーストを {targetName} が受けた：{result}");
        }
    }

    private void OnRacerEventReceived(int racerId, ENetworkRacerEvent racerEvent)
    {
        if (!_table.TryGetProxy(racerId, out RemoteRacer proxy))
        {
            return;
        }

        switch (racerEvent)
        {
            case ENetworkRacerEvent.ShieldBlocked:
                proxy.PlayShieldBlocked();
                break;

            case ENetworkRacerEvent.JammerFireStarted:
                proxy.PlayJammerFire();
                break;
        }
    }

    private void SendRacerEvent(int racerId, ENetworkRacerEvent racerEvent)
    {
        if (NetworkSession.Current == _session)
        {
            _session.SendRacerEvent(racerId, racerEvent);
        }
    }

    // 他の人のスクリプトを変えずに、同じ設定のアセットを読むため（Inspectorで設定していないときだけ）。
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
        if (data.IsPlayer)
        {
            _isPlayerFinishAnnounced = true;
            Log($"自分のゴールを通知：{data.CurrentRank}位（サーバーの確定：{_session.GetConfirmedRank(_localSlot)}位）");
            return;
        }

        // サーバー：担当のCPUのゴールを記録する（代役のゴールはプレイヤーのPCから届くので、ここでは記録しない）。
        if (!_isServer)
        {
            return;
        }

        int racerId = _table.GetId(data.Transform);
        if (racerId < NetworkRacerIds.FirstCpu || !_table.TryGetOwned(racerId, out _))
        {
            return;
        }

        _session.RecordCpuFinish(racerId, ToFinishServerTime(data.FinishTime), data.FinishTime);
    }

    private void Log(string message)
    {
        if (_showDebugLogs)
        {
            Debug.Log($"NetworkRaceBootstrapper: {message}", this);
        }
    }
}
