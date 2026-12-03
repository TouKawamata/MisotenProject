using System;
using UnityEngine;

// オンライン対戦の仮のロビー画面（ロビーのシーンに置く）。サーバーとして起動するか、IPアドレスを入れて参加する。
// 2人そろうと、サーバーの指示で各プレイヤーがゲームシーン（_gameSceneName）を読み込む。サーバーはこのシーンのまま待つ。
// 起動オプション（ビルドしたexeで使う）：
//   -server            サーバーとして起動する（-batchmode -nographics と合わせると、画面を出さずに動く）
//   -connect <IP>      そのサーバーへ参加する
//   -port <番号>       ポート番号（省略時は7777）
// 表示はOnGUI（仮）。本番の見た目はUIを作るときに差し替える。
public class NetworkLobby : MonoBehaviour
{
    [Tooltip("2人そろったときに読み込ませるゲームシーンの名前。Build ProfilesのScene Listに入っている必要がある")]
    [SerializeField] private string _gameSceneName = "NetworkGameScene";

    [Tooltip("参加するときの、サーバーのIPアドレスの初期値")]
    [SerializeField] private string _defaultAddress = "127.0.0.1";

    [SerializeField] private ushort _port = NetworkSession.DefaultPort;

    [Header("サーバー")]
    [Tooltip("サーバーのフレームレートの上限。描画しないと全速で回ってCPUを使い切るため、上限を決める")]
    [SerializeField] private int _serverFrameRate = 60;

    [Header("表示")]
    [Tooltip("画面の高さ1080に対する、文字・ボタンの大きさの倍率")]
    [SerializeField] private float _guiScale = 1.5f;

    private string _address;
    private string _portText;

    private void Start()
    {
        _address = _defaultAddress;
        _port = ReadPortArgument(_port);
        _portText = _port.ToString();

        // ゲームシーンから戻ってきたときなど、すでに接続しているなら何もしない。
        if (NetworkSession.Current != null)
        {
            return;
        }

        if (HasArgument("-server"))
        {
            StartServer();
            return;
        }

        string connectAddress = GetArgumentValue("-connect");
        if (!string.IsNullOrEmpty(connectAddress))
        {
            _address = connectAddress;
            NetworkSession.StartClient(_address, _port);
        }
    }

    private void StartServer()
    {
        // サーバーは描画しないので、垂直同期に頼らずフレームレートの上限を決める。
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = _serverFrameRate;
        NetworkSession.StartServer(_port, _gameSceneName);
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

    private bool TryParsePort(out ushort port)
    {
        if (ushort.TryParse(_portText, out port))
        {
            return true;
        }

        Debug.LogError($"NetworkLobby: ポート番号 '{_portText}' が正しくありません", this);
        return false;
    }

    private static ushort ReadPortArgument(ushort defaultPort)
    {
        string value = GetArgumentValue("-port");
        return ushort.TryParse(value, out ushort port) ? port : defaultPort;
    }

    private static bool HasArgument(string name)
    {
        return Array.IndexOf(Environment.GetCommandLineArgs(), name) >= 0;
    }

    private static string GetArgumentValue(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
}
