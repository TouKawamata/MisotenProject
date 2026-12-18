using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>道路と緑地帯の生成・クリアを行い、建物との重なりを表示する。</summary>
[CustomEditor(typeof(CityRoadGenerator))]
public sealed class CityRoadGeneratorEditor : Editor
{
    private const string Label = "道路と緑地帯を生成";
    private string _overlaps;

    public override void OnInspectorGUI()
    {
        if (DrawDefaultInspector()) _overlaps = null;
        var g = (CityRoadGenerator)target;
        float towerRadius = TowerRadius(g);
        EditorGUILayout.LabelField("塔の適用半径", $"{towerRadius:F2} m");
        if (g.transform.rotation != Quaternion.identity || g.transform.lossyScale != Vector3.one)
            Warn("回転は0、スケールは1を推奨します。");
        if (!g.Ground) Warn("地面を設定してください。");
        if (!g.DonutCity || !g.Style) Warn("街と道路スタイルを設定してください。");
        if (string.IsNullOrWhiteSpace(g.ContainerName) || g.ContainerName.Contains("/"))
        {
            Warn("生成先には直下の子オブジェクト名を指定してください。");
            return;
        }
        if (g.Ground && g.DonutCity && g.Style)
        {
            if (g.transform.position != g.Ground.transform.position || g.transform.position != g.DonutCity.transform.position)
                Warn("街・地面・道路の中心位置が異なります。");
            var layout = CityRoadLayout.Build(g.DonutCity.GetLayoutParams(), g.Style.RingSection, g.Style.RadialSection,
                g.Ground.Radius, g.Ground.TabWidth, g.Ground.TabReach, g.RadialEndOverrides,
                g.BuildingClearance, towerRadius, g.PlazaWidth);
            if (!layout.HasPark) Warn("中心に余裕がないため、公園と内側の環状道路を省略します。");
            if (layout.RingOverflow > 0) Warn($"環状のすき間から {layout.RingOverflow:F2} m はみ出します。");
            if (layout.RadialOverflow > 0) Warn($"放射状のすき間から {layout.RadialOverflow:F2} m はみ出します。");
            if (GUILayout.Button("生成"))
            {
                _overlaps = CheckBuildings(g, layout);
                Generate(g, layout);
            }
            if (!string.IsNullOrEmpty(_overlaps)) Warn(_overlaps);
        }
        if (GUILayout.Button("クリア"))
        {
            Clear(g);
            _overlaps = null;
        }
    }

    private static void Warn(string message) => EditorGUILayout.HelpBox(message, MessageType.Warning);

    private static void BottomCorners(CityRoadGenerator g, Renderer renderer, Vector2[] corners)
    {
        var bounds = renderer.localBounds;
        var matrix = renderer.localToWorldMatrix;
        for (int i = 0; i < 4; i++)
        {
            var bottom = new Vector3(i == 1 || i == 2 ? bounds.max.x : bounds.min.x,
                bounds.min.y, i < 2 ? bounds.min.z : bounds.max.z);
            var p = g.transform.InverseTransformPoint(matrix.MultiplyPoint3x4(bottom));
            corners[i] = new Vector2(p.x, p.z);
        }
    }

    private static float TowerRadius(CityRoadGenerator g)
    {
        if (!g.Tower) return g.TowerRadius;
        var corners = new Vector2[4];
        float radius = 0;
        foreach (var renderer in g.Tower.GetComponentsInChildren<Renderer>(true))
        {
            BottomCorners(g, renderer, corners);
            foreach (var p in corners) radius = Mathf.Max(radius, p.magnitude);
        }
        return radius + g.TowerMargin;
    }

    private static string CheckBuildings(CityRoadGenerator g, CityRoadLayout layout)
    {
        var names = new List<string>();
        var corners = new Vector2[4];
        foreach (var renderer in g.DonutCity.GetComponentsInChildren<Renderer>(true))
        {
            BottomCorners(g, renderer, corners);
            if (layout.OverlapsRoad(corners, g.BuildingClearance)) names.Add(renderer.name);
        }
        return names.Count == 0 ? null : $"道路・歩道から {g.BuildingClearance}m 以内のビル {names.Count}件（最大20件表示）\n" +
            string.Join("\n", names.Take(20));
    }

    private static void Clear(CityRoadGenerator g)
    {
        var old = g.transform.Find(g.ContainerName);
        if (old) Undo.DestroyObjectImmediate(old.gameObject);
    }

    private static Transform Child(string name, Transform parent)
    {
        var go = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(go, Label);
        Undo.SetTransformParent(go.transform, parent, Label);
        Undo.RecordObject(go.transform, Label);
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = Vector3.one;
        return go.transform;
    }

    private static void Generate(CityRoadGenerator g, CityRoadLayout layout)
    {
        var style = g.Style;
        var section = style.RingSection;
        string folder = g.AssetFolder.TrimEnd('/');
        if (!folder.StartsWith("Assets/") || folder.Contains("..") || folder.Contains("\\") ||
            style.name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            Debug.LogError("保存先またはスタイル名が不正です。", g);
            return;
        }
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (!shader)
        {
            Debug.LogError("URP/Lit が見つかりません。", g);
            return;
        }
        string parent = "Assets";
        foreach (string part in folder.Split('/').Skip(1))
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + part)) AssetDatabase.CreateFolder(parent, part);
            parent += "/" + part;
        }

        var road = new CityRoadMeshData();
        var radial = new CityRoadMeshData();
        var plaza = new CityRoadMeshData();
        var walk = new CityRoadMeshData();
        var grass = new CityRoadMeshData();
        var marks = new CityRoadMeshData();
        var edges = new CityRoadMeshData();
        var paths = new CityRoadMeshData();
        float width = section.RoadWidth;
        float sw = section.SidewalkWidth;
        float tile = style.TileLength;
        float glowWidth = Mathf.Min(.4f, sw);
        foreach (var arc in layout.RingArcs)
        {
            var band = arc.Band;
            if (band.Kind == CityBandKind.Road)
                road.AddArc(arc, .05f, 5, CityUvMode.Road, width, tile, tile);
            else if (band.Kind == CityBandKind.Plaza)
                plaza.AddArc(arc, .08f, 5, CityUvMode.World, band.Outer - band.Inner, tile, tile);
            else if (band.Kind == CityBandKind.Sidewalk)
            {
                walk.AddArc(arc, .08f, 5, CityUvMode.World, sw, tile, tile);
                if (style.GlowEdge)
                {
                    bool inner = band.RoadSide == RoadSide.Outer;
                    AddStrip(edges, arc, inner ? band.Outer - glowWidth : band.Inner, glowWidth, .09f, tile);
                }
            }
            else
            {
                grass.AddArc(arc, .03f, 5, CityUvMode.World, band.Outer - band.Inner, tile, tile);
                if (style.HasPath && band.Outer - band.Inner >= 3)
                    AddStrip(paths, arc, (band.Inner + band.Outer - 3) / 2, 3, .04f, tile);
            }
        }
        var lots = new CityRoadMeshData();
        foreach (var arc in layout.LotArcs)
            lots.AddArc(arc, .02f, 5, CityUvMode.World, arc.Band.Outer - arc.Band.Inner, tile, tile);
        var ground = g.Ground;
        var outline = CityGroundShape.BuildOutline(ground.Radius, ground.TabWidth, ground.TabReach, ground.CircleSegments);
        width = style.RadialSection.RoadWidth;
        sw = style.RadialSection.SidewalkWidth;
        glowWidth = Mathf.Min(.4f, sw);
        void Strip(CityRoadMeshData data, CityRadialSpan span, float size, float y, float offset = 0)
        {
            int i = span.RoadIndex;
            var ends = g.RadialEndOverrides;
            bool custom = ends != null && i < ends.Length && ends[i] > 0;
            float end = custom ? ends[i] : CityGroundShape.ExitDistance(span.BearingRad,
                ground.Radius, ground.TabWidth, ground.TabReach);
            bool last = span.End == end;
            data.AddFittedRadial(span, size, y, data == radial ? CityUvMode.Road : CityUvMode.World,
                tile, offset, true, !last || data == grass && custom, last && !custom ? outline : null);
        }
        foreach (var span in layout.RadialRoads)
            Strip(radial, span, width, .05f);
        foreach (var span in layout.RadialSidewalks)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                Strip(walk, span, sw, .08f, side * (width + sw) / 2);
                if (style.GlowEdge)
                    Strip(edges, span, glowWidth, .09f, side * (width + glowWidth) / 2);
            }
        }
        foreach (var span in layout.RadialGreens)
            for (int side = -1; side <= 1; side += 2)
                Strip(grass, span, layout.GreenOuter - layout.GreenInner, .03f,
                    side * (layout.GreenOuter + layout.GreenInner) / 2);
        foreach (var span in layout.Crosswalks)
            for (float x = -width / 2 + 1; x <= width / 2 - .5f; x += 2)
                Strip(marks, span, 1, .06f, x);
        foreach (var span in layout.StopLines)
            marks.AddRadial(span, width, .06f, CityUvMode.World, tile, tile, 0);

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(Label);
        string prefix = $"{folder}/{style.name}_";
        Clear(g);
        var root = Child(g.ContainerName, g.transform);
        void Part(string name, CityRoadMeshData data, Color color, bool lit = false, CityRoadPaint? surface = null)
        {
            if (data.Vertices.Count == 0) return;
            string path = prefix + name;
            Texture2D map = null;
            Texture2D emission = null;
            if (surface.HasValue)
            {
                var paint = surface.Value;
                int columns = Mathf.Max(1, Mathf.RoundToInt(paint.RoadWidth * 8));
                int rows = Mathf.Max(1, Mathf.RoundToInt(tile * 8));
                map = SaveTexture(path + ".png", columns, rows,
                    CityRoadTexturePainter.PaintRoad(paint, columns, rows));
                if (style.EmissionStrength > 0)
                {
                    var mask = new CityRoadPaint(paint.RoadWidth, paint.LanesPerSide, paint.LaneWidth, paint.MedianWidth,
                        Color.black, paint.LaneLine, paint.EdgeLine, paint.CenterLine, Color.black);
                    emission = SaveTexture(prefix + (data == road ? "Emission.png" : "RadialRoadEmission.png"),
                        columns, rows, CityRoadTexturePainter.PaintRoad(mask, columns, rows));
                }
            }
            var mesh = SaveMesh(path + ".asset", data);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path + ".mat");
            bool create = !mat;
            if (create) mat = new Material(shader);
            else Undo.RegisterCompleteObjectUndo(mat, Label);
            mat.shader = shader;
            mat.SetTexture("_BaseMap", map);
            mat.SetColor("_BaseColor", color);
            mat.SetTexture("_EmissionMap", emission);
            if (lit && style.EmissionStrength > 0)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", style.EmissionColor * style.EmissionStrength * color);
            }
            else
            {
                mat.DisableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", Color.black);
            }
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            if (create) AssetDatabase.CreateAsset(mat, path + ".mat");
            EditorUtility.SetDirty(mat);
            var part = Child(name, root).gameObject;
            var filter = Undo.AddComponent<MeshFilter>(part);
            var renderer = Undo.AddComponent<MeshRenderer>(part);
            Undo.RecordObjects(new Object[] { filter, renderer }, Label);
            filter.sharedMesh = mesh;
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }
        Part("Road", road, Color.white, true, style.RingPaint);
        Part("RadialRoad", radial, Color.white, true, style.RadialPaint);
        Part("Plaza", plaza, Color.Lerp(style.Sidewalk, Color.white, .15f));
        Part("Sidewalk", walk, style.Sidewalk);
        Part("Green", grass, style.Green);
        if (style.HasLots) Part("Lots", lots, style.Lot);
        Part("Markings", marks, style.EmissionStrength > 0 ? (Color)style.RadialPaint.LaneLine : Color.white, true);
        Part("Edges", edges, style.RingPaint.LaneLine, true);
        Part("Paths", paths, style.PathColor);
        int count = PlantTrees(style, layout, g.Seed, root);
        AssetDatabase.SaveAssets();
        Undo.CollapseUndoOperations(group);
        Debug.Log($"道路と緑地帯を生成しました。街路樹 {count} 本", g);
    }

    private static void AddStrip(CityRoadMeshData data, CityArcSpan arc, float start, float width, float y, float tile)
    {
        // 切り欠きの直線に沿って、細い帯の両端も補正する。
        float Trim(float r)
        {
            float t = (r - arc.Band.Inner) / (arc.Band.Outer - arc.Band.Inner);
            return (arc.StartRadOuter - arc.StartRadInner) * t;
        }
        var band = new CityRingBand(arc.Band.Kind, start, start + width, arc.Band.RoadIndex, arc.Band.RoadSide);
        data.AddArc(new CityArcSpan(band, arc.StartRadInner + Trim(start), arc.StartRadInner + Trim(start + width),
            arc.EndRadInner - Trim(start), arc.EndRadInner - Trim(start + width)), y, 5, CityUvMode.World, width, tile, tile);
    }

    private static Mesh SaveMesh(string path, CityRoadMeshData data)
    {
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        bool create = !mesh;
        if (create) mesh = new Mesh();
        else
        {
            Undo.RegisterCompleteObjectUndo(mesh, Label);
            mesh.Clear();
        }
        mesh.indexFormat = data.Vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        mesh.SetVertices(data.Vertices);
        mesh.SetUVs(0, data.Uvs);
        mesh.SetTriangles(data.Triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        if (create) AssetDatabase.CreateAsset(mesh, path);
        EditorUtility.SetDirty(mesh);
        return mesh;
    }

    private static Texture2D SaveTexture(string path, int width, int height, Color32[] pixels)
    {
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
        try
        {
            texture.SetPixels32(pixels);
            texture.Apply();
            File.WriteAllBytes(path, texture.EncodeToPNG());
        }
        finally
        {
            DestroyImmediate(texture);
        }
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.wrapMode = TextureWrapMode.Repeat;
        importer.mipmapEnabled = true;
        importer.sRGBTexture = true;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    private static int PlantTrees(CityRoadStyle style, CityRoadLayout layout, int seed, Transform root)
    {
        if (style.Rows == 0 && style.ParkSpacing <= 0) return 0;
        var prefabs = style.Trees.Where(p => p && PrefabUtility.IsPartOfPrefabAsset(p)).ToArray();
        if (prefabs.Length == 0)
        {
            Debug.LogWarning("木のプレハブが未設定です。", style);
            return 0;
        }
        var parent = Child("Trees", root);
        var random = new System.Random(seed);
        var points = layout.PlaceTrees(style.Rows, style.Spacing, style.RowInset, seed, style.ParkSpacing);
        foreach (var point in points)
        {
            var prefab = prefabs[random.Next(prefabs.Length)];
            var tree = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            Undo.RegisterCreatedObjectUndo(tree, Label);
            Undo.RecordObject(tree.transform, Label);
            tree.transform.localPosition = new Vector3(point.x, .03f, point.y);
            tree.transform.localRotation = Quaternion.Euler(0, (float)random.NextDouble() * 360, 0);
            PrefabUtility.RecordPrefabInstancePropertyModifications(tree.transform);
        }
        return points.Count;
    }
}
