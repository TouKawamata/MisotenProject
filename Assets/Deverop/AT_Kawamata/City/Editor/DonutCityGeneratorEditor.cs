using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// DonutCityGeneratorのInspectorに「生成」「クリア」ボタンと、段階ごとの高さの目安を追加する。
/// </summary>
[CustomEditor(typeof(DonutCityGenerator)), CanEditMultipleObjects]
public sealed class DonutCityGeneratorEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        EditorGUILayout.Space();

        if (targets.Length == 1)
        {
            EditorGUILayout.HelpBox(DescribeHeights((DonutCityGenerator)target), MessageType.None);
        }

        foreach (Object t in targets)
        {
            var generator = (DonutCityGenerator)t;
            if (generator.transform.lossyScale != Vector3.one || generator.transform.rotation != Quaternion.identity)
            {
                EditorGUILayout.HelpBox($"{generator.name}: 回転とスケールは0と1にしてください。建物にもかかります。", MessageType.Warning);
            }
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("生成", GUILayout.Height(28)))
            {
                foreach (Object t in targets) Generate((DonutCityGenerator)t);
            }
            if (GUILayout.Button("クリア", GUILayout.Height(28)))
            {
                foreach (Object t in targets) ClearWithUndo((DonutCityGenerator)t);
            }
        }

        if (GUILayout.Button("Seedを変えて生成"))
        {
            foreach (Object t in targets)
            {
                var so = new SerializedObject(t);
                so.FindProperty("_seed").intValue = Random.Range(int.MinValue, int.MaxValue);
                so.ApplyModifiedProperties();
                Generate((DonutCityGenerator)t);
            }
        }
    }

    public static int Generate(DonutCityGenerator generator)
    {
        if (PrefabUtility.IsPartOfPrefabAsset(generator)) return 0;

        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("ドーナツ状にビルを生成");

        Clear(generator);

        // 中身を全部作ってからまとめてUndo登録する
        var container = new GameObject(generator.ContainerName);
        container.transform.SetParent(generator.transform, false);

        int count = 0;
        foreach (DonutCityGenerator.Placement p in generator.BuildPlacements())
        {
            // Prefabとのリンクを保ったまま生成する
            var go = (GameObject)PrefabUtility.InstantiatePrefab(p.Prefab, container.transform);
            go.transform.localPosition = p.LocalPosition;
            go.transform.localRotation = Quaternion.Euler(0f, p.LocalYaw, 0f);
            go.transform.localScale = Vector3.one * p.Scale;
            count++;
        }

        Undo.RegisterCreatedObjectUndo(container, "ドーナツ状にビルを生成");
        Undo.CollapseUndoOperations(group);
        Debug.Log($"ドーナツ配置: {generator.name} に {count} 棟を生成しました。", generator);
        return count;
    }

    private static void ClearWithUndo(DonutCityGenerator generator)
    {
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("ドーナツのビルを削除");
        Clear(generator);
        Undo.CollapseUndoOperations(group);
    }

    private static void Clear(DonutCityGenerator generator)
    {
        Transform t;
        while ((t = generator.transform.Find(generator.ContainerName)) != null)
        {
            Undo.DestroyObjectImmediate(t.gameObject);
        }
    }

    // 「biru02: 46m / 59m / ...」のように、段階ごとの高さと足元の大きさを並べる
    private static string DescribeHeights(DonutCityGenerator generator)
    {
        var sb = new StringBuilder("高さの目安（足元の幅×奥行き）");
        foreach (DonutCityGenerator.BuildingEntry entry in generator.Buildings)
        {
            if (entry == null || entry.Prefab == null || entry.Levels == null) continue;
            if (!DonutCityGenerator.TryMeasureLocalBounds(entry.Prefab, out Bounds b)) continue;

            sb.Append('\n').Append(entry.Prefab.name).Append(": ");
            for (int i = 0; i < entry.Levels.Count; i++)
            {
                DonutCityGenerator.HeightLevel level = entry.Levels[i];
                if (level == null) continue;
                float s = level.Scale;
                if (i > 0) sb.Append(" / ");
                sb.Append($"{b.size.y * s:0}m({b.size.x * s:0}×{b.size.z * s:0})");
            }
        }
        return sb.ToString();
    }
}
