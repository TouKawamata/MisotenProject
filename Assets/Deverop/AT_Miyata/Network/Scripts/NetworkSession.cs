using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

// オンライン対戦の接続と通信をまとめる窓口（シーンをまたいで残る。static Current）。
// 構成：サーバー（描画しなくてよい。プレイヤーはいない）＋プレイヤー2人（Client）。
// ・各プレイヤーのPCが自分のPlayerを計算し、位置・状態をサーバーへ送る。サーバーはもう1人へ中継する。
// ・サーバーは、プレイヤーの番号（Slot。0か1）の割り当て、スタートの時刻の決定、ゴールの記録の確定を受け持つ。
// NetworkObjectは使わず、名前付きメッセージ（CustomMessagingManager）だけでやりとりする。
// ゲームシーンへは、各プレイヤーがいつもの流れ（Entry → GameScene）で自分のタイミングで移る（サーバーは読み込みを指示しない。
// NetworkManagerのシーン管理も使わない）。そろえるのはゲームシーンに入ってから：NetworkRaceStartGateが「準備完了」を送り、
// 2人の準備完了がそろったらサーバーがスタートの時刻を送る（その時刻に画面が明けてスタートの演出）。
// 演出が終わったら「演出の終わり」を送り、2人そろったらサーバーがカウントダウンの時刻を送る。サーバーはNetworkLobbyのシーンで待つ。
// 段階2：プレイヤー同士のやりとり（体当たり・妨害弾・リング・一度きりの演出）は、送った人以外へ中身をそのまま中継する（サーバーは中身を見ない）。
public class NetworkSession : MonoBehaviour
{
    public const int MaxPlayers = 2;
    public const ushort DefaultPort = 7777;

    // ゴールした人の順位を確定するまでに待つ秒数（サーバーの時刻で）。もう1人がそれより早くゴールしていれば、この間に知らせが届く
    // （LANの通信の遅れ＋Clientのサーバーの時刻の推定の遅れより長くする）。
    public const double FinishConfirmMargin = 0.3d;

    private const string SlotMessage = "MR.Slot";
    private const string PlayersMessage = "MR.Players";
    private const string ReadyMessage = "MR.Ready";
    private const string StartMessage = "MR.Start";
    private const string IntroDoneMessage = "MR.IntroDone";
    private const string CountdownMessage = "MR.Countdown";
    private const string StateMessage = "MR.State";
    private const string FinishMessage = "MR.Finish";
    private const string ResultMessage = "MR.Result";

    // 段階2：プレイヤー同士のやりとり（C→S→もう1人のC）。
    private const string BoostHitMessage = "MR.BoostHit";
    private const string JammerFireMessage = "MR.JammerFire";
    private const string JammerResultMessage = "MR.JammerResult";
    private const string RingSwapMessage = "MR.RingSwap";
    private const string EventMessage = "MR.Event";

    private static readonly string[] RelayMessages = { BoostHitMessage, JammerFireMessage, JammerResultMessage, RingSwapMessage, EventMessage };

    // 補間用に1人分で持っておく状態の数（30回/秒で約2秒分）。
    private const int MaxSnapshotsPerSlot = 64;

    private const byte FlagBoosting = 1 << 0;
    private const byte FlagShielding = 1 << 1;
    private const byte FlagStunned = 1 << 2;

    private enum EServerPhase
    {
        // 接続を受け付け、2人の準備完了（ゲームシーンでの配置が終わった）を待っている。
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

    // Client側：つながるまでのログを出さない（NetworkConnectorが数秒ごとにやり直すため）。
    private bool _isQuietUntilJoined;

    // 両方：ゴールの記録（Slotごと。まだならNaN）。タイムは本人のPCで測ったGOからの秒数（表示用）。
    private readonly float[] _finishTimes = new float[MaxPlayers];

    // 両方：ゴールした瞬間のサーバーの時刻（まだならNaN）。2台で同じ時計なので、順位はこれで決める。
    private readonly double[] _finishServerTimes = new double[MaxPlayers];

    // 両方：サーバーが確定した順位（まだなら0）。
    private readonly int[] _confirmedRanks = new int[MaxPlayers];

    // Client側：届いた相手の状態（Slotごと、古い順）。
    private readonly List<NetworkRacerSnapshot>[] _snapshots = new List<NetworkRacerSnapshot>[MaxPlayers];

    // Client側：接続中のSlot（自分も含む。サーバーから切断の知らせが来たらfalse）。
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

    public int ConnectedPlayerCount => Role == ENetworkRole.Server ? _slotByClientId.Count : CountConnectedSlots();

    // ゴールの記録が変わったとき。
    public event Action ResultsChanged;

    // 相手が切断したとき（引数はSlot）。
    public event Action<int> PlayerLeft;

    // 以下は段階2のやりとりを受け取ったとき（Client側）。最初の引数は送った人のSlot。
    public event Action<int, NetworkBoostHit> BoostHitReceived;

    public event Action<int, NetworkJammerFire> JammerFireReceived;

    public event Action<int, NetworkJammerResult> JammerResultReceived;

    // 引数はリングの位置（妨害弾が狙う位置）。
    public event Action<int, Vector3> RingSwapReceived;

    public event Action<int, ENetworkRacerEvent> RacerEventReceived;

    // サーバーとして起動する。サーバーは描画しないので、垂直同期に頼らずフレームレートの上限（frameRate）を決める
    // （決めないと全速で回ってCPUを使い切る）。
    public static NetworkSession StartServer(ushort port, int frameRate = 60)
    {
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = frameRate;

        NetworkSession session = Create();
        session.Role = ENetworkRole.Server;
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
        session.StatusText = $"サーバー起動中（ポート {port}）。プレイヤーを待っています 0/{MaxPlayers}";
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

    // サーバーへ準備ができたことを知らせる（ゲームシーンの配置が終わった後に呼ぶ）。2人そろうとスタートの時刻が届く。
    // 新しいレースの始まりなので、前のレースの記録・相手の状態は消す。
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

        // 自分のPCの時計（位置を計算したフレームの時刻）。NetworkRacerSnapshot.SenderTimeを参照。
        double time = Time.unscaledTimeAsDouble;
        int slot = LocalSlot;
        SendToServer(StateMessage, NetworkDelivery.UnreliableSequenced, (ref FastBufferWriter writer) =>
        {
            WriteState(ref writer, slot, time, position, rotation, velocity, flags);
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

    // ブーストを相手に当てた（自分のPCで判定した）。相手のPCが自分のPlayerに効果をかける。
    public void SendBoostHit(NetworkBoostHit hit)
    {
        SendToServer(BoostHitMessage, NetworkDelivery.Reliable, (ref FastBufferWriter writer) =>
        {
            writer.WriteValueSafe(hit.PushDirection);
            writer.WriteValueSafe(hit.Closeness);
            writer.WriteValueSafe(hit.HitShell);
            writer.WriteValueSafe(hit.AttackerForwardSpeed);
            writer.WriteValueSafe((byte)hit.PredictedResult);
        });
    }

    // 妨害弾を撃った。相手のPCが同じ弾を作る。
    public void SendJammerFire(NetworkJammerFire fire)
    {
        SendToServer(JammerFireMessage, NetworkDelivery.Reliable, (ref FastBufferWriter writer) =>
        {
            writer.WriteValueSafe(fire.TypeIndex);
            writer.WriteValueSafe(fire.Position);
            writer.WriteValueSafe(fire.Direction);
            writer.WriteValueSafe(fire.TargetsRing);
            writer.WriteValueSafe(fire.RingPosition);
        });
    }

    // 相手の撃った妨害弾が、自分のPCで自分のPlayerに当たった結果。
    public void SendJammerResult(NetworkJammerResult result)
    {
        SendToServer(JammerResultMessage, NetworkDelivery.Reliable, (ref FastBufferWriter writer) =>
        {
            writer.WriteValueSafe(result.TypeIndex);
            writer.WriteValueSafe((byte)result.Result);
        });
    }

    // 自分の撃った妨害弾で、加速リングが減速リングに変わった。ringPositionはリングの位置（妨害弾が狙う位置）。
    public void SendRingSwap(Vector3 ringPosition)
    {
        SendToServer(RingSwapMessage, NetworkDelivery.Reliable, (ref FastBufferWriter writer) => writer.WriteValueSafe(ringPosition));
    }

    public void SendRacerEvent(ENetworkRacerEvent racerEvent)
    {
        SendToServer(EventMessage, NetworkDelivery.Reliable, (ref FastBufferWriter writer) => writer.WriteValueSafe((byte)racerEvent));
    }

    // 相手の状態（古い順）。まだ届いていなければ空。
    public IReadOnlyList<NetworkRacerSnapshot> GetSnapshots(int slot)
    {
        if (slot < 0 || slot >= MaxPlayers)
        {
            return Array.Empty<NetworkRacerSnapshot>();
        }

        return _snapshots[slot];
    }

    public bool IsSlotConnected(int slot)
    {
        return slot >= 0 && slot < MaxPlayers && _isSlotConnected[slot];
    }

    // ゴールの記録。まだゴールしていなければNaN。
    public float GetFinishTime(int slot)
    {
        return slot >= 0 && slot < MaxPlayers ? _finishTimes[slot] : float.NaN;
    }

    // ゴールした瞬間のサーバーの時刻。まだゴールしていなければNaN。
    public double GetFinishServerTime(int slot)
    {
        return slot >= 0 && slot < MaxPlayers ? _finishServerTimes[slot] : double.NaN;
    }

    // サーバーが確定した順位。まだ確定していなければ0。
    public int GetConfirmedRank(int slot)
    {
        return slot >= 0 && slot < MaxPlayers ? _confirmedRanks[slot] : 0;
    }

    public static string GetPlayerName(int slot)
    {
        return $"Player {slot + 1}";
    }

    private void Awake()
    {
        for (int i = 0; i < MaxPlayers; i++)
        {
            _snapshots[i] = new List<NetworkRacerSnapshot>(MaxSnapshotsPerSlot);
        }

        ResetRaceState();
    }

    private void OnDestroy()
    {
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
        RaceStartServerTime = double.NaN;
        CountdownServerTime = double.NaN;
        for (int i = 0; i < MaxPlayers; i++)
        {
            _isSlotIntroDone[i] = false;
            _finishTimes[i] = float.NaN;
            _finishServerTimes[i] = double.NaN;
            _confirmedRanks[i] = 0;
            _isSlotReady[i] = false;
            _snapshots[i]?.Clear();
        }
    }

    // ===== サーバー =====

    private void RegisterServerHandlers()
    {
        CustomMessagingManager messaging = _networkManager.CustomMessagingManager;
        messaging.RegisterNamedMessageHandler(ReadyMessage, OnServerReady);
        messaging.RegisterNamedMessageHandler(IntroDoneMessage, OnServerIntroDone);
        messaging.RegisterNamedMessageHandler(StateMessage, OnServerState);
        messaging.RegisterNamedMessageHandler(FinishMessage, OnServerFinish);
        foreach (string messageName in RelayMessages)
        {
            string name = messageName;
            messaging.RegisterNamedMessageHandler(name, (senderClientId, reader) => OnServerRelay(name, senderClientId, reader));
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
        SendToClient(clientId, SlotMessage, NetworkDelivery.ReliableSequenced, (ref FastBufferWriter writer) => writer.WriteValueSafe(slot));
        BroadcastPlayers();
        UpdateLobbyStatus();
        Log($"{GetPlayerName(slot)} が参加（Client {clientId}）。{StatusText}");
    }

    private void OnServerClientDisconnected(ulong clientId)
    {
        if (!_slotByClientId.TryGetValue(clientId, out int slot))
        {
            return;
        }

        _slotByClientId.Remove(clientId);
        _isSlotReady[slot] = false;
        Log($"{GetPlayerName(slot)} が切断（Client {clientId}）");
        BroadcastPlayers();

        if (_slotByClientId.Count == 0)
        {
            // 全員いなくなったら、次の対戦を受け付ける。
            _serverPhase = EServerPhase.Lobby;
            ResetRaceState();
        }

        if (_serverPhase == EServerPhase.Lobby)
        {
            UpdateLobbyStatus();
            return;
        }

        StatusText = $"{GetPlayerName(slot)} が切断しました。残りのプレイヤーがゴールするか抜けると、次の対戦を受け付けます";
        SendCountdownIfAllIntroDone();
        ReturnToLobbyIfAllConfirmed();
    }

    // 準備完了（ゲームシーンで配置が終わった）。2人そろったらスタートの時刻を送る。
    private void OnServerReady(ulong senderClientId, FastBufferReader reader)
    {
        if (!_slotByClientId.TryGetValue(senderClientId, out int slot))
        {
            return;
        }

        if (_serverPhase == EServerPhase.Racing)
        {
            // 前のレースの途中で抜けて（タイトルへ戻るなど）、次のレースに入ってきた。前のレースは終わりにする。
            Debug.LogWarning($"NetworkSession: {GetPlayerName(slot)} がレースの途中で次のレースの準備をしたため、前のレースを終わりにします");
            _serverPhase = EServerPhase.Lobby;
        }

        _isSlotReady[slot] = true;
        Log($"{GetPlayerName(slot)} の準備ができました");
        UpdateLobbyStatus();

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

        StartRace();
    }

    // 2人とも準備ができたら、少し先の時刻を同時に始める時刻として送る（届くまでの遅れを吸収するため）。
    private void StartRace()
    {
        ResetRaceState();
        double startTime = ServerTime + _startDelay;
        RaceStartServerTime = startTime;
        _serverPhase = EServerPhase.Racing;
        SendToAllClients(StartMessage, NetworkDelivery.ReliableSequenced, (ref FastBufferWriter writer) => writer.WriteValueSafe(startTime));
        StatusText = "レース中";
        Log($"スタートの時刻を送りました（{startTime:F2}）");
    }

    // スタートの演出が終わった。接続している全員がそろったら、カウントダウンの時刻を送る。
    private void OnServerIntroDone(ulong senderClientId, FastBufferReader reader)
    {
        if (_serverPhase != EServerPhase.Racing || !_slotByClientId.TryGetValue(senderClientId, out int slot))
        {
            return;
        }

        _isSlotIntroDone[slot] = true;
        Log($"{GetPlayerName(slot)} のスタートの演出が終わりました");
        SendCountdownIfAllIntroDone();
    }

    private void SendCountdownIfAllIntroDone()
    {
        if (_serverPhase != EServerPhase.Racing || HasCountdownTime || _slotByClientId.Count == 0)
        {
            return;
        }

        foreach (int slot in _slotByClientId.Values)
        {
            if (!_isSlotIntroDone[slot])
            {
                return;
            }
        }

        double countdownTime = ServerTime + _countdownDelay;
        CountdownServerTime = countdownTime;
        SendToAllClients(CountdownMessage, NetworkDelivery.ReliableSequenced, (ref FastBufferWriter writer) => writer.WriteValueSafe(countdownTime));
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

        StatusText = $"プレイヤーを待っています：参加 {_slotByClientId.Count}/{MaxPlayers}、ゲームシーンで準備完了 {readyCount}/{MaxPlayers}";
    }

    // 接続しているプレイヤー（Slotのビット）を全員へ知らせる。Clientは、相手がいるか・抜けたかをこれで知る。
    private void BroadcastPlayers()
    {
        byte mask = 0;
        foreach (int slot in _slotByClientId.Values)
        {
            mask |= (byte)(1 << slot);
        }

        SendToAllClients(PlayersMessage, NetworkDelivery.ReliableSequenced, (ref FastBufferWriter writer) => writer.WriteValueSafe(mask));
    }

    // 送り主のSlotはサーバーが持っている対応で決める（送られてきたSlotは使わない）。もう1人へそのまま中継する。
    private void OnServerState(ulong senderClientId, FastBufferReader reader)
    {
        if (!_slotByClientId.TryGetValue(senderClientId, out int slot))
        {
            return;
        }

        ReadState(ref reader, out _, out double time, out Vector3 position, out Quaternion rotation, out Vector3 velocity, out byte flags);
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

    // 段階2のやりとり：中身は見ずに、送り主のSlotを先頭に付けてもう1人へ中継する。レース中でなければ捨てる。
    private void OnServerRelay(string messageName, ulong senderClientId, FastBufferReader reader)
    {
        if (_serverPhase != EServerPhase.Racing || !_slotByClientId.TryGetValue(senderClientId, out int slot))
        {
            return;
        }

        int size = reader.Length - reader.Position;
        byte[] payload = new byte[Mathf.Max(0, size)];
        if (size > 0)
        {
            reader.ReadBytesSafe(ref payload, size);
        }

        foreach (KeyValuePair<ulong, int> pair in _slotByClientId)
        {
            if (pair.Key == senderClientId)
            {
                continue;
            }

            SendToClient(pair.Key, messageName, NetworkDelivery.Reliable, (ref FastBufferWriter writer) =>
            {
                writer.WriteValueSafe(slot);
                writer.WriteBytesSafe(payload, payload.Length);
            });
        }
    }

    private void OnServerFinish(ulong senderClientId, FastBufferReader reader)
    {
        if (!_slotByClientId.TryGetValue(senderClientId, out int slot))
        {
            return;
        }

        reader.ReadValueSafe(out double finishServerTime);
        reader.ReadValueSafe(out float finishTime);
        if (_serverPhase != EServerPhase.Racing || !double.IsNaN(_finishServerTimes[slot]))
        {
            return;
        }

        _finishServerTimes[slot] = finishServerTime;
        _finishTimes[slot] = finishTime;
        Log($"{GetPlayerName(slot)} がゴール（{finishTime:F2}秒、サーバーの時刻 {finishServerTime:F3}、今 {ServerTime:F3}）");
        ConfirmRanks();
    }

    private void Update()
    {
        if (Role == ENetworkRole.Server && _serverPhase == EServerPhase.Racing)
        {
            ConfirmRanks();
        }
    }

    // ゴールした人の順位を確定する。確定してよいのは、もっと早くゴールした人がもう来ないと分かったとき：
    // ゴールしてからFinishConfirmMarginがたった、または接続している全員がゴールした。
    // 順位＝自分より早くゴールした人の数＋1（同じ時刻ならSlotの小さい方を先にする）。確定が増えたら全員へ送る。
    private void ConfirmRanks()
    {
        bool isAllFinished = true;
        foreach (int slot in _slotByClientId.Values)
        {
            if (double.IsNaN(_finishServerTimes[slot]))
            {
                isAllFinished = false;
            }
        }

        bool isChanged = false;
        for (int slot = 0; slot < MaxPlayers; slot++)
        {
            double time = _finishServerTimes[slot];
            if (_confirmedRanks[slot] != 0 || double.IsNaN(time))
            {
                continue;
            }

            if (!isAllFinished && ServerTime < time + FinishConfirmMargin)
            {
                continue;
            }

            int rank = 1;
            for (int other = 0; other < MaxPlayers; other++)
            {
                double otherTime = _finishServerTimes[other];
                if (other != slot && !double.IsNaN(otherTime) && (otherTime < time || (otherTime == time && other < slot)))
                {
                    rank++;
                }
            }

            _confirmedRanks[slot] = rank;
            isChanged = true;
            Log($"{GetPlayerName(slot)} の順位を確定：{rank}位");
        }

        if (isChanged)
        {
            BroadcastResults();
            ResultsChanged?.Invoke();
        }

        ReturnToLobbyIfAllConfirmed();
    }

    // 接続している全員の順位が確定したら、次のレースの準備完了を受け付ける（記録は次のレースが始まるまで残す）。
    private void ReturnToLobbyIfAllConfirmed()
    {
        if (_serverPhase != EServerPhase.Racing || _slotByClientId.Count == 0)
        {
            return;
        }

        foreach (int slot in _slotByClientId.Values)
        {
            if (_confirmedRanks[slot] == 0)
            {
                return;
            }
        }

        _serverPhase = EServerPhase.Lobby;
        UpdateLobbyStatus();
        Log("全員の順位が確定したので、次のレースを受け付けます");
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
        messaging.RegisterNamedMessageHandler(ResultMessage, OnClientResult);
        messaging.RegisterNamedMessageHandler(BoostHitMessage, OnClientBoostHit);
        messaging.RegisterNamedMessageHandler(JammerFireMessage, OnClientJammerFire);
        messaging.RegisterNamedMessageHandler(JammerResultMessage, OnClientJammerResult);
        messaging.RegisterNamedMessageHandler(RingSwapMessage, OnClientRingSwap);
        messaging.RegisterNamedMessageHandler(EventMessage, OnClientRacerEvent);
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
        LocalSlot = slot;
        _isSlotConnected[slot] = true;
        StatusText = $"{GetPlayerName(slot)} として参加しました";
        Log(StatusText);
    }

    // 接続しているプレイヤー（Slotのビット）。前は接続していて、今はいないSlotは「抜けた」。
    private void OnClientPlayers(ulong senderClientId, FastBufferReader reader)
    {
        reader.ReadValueSafe(out byte mask);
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
        RaceStartServerTime = startTime;
        Log($"スタートの時刻を受け取りました（{startTime:F2}、今 {ServerTime:F2}）");
    }

    private void OnClientCountdown(ulong senderClientId, FastBufferReader reader)
    {
        reader.ReadValueSafe(out double countdownTime);
        CountdownServerTime = countdownTime;
        Log($"カウントダウンの時刻を受け取りました（{countdownTime:F2}、今 {ServerTime:F2}）");
    }

    private void OnClientState(ulong senderClientId, FastBufferReader reader)
    {
        ReadState(ref reader, out int slot, out double time, out Vector3 position, out Quaternion rotation, out Vector3 velocity, out byte flags);
        if (slot < 0 || slot >= MaxPlayers || slot == LocalSlot)
        {
            return;
        }

        List<NetworkRacerSnapshot> list = _snapshots[slot];

        // 順番が入れ替わって届いた古いものは捨てる。
        if (list.Count > 0 && time <= list[list.Count - 1].SenderTime)
        {
            return;
        }

        if (list.Count >= MaxSnapshotsPerSlot)
        {
            list.RemoveAt(0);
        }

        list.Add(new NetworkRacerSnapshot
        {
            SenderTime = time,
            ReceivedTime = Time.unscaledTimeAsDouble,
            Position = position,
            Rotation = rotation,
            Velocity = velocity,
            IsBoosting = (flags & FlagBoosting) != 0,
            IsShielding = (flags & FlagShielding) != 0,
            IsStunned = (flags & FlagStunned) != 0,
        });
    }

    private void OnClientResult(ulong senderClientId, FastBufferReader reader)
    {
        reader.ReadValueSafe(out int count);
        for (int i = 0; i < count; i++)
        {
            reader.ReadValueSafe(out float time);
            reader.ReadValueSafe(out double serverTime);
            reader.ReadValueSafe(out int rank);
            if (i < MaxPlayers)
            {
                _finishTimes[i] = time;
                _finishServerTimes[i] = serverTime;
                _confirmedRanks[i] = rank;
            }
        }

        ResultsChanged?.Invoke();
    }

    // 以下は段階2のやりとり。先頭はサーバーが付けた送り主のSlot。

    private void OnClientBoostHit(ulong senderClientId, FastBufferReader reader)
    {
        reader.ReadValueSafe(out int slot);
        reader.ReadValueSafe(out Vector3 pushDirection);
        reader.ReadValueSafe(out float closeness);
        reader.ReadValueSafe(out bool hitShell);
        reader.ReadValueSafe(out float attackerForwardSpeed);
        reader.ReadValueSafe(out byte predicted);
        BoostHitReceived?.Invoke(slot, new NetworkBoostHit
        {
            PushDirection = pushDirection,
            Closeness = closeness,
            HitShell = hitShell,
            AttackerForwardSpeed = attackerForwardSpeed,
            PredictedResult = (EBoostHitResult)predicted,
        });
    }

    private void OnClientJammerFire(ulong senderClientId, FastBufferReader reader)
    {
        reader.ReadValueSafe(out int slot);
        reader.ReadValueSafe(out int typeIndex);
        reader.ReadValueSafe(out Vector3 position);
        reader.ReadValueSafe(out Vector3 direction);
        reader.ReadValueSafe(out bool targetsRing);
        reader.ReadValueSafe(out Vector3 ringPosition);
        JammerFireReceived?.Invoke(slot, new NetworkJammerFire
        {
            TypeIndex = typeIndex,
            Position = position,
            Direction = direction,
            TargetsRing = targetsRing,
            RingPosition = ringPosition,
        });
    }

    private void OnClientJammerResult(ulong senderClientId, FastBufferReader reader)
    {
        reader.ReadValueSafe(out int slot);
        reader.ReadValueSafe(out int typeIndex);
        reader.ReadValueSafe(out byte result);
        JammerResultReceived?.Invoke(slot, new NetworkJammerResult { TypeIndex = typeIndex, Result = (EJammerHitResult)result });
    }

    private void OnClientRingSwap(ulong senderClientId, FastBufferReader reader)
    {
        reader.ReadValueSafe(out int slot);
        reader.ReadValueSafe(out Vector3 ringPosition);
        RingSwapReceived?.Invoke(slot, ringPosition);
    }

    private void OnClientRacerEvent(ulong senderClientId, FastBufferReader reader)
    {
        reader.ReadValueSafe(out int slot);
        reader.ReadValueSafe(out byte racerEvent);
        RacerEventReceived?.Invoke(slot, (ENetworkRacerEvent)racerEvent);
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

    // ===== 送受信の共通部分 =====

    private delegate void WriteAction(ref FastBufferWriter writer);

    private static void WriteState(ref FastBufferWriter writer, int slot, double time, Vector3 position, Quaternion rotation, Vector3 velocity, byte flags)
    {
        writer.WriteValueSafe(slot);
        writer.WriteValueSafe(time);
        writer.WriteValueSafe(position);
        writer.WriteValueSafe(rotation);
        writer.WriteValueSafe(velocity);
        writer.WriteValueSafe(flags);
    }

    private static void ReadState(ref FastBufferReader reader, out int slot, out double time, out Vector3 position, out Quaternion rotation, out Vector3 velocity, out byte flags)
    {
        reader.ReadValueSafe(out slot);
        reader.ReadValueSafe(out time);
        reader.ReadValueSafe(out position);
        reader.ReadValueSafe(out rotation);
        reader.ReadValueSafe(out velocity);
        reader.ReadValueSafe(out flags);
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
        var writer = new FastBufferWriter(256, Allocator.Temp);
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
