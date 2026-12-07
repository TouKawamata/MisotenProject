using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// オンライン対戦の準備のメニュー（Tools > Network）。
// ・Create Network Lobby Scene：NetworkLobby.unity（サーバーの待ち場所・デバッグ用の手動接続）を作り、Build Profiles の Scene List の最後に足す。
//   前に使っていた NetworkGameScene が Scene List に残っていれば外す。
// ・Add Network Connector to Open Scene：開いているシーン（Entryのシーン）に NetworkConnector プレハブを置く。
// ・Add Network Race Rig to Open Scene：開いているシーン（ゲームシーン）に NetworkRaceRig プレハブを置く。
// シーンは保存しない（置いた後に自分で保存する）。既に置いてあれば何もしない。
public static class NetworkSceneCreator
{
    private const string NetworkFolder = "Assets/Deverop/AT_Miyata/Network";
    private const string LobbyScenePath = NetworkFolder + "/Scenes/NetworkLobby.unity";
    private const string OldGameScenePath = NetworkFolder + "/Scenes/NetworkGameScene.unity";
    private const string ConnectorPrefabPath = NetworkFolder + "/Prefabs/NetworkConnector.prefab";
    private const string RaceRigPrefabPath = NetworkFolder + "/Prefabs/NetworkRaceRig.prefab";

    [MenuItem("Tools/Network/Create Network Lobby Scene")]
    private static void CreateLobbyScene()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }

        if (File.Exists(LobbyScenePath))
        {
            Debug.Log($"NetworkSceneCreator: {LobbyScenePath} は既にあるので作りません");
        }
        else
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LobbyScenePath));
            AssetDatabase.Refresh();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var lobby = new GameObject("NetworkLobby");
            lobby.AddComponent<NetworkLobby>();
            EditorSceneManager.SaveScene(scene, LobbyScenePath);
            Debug.Log($"NetworkSceneCreator: {LobbyScenePath} を作りました");
        }

        UpdateBuildSettings();
    }

    [MenuItem("Tools/Network/Add Network Connector to Open Scene")]
    private static void AddConnector()
    {
        AddPrefabToActiveScene<NetworkConnector>(ConnectorPrefabPath);
    }

    [MenuItem("Tools/Network/Add Network Race Rig to Open Scene")]
    private static void AddRaceRig()
    {
        AddPrefabToActiveScene<NetworkRaceBootstrapper>(RaceRigPrefabPath);
    }

    private static void AddPrefabToActiveScene<T>(string prefabPath) where T : Component
    {
        Scene scene = SceneManager.GetActiveScene();
        T existing = Object.FindAnyObjectByType<T>(FindObjectsInactive.Include);
        if (existing != null)
        {
            Debug.Log($"NetworkSceneCreator: {scene.name} には既に {typeof(T).Name} があります（{existing.name}）", existing);
            Selection.activeGameObject = existing.gameObject;
            return;
        }

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null)
        {
            Debug.LogError($"NetworkSceneCreator: {prefabPath} がありません");
            return;
        }

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        Undo.RegisterCreatedObjectUndo(instance, $"Add {prefab.name}");
        Selection.activeGameObject = instance;
        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log($"NetworkSceneCreator: {scene.name} に {prefab.name} を置きました。シーンを保存してください", instance);
    }

    // NetworkLobbyをScene Listの最後に足し（既にあれば何もしない。今の並び・有効無効は変えない）、前のNetworkGameSceneを外す。
    private static void UpdateBuildSettings()
    {
        var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        bool isChanged = scenes.RemoveAll(scene => scene.path == OldGameScenePath) > 0;
        if (isChanged)
        {
            Debug.Log($"NetworkSceneCreator: {OldGameScenePath} を Scene List から外しました");
        }

        if (File.Exists(LobbyScenePath) && !scenes.Exists(scene => scene.path == LobbyScenePath))
        {
            scenes.Add(new EditorBuildSettingsScene(LobbyScenePath, true));
            isChanged = true;
            Debug.Log($"NetworkSceneCreator: {LobbyScenePath} を Scene List に足しました");
        }

        if (isChanged)
        {
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
