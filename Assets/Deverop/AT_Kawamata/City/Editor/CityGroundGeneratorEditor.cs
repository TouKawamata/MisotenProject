using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>ビルの範囲から地面の寸法を提案し、地面のメッシュを生成して割り当てる。</summary>
[CustomEditor(typeof(CityGroundGenerator))]
public sealed class CityGroundGeneratorEditor : Editor
{
    private Vector3 _proposal;
    private string _warning;
    private bool _measured;

    public override void OnInspectorGUI()
    {
        if (DrawDefaultInspector()) _measured = false;
        var g = (CityGroundGenerator)target;
        Transform t = g.transform;
        if (t.lossyScale != Vector3.one || t.rotation != Quaternion.identity)
            EditorGUILayout.HelpBox($"{g.name}: 回転は0、スケールは1を推奨します。生成時にローカルスケールを1にします。", MessageType.Warning);

        using (new EditorGUI.DisabledScope(g.DonutCity == null))
        {
            if (GUILayout.Button("測る")) Measure(g);
        }
        if (_measured)
        {
            EditorGUILayout.HelpBox($"提案（m） 半径 {_proposal.x:F1}　幅 {_proposal.y:F1}　到達距離 {_proposal.z:F1}", MessageType.Info);
            if (_warning != null) EditorGUILayout.HelpBox(_warning, MessageType.Warning);
            if (GUILayout.Button("提案値を入れる"))
            {
                serializedObject.Update();
                serializedObject.FindProperty("_radius").floatValue = _proposal.x;
                serializedObject.FindProperty("_tabWidth").floatValue = _proposal.y;
                serializedObject.FindProperty("_tabReach").floatValue = _proposal.z;
                serializedObject.ApplyModifiedProperties();
                Measure(g);
            }
        }

        var filter = g.GetComponent<MeshFilter>();
        var collider = g.GetComponent<MeshCollider>();
        if (!filter || !collider || PrefabUtility.IsPartOfPrefabAsset(g))
        {
            EditorGUILayout.HelpBox("シーン内のMeshFilterとMeshColliderがある地面に追加してください。", MessageType.Warning);
            return;
        }

        if (GUILayout.Button("生成", GUILayout.Height(28))) Generate(g, filter, collider);
    }

    private void Measure(CityGroundGenerator g)
    {
        Transform t = g.transform;
        var names = new List<string>();
        int outsideCount = 0;
        float radius = 0f, halfWidth = 0f, reach = 0f;
        foreach (Renderer renderer in g.DonutCity.GetComponentsInChildren<Renderer>(true))
        {
            Bounds b = renderer.bounds;
            bool outside = false;
            float farthest = 0f, width = 0f, depth = 0f;
            for (int i = 0; i < 4; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, b.center.y,
                    (i & 2) == 0 ? b.min.z : b.max.z);
                // 元のPlaneの拡大率を打ち消し、生成後の座標で測る。
                Vector3 local = Vector3.Scale(t.InverseTransformPoint(corner), t.localScale);
                var p = new Vector2(local.x, local.z);
                farthest = Mathf.Max(farthest, p.magnitude);
                width = Mathf.Max(width, Mathf.Abs(p.x));
                depth = Mathf.Max(depth, -p.y);
                float edge = CityGroundShape.ExitDistance(Mathf.Atan2(p.x, p.y), g.Radius, g.TabWidth, g.TabReach);
                if (p.magnitude > edge) outside = true;
            }
            if (outside)
            {
                outsideCount++;
                if (names.Count < 20) names.Add(renderer.name);
            }

            reach = Mathf.Max(reach, depth);
            if (depth > 0f && farthest > g.Radius)
                halfWidth = Mathf.Max(halfWidth, width);
            else
                radius = Mathf.Max(radius, farthest);
        }

        _proposal = new Vector3(radius > 0f ? radius + g.Margin : g.Radius,
            halfWidth > 0f ? 2f * (halfWidth + g.Margin) : g.TabWidth,
            reach > 0f ? reach + g.Margin : g.TabReach);
        _warning = outsideCount == 0 ? null : $"地面の外にあるRenderer（全{outsideCount}件、最大20件表示）\n" + string.Join("\n", names);
        _measured = true;
    }

    private static void Generate(CityGroundGenerator g, MeshFilter filter, MeshCollider collider)
    {
        string path = g.MeshAssetPath;
        if (!path.StartsWith("Assets/Deverop/AT_Kawamata/City/Generated/") || !path.EndsWith(".asset")
            || path.Contains("..") || path.Contains('\\') || path.Contains("//"))
        {
            Debug.LogError("City/Generated/ 以下の .asset を指定してください。", g);
            return;
        }
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (!mesh && !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path)))
        {
            Debug.LogError("保存先に別のアセットがあります。", g);
            return;
        }

        var outline = CityGroundShape.BuildOutline(g.Radius, g.TabWidth, g.TabReach, g.CircleSegments);
        var points = new List<Vector2>();
        var triangles = new List<int>();
        CityGroundShape.BuildGrid(outline, g.MaxEdge, points, triangles);
        var vertices = new Vector3[points.Count];
        var normals = new Vector3[points.Count];
        var uv = new Vector2[points.Count];
        for (int i = 0; i < points.Count; i++)
        {
            Vector2 p = points[i];
            vertices[i] = new Vector3(p.x, 0f, p.y);
            normals[i] = Vector3.up;
            uv[i] = p / g.UvTileSize + Vector2.one * 0.5f;
        }

        const string label = "地面を生成";
        bool create = mesh == null;
        if (create)
        {
            string[] parts = path.Split('/');
            string folder = parts[0];
            for (int i = 1; i < parts.Length - 1; i++)
            {
                string next = folder + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(folder, parts[i]);
                if (!AssetDatabase.IsValidFolder(next)) return;
                folder = next;
            }
            mesh = new Mesh { name = "CityGround" };
        }
        else
        {
            Undo.RegisterCompleteObjectUndo(mesh, label);
            mesh.Clear();
        }
        mesh.indexFormat = vertices.Length > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        mesh.vertices = vertices;
        mesh.normals = normals;
        mesh.uv = uv;
        mesh.triangles = triangles.ToArray();
        mesh.RecalculateBounds();
        if (create) AssetDatabase.CreateAsset(mesh, path);
        if (!AssetDatabase.Contains(mesh)) return;
        EditorUtility.SetDirty(mesh);
        AssetDatabase.SaveAssetIfDirty(mesh);

        Undo.RecordObjects(new Object[] { g.transform, filter, collider }, label);
        g.transform.localScale = Vector3.one;
        filter.sharedMesh = mesh;
        collider.sharedMesh = null;
        collider.sharedMesh = mesh;
        PrefabUtility.RecordPrefabInstancePropertyModifications(g.transform);
        PrefabUtility.RecordPrefabInstancePropertyModifications(filter);
        PrefabUtility.RecordPrefabInstancePropertyModifications(collider);
    }
}
