using UnityEngine;
using UnityEngine.SceneManagement;

// オンライン対戦のロビー画面（仮。NetworkLobbyのシーンに置く）。2つの使い方がある：
// ・サーバーの待ち場所：NetworkConnectorがサーバーになった機械をこのシーンへ移す。接続の状態を出すだけ。
//   1人目が参加すると、サーバーはCPUを動かすため Game Scene へ移る（NetworkSession）。
// ・デバッグ用：このシーンを直接再生して、手でサーバーとして起動したり、IPアドレスを入れて参加したりする。
//   参加した後は「ゲームシーンへ」で Game Scene を読み込む（ふだんはEntry → GameSceneの流れで移る。サーバーは読み込みを指示しない）。
// 起動オプション：NetworkCommandLine を参照（-server / -connect <IP> / -port <番号>）。
// 表示はOnGUI（仮）。
public class NetworkLobby : MonoBehaviour
{
    [Tooltip("デバッグ用：参加した後に「ゲームシーンへ」で読み込むシーンの名前。Build ProfilesのScene Listに入っている必要がある")]
    [SerializeField] private string _gameSceneName = "GameScene";

    [Tooltip("参加するときの、サーバーのIPアドレスの初期値")]
    [SerializeField] private string _defaultAddress = "127.0.0.1";

    [SerializeField] private ushort _port = NetworkSession.DefaultPort;

    [Header("サーバー")]
    [Tooltip("サーバーのフレームレートの上限。描画しないと全速で回ってCPUを使い切るため、上限を決める")]
    [SerializeField] private int _serverFrameRate = 60;

    [Tooltip("サーバー：最初のプレイヤーがゲームシーンに入ってから、相手を待つ秒数。来なければ来た人だけで始める（空いた枠はCPU）")]
    [SerializeField] private float _opponentWaitSeconds = NetworkSession.DefaultOpponentWaitSeconds;

    [Tooltip("サーバー：CPUなし（プレイヤー2人だけの1v1）。2人そろうまでずっと待つ（Opponent Wait Seconds は使わない）")]
    [SerializeField] private bool _noCpu;

    [Header("表示")]
    [Tooltip("画面の高さ1080に対する、文字・ボタンの大きさの倍率")]
    [SerializeField] private float _guiScale = 1.5f;

    private string _address;
    private string _portText;

    private void Start()
    {
        _address = _defaultAddress;
        _port = NetworkCommandLine.ReadPort(_port);
        _portText = _port.ToString();

        // ゲームシーンから戻ってきたときなど、すでに接続しているなら何もしない。
        if (NetworkSession.Current != null)
        {
            return;
        }

        if (NetworkLaunchSettings.IsServer)
        {
            StartServer();
            return;
        }

        string connectAddress = NetworkCommandLine.ConnectAddress;
        if (!string.IsNullOrEmpty(connectAddress))
        {
            _address = connectAddress;
            NetworkSession.StartClient(_address, _port);
        }
    }

    private void StartServer()
    {
        NetworkSession.StartServer(_port, _serverFrameRate, _gameSceneName, NetworkLaunchSettings.GetOpponentWait(_opponentWaitSeconds), NetworkLaunchSettings.GetNoCpu(_noCpu));
    }

    private void OnGUI()
    {
        float scale = Screen.height / 1080f * _guiScale;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

        GUILayout.BeginArea(new Rect(20f, 20f, 520f, 600f), GUI.skin.box);
        GUILayout.Label("オンライン対戦（テスト）");

        NetworkSession session = NetworkSession.Current;
        if (session == null)
        {
            DrawStartButtons();
        }
        else
        {
            GUILayout.Label(session.Role == ENetworkRole.Server ? "サーバー" : "プレイヤー");
            GUILayout.Label(session.StatusText);
            if (session.IsJoined && GUILayout.Button("ゲームシーンへ"))
            {
                LoadGameScene();
            }

            if (GUILayout.Button("切断する"))
            {
                session.Shutdown();
            }
        }

        GUILayout.EndArea();
    }

    private void DrawStartButtons()
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label("ポート", GUILayout.Width(80f));
        _portText = GUILayout.TextField(_portText);
        GUILayout.EndHorizontal();

        if (GUILayout.Button("サーバーとして起動"))
        {
            if (TryParsePort(out ushort port))
            {
                _port = port;
                StartServer();
            }
        }

        GUILayout.Space(10f);
        GUILayout.BeginHorizontal();
        GUILayout.Label("IP", GUILayout.Width(80f));
        _address = GUILayout.TextField(_address);
        GUILayout.EndHorizontal();

        if (GUILayout.Button("プレイヤーとして参加"))
        {
            if (TryParsePort(out ushort port))
            {
                _port = port;
                NetworkSession.StartClient(_address.Trim(), _port);
            }
        }
    }

    private void LoadGameScene()
    {
        if (!Application.CanStreamedLevelBeLoaded(_gameSceneName))
        {
            Debug.LogError($"NetworkLobby: シーン '{_gameSceneName}' がBuild ProfilesのScene Listにありません", this);
            return;
        }

        Time.timeScale = 1f;
        SceneManager.LoadScene(_gameSceneName);
    }

    private bool TryParsePort(out ushort port)
    {
        if (ushort.TryParse(_portText, out port))
        {
            return true;
        }

        Debug.LogError($"NetworkLobby: ポート番号 '{_portText}' が正しくありません", this);
        return false;
    }
}
