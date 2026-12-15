using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;

// オンライン対戦の接続と通信をまとめる窓口（シーンをまたいで残る。static Current）。
// 構成：サーバー（描画しなくてよい）＋プレイヤー2人（Client）。
// ・レーサーごとに担当の機械を決める（段階3）：プレイヤーはそれぞれのPC、CPUはサーバー。担当の機械がそのレーサーを計算し、状態を送る。
//   レーサーは「ネットワークの番号」で表す（NetworkRacerIds：プレイヤーはSlot 0・1、CPUは2から）。
// ・プレイヤーのPCは自分のPlayerの状態をサーバーへ送り、サーバーはもう1人へ中継する。サーバーはCPUの状態を全員へ送る。
// ・サーバーは、Slotの割り当て、スタート・カウントダウンの時刻の決定、全員のゴールの順位の確定を受け持つ。
// NetworkObjectは使わず、名前付きメッセージ（CustomMessagingManager）だけでやりとりする。
// ゲームシーンへは、各プレイヤーがいつもの流れ（Entry → GameScene）で自分のタイミングで移る（サーバーは読み込みを指示しない。
// NetworkManagerのシーン管理も使わない）。そろえるのはゲームシーンに入ってから：NetworkRaceStartGateが「準備完了」を送り、
// 2人＋サーバーのゲームシーンの準備がそろったらサーバーがスタートの時刻を送る（その時刻に画面が明けてスタートの演出）。
// 演出が終わったら「演出の終わり」を送り、2人そろったらサーバーがカウントダウンの時刻を送る。
// サーバーは、1人目が参加したらゲームシーン（CPUを動かす）を読み込む。レースが終わったら、次のレースの準備完了が届いたときに読み込み直す。
// 相手を待つ（2026-12-07）：最初の準備完了から Opponent Wait 秒（初期値15）たってもそろわなければ、準備ができた人だけで始める。
//   来なかった人の枠はCPU（オフラインと同じ8人）。サーバーはその形でゲームシーンを読み込み直してから始める。
//   参加者はMR.Players・MR.Startで知らせる。レースに入っていない人（遅れて来た）は、その回はオフラインで走る。
// レーサー同士のやりとり（体当たり・妨害弾・リング・演出・爆弾）：サーバーは宛先の担当の機械へ届ける（全員宛てなら送った機械以外の全員へ）。
//   サーバーが担当のもの（CPU宛て・全員宛て）は、サーバーでもイベントを出す。
public class NetworkSession : MonoBehaviour
{
    public const int MaxPlayers = 2;
    public const ushort DefaultPort = 7777;

    // プレイヤー全員（Slotのビット）。
    public const byte AllPlayersMask = (1 << MaxPlayers) - 1;

    // 相手を待つ秒数の初期値（NetworkLaunchSettings・Inspectorで変えられる）。
    public const float DefaultOpponentWaitSeconds = 15f;

    // ゴールした人の順位を確定するまでに待つ秒数（サーバーの時刻で）。ほかの人がそれより早くゴールしていれば、この間に知らせが届く
    // （LANの通信の遅れ＋Clientのサーバーの時刻の推定の遅れより長くする）。
    public const double FinishConfirmMargin = 0.3d;

    private const string SlotMessage = "MR.Slot";
    private const string PlayersMessage = "MR.Players";
    private const string ReadyMessage = "MR.Ready";
    private const string StartMessage = "MR.Start";
    private const string IntroDoneMessage = "MR.IntroDone";
    private const string CountdownMessage = "MR.Countdown";
    private const string StateMessage = "MR.State";
    private const string CpuStatesMessage = "MR.CpuStates";
    private const string FinishMessage = "MR.Finish";
    private const string ResultMessage = "MR.Result";

    // レーサー同士のやりとり。先頭に宛先（ルート）を付けて送り、サーバーが届け先を決める。
    private const string BoostHitMessage = "MR.BoostHit";
    private const string JammerFireMessage = "MR.JammerFire";
    private const string JammerResultMessage = "MR.JammerResult";
    private const string RingSwapMessage = "MR.RingSwap";
    private const string EventMessage = "MR.Event";
    private const string BombMessage = "MR.Bomb";

    private static readonly string[] InteractionMessages = { BoostHitMessage, JammerFireMessage, JammerResultMessage, RingSwapMessage, EventMessage, BombMessage };

    // やりとりの宛先：全員（送った機械以外）。それ以外の値はレーサーの番号で、そのレーサーの担当の機械へ届ける。
    private const int RouteBroadcast = -2;

    // 補間用に1人分で持っておく状態の数（30回/秒で約2秒分）。
    private const int MaxSnapshotsPerRacer = 64;

    private const byte FlagBoosting = 1 << 0;
    private const byte FlagShielding = 1 << 1;
    private const byte FlagStunned = 1 << 2;

    private enum EServerPhase
    {
        // 接続を受け付け、2人の準備完了（ゲームシーンでの配置が終わった）とサーバーのゲームシーンの準備を待っている。
        Lobby,

        // スタートの時刻を送った後。接続している全員の順位が確定したらLobbyに戻る。
        Racing,
    }

    private NetworkManager _networkManager;
    private UnityTransport _transport;

    // サーバー側：ClientのIDとSlotの対応。
    private readonly Dictionary<ulong, int> _slotByClientId = new Dictionary<ulong, int>();
    private readonly bool[] _isSlotReady = new bool[MaxPlayers];
    private readonly bool[] _isSlotIntroDone = new bool[MaxPlayers];
    private EServerPhase _serverPhase = EServerPhase.Lobby;
    private float _startDelay = 1f;

    // 2人の演出の終わりがそろってから、カウントダウンを始めるまでの秒数（届くまでの遅れを吸収するため）。
    private float _countdownDelay = 0.3f;

    // サーバー側：CPUを動かすゲームシーン。
    private string _serverGameSceneName;

    // サーバー側：今のゲームシーンが、まだレースに使っていない（読み込み直さなくてよい）か。
    private bool _isServerSceneFresh;

    // サーバー側：ゲームシーンで配置が終わった（NetworkRaceStartGateが知らせる）。
    private bool _isServerSceneReady;

    // サーバー側：ゲームシーンのCPUの数（番号は FirstCpu から）。順位の確定で、全員がゴールしたかを見るのに使う。
    private int _serverCpuCount;

    // サーバー側：相手を待つ秒数。最初の準備完了からこの秒数たってもそろわなければ、準備ができた人だけで始める（空いた枠はCPU）。
    private float _opponentWaitSeconds = DefaultOpponentWaitSeconds;

    // 両方：CPUなし（プレイヤー2人だけの1v1）。サーバーの設定で決まり、ClientにはMR.Slotと一緒に届く。
    // このときは相手が来るまでずっと待つ（Opponent Wait を使わない。空いた枠を走らせるCPUがいないため）。
    private bool _isNoCpu;

    // サーバー側：最初の準備完了の時刻（Time.unscaledTime）。まだなら負。
    private float _firstReadyRealtime = -1f;

    // サーバー側：今のレース（または始める準備中のレース）に参加するプレイヤー（Slotのビット）。決まっていなければ0。
    private byte _participantMask;

    // サーバー側：今のゲームシーンを読み込んだときの参加者（いない枠はNetworkRaceBootstrapperがCPUにする）。
    private byte _loadedSceneMask = AllPlayersMask;

    // Client側：サーバーのレースの参加者（MR.Players）。レースをしていなければ0。
    private byte _serverRaceMask;

    // サーバー側：プレイヤーのPCからの「サーバーはいますか」に返事をする（自動でサーバーを見つけるため）。
    private NetworkDiscoveryResponder _discoveryResponder;

    // Client側：つながるまでのログを出さない（NetworkConnectorが数秒ごとにやり直すため）。
    private bool _isQuietUntilJoined;

    // 両方：ゴールの記録（レーサーの番号ごと。まだならNaN）。タイムは担当の機械で測ったGOからの秒数（表示用）。
    private readonly float[] _finishTimes = new float[NetworkRacerIds.Max];

    // 両方：ゴールした瞬間のサーバーの時刻（まだならNaN）。どの機械でも同じ時計なので、順位はこれで決める。
    private readonly double[] _finishServerTimes = new double[NetworkRacerIds.Max];

    // 両方：サーバーが確定した順位（まだなら0）。
    private readonly int[] _confirmedRanks = new int[NetworkRacerIds.Max];

    // 両方：届いたレーサーの状態（番号ごと、古い順）。Clientは相手のプレイヤーとCPU、サーバーは2人のプレイヤー。
    private readonly List<NetworkRacerSnapshot>[] _snapshots = new List<NetworkRacerSnapshot>[NetworkRacerIds.Max];

    // Client側：接続中のSlot（自分も含む）。
    private readonly bool[] _isSlotConnected = new bool[MaxPlayers];

    public static NetworkSession Current { get; private set; }

    public ENetworkRole Role { get; private set; } = ENetworkRole.None;

    // 自分のSlot（0か1）。サーバー・未割り当てのときは-1。
    public int LocalSlot { get; private set; } = -1;

    // スタートの時刻（サーバーの時間軸の秒）。まだ届いていなければNaN。
    public double RaceStartServerTime { get; private set; } = double.NaN;

    public bool HasRaceStartTime => !double.IsNaN(RaceStartServerTime);

    // カウントダウンを始める時刻（サーバーの時間軸の秒）。まだ届いていなければNaN。
    public double CountdownServerTime { get; private set; } = double.NaN;

    public bool HasCountdownTime => !double.IsNaN(CountdownServerTime);

    // 画面に出す、今の状態の説明。
    public string StatusText { get; private set; } = "";

    // サーバーの時間軸の今の時刻（秒）。Clientでは推定値。
    public double ServerTime => _networkManager != null ? _networkManager.ServerTime.Time : 0d;

    public bool IsRunning => _networkManager != null && _networkManager.IsListening;

    // Clientで、サーバーにつながってSlotを割り当てられた（オンラインのレースができる）。
    public bool IsJoined => Role == ENetworkRole.Client && LocalSlot >= 0 && IsRunning;

    public bool IsServer => Role == ENetworkRole.Server && IsRunning;

    // サーバー：今のゲームシーンの参加者（Slotのビット）。いない枠はCPUにする。
    public byte ServerSceneParticipantMask => _loadedSceneMask;

    // Client：始まるレースの参加者（MR.Start。届くまではAllPlayersMask）。相手がいなければ、相手の枠はCPU。
    public byte RaceParticipantMask { get; private set; } = AllPlayersMask;

    // Client：サーバーが、自分の入っていないレースをしている（遅れて来た。この回はオフラインで走る）。
    public bool IsExcludedFromRace => Role == ENetworkRole.Client && LocalSlot >= 0 && _serverRaceMask != 0 && !IsInMask(_serverRaceMask, LocalSlot);

    public static bool IsInMask(byte mask, int slot)
    {
        return slot >= 0 && slot < MaxPlayers && (mask & (1 << slot)) != 0;
    }

    // CPUなし（プレイヤー2人だけの1v1）か。Clientでは、MR.Slotが届いてから正しい値になる（参加した後に読む）。
    public bool IsNoCpu => _isNoCpu;

    public int ConnectedPlayerCount => Role == ENetworkRole.Server ? _slotByClientId.Count : CountConnectedSlots();

    // ゴールの記録が変わったとき。
    public event Action ResultsChanged;

    // 相手が切断したとき（引数はSlot）。
    public event Action<int> PlayerLeft;

    // 以下はレーサー同士のやりとりを受け取ったとき（この機械が担当するもの・全員宛てのもの）。
    public event Action<NetworkBoostHit> BoostHitReceived;

    public event Action<NetworkJammerFire> JammerFireReceived;

    public event Action<NetworkJammerResult> JammerResultReceived;

    // 引数はリングの位置（妨害弾が狙う位置）。
    public event Action<Vector3> RingSwapReceived;

    // 引数はレーサーの番号と演出。
    public event Action<int, ENetworkRacerEvent> RacerEventReceived;

    // 引数は爆発した爆弾の位置。
    public event Action<Vector3> BombExplodedReceived;

    // サーバーとして起動する。サーバーは描画しないので、垂直同期に頼らずフレームレートの上限（frameRate）を決める
    // （決めないと全速で回ってCPUを使い切る）。gameSceneNameは、CPUを動かすゲームシーン（1人目が参加したら読み込む）。
    // opponentWaitSecondsは、最初の準備完了から相手を待つ秒数。noCpuなら、CPUなし（プレイヤー2人だけの1v1）で、相手が来るまでずっと待つ。
    public static NetworkSession StartServer(ushort port, int frameRate, string gameSceneName, float opponentWaitSeconds, bool noCpu)
    {
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = frameRate;

        NetworkSession session = Create();
        session.Role = ENetworkRole.Server;
        session._serverGameSceneName = gameSceneName;
        session._opponentWaitSeconds = Mathf.Max(0f, opponentWaitSeconds);
        session._isNoCpu = noCpu;
        session._transport.SetConnectionData("0.0.0.0", port);
        session._networkManager.ConnectionApprovalCallback = session.ApproveConnection;
        session._networkManager.OnClientConnectedCallback += session.OnServerClientConnected;
        session._networkManager.OnClientDisconnectCallback += session.OnServerClientDisconnected;

        if (!session._networkManager.StartServer())
        {
            session.Fail($"サーバーを起動できませんでした（ポート {port} が使われているかもしれません）");
            return null;
        }

        session.RegisterServerHandlers();
        session._discoveryResponder = NetworkDiscoveryResponder.Start(NetworkLaunchSettings.GetDiscoveryPort(), port);
        session.StatusText = $"サーバー起動中（ポート {port}{(noCpu ? "、CPUなしの1v1" : "")}）。プレイヤーを待っています 0/{MaxPlayers}";
        session.Log(session.StatusText);
        return session;
    }

    // isQuietUntilJoined：Slotを割り当てられるまでログを出さない（つながるまで何度もやり直すとき）。
    public static NetworkSession StartClient(string address, ushort port, bool isQuietUntilJoined = false)
    {
        NetworkSession session = Create();
        session.Role = ENetworkRole.Client;
        session._isQuietUntilJoined = isQuietUntilJoined;
        session._transport.SetConnectionData(address, port);
        session._networkManager.OnClientConnectedCallback += session.OnClientConnected;
        session._networkManager.OnClientDisconnectCallback += session.OnClientDisconnected;

        if (!session._networkManager.StartClient())
        {
            session.Fail($"{address}:{port} へ接続を始められませんでした");
            return null;
        }

        session.RegisterClientHandlers();
        session.StatusText = $"{address}:{port} へ接続中…";
        session.Log(session.StatusText);
        return session;
    }

    // 接続を切って、このオブジェクトを消す。
    public void Shutdown()
    {
        if (_networkManager != null && _networkManager.IsListening)
        {
            _networkManager.Shutdown();
        }

        Destroy(gameObject);
    }

    // サーバーへ準備ができたことを知らせる（ゲームシーンの配置が終わった後に呼ぶ）。そろうとスタートの時刻が届く。
    // 新しいレースの始まりなので、前のレースの記録・ほかのレーサーの状態は消す。
    public void SendReady()
    {
        ResetRaceState();
        SendToServer(ReadyMessage, NetworkDelivery.ReliableSequenced, (ref FastBufferWriter writer) => writer.WriteValueSafe((byte)0));
    }

    // スタートの演出が終わったことを知らせる。2人そろうとカウントダウンの時刻が届く。
    public void SendIntroDone()
    {
        SendToServer(IntroDoneMessage, NetworkDelivery.ReliableSequenced, (ref FastBufferWriter writer) => writer.WriteValueSafe((byte)0));
    }

    // 自分のPlayerの状態を送る（毎フレーム呼んでよい。届かなくても次で上書きされる）。
    public void SendLocalState(Vector3 position, Quaternion rotation, Vector3 velocity, bool isBoosting, bool isShielding, bool isStunned)
    {
        if (LocalSlot < 0)
        {
            return;
        }

        byte flags = MakeFlags(isBoosting, isShielding, isStunned);

        // 自分のPCの時計（位置を計算したフレームの時刻）。NetworkRacerSnapshot.SenderTimeを参照。
        double time = Time.unscaledTimeAsDouble;
        int slot = LocalSlot;
        SendToServer(StateMessage, NetworkDelivery.UnreliableSequenced, (ref FastBufferWriter writer) =>
        {
            WriteState(ref writer, slot, time, position, rotation, velocity, flags);
        });
    }

    // サーバー：ゲームシーンの準備ができた（NetworkRaceStartGateから）。cpuCountはゲームシーンのCPUの数。
    public void SetServerSceneReady(int cpuCount)
    {
        if (Role != ENetworkRole.Server)
        {
            return;
        }

        _serverCpuCount = Mathf.Clamp(cpuCount, 0, NetworkRacerIds.Max - NetworkRacerIds.FirstCpu);
        _isServerSceneReady = true;
        Log($"ゲームシーンの準備ができました（CPU {_serverCpuCount}体）");
        TryStartRace();
    }

    // サーバー：CPUの状態を全員へ送る（1回で全員分。毎フレーム呼んでよい）。
    public void SendCpuStates(IReadOnlyList<int> racerIds, IReadOnlyList<NetworkRacerSnapshot> states)
    {
        if (!IsServer || _slotByClientId.Count == 0 || racerIds.Count == 0)
        {
            return;
        }

        // 終わったレースのゲームシーン（読み込み直す前）のCPUは送らない（次のレースの代役が、前のレースの位置に飛ばないように）。
        if (_serverPhase != EServerPhase.Racing && !_isServerSceneFresh)
        {
            return;
        }

        double time = Time.unscaledTimeAsDouble;
        int count = Mathf.Min(racerIds.Count, states.Count);
        SendToAllClients(CpuStatesMessage, NetworkDelivery.UnreliableSequenced, (ref FastBufferWriter writer) =>
        {
            writer.WriteValueSafe(count);
            for (int i = 0; i < count; i++)
            {
                NetworkRacerSnapshot state = states[i];
                WriteState(ref writer, racerIds[i], time, state.Position, state.Rotation, state.Velocity, MakeFlags(state.IsBoosting, state.IsShielding, state.IsStunned));
            }
        });
    }

    // ゴールを送る。finishServerTimeはゴールした瞬間のサーバーの時刻、finishTimeはGOからの秒数（表示用）。
    public void SendFinish(double finishServerTime, float finishTime)
    {
        SendToServer(FinishMessage, NetworkDelivery.ReliableSequenced, (ref FastBufferWriter writer) =>
        {
            writer.WriteValueSafe(finishServerTime);
            writer.WriteValueSafe(finishTime);
        });
    }

    // サーバー：CPUがゴールした。
    public void RecordCpuFinish(int racerId, double finishServerTime, float finishTime)
    {
        if (Role != ENetworkRole.Server || racerId < NetworkRacerIds.FirstCpu || !NetworkRacerIds.IsValid(racerId))
        {
            return;
        }

        RecordFinish(racerId, finishServerTime, finishTime);
    }

    // ブーストを当てた。当てられたレーサー（TargetId）の担当の機械が効果をかける。
    public void SendBoostHit(NetworkBoostHit hit)
    {
        SendInteraction(BoostHitMessage, hit.TargetId, (ref FastBufferWriter writer) =>
        {
            writer.WriteValueSafe(hit.AttackerId);
            writer.WriteValueSafe(hit.TargetId);
            writer.WriteValueSafe(hit.PushDirection);
            writer.WriteValueSafe(hit.Closeness);
            writer.WriteValueSafe(hit.HitShell);
            writer.WriteValueSafe(hit.AttackerForwardSpeed);
            writer.WriteValueSafe((byte)hit.PredictedResult);
        });
    }

    // 妨害弾を撃った。ほかの機械が同じ弾を作る。
    public void SendJammerFire(NetworkJammerFire fire)
    {
        SendInteraction(JammerFireMessage, RouteBroadcast, (ref FastBufferWriter writer) =>
        {
            writer.WriteValueSafe(fire.ShooterId);
            writer.WriteValueSafe(fire.TargetId);
            writer.WriteValueSafe(fire.TypeName ?? "");
            writer.WriteValueSafe(fire.Position);
            writer.WriteValueSafe(fire.Direction);
            writer.WriteValueSafe(fire.TargetsRing);
            writer.WriteValueSafe(fire.RingPosition);
        });
    }

    // ほかの機械の撃った妨害弾が、自分が担当するレーサーに当たった結果。撃ったレーサーの担当の機械へ届ける。
    public void SendJammerResult(NetworkJammerResult result)
    {
        SendInteraction(JammerResultMessage, result.ShooterId, (ref FastBufferWriter writer) =>
        {
            writer.WriteValueSafe(result.ShooterId);
            writer.WriteValueSafe(result.TypeName ?? "");
            writer.WriteValueSafe((byte)result.Result);
        });
    }

    // 自分の機械の妨害弾で、加速リングが減速リングに変わった。ringPositionはリングの位置（妨害弾が狙う位置）。
    public void SendRingSwap(Vector3 ringPosition)
    {
        SendInteraction(RingSwapMessage, RouteBroadcast, (ref FastBufferWriter writer) => writer.WriteValueSafe(ringPosition));
    }

    // 自分が担当するレーサーの一度きりの演出。
    public void SendRacerEvent(int racerId, ENetworkRacerEvent racerEvent)
    {
        SendInteraction(EventMessage, RouteBroadcast, (ref FastBufferWriter writer) =>
        {
            writer.WriteValueSafe(racerId);
            writer.WriteValueSafe((byte)racerEvent);
        });
    }

    // 自分の機械で爆弾が爆発した。
    public void SendBombExploded(Vector3 position)
    {
        SendInteraction(BombMessage, RouteBroadcast, (ref FastBufferWriter writer) => writer.WriteValueSafe(position));
    }

    // そのレーサーの届いた状態（古い順）。まだ届いていなければ空。
    public IReadOnlyList<NetworkRacerSnapshot> GetSnapshots(int racerId)
    {
        if (!NetworkRacerIds.IsValid(racerId))
        {
            return Array.Empty<NetworkRacerSnapshot>();
        }

        return _snapshots[racerId];
    }

    public bool IsSlotConnected(int slot)
    {
        if (Role == ENetworkRole.Server)
        {
            return _slotByClientId.ContainsValue(slot);
        }

        return slot >= 0 && slot < MaxPlayers && _isSlotConnected[slot];
    }

    // ゴールの記録。まだゴールしていなければNaN。
    public float GetFinishTime(int racerId)
    {
        return NetworkRacerIds.IsValid(racerId) ? _finishTimes[racerId] : float.NaN;
    }

    // ゴールした瞬間のサーバーの時刻。まだゴールしていなければNaN。
    public double GetFinishServerTime(int racerId)
    {
        return NetworkRacerIds.IsValid(racerId) ? _finishServerTimes[racerId] : double.NaN;
    }

    // サーバーが確定した順位。まだ確定していなければ0。
    public int GetConfirmedRank(int racerId)
    {
        return NetworkRacerIds.IsValid(racerId) ? _confirmedRanks[racerId] : 0;
    }

    public static string GetPlayerName(int slot)
    {
        return $"Player {slot + 1}";
    }

    public static string GetRacerName(int racerId)
    {
        return NetworkRacerIds.IsPlayer(racerId) ? GetPlayerName(racerId) : $"CPU {racerId - NetworkRacerIds.FirstCpu + 1}";
    }

    private void Awake()
    {
        for (int i = 0; i < NetworkRacerIds.Max; i++)
        {
            _snapshots[i] = new List<NetworkRacerSnapshot>(MaxSnapshotsPerRacer);
        }

        ResetRaceState();
    }

    private void OnDestroy()
    {
        _discoveryResponder?.Dispose();
        _discoveryResponder = null;
        if (Current == this)
        {
            Current = null;
        }
    }

    // NetworkManagerは、Awakeの時点で設定（NetworkConfig）が入っている必要があるので、止めたGameObjectに部品を付けて設定してから動かす。
    private static NetworkSession Create()
    {
        if (Current != null)
        {
            Current.Shutdown();
        }

        var gameObject = new GameObject("NetworkSession");
        gameObject.SetActive(false);

        UnityTransport transport = gameObject.AddComponent<UnityTransport>();
        NetworkManager networkManager = gameObject.AddComponent<NetworkManager>();
        networkManager.NetworkConfig = new NetworkConfig
        {
            NetworkTransport = transport,
            ConnectionApproval = true,
            EnableSceneManagement = false,
        };

        NetworkSession session = gameObject.AddComponent<NetworkSession>();
        session._networkManager = networkManager;
        session._transport = transport;
        Current = session;

        gameObject.SetActive(true);
        DontDestroyOnLoad(gameObject);
        return session;
    }

    private void Fail(string message)
    {
        Debug.LogError($"NetworkSession: {message}");
        Shutdown();
    }

    private void ResetRaceState()
    {
        RaceParticipantMask = AllPlayersMask;
        RaceStartServerTime = double.NaN;
        CountdownServerTime = double.NaN;
        for (int i = 0; i < MaxPlayers; i++)
        {
            _isSlotIntroDone[i] = false;
            _isSlotReady[i] = false;
        }

        for (int i = 0; i < NetworkRacerIds.Max; i++)
        {
            _finishTimes[i] = float.NaN;
            _finishServerTimes[i] = double.NaN;
            _confirmedRanks[i] = 0;
            _snapshots[i]?.Clear();
        }
    }

    private void StoreSnapshot(int racerId, double senderTime, Vector3 position, Quaternion rotation, Vector3 velocity, byte flags)
    {
        if (!NetworkRacerIds.IsValid(racerId))
        {
            return;
        }

        List<NetworkRacerSnapshot> list = _snapshots[racerId];

        // 順番が入れ替わって届いた古いものは捨てる。
        if (list.Count > 0 && senderTime <= list[list.Count - 1].SenderTime)
        {
            return;
        }

        if (list.Count >= MaxSnapshotsPerRacer)
        {
            list.RemoveAt(0);
        }

        list.Add(new NetworkRacerSnapshot
        {
            SenderTime = senderTime,
            ReceivedTime = Time.unscaledTimeAsDouble,
            Position = position,
            Rotation = rotation,
            Velocity = velocity,
            IsBoosting = (flags & FlagBoosting) != 0,
            IsShielding = (flags & FlagShielding) != 0,
            IsStunned = (flags & FlagStunned) != 0,
        });
    }

    private void RecordFinish(int racerId, double finishServerTime, float finishTime)
    {
        if (_serverPhase != EServerPhase.Racing || !double.IsNaN(_finishServerTimes[racerId]))
        {
            return;
        }

        _finishServerTimes[racerId] = finishServerTime;
        _finishTimes[racerId] = finishTime;
        Log($"{GetRacerName(racerId)} がゴール（{finishTime:F2}秒、サーバーの時刻 {finishServerTime:F3}、今 {ServerTime:F3}）");
        ConfirmRanks();
    }

    // ===== サーバー =====

    private void RegisterServerHandlers()
    {
        CustomMessagingManager messaging = _networkManager.CustomMessagingManager;
        messaging.RegisterNamedMessageHandler(ReadyMessage, OnServerReady);
        messaging.RegisterNamedMessageHandler(IntroDoneMessage, OnServerIntroDone);
        messaging.RegisterNamedMessageHandler(StateMessage, OnServerState);
        messaging.RegisterNamedMessageHandler(FinishMessage, OnServerFinish);
        foreach (string messageName in InteractionMessages)
        {
            string name = messageName;
            messaging.RegisterNamedMessageHandler(name, (senderClientId, reader) => OnServerInteraction(name, senderClientId, reader));
        }
    }

    // レースの途中・満員のときは参加させない。プレイヤーのオブジェクトは作らない。
    private void ApproveConnection(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
    {
        response.CreatePlayerObject = false;
        if (_serverPhase != EServerPhase.Lobby)
        {
            response.Approved = false;
            response.Reason = "レース中のため参加できません";
            return;
        }

        if (_slotByClientId.Count >= MaxPlayers)
        {
            response.Approved = false;
            response.Reason = "満員のため参加できません";
            return;
        }

        response.Approved = true;
    }

    private void OnServerClientConnected(ulong clientId)
    {
        if (clientId == NetworkManager.ServerClientId)
        {
            return;
        }

        int slot = FindFreeSlot();
        if (slot < 0)
        {
            _networkManager.DisconnectClient(clientId, "満員のため参加できません");
            return;
        }

        _slotByClientId[clientId] = slot;
        _isSlotReady[slot] = false;
        bool isNoCpu = _isNoCpu;
        SendToClient(clientId, SlotMessage, NetworkDelivery.ReliableSequenced, (ref FastBufferWriter writer) =>
        {
            writer.WriteValueSafe(slot);
            writer.WriteValueSafe(isNoCpu);
        });
        BroadcastPlayers();
        UpdateLobbyStatus();
        Log($"{GetPlayerName(slot)} が参加（Client {clientId}）。{StatusText}");

        // プレイヤーがEntryをしている間に、CPUを動かすゲームシーンを読み込んでおく。
        PreloadServerGameScene();
    }

    private void OnServerClientDisconnected(ulong clientId)
    {
        if (!_slotByClientId.TryGetValue(clientId, out int slot))
        {
            return;
        }

        _slotByClientId.Remove(clientId);
        _isSlotReady[slot] = false;
        _snapshots[slot].Clear();
        Log($"{GetPlayerName(slot)} が切断（Client {clientId}）");
        BroadcastPlayers();

        if (_slotByClientId.Count == 0)
        {
            // 全員いなくなったら、次の対戦を受け付ける（ゲームシーンは次の参加のときに読み込み直す）。
            if (_serverPhase == EServerPhase.Racing)
            {
                _isServerSceneFresh = false;
            }

            _serverPhase = EServerPhase.Lobby;
            _firstReadyRealtime = -1f;
            ResetRaceState();
            ClearParticipants();
        }

        if (_serverPhase == EServerPhase.Lobby)
        {
            // 始める準備中のレースの参加者が抜けたら、決め直す（相手を待つ時間は続ける）。
            if (IsInMask(_participantMask, slot))
            {
                Log("参加者が抜けたので、参加者を決め直します");
                ClearParticipants();
            }

            UpdateLobbyStatus();
            return;
        }

        StatusText = $"{GetPlayerName(slot)} が切断しました。残りのプレイヤーがゴールするか抜けると、次の対戦を受け付けます";
        SendCountdownIfAllIntroDone();
        ReturnToLobbyIfAllConfirmed();
    }

    // 準備完了（ゲームシーンで配置が終わった）。2人とサーバーのゲームシーンがそろったらスタートの時刻を送る。
    private void OnServerReady(ulong senderClientId, FastBufferReader reader)
    {
        if (!_slotByClientId.TryGetValue(senderClientId, out int slot))
        {
            return;
        }

        if (_serverPhase == EServerPhase.Racing)
        {
            if (!IsInMask(_participantMask, slot))
            {
                // 遅れて来た（自分の入っていないレースの途中）。この回はそのPCだけオフラインで走る（MR.Playersで分かる）。
                Log($"{GetPlayerName(slot)} はレースに入っていないため、この回はオフラインで走ります");
                return;
            }

            // 前のレースの途中で抜けて（タイトルへ戻るなど）、次のレースに入ってきた。前のレースは終わりにする。
            Debug.LogWarning($"NetworkSession: {GetPlayerName(slot)} がレースの途中で次のレースの準備をしたため、前のレースを終わりにします");
            _serverPhase = EServerPhase.Lobby;
            _isServerSceneFresh = false;
            ClearParticipants();
        }
        else if (_participantMask != 0 && !IsInMask(_participantMask, slot))
        {
            // 参加者を決めた後（ゲームシーンを読み込み直している間など）に来た。この回はオフライン。
            Log($"{GetPlayerName(slot)} は参加者を決めた後に来たため、この回はオフラインで走ります");
            return;
        }

        _isSlotReady[slot] = true;
        if (_firstReadyRealtime < 0f)
        {
            _firstReadyRealtime = Time.unscaledTime;
        }

        Log($"{GetPlayerName(slot)} の準備ができました");

        // 前のレースに使ったゲームシーンなら、ここで読み込み直す（相手を待っている間に終わる）。
        PreloadServerGameScene();
        UpdateLobbyStatus();
        TryStartRace();
    }

    // 参加者が決まる前に、接続している人の形でゲームシーンを読み込んでおく（決まった形と違えば、決まったときに読み込み直す）。
    private void PreloadServerGameScene()
    {
        if (_participantMask == 0)
        {
            // CPUなしでは必ず2人そろってから始めるので、はじめから2人の形で読み込む（そろったときに読み込み直さないように）。
            EnsureServerGameScene(_isNoCpu ? AllPlayersMask : GetConnectedMask());
        }
    }

    // 参加者を決める。全員にMR.Playersで知らせ、ゲームシーンがその形でなければ読み込み直す。
    private void DecideParticipants(byte mask)
    {
        _participantMask = mask;
        BroadcastPlayers();
        Log($"参加者を決めました：{DescribeMask(mask)}");
        EnsureServerGameScene(mask);
        TryStartRace();
    }

    private void ClearParticipants()
    {
        if (_participantMask == 0)
        {
            return;
        }

        _participantMask = 0;
        BroadcastPlayers();
    }

    private byte GetConnectedMask()
    {
        byte mask = 0;
        foreach (int slot in _slotByClientId.Values)
        {
            mask |= (byte)(1 << slot);
        }

        return mask;
    }

    private static string DescribeMask(byte mask)
    {
        var names = new List<string>();
        for (int slot = 0; slot < MaxPlayers; slot++)
        {
            names.Add(IsInMask(mask, slot) ? GetPlayerName(slot) : $"{GetPlayerName(slot)}の枠はCPU");
        }

        return string.Join("、", names);
    }

    // 参加者が接続していて、レースに入っているSlot。
    private List<int> GetConnectedParticipants()
    {
        var slots = new List<int>();
        foreach (int slot in _slotByClientId.Values)
        {
            if (IsInMask(_participantMask, slot))
            {
                slots.Add(slot);
            }
        }

        return slots;
    }

    // CPUを動かすゲームシーンが、まだレースに使っていない・参加者がmaskの形になっているようにする（必要なら読み込む）。
    private void EnsureServerGameScene(byte mask)
    {
        if (mask == 0)
        {
            mask = AllPlayersMask;
        }

        if (_serverPhase != EServerPhase.Lobby || (_isServerSceneFresh && _loadedSceneMask == mask))
        {
            return;
        }

        _isServerSceneFresh = true;
        _isServerSceneReady = false;
        _loadedSceneMask = mask;

        // 前のレースの時刻が残っていると、新しいゲームシーンのStartGateがすぐに進んでしまうので消す（準備完了の印は残す）。
        RaceStartServerTime = double.NaN;
        CountdownServerTime = double.NaN;
        if (string.IsNullOrEmpty(_serverGameSceneName) || !Application.CanStreamedLevelBeLoaded(_serverGameSceneName))
        {
            Debug.LogError($"NetworkSession: サーバーのゲームシーン '{_serverGameSceneName}' を読み込めません（Build ProfilesのScene Listを確認）。CPUなしで進めます");
            _isServerSceneReady = true;
            _serverCpuCount = 0;
            return;
        }

        Log($"{_serverGameSceneName} を読み込みます（CPUを動かすため。{DescribeMask(mask)}）");
        Time.timeScale = 1f;
        SceneManager.LoadScene(_serverGameSceneName);
    }

    // 2人そろったら参加者を決める（そろわないときはUpdateで、相手を待つ秒数がたったら決める）。
    // 決まっていて、ゲームシーンがその形で準備できたら始める。
    private void TryStartRace()
    {
        if (_serverPhase != EServerPhase.Lobby)
        {
            return;
        }

        if (_participantMask == 0)
        {
            if (_slotByClientId.Count < MaxPlayers)
            {
                return;
            }

            foreach (int connectedSlot in _slotByClientId.Values)
            {
                if (!_isSlotReady[connectedSlot])
                {
                    return;
                }
            }

            DecideParticipants(GetConnectedMask());
            return;
        }

        if (!_isServerSceneReady || !_isServerSceneFresh || _loadedSceneMask != _participantMask)
        {
            Log("参加者が決まりました。サーバーのゲームシーンの準備を待ちます");
            return;
        }

        StartRace();
    }

    // 相手を待つ秒数がたったら、準備ができた人だけで始める。
    // CPUなしでは待ち続ける（2人そろったらTryStartRaceで始まる）。
    private void UpdateOpponentWait()
    {
        if (_isNoCpu || _serverPhase != EServerPhase.Lobby || _participantMask != 0 || _firstReadyRealtime < 0f)
        {
            return;
        }

        if (Time.unscaledTime - _firstReadyRealtime < _opponentWaitSeconds)
        {
            return;
        }

        byte readyMask = 0;
        foreach (int slot in _slotByClientId.Values)
        {
            if (_isSlotReady[slot])
            {
                readyMask |= (byte)(1 << slot);
            }
        }

        if (readyMask == 0)
        {
            _firstReadyRealtime = -1f;
            return;
        }

        Log($"{_opponentWaitSeconds}秒待っても相手がそろわないため、準備ができた人だけで始めます（空いた枠はCPU）");
        DecideParticipants(readyMask);
    }

    // そろったら、少し先の時刻を同時に始める時刻として送る（届くまでの遅れを吸収するため）。
    private void StartRace()
    {
        ResetRaceState();
        _isServerSceneFresh = false;
        _firstReadyRealtime = -1f;
        double startTime = ServerTime + _startDelay;
        RaceStartServerTime = startTime;
        RaceParticipantMask = _participantMask;
        _serverPhase = EServerPhase.Racing;
        byte participantMask = _participantMask;
        foreach (int slot in GetConnectedParticipants())
        {
            ulong clientId = GetClientId(slot);
            SendToClient(clientId, StartMessage, NetworkDelivery.ReliableSequenced, (ref FastBufferWriter writer) =>
            {
                writer.WriteValueSafe(startTime);
                writer.WriteValueSafe(participantMask);
            });
        }

        StatusText = "レース中";
        Log($"スタートの時刻を送りました（{startTime:F2}）");
    }

    // スタートの演出が終わった。接続している全員がそろったら、カウントダウンの時刻を送る。
    private void OnServerIntroDone(ulong senderClientId, FastBufferReader reader)
    {
        if (_serverPhase != EServerPhase.Racing || !_slotByClientId.TryGetValue(senderClientId, out int slot) || !IsInMask(_participantMask, slot))
        {
            return;
        }

        _isSlotIntroDone[slot] = true;
        Log($"{GetPlayerName(slot)} のスタートの演出が終わりました");
        SendCountdownIfAllIntroDone();
    }

    private void SendCountdownIfAllIntroDone()
    {
        List<int> participants = GetConnectedParticipants();
        if (_serverPhase != EServerPhase.Racing || HasCountdownTime || participants.Count == 0)
        {
            return;
        }

        foreach (int slot in participants)
        {
            if (!_isSlotIntroDone[slot])
            {
                return;
            }
        }

        double countdownTime = ServerTime + _countdownDelay;
        CountdownServerTime = countdownTime;
        foreach (int slot in participants)
        {
            SendToClient(GetClientId(slot), CountdownMessage, NetworkDelivery.ReliableSequenced, (ref FastBufferWriter writer) => writer.WriteValueSafe(countdownTime));
        }

        Log($"カウントダウンの時刻を送りました（{countdownTime:F2}）");
    }

    private void UpdateLobbyStatus()
    {
        if (_serverPhase != EServerPhase.Lobby)
        {
            return;
        }

        int readyCount = 0;
        foreach (int slot in _slotByClientId.Values)
        {
            if (_isSlotReady[slot])
            {
                readyCount++;
            }
        }

        string wait = !_isNoCpu && _firstReadyRealtime >= 0f && _participantMask == 0 ? $"（あと {Mathf.Max(0f, _opponentWaitSeconds - (Time.unscaledTime - _firstReadyRealtime)):F0}秒で始めます）" : "";
        StatusText = $"プレイヤーを待っています：参加 {_slotByClientId.Count}/{MaxPlayers}、ゲームシーンで準備完了 {readyCount}/{MaxPlayers}{wait}";
    }

    // 接続しているプレイヤーと、レースの参加者（どちらもSlotのビット）を全員へ知らせる。
    // Clientは、相手がいるか・抜けたか、自分の入っていないレースをサーバーがしているか（遅れて来た）をこれで知る。
    private void BroadcastPlayers()
    {
        byte mask = GetConnectedMask();
        byte raceMask = _participantMask;
        SendToAllClients(PlayersMessage, NetworkDelivery.ReliableSequenced, (ref FastBufferWriter writer) =>
        {
            writer.WriteValueSafe(mask);
            writer.WriteValueSafe(raceMask);
        });
    }

    private ulong GetClientId(int slot)
    {
        foreach (KeyValuePair<ulong, int> pair in _slotByClientId)
        {
            if (pair.Value == slot)
            {
                return pair.Key;
            }
        }

        return ulong.MaxValue;
    }

    // 送り主のSlotはサーバーが持っている対応で決める（送られてきた番号は使わない）。サーバーでも持っておき（代役が使う）、もう1人へ中継する。
    private void OnServerState(ulong senderClientId, FastBufferReader reader)
    {
        if (!_slotByClientId.TryGetValue(senderClientId, out int slot))
        {
            return;
        }

        // レースに入っていない人（この回はオフライン）の状態は使わない。
        if (_serverPhase == EServerPhase.Racing && !IsInMask(_participantMask, slot))
        {
            return;
        }

        ReadState(ref reader, out _, out double time, out Vector3 position, out Quaternion rotation, out Vector3 velocity, out byte flags);
        StoreSnapshot(slot, time, position, rotation, velocity, flags);
        foreach (KeyValuePair<ulong, int> pair in _slotByClientId)
        {
            if (pair.Key == senderClientId)
            {
                continue;
            }

            SendToClient(pair.Key, StateMessage, NetworkDelivery.UnreliableSequenced, (ref FastBufferWriter writer) =>
            {
                WriteState(ref writer, slot, time, position, rotation, velocity, flags);
            });
        }
    }

    // レーサー同士のやりとり：先頭の宛先を見て届ける。レース中でなければ捨てる。
    private void OnServerInteraction(string messageName, ulong senderClientId, FastBufferReader reader)
    {
        if (_serverPhase != EServerPhase.Racing || !_slotByClientId.TryGetValue(senderClientId, out int senderSlot) || !IsInMask(_participantMask, senderSlot))
        {
            return;
        }

        reader.ReadValueSafe(out int route);
        int size = reader.Length - reader.Position;
        byte[] payload = new byte[Mathf.Max(0, size)];
        if (size > 0)
        {
            reader.ReadBytesSafe(ref payload, size);
        }

        RoutePayload(messageName, route, payload, senderClientId);
    }

    // サーバーで：宛先が全員なら送り主以外のClientへ送り、自分でも受け取る。プレイヤー宛てならそのClientへ。CPU宛てなら自分で受け取る。
    private void RoutePayload(string messageName, int route, byte[] payload, ulong excludeClientId)
    {
        if (route == RouteBroadcast || NetworkRacerIds.IsPlayer(route))
        {
            foreach (KeyValuePair<ulong, int> pair in _slotByClientId)
            {
                bool isTarget = (route == RouteBroadcast ? pair.Key != excludeClientId : pair.Value == route) && IsInMask(_participantMask, pair.Value);
                if (!isTarget)
                {
                    continue;
                }

                SendToClient(pair.Key, messageName, NetworkDelivery.Reliable, (ref FastBufferWriter writer) => writer.WriteBytesSafe(payload, payload.Length));
            }
        }

        if (route == RouteBroadcast || !NetworkRacerIds.IsPlayer(route))
        {
            var localReader = new FastBufferReader(payload, Allocator.Temp);
            try
            {
                DispatchInteraction(messageName, localReader);
            }
            finally
            {
                localReader.Dispose();
            }
        }
    }

    private void OnServerFinish(ulong senderClientId, FastBufferReader reader)
    {
        if (!_slotByClientId.TryGetValue(senderClientId, out int slot) || !IsInMask(_participantMask, slot))
        {
            return;
        }

        reader.ReadValueSafe(out double finishServerTime);
        reader.ReadValueSafe(out float finishTime);
        RecordFinish(slot, finishServerTime, finishTime);
    }

    private void Update()
    {
        if (Role != ENetworkRole.Server)
        {
            return;
        }

        if (_serverPhase == EServerPhase.Racing)
        {
            ConfirmRanks();
        }
        else
        {
            UpdateOpponentWait();
            UpdateLobbyStatus();
        }
    }

    // ゴールしたレーサーの順位を確定する。確定してよいのは、もっと早くゴールした人がもう来ないと分かったとき：
    // ゴールしてからFinishConfirmMarginがたった、または参加者（接続している参加プレイヤーとCPU）の全員がゴールした。
    // 順位＝自分より早くゴールした人の数＋1（同じ時刻なら番号の小さい方を先にする）。確定が増えたら全員へ送る。
    private void ConfirmRanks()
    {
        bool isAllFinished = true;
        foreach (int slot in GetConnectedParticipants())
        {
            if (double.IsNaN(_finishServerTimes[slot]))
            {
                isAllFinished = false;
            }
        }

        for (int i = 0; i < _serverCpuCount; i++)
        {
            if (double.IsNaN(_finishServerTimes[NetworkRacerIds.FirstCpu + i]))
            {
                isAllFinished = false;
            }
        }

        bool isChanged = false;
        for (int id = 0; id < NetworkRacerIds.Max; id++)
        {
            double time = _finishServerTimes[id];
            if (_confirmedRanks[id] != 0 || double.IsNaN(time))
            {
                continue;
            }

            if (!isAllFinished && ServerTime < time + FinishConfirmMargin)
            {
                continue;
            }

            int rank = 1;
            for (int other = 0; other < NetworkRacerIds.Max; other++)
            {
                double otherTime = _finishServerTimes[other];
                if (other != id && !double.IsNaN(otherTime) && (otherTime < time || (otherTime == time && other < id)))
                {
                    rank++;
                }
            }

            _confirmedRanks[id] = rank;
            isChanged = true;
            Log($"{GetRacerName(id)} の順位を確定：{rank}位");
        }

        if (isChanged)
        {
            BroadcastResults();
            ResultsChanged?.Invoke();
        }

        ReturnToLobbyIfAllConfirmed();
    }

    // 接続しているプレイヤー全員の順位が確定したら、次のレースの準備完了を受け付ける（記録は次のレースが始まるまで残す）。
    // 参加者が誰も残っていなくても、次のレースを受け付ける（この回はオフラインで走っている人が次のレースに入れるように）。
    private void ReturnToLobbyIfAllConfirmed()
    {
        if (_serverPhase != EServerPhase.Racing)
        {
            return;
        }

        foreach (int slot in GetConnectedParticipants())
        {
            if (_confirmedRanks[slot] == 0)
            {
                return;
            }
        }

        _serverPhase = EServerPhase.Lobby;
        _firstReadyRealtime = -1f;
        ClearParticipants();
        UpdateLobbyStatus();
        Log("参加したプレイヤー全員の順位が確定した（または抜けた）ので、次のレースを受け付けます");
    }

    private void BroadcastResults()
    {
        float[] times = (float[])_finishTimes.Clone();
        double[] serverTimes = (double[])_finishServerTimes.Clone();
        int[] ranks = (int[])_confirmedRanks.Clone();
        SendToAllClients(ResultMessage, NetworkDelivery.ReliableSequenced, (ref FastBufferWriter writer) =>
        {
            writer.WriteValueSafe(times.Length);
            for (int i = 0; i < times.Length; i++)
            {
                writer.WriteValueSafe(times[i]);
                writer.WriteValueSafe(serverTimes[i]);
                writer.WriteValueSafe(ranks[i]);
            }
        });
    }

    private int FindFreeSlot()
    {
        for (int slot = 0; slot < MaxPlayers; slot++)
        {
            if (!_slotByClientId.ContainsValue(slot))
            {
                return slot;
            }
        }

        return -1;
    }

    // ===== Client =====

    private void RegisterClientHandlers()
    {
        CustomMessagingManager messaging = _networkManager.CustomMessagingManager;
        messaging.RegisterNamedMessageHandler(SlotMessage, OnClientSlot);
        messaging.RegisterNamedMessageHandler(PlayersMessage, OnClientPlayers);
        messaging.RegisterNamedMessageHandler(StartMessage, OnClientStart);
        messaging.RegisterNamedMessageHandler(CountdownMessage, OnClientCountdown);
        messaging.RegisterNamedMessageHandler(StateMessage, OnClientState);
        messaging.RegisterNamedMessageHandler(CpuStatesMessage, OnClientCpuStates);
        messaging.RegisterNamedMessageHandler(ResultMessage, OnClientResult);
        foreach (string messageName in InteractionMessages)
        {
            string name = messageName;
            messaging.RegisterNamedMessageHandler(name, (senderClientId, reader) => DispatchInteraction(name, reader));
        }
    }

    private void OnClientConnected(ulong clientId)
    {
        if (clientId != _networkManager.LocalClientId)
        {
            return;
        }

        StatusText = "接続しました。番号の割り当てを待っています";
        Log(StatusText);
    }

    private void OnClientDisconnected(ulong clientId)
    {
        if (clientId != _networkManager.LocalClientId && clientId != NetworkManager.ServerClientId)
        {
            return;
        }

        string reason = _networkManager.DisconnectReason;
        StatusText = string.IsNullOrEmpty(reason) ? "サーバーから切断されました" : $"切断されました：{reason}";
        Log(StatusText);
        for (int i = 0; i < MaxPlayers; i++)
        {
            _isSlotConnected[i] = false;
        }
    }

    private void OnClientSlot(ulong senderClientId, FastBufferReader reader)
    {
        reader.ReadValueSafe(out int slot);
        reader.ReadValueSafe(out bool isNoCpu);
        LocalSlot = slot;
        _isNoCpu = isNoCpu;
        _isSlotConnected[slot] = true;
        StatusText = $"{GetPlayerName(slot)} として参加しました{(isNoCpu ? "（CPUなしの1v1）" : "")}";
        Log(StatusText);
    }

    // 接続しているプレイヤー（Slotのビット）。前は接続していて、今はいないSlotは「抜けた」。
    private void OnClientPlayers(ulong senderClientId, FastBufferReader reader)
    {
        reader.ReadValueSafe(out byte mask);
        reader.ReadValueSafe(out byte raceMask);
        bool wasExcluded = IsExcludedFromRace;
        _serverRaceMask = raceMask;
        if (IsExcludedFromRace != wasExcluded)
        {
            Log(IsExcludedFromRace ? "サーバーは自分の入っていないレースをしています（この回はオフラインで走ります）" : "次のレースに入れるようになりました");
        }

        for (int slot = 0; slot < MaxPlayers; slot++)
        {
            bool isConnected = (mask & (1 << slot)) != 0;
            bool wasConnected = _isSlotConnected[slot];
            _isSlotConnected[slot] = isConnected;
            if (slot == LocalSlot || isConnected == wasConnected)
            {
                continue;
            }

            if (isConnected)
            {
                Log($"{GetPlayerName(slot)} が参加しました");
            }
            else
            {
                Log($"{GetPlayerName(slot)} が切断しました");
                PlayerLeft?.Invoke(slot);
            }
        }
    }

    private void OnClientStart(ulong senderClientId, FastBufferReader reader)
    {
        reader.ReadValueSafe(out double startTime);
        reader.ReadValueSafe(out byte participantMask);
        RaceStartServerTime = startTime;
        RaceParticipantMask = participantMask;
        Log($"スタートの時刻を受け取りました（{startTime:F2}、今 {ServerTime:F2}。{DescribeMask(participantMask)}）");
    }

    private void OnClientCountdown(ulong senderClientId, FastBufferReader reader)
    {
        reader.ReadValueSafe(out double countdownTime);
        CountdownServerTime = countdownTime;
        Log($"カウントダウンの時刻を受け取りました（{countdownTime:F2}、今 {ServerTime:F2}）");
    }

    private void OnClientState(ulong senderClientId, FastBufferReader reader)
    {
        ReadState(ref reader, out int racerId, out double time, out Vector3 position, out Quaternion rotation, out Vector3 velocity, out byte flags);
        if (racerId == LocalSlot)
        {
            return;
        }

        StoreSnapshot(racerId, time, position, rotation, velocity, flags);
    }

    private void OnClientCpuStates(ulong senderClientId, FastBufferReader reader)
    {
        reader.ReadValueSafe(out int count);
        for (int i = 0; i < count; i++)
        {
            ReadState(ref reader, out int racerId, out double time, out Vector3 position, out Quaternion rotation, out Vector3 velocity, out byte flags);
            if (racerId >= NetworkRacerIds.FirstCpu)
            {
                StoreSnapshot(racerId, time, position, rotation, velocity, flags);
            }
        }
    }

    private void OnClientResult(ulong senderClientId, FastBufferReader reader)
    {
        reader.ReadValueSafe(out int count);
        for (int i = 0; i < count; i++)
        {
            reader.ReadValueSafe(out float time);
            reader.ReadValueSafe(out double serverTime);
            reader.ReadValueSafe(out int rank);
            if (NetworkRacerIds.IsValid(i))
            {
                _finishTimes[i] = time;
                _finishServerTimes[i] = serverTime;
                _confirmedRanks[i] = rank;
            }
        }

        ResultsChanged?.Invoke();
    }

    private int CountConnectedSlots()
    {
        int count = 0;
        foreach (bool isConnected in _isSlotConnected)
        {
            if (isConnected)
            {
                count++;
            }
        }

        return count;
    }

    // ===== やりとりの受け取り（サーバー・Client共通） =====

    private void DispatchInteraction(string messageName, FastBufferReader reader)
    {
        switch (messageName)
        {
            case BoostHitMessage:
                reader.ReadValueSafe(out int attackerId);
                reader.ReadValueSafe(out int targetId);
                reader.ReadValueSafe(out Vector3 pushDirection);
                reader.ReadValueSafe(out float closeness);
                reader.ReadValueSafe(out bool hitShell);
                reader.ReadValueSafe(out float attackerForwardSpeed);
                reader.ReadValueSafe(out byte predicted);
                BoostHitReceived?.Invoke(new NetworkBoostHit
                {
                    AttackerId = attackerId,
                    TargetId = targetId,
                    PushDirection = pushDirection,
                    Closeness = closeness,
                    HitShell = hitShell,
                    AttackerForwardSpeed = attackerForwardSpeed,
                    PredictedResult = (EBoostHitResult)predicted,
                });
                break;

            case JammerFireMessage:
                reader.ReadValueSafe(out int shooterId);
                reader.ReadValueSafe(out int jammerTargetId);
                reader.ReadValueSafe(out string typeName);
                reader.ReadValueSafe(out Vector3 position);
                reader.ReadValueSafe(out Vector3 direction);
                reader.ReadValueSafe(out bool targetsRing);
                reader.ReadValueSafe(out Vector3 ringPosition);
                JammerFireReceived?.Invoke(new NetworkJammerFire
                {
                    ShooterId = shooterId,
                    TargetId = jammerTargetId,
                    TypeName = typeName,
                    Position = position,
                    Direction = direction,
                    TargetsRing = targetsRing,
                    RingPosition = ringPosition,
                });
                break;

            case JammerResultMessage:
                reader.ReadValueSafe(out int resultShooterId);
                reader.ReadValueSafe(out string resultTypeName);
                reader.ReadValueSafe(out byte result);
                JammerResultReceived?.Invoke(new NetworkJammerResult { ShooterId = resultShooterId, TypeName = resultTypeName, Result = (EJammerHitResult)result });
                break;

            case RingSwapMessage:
                reader.ReadValueSafe(out Vector3 swappedRingPosition);
                RingSwapReceived?.Invoke(swappedRingPosition);
                break;

            case EventMessage:
                reader.ReadValueSafe(out int racerId);
                reader.ReadValueSafe(out byte racerEvent);
                RacerEventReceived?.Invoke(racerId, (ENetworkRacerEvent)racerEvent);
                break;

            case BombMessage:
                reader.ReadValueSafe(out Vector3 bombPosition);
                BombExplodedReceived?.Invoke(bombPosition);
                break;
        }
    }

    // ===== 送受信の共通部分 =====

    private delegate void WriteAction(ref FastBufferWriter writer);

    private static byte MakeFlags(bool isBoosting, bool isShielding, bool isStunned)
    {
        byte flags = 0;
        if (isBoosting)
        {
            flags |= FlagBoosting;
        }

        if (isShielding)
        {
            flags |= FlagShielding;
        }

        if (isStunned)
        {
            flags |= FlagStunned;
        }

        return flags;
    }

    private static void WriteState(ref FastBufferWriter writer, int racerId, double time, Vector3 position, Quaternion rotation, Vector3 velocity, byte flags)
    {
        writer.WriteValueSafe(racerId);
        writer.WriteValueSafe(time);
        writer.WriteValueSafe(position);
        writer.WriteValueSafe(rotation);
        writer.WriteValueSafe(velocity);
        writer.WriteValueSafe(flags);
    }

    private static void ReadState(ref FastBufferReader reader, out int racerId, out double time, out Vector3 position, out Quaternion rotation, out Vector3 velocity, out byte flags)
    {
        reader.ReadValueSafe(out racerId);
        reader.ReadValueSafe(out time);
        reader.ReadValueSafe(out position);
        reader.ReadValueSafe(out rotation);
        reader.ReadValueSafe(out velocity);
        reader.ReadValueSafe(out flags);
    }

    // やりとりを送る。Client：宛先を先頭に付けてサーバーへ。サーバー：宛先の機械へ（CPU宛て・全員宛ては自分でも受け取る）。
    private void SendInteraction(string messageName, int route, WriteAction write)
    {
        if (Role == ENetworkRole.Client)
        {
            SendToServer(messageName, NetworkDelivery.Reliable, (ref FastBufferWriter writer) =>
            {
                writer.WriteValueSafe(route);
                write(ref writer);
            });
            return;
        }

        if (!IsServer || _serverPhase != EServerPhase.Racing)
        {
            return;
        }

        var payloadWriter = new FastBufferWriter(256, Allocator.Temp, 4096);
        byte[] payload;
        try
        {
            write(ref payloadWriter);
            payload = payloadWriter.ToArray();
        }
        finally
        {
            payloadWriter.Dispose();
        }

        // サーバー自身が送ったものは、全員宛てでも自分では受け取らない（自分の機械で起きたことなので）。
        if (route == RouteBroadcast)
        {
            foreach (ulong clientId in _slotByClientId.Keys)
            {
                SendToClient(clientId, messageName, NetworkDelivery.Reliable, (ref FastBufferWriter writer) => writer.WriteBytesSafe(payload, payload.Length));
            }

            return;
        }

        RoutePayload(messageName, route, payload, NetworkManager.ServerClientId);
    }

    private void SendToServer(string messageName, NetworkDelivery delivery, WriteAction write)
    {
        if (Role != ENetworkRole.Client || !IsRunning || !_networkManager.IsConnectedClient)
        {
            return;
        }

        SendToClient(NetworkManager.ServerClientId, messageName, delivery, write);
    }

    private void SendToClient(ulong clientId, string messageName, NetworkDelivery delivery, WriteAction write)
    {
        var writer = new FastBufferWriter(256, Allocator.Temp, 8192);
        try
        {
            write(ref writer);
            _networkManager.CustomMessagingManager.SendNamedMessage(messageName, clientId, writer, delivery);
        }
        finally
        {
            writer.Dispose();
        }
    }

    private void SendToAllClients(string messageName, NetworkDelivery delivery, WriteAction write)
    {
        foreach (ulong clientId in _slotByClientId.Keys)
        {
            SendToClient(clientId, messageName, delivery, write);
        }
    }

    private void Log(string message)
    {
        if (_isQuietUntilJoined && LocalSlot < 0)
        {
            return;
        }

        Debug.Log($"NetworkSession: {message}");
    }
}

public enum ENetworkRole
{
    None,
    Server,
    Client,
}
