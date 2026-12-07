using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

// オンライン対戦の接続を、Entryのシーンの中で自動で行う（NetworkConnectorプレハブ。Entryのシーンに置くだけ）。
// ・プレイヤー：起動すると裏でサーバーへ接続を始め、つながるまで数秒ごとにやり直す。キャリブレーションの間につながる想定。
//   つながらないままGameSceneへ移ったら、今までどおり1人でCPUと走る（このシーンを出るときに、つながりかけの接続は切る。
//   ゲームの途中でつながると、相手のPCとオンラインかどうかが食い違うため）。
//   接続（NetworkSession）はシーンをまたいで残るので、レースの後にEntryへ戻ってきたときは何もしない。
// ・サーバー：起動オプション -server、またはエディタの Multiplayer Play Mode でこの機械に Server Tag のタグが付いているとき。
//   Entryはせずにすぐサーバーを始め、Server Scene（NetworkLobby。状態の表示だけ）へ移る（カメラ・トラッキングを使わないため）。
// 接続先は Address・Port。ビルドでは起動オプション -connect <IP>・-port <番号> で上書きする。
// 表示はOnGUI（仮）。画面の隅に接続の状態を小さく出す（Show Status で消せる）。
public class NetworkConnector : MonoBehaviour
{
    [Tooltip("OFFにすると何もしない（オフラインで試したいとき）")]
    [SerializeField] private bool _connectOnStart = true;

    [Header("接続先")]
    [Tooltip("サーバーのIPアドレス。起動オプション -connect <IP> があればそちらを使う")]
    [SerializeField] private string _address = "127.0.0.1";

    [Tooltip("起動オプション -port <番号> があればそちらを使う")]
    [SerializeField] private ushort _port = NetworkSession.DefaultPort;

    [Tooltip("つながらなかったとき、やり直すまでの秒数")]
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

    [Tooltip("サーバーのフレームレートの上限")]
    [SerializeField] private int _serverFrameRate = 60;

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

    private void Start()
    {
        if (!_connectOnStart)
        {
            return;
        }

        _address = string.IsNullOrEmpty(NetworkCommandLine.ConnectAddress) ? _address : NetworkCommandLine.ConnectAddress;
        _port = NetworkCommandLine.ReadPort(_port);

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

        _isActive = true;
        _nextAttemptTime = Time.unscaledTime;
    }

    private void Update()
    {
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
            return;
        }

        if (Time.unscaledTime < _nextAttemptTime)
        {
            return;
        }

        if (!_hasLoggedFirstAttempt)
        {
            Log($"{_address}:{_port} へ接続を試します（つながるまで {_retryInterval}秒ごとにやり直します）");
            _hasLoggedFirstAttempt = true;
        }

        _attemptStartTime = Time.unscaledTime;
        if (NetworkSession.StartClient(_address, _port, isQuietUntilJoined: true) == null)
        {
            _nextAttemptTime = Time.unscaledTime + _retryInterval;
        }
    }

    // つながりかけ（参加する前）の接続は、このシーンを出るときに切る。
    private void OnDestroy()
    {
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
        if (NetworkCommandLine.IsServer)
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
        if (NetworkSession.StartServer(_port, _serverFrameRate, _serverGameSceneName) == null)
        {
            return;
        }

        Log("サーバーとして起動しました");
        if (string.IsNullOrEmpty(_serverSceneName))
        {
            return;
        }

        if (!Application.CanStreamedLevelBeLoaded(_serverSceneName))
        {
            Debug.LogWarning($"NetworkConnector: Server Scene '{_serverSceneName}' がBuild ProfilesのScene Listに無いため、このシーンのままサーバーを続けます（Tools > Network > Create Network Lobby Scene で追加されます）", this);
            return;
        }

        SceneManager.LoadScene(_serverSceneName);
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

        if (!_isActive)
        {
            return null;
        }

        if (session == null || !session.IsJoined)
        {
            return $"オンライン：{_address}:{_port} へ接続中…（つながらなければ1人で走ります）";
        }

        int remoteSlot = session.LocalSlot == 0 ? 1 : 0;
        string remote = session.IsSlotConnected(remoteSlot) ? "相手も参加しています" : "相手の参加を待っています";
        return $"オンライン：{NetworkSession.GetPlayerName(session.LocalSlot)} として参加（{remote}）";
    }

    private void Log(string message)
    {
        if (_showDebugLogs)
        {
            Debug.Log($"NetworkConnector: {message}", this);
        }
    }
}
