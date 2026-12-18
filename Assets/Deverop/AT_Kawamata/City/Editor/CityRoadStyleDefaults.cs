using System.Linq;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>街路樹のプレハブを読み込み、初期の道路スタイル3種を作成する。</summary>
public static class CityRoadStyleDefaults
{
    private const string Folder = "Assets/Deverop/AT_Kawamata/City/RoadStyles";
    private const string Birch = "Assets/Deverop/AD_Suzuki/Next_Spring/Tree_Bundle/Prefabs/White_Birch/Mobile";

    [MenuItem("Tools/City/道路スタイルの初期3種を作る")]
    private static void Create() => Initialize(false);

    [MenuItem("Tools/City/道路スタイルの初期3種を作り直す")]
    private static void Recreate() => Initialize(true);

    private static void Initialize(bool overwrite)
    {
        if (!AssetDatabase.IsValidFolder(Folder))
            AssetDatabase.CreateFolder(Path.GetDirectoryName(Folder).Replace('\\', '/'), "RoadStyles");
        var trees = AssetDatabase.FindAssets("t:Prefab", new[] { Birch })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => Path.GetFileName(p).StartsWith("M_Realistic21_") && p.EndsWith(".prefab"))
            .OrderBy(p => p, System.StringComparer.Ordinal)
            .Select(AssetDatabase.LoadAssetAtPath<GameObject>).Where(t => t != null).ToArray();
        if (trees.Length == 0) Debug.LogWarning("白樺のプレハブが見つかりません。");
        foreach (string name in new[] { "クリーン近未来", "ネオン", "グリーン" })
        {
            string path = $"{Folder}/{name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<CityRoadStyle>(path);
            if (File.Exists(path) && (!overwrite || !existing)) continue;
            var style = ScriptableObject.CreateInstance<CityRoadStyle>();
            style.Initialize(trees, name == "ネオン", name == "グリーン");
            if (!existing) AssetDatabase.CreateAsset(style, path);
            else
            {
                Undo.RegisterCompleteObjectUndo(existing, "道路スタイルを初期化");
                style.name = name;
                EditorUtility.CopySerialized(style, existing);
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(style);
            }
        }
        AssetDatabase.SaveAssets();
    }
}
