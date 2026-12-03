using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// オンライン対戦のテスト用シーンを作る（メニュー Tools > Network > Create Network Scenes）。
// ・NetworkLobby.unity：空のシーンにロビー（NetworkLobby）を置く
// ・NetworkGameScene.unity：MainScenes/GameScene をコピーし、相手のプレイヤー（RemoteRacer）と、オンライン用の部品
//   （NetworkRaceBootstrapper・NetworkRaceStartGate・NetworkRaceHud）を置く。RaceManagerのIntroはStartGateに差し替え、元の演出はStartGateの中から再生する
// ・2つのシーンを Build Profiles の Scene List の最後に足す（Clientがシーンの名前で読み込むため）
// 元のシーン（MainScenes）は変えない。作るシーンが既にあれば、そのシーンは作らない（作り直すときは消してから実行）。
public static class NetworkSceneCreator
{
    private const string SceneFolder = "Assets/Deverop/AT_Miyata/Network/Scenes";
    private const string LobbyScenePath = SceneFolder + "/NetworkLobby.unity";
    private const string GameScenePath = SceneFolder + "/NetworkGameScene.unity";
    private const string SourceGameScenePath = "Assets/MainScenes/GameScene.unity";
    private const string RemoteVisualPrefabPath = "Assets/Deverop/AT_Kawamata/Prefab/CPURacer.prefab";

    [MenuItem("Tools/Network/Create Network Scenes")]
    private static void CreateScenes()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }

        Directory.CreateDirectory(SceneFolder);
        AssetDatabase.Refresh();

        CreateLobbyScene();
        CreateGameScene();
        AddScenesToBuildSettings(LobbyScenePath, GameScenePath);

        EditorSceneManager.OpenScene(LobbyScenePath);
        Debug.Log("NetworkSceneCreator: 完了。NetworkLobby を開いた状態で再生してください（Multiplayer Play Mode でプレイヤーを2人足す）");
    }

    private static void CreateLobbyScene()
    {
        if (File.Exists(LobbyScenePath))
        {
            Debug.Log($"NetworkSceneCreator: {LobbyScenePath} は既にあるので作りません");
            return;
        }

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        var lobby = new GameObject("NetworkLobby");
        lobby.AddComponent<NetworkLobby>();
        EditorSceneManager.SaveScene(scene, LobbyScenePath);
        Debug.Log($"NetworkSceneCreator: {LobbyScenePath} を作りました");
    }

    private static void CreateGameScene()
    {
        if (File.Exists(GameScenePath))
        {
            Debug.Log($"NetworkSceneCreator: {GameScenePath} は既にあるので作りません");
            return;
        }

        if (!AssetDatabase.CopyAsset(SourceGameScenePath, GameScenePath))
        {
            Debug.LogError($"NetworkSceneCreator: {SourceGameScenePath} をコピーできませんでした");
            return;
        }

        Scene scene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);
        RaceManager raceManager = FindInScene<RaceManager>(scene);
        if (raceManager == null)
        {
            Debug.LogError("NetworkSceneCreator: コピーしたシーンに RaceManager がありません");
            return;
        }

        var raceSerialized = new SerializedObject(raceManager);
        var playerManager = raceSerialized.FindProperty("_playerManager").objectReferenceValue as PlayerManager;
        SerializedProperty cpuProperty = raceSerialized.FindProperty("_cpuRacers");
        SerializedProperty introProperty = raceSerialized.FindProperty("_intro");

        var cpus = new List<GameObject>();
        for (int i = 0; i < cpuProperty.arraySize; i++)
        {
            if (cpuProperty.GetArrayElementAtIndex(i).objectReferenceValue is GameObject cpu)
            {
                cpus.Add(cpu);
            }
        }

        // 相手のプレイヤー
        var remoteObject = new GameObject("RemotePlayer");
        RemoteRacer remoteRacer = remoteObject.AddComponent<RemoteRacer>();
        var visualPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RemoteVisualPrefabPath);
        if (visualPrefab == null)
        {
            Debug.LogWarning($"NetworkSceneCreator: {RemoteVisualPrefabPath} が無いため、相手の見た目は未設定です");
        }

        var remoteSerialized = new SerializedObject(remoteRacer);
        remoteSerialized.FindProperty("_visualPrefab").objectReferenceValue = visualPrefab;
        remoteSerialized.ApplyModifiedPropertiesWithoutUndo();

        // オンライン用の部品
        var networkObject = new GameObject("------- Network -------");
        NetworkRaceBootstrapper bootstrapper = networkObject.AddComponent<NetworkRaceBootstrapper>();
        NetworkRaceStartGate startGate = networkObject.AddComponent<NetworkRaceStartGate>();
        networkObject.AddComponent<NetworkRaceHud>();

        var bootstrapperSerialized = new SerializedObject(bootstrapper);
        bootstrapperSerialized.FindProperty("_raceManager").objectReferenceValue = raceManager;
        bootstrapperSerialized.FindProperty("_playerManager").objectReferenceValue = playerManager;
        bootstrapperSerialized.FindProperty("_remoteRacer").objectReferenceValue = remoteRacer;
        SerializedProperty disableProperty = bootstrapperSerialized.FindProperty("_cpuObjectsToDisable");
        disableProperty.arraySize = cpus.Count;
        for (int i = 0; i < cpus.Count; i++)
        {
            disableProperty.GetArrayElementAtIndex(i).objectReferenceValue = cpus[i];
        }

        bootstrapperSerialized.ApplyModifiedPropertiesWithoutUndo();

        // 元のスタートの演出はStartGateの中から再生する。
        var startGateSerialized = new SerializedObject(startGate);
        startGateSerialized.FindProperty("_innerIntro").objectReferenceValue = introProperty.objectReferenceValue;
        startGateSerialized.ApplyModifiedPropertiesWithoutUndo();

        introProperty.objectReferenceValue = startGate;
        raceSerialized.ApplyModifiedPropertiesWithoutUndo();

        if (playerManager == null)
        {
            Debug.LogWarning("NetworkSceneCreator: RaceManager の Player Manager が未設定です。NetworkRaceBootstrapper の Player Manager を手で設定してください");
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"NetworkSceneCreator: {GameScenePath} を作りました（オンラインのときに止めるCPU：{cpus.Count}体）");
    }

    private static T FindInScene<T>(Scene scene) where T : Component
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            T component = root.GetComponentInChildren<T>(true);
            if (component != null)
            {
                return component;
            }
        }

        return null;
    }

    // Scene Listの最後に足す（既にあれば何もしない。今の並び・有効無効は変えない）。
    private static void AddScenesToBuildSettings(params string[] paths)
    {
        var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        bool isChanged = false;
        foreach (string path in paths)
        {
            if (!File.Exists(path) || scenes.Exists(scene => scene.path == path))
            {
                continue;
            }

            scenes.Add(new EditorBuildSettingsScene(path, true));
            isChanged = true;
            Debug.Log($"NetworkSceneCreator: {path} を Scene List に足しました");
        }

        if (isChanged)
        {
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
