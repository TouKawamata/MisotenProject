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

        Launch(NetworkLaunchSettings.GetPort(NetworkSession.DefaultPort), ServerFrameRate, LobbySceneName, GameSceneName, NetworkLaunchSettings.GetOpponentWait(NetworkSession.DefaultOpponentWaitSeconds), NetworkLaunchSettings.GetNoCpu(false));
    }

    // サーバーを始め、待ち場所のシーン（lobbySceneName。空ならこのシーンのまま）へ移る。始められなければfalse。
    // opponentWaitSecondsは、相手を待つ秒数。noCpuなら、CPUなし（プレイヤー2人だけの1v1）。
    public static bool Launch(ushort port, int frameRate, string lobbySceneName, string gameSceneName, float opponentWaitSeconds, bool noCpu)
    {
        if (NetworkSession.StartServer(port, frameRate, gameSceneName, opponentWaitSeconds, noCpu) == null)
        {
            return false;
        }

        Debug.Log($"NetworkServerLauncher: サーバーとして起動しました（ポート {port}、{(noCpu ? "CPUなしの1v1（相手が来るまで待つ）" : $"相手を待つ秒数 {opponentWaitSeconds}")}）");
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
