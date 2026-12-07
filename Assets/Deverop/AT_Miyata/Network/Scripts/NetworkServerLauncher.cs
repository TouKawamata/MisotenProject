using UnityEngine;
using UnityEngine.SceneManagement;

// ビルドしたサーバー機を、最初のシーン（タイトル）を待たずにサーバーとして始める。
// -server、または設定ファイル（network.txt）の role = server のとき、起動した直後にサーバーを始めて NetworkLobby へ移る。
// エディタでは何もしない（Entryのシーンの NetworkConnector が、Multiplayer Play Mode のタグで決める）。
public static class NetworkServerLauncher
{
    public const string LobbySceneName = "NetworkLobby";
    public const string GameSceneName = "GameScene";
    public const int ServerFrameRate = 60;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void LaunchIfServer()
    {
        if (Application.isEditor || NetworkSession.Current != null || !NetworkLaunchSettings.IsServer)
        {
            return;
        }

        Launch(NetworkLaunchSettings.GetPort(NetworkSession.DefaultPort), ServerFrameRate, LobbySceneName, GameSceneName);
    }

    // サーバーを始め、待ち場所のシーン（lobbySceneName。空ならこのシーンのまま）へ移る。始められなければfalse。
    public static bool Launch(ushort port, int frameRate, string lobbySceneName, string gameSceneName)
    {
        if (NetworkSession.StartServer(port, frameRate, gameSceneName) == null)
        {
            return false;
        }

        Debug.Log($"NetworkServerLauncher: サーバーとして起動しました（ポート {port}）");
        if (string.IsNullOrEmpty(lobbySceneName))
        {
            return true;
        }

        if (!Application.CanStreamedLevelBeLoaded(lobbySceneName))
        {
            Debug.LogWarning($"NetworkServerLauncher: シーン '{lobbySceneName}' がBuild ProfilesのScene Listに無いため、このシーンのままサーバーを続けます（Tools > Network > Create Network Lobby Scene で追加されます）");
            return true;
        }

        SceneManager.LoadScene(lobbySceneName);
        return true;
    }
}
