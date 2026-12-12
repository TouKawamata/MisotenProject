using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

// オンライン対戦の接続を、Entryのシーンの中で自動で行う（NetworkConnectorプレハブ。Entryのシーンに置くだけ）。
// ・プレイヤー：起動すると裏でサーバーへ接続を始め、つながるまで数秒ごとにやり直す。キャリブレーションの間につながる想定。
//   つながらないままGameSceneへ移ったら、今までどおり1人でCPUと走る（このシーンを出るときに、つながりかけの接続は切る。
//   ゲームの途中でつながると、相手のPCとオンラインかどうかが食い違うため）。
//   接続（NetworkSession）はシーンをまたいで残るので、レースの後にEntryへ戻ってきたときは何もしない。
// ・サーバー：エディタの Multiplayer Play Mode でこの機械に Server Tag のタグが付いているとき（起動オプション -server でも）。
//   Entryはせずにすぐサーバーを始め、Server Scene（NetworkLobby。状態の表示だけ）へ移る（カメラ・トラッキングを使わないため）。
//   ビルドしたサーバー機は、NetworkServerLauncherが起動した直後に始める（タイトルを待たない）。
// 接続先は Address・Port。ビルドでは起動オプション（-connect <IP>・-port <番号>）→ 設定ファイル（network.txt）の順で上書きする
// （NetworkLaunchSettings）。Address が auto なら、同じネットワークのサーバーを自動で探す（NetworkDiscovery）。
// 表示はOnGUI（仮）。画面の隅に接続の状態を小さく出す（Show Status で消せる）。
// シングルプレイ／マルチプレイ（2026-12-12）：プレイヤーのPCで、Entryの間に Play Mode Key（初期値 M）を押すたびに切り替える。
//   シングル：サーバーにつながない（つながっていれば切る）＝今までのオフラインのレース（1人でCPUと走る）。
//   マルチ：今までどおり（自動でつなぎ、つながればオンライン）。
//   選んだモードはゲームを閉じるまで残る（レースの後にEntryへ戻っても同じ）。起動したときのモードは、
//   起動オプション -single → 設定ファイルの mode（single / multi）→ Start In Single Play の順で決める。
public class NetworkConnector : MonoBehaviour
{
    [Tooltip("OFFにすると何もしない（オフラインで試したいとき）")]
    [SerializeField] private bool _connectOnStart = true;

    [Header("接続先")]
    [Tooltip("サーバーのIPアドレス。auto なら同じネットワークのサーバーを自動で探す。ビルドでは起動オプション -connect <IP>・設定ファイル network.txt の server があればそちらを使う")]
    [SerializeField] private string _address = NetworkLaunchSettings.AutoAddress;

    [Tooltip("起動オプション -port <番号> があればそちらを使う")]
    [SerializeField] private ushort _port = NetworkSession.DefaultPort;

    [Tooltip("つながらなかったとき・サーバーが見つからなかったとき、やり直すまでの秒数")]
    [SerializeField] private float _retryInterval = 3f;

    [Tooltip("接続を始めてから、この秒数たっても参加できなければ、やめてやり直す")]
    [SerializeField] private float _connectTimeout = 5f;

    [Header("サーバー")]
    [Tooltip("エディタの Multiplayer Play Mode で、このタグが付いた機械（メインのエディタなど）をサーバーにする")]
    [SerializeField] private string _serverTag = "Server";

    [Tooltip("サーバーになったときに移るシーン（Build ProfilesのScene Listに入っている必要がある）。空ならこのシーンのまま")]
    [SerializeField] private string _serverSceneName = "NetworkLobby";

    [Tooltip("サーバーがCPUを動かすゲームシーン（1人目が参加したら読み込む。Build ProfilesのScene Listに入っている必要がある）")]
    [SerializeField] private string _serverGameSceneName = "GameScene";

    [Tooltip("最初のプレイヤーがゲームシーンに入ってから、相手を待つ秒数。来なければ来た人だけで始める（空いた枠はCPU）。ビルドでは設定ファイルの opponentWait があればそちらを使う")]
    [SerializeField] private float _opponentWaitSeconds = NetworkSession.DefaultOpponentWaitSeconds;

    [Tooltip("CPUなし（プレイヤー2人だけの1v1）。2人そろうまでずっと待つ（Opponent Wait Seconds は使わない）。ビルドでは設定ファイルの cpu（on / off）・起動オプション -noCpu があればそちらを使う")]
    [SerializeField] private bool _noCpu;

    [Tooltip("サーバーのフレームレートの上限")]
    [SerializeField] private int _serverFrameRate = 60;

    [Header("シングル／マルチ")]
    [Tooltip("起動したときにシングルプレイ（サーバーにつながない）にする。ビルドでは起動オプション -single・設定ファイルの mode（single / multi）があればそちらを使う")]
    [SerializeField] private bool _startInSinglePlay;

    [Tooltip("Entryの間にこのキーを押すたびに、シングルプレイとマルチプレイを切り替える。None なら切り替えない")]
    [SerializeField] private Key _playModeKey = Key.M;

    [Header("表示")]
    [Tooltip("画面の左下に接続の状態を出す（仮）")]
    [SerializeField] private bool _showStatus = true;

    [Tooltip("画面の高さ1080に対する、文字の大きさの倍率")]
    [SerializeField] private float _guiScale = 1f;

    [SerializeField] private bool _showDebugLogs = true;

    private float _nextAttemptTime;
    private float _attemptStartTime;
    private bool _isActive;
    private bool _hasLoggedFirstAttempt;

    // 接続先を自動で探すか（Address が auto）。
    private bool _isAutoAddress;

    // 自動で探したときの、見つかったサーバー（まだならnull）。
    private string _foundAddress;
    private ushort _foundPort;
    private NetworkDiscoveryFinder _finder;

    // このシーンでシングル／マルチを切り替えられるか（プレイヤーのPCで、Connect On Start がON）。
    private bool _canSwitchPlayMode;

    // 今のモード（trueならシングルプレイ）。シーンをまたいで残り、ゲームを閉じるまで同じ。最初のStartで設定から決める。
    private static bool _isSinglePlay;
    private static bool _isPlayModeDecided;

    // シングルプレイ（サーバーにつながない）か。
    public static bool IsSinglePlay => _isSinglePlay;

    // エディタで再生し直したとき（ドメインの再読み込みをしない設定でも）、起動したときのモードから決め直す。
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetPlayMode()
    {
        _isSinglePlay = false;
        _isPlayModeDecided = false;
    }

    private void Start()
    {
        if (!_connectOnStart)
        {
            return;
        }

        _address = NetworkLaunchSettings.GetConnectAddress(_address);
        _isAutoAddress = NetworkLaunchSettings.IsAuto(_address);
        _port = NetworkLaunchSettings.GetPort(_port);

        NetworkSession session = NetworkSession.Current;
        if (session != null && session.Role == ENetworkRole.Server)
        {
            return;
        }

        if (IsServerMachine())
        {
            StartServer();
            return;
        }

        if (!_isPlayModeDecided)
        {
            _isSinglePlay = NetworkLaunchSettings.GetSinglePlay(_startInSinglePlay);
            _isPlayModeDecided = true;
            Log(_isSinglePlay ? "シングルプレイで始めます（サーバーにつなぎません）" : "マルチプレイで始めます（サーバーにつなぎます）");
        }

        _canSwitchPlayMode = true;
        if (!_isSinglePlay)
        {
            _isActive = true;
            _nextAttemptTime = Time.unscaledTime;
        }
    }

    private void Update()
    {
        UpdatePlayModeKey();
        if (!_isActive)
        {
            return;
        }

        NetworkSession session = NetworkSession.Current;
        if (session != null && session.Role != ENetworkRole.Client)
        {
            return;
        }

        if (session != null && session.IsJoined)
        {
            StopFinder();
            return;
        }

        if (session != null)
        {
            // 切断された・時間内に参加できなかったら、やめてやり直す。
            bool isTimedOut = Time.unscaledTime - _attemptStartTime >= _connectTimeout;
            if (session.IsRunning && !isTimedOut)
            {
                return;
            }

            session.Shutdown();
            _nextAttemptTime = Time.unscaledTime + _retryInterval;

            // 自動で探したときは、見つけ直す（サーバーが入れ替わったかもしれないため）。
            _foundAddress = null;
            return;
        }

        if (_isAutoAddress && _foundAddress == null)
        {
            UpdateDiscovery();
            return;
        }

        if (Time.unscaledTime < _nextAttemptTime)
        {
            return;
        }

        string address = _isAutoAddress ? _foundAddress : _address;
        ushort port = _isAutoAddress ? _foundPort : _port;
        if (!_hasLoggedFirstAttempt)
        {
            Log($"{address}:{port} へ接続を試します（つながるまで {_retryInterval}秒ごとにやり直します）");
            _hasLoggedFirstAttempt = true;
        }

        _attemptStartTime = Time.unscaledTime;
        if (NetworkSession.StartClient(address, port, isQuietUntilJoined: true) == null)
        {
            _nextAttemptTime = Time.unscaledTime + _retryInterval;
            _foundAddress = null;
        }
    }

    private void UpdatePlayModeKey()
    {
        if (!_canSwitchPlayMode || _playModeKey == Key.None)
        {
            return;
        }

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null || !keyboard[_playModeKey].wasPressedThisFrame)
        {
            return;
        }

        SetSinglePlay(!_isSinglePlay);
    }

    // シングルにしたら、接続をやめる（参加していても切る）。マルチにしたら、接続を始める。
    private void SetSinglePlay(bool isSinglePlay)
    {
        _isSinglePlay = isSinglePlay;
        if (isSinglePlay)
        {
            _isActive = false;
            StopFinder();
            NetworkSession session = NetworkSession.Current;
            if (session != null && session.Role == ENetworkRole.Client)
            {
                session.Shutdown();
            }

            Log("シングルプレイにしました（サーバーにつながず、1人でCPUと走ります）");
            return;
        }

        _isActive = true;
        _foundAddress = null;
        _hasLoggedFirstAttempt = false;
        _nextAttemptTime = Time.unscaledTime;
        Log("マルチプレイにしました（サーバーにつなぎます）");
    }

    // サーバーを探す：Retry Intervalごとに問い合わせ、返事が届いたらすぐ接続する。
    private void UpdateDiscovery()
    {
        if (_finder == null)
        {
            try
            {
                _finder = new NetworkDiscoveryFinder(NetworkLaunchSettings.GetDiscoveryPort());
                Log($"同じネットワークのサーバーを探します（ポート {NetworkLaunchSettings.GetDiscoveryPort()}、{_retryInterval}秒ごと）");
            }
            catch (System.Exception exception)
            {
                Debug.LogWarning($"NetworkConnector: サーバーを探す準備ができませんでした：{exception.Message}", this);
                _isActive = false;
                return;
            }
        }

        if (_finder.TryReceive(out string address, out ushort port))
        {
            _foundAddress = address;
            _foundPort = port;
            _hasLoggedFirstAttempt = false;
            _nextAttemptTime = Time.unscaledTime;
            Log($"サーバーが見つかりました：{address}:{port}");
            return;
        }

        if (Time.unscaledTime >= _nextAttemptTime)
        {
            _finder.SendQuery();
            _nextAttemptTime = Time.unscaledTime + _retryInterval;
        }
    }

    private void StopFinder()
    {
        _finder?.Dispose();
        _finder = null;
    }

    // つながりかけ（参加する前）の接続は、このシーンを出るときに切る。
    private void OnDestroy()
    {
        StopFinder();
        if (!_isActive)
        {
            return;
        }

        NetworkSession session = NetworkSession.Current;
        if (session != null && session.Role == ENetworkRole.Client && !session.IsJoined)
        {
            session.Shutdown();
            Log("参加する前にシーンを出たので、接続をやめました（オフラインで進めます）");
        }
    }

    private bool IsServerMachine()
    {
        if (NetworkLaunchSettings.IsServer)
        {
            return true;
        }

#if UNITY_EDITOR
        if (!string.IsNullOrEmpty(_serverTag) && Unity.Multiplayer.PlayMode.CurrentPlayer.Tags.Contains(_serverTag))
        {
            return true;
        }
#endif

        return false;
    }

    private void StartServer()
    {
        NetworkServerLauncher.Launch(_port, _serverFrameRate, _serverSceneName, _serverGameSceneName, NetworkLaunchSettings.GetOpponentWait(_opponentWaitSeconds), NetworkLaunchSettings.GetNoCpu(_noCpu));
    }

    private void OnGUI()
    {
        if (!_showStatus)
        {
            return;
        }

        string text = GetStatusText();
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        float scale = Screen.height / 1080f * _guiScale;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        float height = 30f;
        GUI.Label(new Rect(10f, Screen.height / scale - height - 10f, 900f, height), text);
    }

    private string GetStatusText()
    {
        NetworkSession session = NetworkSession.Current;
        if (session != null && session.Role == ENetworkRole.Server)
        {
            return $"オンライン：サーバー　{session.StatusText}";
        }

        string keyHint = _canSwitchPlayMode && _playModeKey != Key.None ? $"　［{_playModeKey}：{(_isSinglePlay ? "マルチ" : "シングル")}にする］" : "";
        if (_canSwitchPlayMode && _isSinglePlay)
        {
            return $"シングルプレイ（1人でCPUと走ります）{keyHint}";
        }

        if (!_isActive)
        {
            return null;
        }

        if (session == null || !session.IsJoined)
        {
            if (_isAutoAddress && _foundAddress == null)
            {
                return $"マルチプレイ：サーバーを探しています…（見つからなければ1人で走ります）{keyHint}";
            }

            string address = _isAutoAddress ? $"{_foundAddress}:{_foundPort}" : $"{_address}:{_port}";
            return $"マルチプレイ：{address} へ接続中…（つながらなければ1人で走ります）{keyHint}";
        }

        int remoteSlot = session.LocalSlot == 0 ? 1 : 0;
        string remote = session.IsSlotConnected(remoteSlot) ? "相手も参加しています" : "相手の参加を待っています";
        string noCpu = session.IsNoCpu ? "、CPUなしの1v1" : "";
        return $"マルチプレイ：{NetworkSession.GetPlayerName(session.LocalSlot)} として参加（{remote}{noCpu}）{keyHint}";
    }

    private void Log(string message)
    {
        if (_showDebugLogs)
        {
            Debug.Log($"NetworkConnector: {message}", this);
        }
    }
}
