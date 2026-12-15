using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// sou_GameScene用の一括セットアップ。
/// 背景ビルのプレハブを作り、タワーの位置にDonutCityGeneratorを置いてプレハブと高さの段階をセットし、生成する。
/// 元からあるビルは非表示の _OldBuildings にまとめる。何度実行しても同じ状態になる。
/// </summary>
public static class DonutCitySetup
{
    private const string ScenePath = "Assets/Deverop/AD_Suzuki/sou_GameScene.unity";
    private const string ModelFolder = "Assets/Deverop/AD_Suzuki/building/";
    private const string PrefabFolder = "Assets/Deverop/AT_Kawamata/City/Buildings";
    private const string TowerMeshAsset = "Assets/TeamResources/Art/Models/Environment/Towor/tower.fbx";
    private const string GeneratorName = "DonutCity";
    private const string OldContainerName = "_OldBuildings";

    // 標準の大きさは、シーンで一番多く使われていたスケール。段階はその倍率で、重みはシーンでの棟数
    private sealed class Definition
    {
        public string Model;
        public Vector3 RootScale;
        public float ChildScale; // 0なら変えない
        public float Weight;
        public float[] Scales;
        public float[] LevelWeights;
    }

    private static readonly Definition[] Definitions =
    {
        new Definition { Model = "biru02", RootScale = new Vector3(0.01173f, 0.01354f, 0.01173f), Weight = 40f,
            Scales = new[] { 0.53f, 0.68f, 0.86f, 1f, 1.29f }, LevelWeights = new[] { 21f, 52f, 109f, 128f, 44f } },
        new Definition { Model = "biru04 shiro", RootScale = Vector3.one * 0.8971974f, Weight = 22f,
            Scales = new[] { 0.48f, 0.64f, 0.79f, 0.89f, 1f }, LevelWeights = new[] { 13f, 7f, 25f, 32f, 113f } },
        new Definition { Model = "biru03", RootScale = new Vector3(0.2318f, 0.7647f, 0.2759f), Weight = 17f,
            Scales = new[] { 0.42f, 0.56f, 0.85f, 1f }, LevelWeights = new[] { 4f, 14f, 24f, 107f } },
        new Definition { Model = "biru04fbx", RootScale = Vector3.one * 1.4833429f, ChildScale = 0.0047672f, Weight = 16f,
            Scales = new[] { 0.5f, 0.74f, 1f, 1.13f, 1.38f }, LevelWeights = new[] { 4f, 16f, 98f, 14f, 2f } },
        new Definition { Model = "biru01", RootScale = new Vector3(0.3685f, 0.4752f, 0.3548f), Weight = 3f,
            Scales = new[] { 0.8f, 1f, 1.2f }, LevelWeights = new[] { 1f, 2f, 1f } },
        new Definition { Model = "biru3kaku 1", RootScale = Vector3.one * 0.1635f, Weight = 2f,
            Scales = new[] { 0.8f, 1f, 1.2f }, LevelWeights = new[] { 1f, 2f, 1f } },
    };

    [MenuItem("Tools/City/ドーナツ街区をセットアップ（sou_GameScene）")]
    private static void Setup()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            Debug.LogError($"ドーナツ街区: {ScenePath} を開いてから実行してください。");
            return;
        }

        var entries = new List<DonutCityGenerator.BuildingEntry>();
        foreach (Definition d in Definitions)
        {
            GameObject prefab = CreatePrefab(d);
            if (prefab == null) return;

            var levels = new DonutCityGenerator.HeightLevel[d.Scales.Length];
            for (int i = 0; i < levels.Length; i++) levels[i] = new DonutCityGenerator.HeightLevel(d.Scales[i], d.LevelWeights[i]);
            entries.Add(new DonutCityGenerator.BuildingEntry(prefab, d.Weight, levels));
        }

        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("ドーナツ街区をセットアップ");

        DonutCityGenerator generator = Object.FindFirstObjectByType<DonutCityGenerator>(FindObjectsInactive.Include);
        GameObject old = FindRoot(scene, OldContainerName);

        List<Transform> units = FindOldBuildings(generator, old);
        float groundY = MedianBottom(units, generator);
        Vector3 center = FindTowerCenter();

        if (old == null)
        {
            old = new GameObject(OldContainerName);
            Undo.RegisterCreatedObjectUndo(old, "ドーナツ街区をセットアップ");
        }
        foreach (Transform unit in units)
        {
            Undo.SetTransformParent(unit, old.transform, "ドーナツ街区をセットアップ");
        }
        Undo.RecordObject(old, "ドーナツ街区をセットアップ");
        old.SetActive(false);

        if (generator == null)
        {
            var go = new GameObject(GeneratorName);
            Undo.RegisterCreatedObjectUndo(go, "ドーナツ街区をセットアップ");
            generator = Undo.AddComponent<DonutCityGenerator>(go);
        }
        Undo.RecordObject(generator.transform, "ドーナツ街区をセットアップ");
        generator.transform.SetPositionAndRotation(new Vector3(center.x, groundY, center.z), Quaternion.identity);
        generator.transform.localScale = Vector3.one;
        Undo.RecordObject(generator, "ドーナツ街区をセットアップ");
        generator.SetBuildings(entries.ToArray());
        EditorUtility.SetDirty(generator);

        int count = DonutCityGeneratorEditor.Generate(generator);
        Undo.CollapseUndoOperations(group);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = generator.gameObject;
        Debug.Log($"ドーナツ街区: プレハブ {entries.Count} 種類を {PrefabFolder} に作成。中心 ({center.x:0}, {center.z:0})、地面の高さ {groundY:0.0}。元のビル {units.Count} 個を {OldContainerName}（非表示）へ移動し、{count} 棟を生成してシーンを保存しました。", generator);
    }

    private static GameObject CreatePrefab(Definition d)
    {
        string modelPath = ModelFolder + d.Model + ".fbx";
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        if (model == null)
        {
            Debug.LogError($"ドーナツ街区: {modelPath} が見つかりません。");
            return null;
        }

        if (!AssetDatabase.IsValidFolder(PrefabFolder))
        {
            AssetDatabase.CreateFolder(Path.GetDirectoryName(PrefabFolder).Replace('\\', '/'), Path.GetFileName(PrefabFolder));
        }

        var root = new GameObject(d.Model);
        try
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = d.RootScale;
            if (d.ChildScale > 0f)
            {
                foreach (MeshFilter filter in instance.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (filter.transform != instance.transform) filter.transform.localScale = Vector3.one * d.ChildScale;
                }
            }

            // 足元の中心がルートの原点に来るようにずらす
            if (!DonutCityGenerator.TryMeasureLocalBounds(root, out Bounds b))
            {
                Debug.LogError($"ドーナツ街区: {modelPath} にメッシュがありません。");
                return null;
            }
            instance.transform.localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z);

            string path = $"{PrefabFolder}/{d.Model}.prefab";
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Debug.Log($"ドーナツ街区: {path} 標準の大きさ 幅{b.size.x:0.0} × 奥行き{b.size.z:0.0} × 高さ{b.size.y:0.0} m");
            return prefab;
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    // 元からある背景ビル（biru*のモデル）を、一番外側の単位で集める
    private static List<Transform> FindOldBuildings(DonutCityGenerator generator, GameObject old)
    {
        var set = new HashSet<Transform>();
        foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (generator != null && t.IsChildOf(generator.transform)) continue;
            if (old != null && t.IsChildOf(old.transform)) continue;

            GameObject go = t.gameObject;
            if (PrefabUtility.IsOutermostPrefabInstanceRoot(go))
            {
                if (IsBuildingModel(AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromOriginalSource(go)))) set.Add(t);
            }
            else if (!PrefabUtility.IsPartOfPrefabInstance(go) || PrefabUtility.IsAddedGameObjectOverride(go))
            {
                var filter = go.GetComponent<MeshFilter>();
                if (filter != null && filter.sharedMesh != null && IsBuildingModel(AssetDatabase.GetAssetPath(filter.sharedMesh))) set.Add(t);
            }
        }

        var units = new List<Transform>();
        foreach (Transform t in set)
        {
            bool nested = false;
            for (Transform p = t.parent; p != null && !nested; p = p.parent) nested = set.Contains(p);
            if (!nested) units.Add(t);
        }
        return units;
    }

    private static bool IsBuildingModel(string path)
    {
        return !string.IsNullOrEmpty(path) && path.StartsWith(ModelFolder) && Path.GetFileName(path).StartsWith("biru");
    }

    // 元のビルの足元の高さの中央値。元のビルがなければ今の生成位置の高さ
    private static float MedianBottom(List<Transform> units, DonutCityGenerator generator)
    {
        var bottoms = new List<float>();
        foreach (Transform unit in units)
        {
            Renderer[] renderers = unit.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) continue;
            float min = float.MaxValue;
            foreach (Renderer r in renderers) min = Mathf.Min(min, r.bounds.min.y);
            bottoms.Add(min);
        }

        if (bottoms.Count == 0) return generator != null ? generator.transform.position.y : 0f;
        bottoms.Sort();
        return bottoms[bottoms.Count / 2];
    }

    private static Vector3 FindTowerCenter()
    {
        foreach (MeshFilter filter in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
        {
            if (filter.sharedMesh == null || AssetDatabase.GetAssetPath(filter.sharedMesh) != TowerMeshAsset) continue;
            GameObject root = PrefabUtility.GetOutermostPrefabInstanceRoot(filter.gameObject);
            return (root != null ? root.transform : filter.transform).position;
        }

        Debug.LogWarning("ドーナツ街区: Towor/tower.fbx のタワーが見つからないため、(0, 0, 1242) を中心にします。");
        return new Vector3(0f, 0f, 1242f);
    }

    private static GameObject FindRoot(UnityEngine.SceneManagement.Scene scene, string name)
    {
        foreach (GameObject go in scene.GetRootGameObjects())
        {
            if (go.name == name) return go;
        }
        return null;
    }
}
