using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// 背景のビルを、タワーを中心にしたドーナツ状に並べ直す。スケールとY座標は変えない。Undoで一度に戻せる。
public sealed class DonutCityArrangerWindow : EditorWindow
{
    private const string BuildingFolder = "Assets/Deverop/AD_Suzuki/building/";
    private const string TowerFolder = "Assets/Deverop/AD_Suzuki/tower/";
    private const string BridgeFolder = "Assets/Deverop/AD_Suzuki/bridge/";
    private const string TowerMeshAsset = "Assets/TeamResources/Art/Models/Environment/Towor/tower.fbx";
    private const float South = -Mathf.PI * 0.5f;

    [SerializeField] private Vector2 _newCenter = new Vector2(0f, 1242f);
    [SerializeField] private float _outerRadius = 1100f;
    [SerializeField] private float _innerRadius = 400f;
    [SerializeField] private float _rowPitch = 55f;
    [SerializeField] private float _gap = 4f;
    [SerializeField] private float _entranceWidth = 110f;

    private readonly List<Unit> _buildings = new List<Unit>();
    private readonly List<Transform> _centerObjects = new List<Transform>();
    private readonly List<Transform> _attachments = new List<Transform>();
    private Transform _tower;
    private Layout _preview;
    private string _previewError;

    private sealed class Unit
    {
        public Transform Transform;
        public readonly List<MeshFilter> Meshes = new List<MeshFilter>();
        public Vector2 VisibleCenter;
        public float OldRadius;
        public float OldAngle;
        public float TangentWidth;
        public float RadialDepth;
    }

    private sealed class Row
    {
        public float Radius;
        public float Capacity;
        public float Target;
        public float Used;
        public readonly List<Unit> Units = new List<Unit>();
    }

    private sealed class Layout
    {
        public readonly List<Row> Rows = new List<Row>();
        public float InnerEdge;
        public float OuterEdge;
        public int InnerRowCount;
        public int OuterRowCount;
    }

    private struct Pose
    {
        public Transform Transform;
        public Vector3 Position;
        public Quaternion Rotation;
    }

    // 移動前の見た目の中心と、移動後の中心・回転。付属物を同じように動かすのに使う。
    private struct RigidMove
    {
        public Vector3 From;
        public Vector3 To;
        public Quaternion Rotation;

        public Pose Apply(Transform t)
        {
            Vector3 offset = t.position - From;
            return new Pose
            {
                Transform = t,
                Position = To + Rotation * offset,
                Rotation = Rotation * t.rotation,
            };
        }
    }

    [MenuItem("Tools/City/背景をドーナツ状に並べる")]
    private static void Open()
    {
        GetWindow<DonutCityArrangerWindow>("ドーナツ配置");
    }

    private void OnEnable()
    {
        SceneView.duringSceneGui += OnSceneGui;
        Detect();
    }

    private void OnDisable()
    {
        SceneView.duringSceneGui -= OnSceneGui;
    }

    private void OnGUI()
    {
        EditorGUI.BeginChangeCheck();
        _newCenter = EditorGUILayout.Vector2Field("新しい中心 (X, Z)", _newCenter);
        _outerRadius = EditorGUILayout.FloatField("外径 (m)", _outerRadius);
        _innerRadius = EditorGUILayout.FloatField("穴の半径 (m)", _innerRadius);
        _rowPitch = EditorGUILayout.FloatField("列の間隔 (m)", _rowPitch);
        _gap = EditorGUILayout.FloatField("ビル同士の最小の隙間 (m)", _gap);
        _entranceWidth = EditorGUILayout.FloatField("南の入口道路の幅 (m)", _entranceWidth);
        if (EditorGUI.EndChangeCheck())
        {
            RebuildPreview();
            SceneView.RepaintAll();
        }

        EditorGUILayout.Space();
        string towerText = _tower != null ? $"({_tower.position.x:0}, {_tower.position.z:0})" : "見つかりません";
        EditorGUILayout.HelpBox(
            $"ビル: {_buildings.Count} 棟\n中心物（タワー・橋など）: {_centerObjects.Count} 個\n付属物（看板・スクリーン）: {_attachments.Count} 個\n今の中心（タワー）: {towerText}",
            MessageType.None);

        if (_previewError != null)
        {
            EditorGUILayout.HelpBox(_previewError, MessageType.Error);
        }
        else if (_preview != null)
        {
            EditorGUILayout.HelpBox(
                $"列: 内側 {_preview.InnerRowCount} 列 / 外側 {_preview.OuterRowCount} 列\n環状道路: 半径 {_preview.InnerEdge:0}〜{_preview.OuterEdge:0} m（幅 {_preview.OuterEdge - _preview.InnerEdge:0} m）",
                MessageType.Info);
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("対象を検出し直す", GUILayout.Height(28)))
            {
                Detect();
                SceneView.RepaintAll();
            }

            using (new EditorGUI.DisabledScope(_previewError != null || _tower == null))
            {
                if (GUILayout.Button("並べる", GUILayout.Height(28)))
                {
                    Arrange();
                }
            }
        }
    }

    private void Detect()
    {
        _buildings.Clear();
        _centerObjects.Clear();
        _attachments.Clear();
        _tower = null;

        Dictionary<Transform, Unit> units = new Dictionary<Transform, Unit>();
        HashSet<Transform> centers = new HashSet<Transform>();

        foreach (MeshFilter filter in FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (filter.sharedMesh == null || EditorUtility.IsPersistent(filter))
            {
                continue;
            }

            string path = AssetDatabase.GetAssetPath(filter.sharedMesh);
            if (IsBuildingMesh(path))
            {
                Transform root = GetUnitRoot(filter.gameObject);
                if (!units.TryGetValue(root, out Unit unit))
                {
                    unit = new Unit { Transform = root };
                    units.Add(root, unit);
                }

                unit.Meshes.Add(filter);
            }
            else if (path == TowerMeshAsset || path.StartsWith(TowerFolder) || path.StartsWith(BridgeFolder))
            {
                Transform root = GetUnitRoot(filter.gameObject);
                centers.Add(root);
                if (path == TowerMeshAsset)
                {
                    _tower = root;
                }
            }
        }

        _buildings.AddRange(units.Values);
        _centerObjects.AddRange(centers);
        _buildings.Sort((a, b) => GetDepth(a.Transform).CompareTo(GetDepth(b.Transform)));

        DetectAttachments(units, centers);
        RebuildPreview();
    }

    private static bool IsBuildingMesh(string path)
    {
        if (!path.StartsWith(BuildingFolder) || !path.EndsWith(".fbx"))
        {
            return false;
        }

        return System.IO.Path.GetFileName(path).StartsWith("biru");
    }

    // プレハブなら一番外側のインスタンス、そうでなければ（展開済み・後から足した物）そのGameObjectを1つの単位にする。
    private static Transform GetUnitRoot(GameObject go)
    {
        if (PrefabUtility.IsPartOfPrefabInstance(go) && !PrefabUtility.IsAddedGameObjectOverride(go))
        {
            GameObject root = PrefabUtility.GetOutermostPrefabInstanceRoot(go);
            if (root != null)
            {
                return root.transform;
            }
        }

        return go.transform;
    }

    private void DetectAttachments(Dictionary<Transform, Unit> units, HashSet<Transform> centers)
    {
        HashSet<Transform> found = new HashSet<Transform>();
        foreach (SmartArrowSignageController controller in FindObjectsByType<SmartArrowSignageController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            found.Add(GetUnitRoot(controller.gameObject));
        }

        foreach (MeshFilter filter in FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (filter.sharedMesh != null && filter.sharedMesh.name.StartsWith("SmartArrow")
                && filter.GetComponentInParent<SmartArrowSignageController>(true) == null)
            {
                found.Add(GetUnitRoot(filter.gameObject));
            }
        }

        // 他の対象の子は親と一緒に動くので、個別には動かさない。
        foreach (Transform t in found)
        {
            bool underOther = false;
            for (Transform p = t.parent; p != null; p = p.parent)
            {
                if (units.ContainsKey(p) || centers.Contains(p) || found.Contains(p))
                {
                    underOther = true;
                    break;
                }
            }

            if (!underOther)
            {
                _attachments.Add(t);
            }
        }
    }

    private static int GetDepth(Transform t)
    {
        int depth = 0;
        for (Transform p = t.parent; p != null; p = p.parent)
        {
            depth++;
        }

        return depth;
    }

    private Vector2 OldCenter => _tower != null ? new Vector2(_tower.position.x, _tower.position.z) : Vector2.zero;

    private void RebuildPreview()
    {
        _preview = null;
        _previewError = null;
        if (_tower == null)
        {
            _previewError = "Towor/tower.fbx のタワーが見つからないため、今の中心が分かりません。";
            return;
        }

        if (_buildings.Count == 0)
        {
            _previewError = "ビルが見つかりません。";
            return;
        }

        foreach (Unit unit in _buildings)
        {
            Measure(unit, OldCenter);
        }

        _preview = BuildLayout(out _previewError);
    }

    // 中心から見た角度・半径と、環状方向の幅・半径方向の奥行きを、メッシュの見た目から求める。
    private static void Measure(Unit unit, Vector2 center)
    {
        Vector2 rough = Vector2.zero;
        int count = 0;
        foreach (MeshFilter filter in unit.Meshes)
        {
            Vector3 c = filter.transform.TransformPoint(filter.sharedMesh.bounds.center);
            rough += new Vector2(c.x, c.z);
            count++;
        }

        rough /= count;
        float angle = Mathf.Atan2(rough.y - center.y, rough.x - center.x);
        Vector2 radial = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        Vector2 tangent = new Vector2(-radial.y, radial.x);

        float tMin = float.MaxValue, tMax = float.MinValue, rMin = float.MaxValue, rMax = float.MinValue;
        foreach (MeshFilter filter in unit.Meshes)
        {
            Bounds b = filter.sharedMesh.bounds;
            Matrix4x4 m = filter.transform.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = new Vector3(
                    (i & 1) == 0 ? b.min.x : b.max.x,
                    (i & 2) == 0 ? b.min.y : b.max.y,
                    (i & 4) == 0 ? b.min.z : b.max.z);
                Vector3 w = m.MultiplyPoint3x4(corner);
                Vector2 d = new Vector2(w.x - center.x, w.z - center.y);
                float t = Vector2.Dot(d, tangent);
                float r = Vector2.Dot(d, radial);
                tMin = Mathf.Min(tMin, t);
                tMax = Mathf.Max(tMax, t);
                rMin = Mathf.Min(rMin, r);
                rMax = Mathf.Max(rMax, r);
            }
        }

        unit.VisibleCenter = center + tangent * ((tMin + tMax) * 0.5f) + radial * ((rMin + rMax) * 0.5f);
        unit.OldRadius = (unit.VisibleCenter - center).magnitude;
        unit.OldAngle = Mathf.Atan2(unit.VisibleCenter.y - center.y, unit.VisibleCenter.x - center.x);
        unit.TangentWidth = tMax - tMin;
        unit.RadialDepth = rMax - rMin;
    }

    private Layout BuildLayout(out string error)
    {
        error = null;
        if (_innerRadius <= 0f || _outerRadius <= _innerRadius || _rowPitch <= 0f || _gap < 0f || _entranceWidth < 0f)
        {
            error = "外径 > 穴の半径 > 0、列の間隔 > 0、隙間と入口の幅 >= 0 にしてください。";
            return null;
        }

        float required = 0f;
        foreach (Unit unit in _buildings)
        {
            required += unit.TangentWidth + _gap;
        }

        // 外端と内端から交互に列を足していき、必要な長さが入ったら止める。残った真ん中が環状道路になる。
        Layout layout = new Layout();
        float capacity = 0f;
        float nextOuter = _outerRadius - _rowPitch * 0.5f;
        float nextInner = _innerRadius + _rowPitch * 0.5f;
        while (capacity < required)
        {
            if (nextInner > nextOuter + 0.01f)
            {
                error = $"ビルが入りきりません（必要な長さ {required:0} m に対して {capacity:0} m）。外径を広げるか、穴・隙間・列の間隔を小さくしてください。";
                return null;
            }

            bool addOuter = layout.OuterRowCount <= layout.InnerRowCount;
            float radius = addOuter ? nextOuter : nextInner;
            Row row = new Row { Radius = radius, Capacity = ArcLength(radius) };
            layout.Rows.Add(row);
            capacity += row.Capacity;
            if (addOuter)
            {
                layout.OuterRowCount++;
                nextOuter -= _rowPitch;
            }
            else
            {
                layout.InnerRowCount++;
                nextInner += _rowPitch;
            }
        }

        layout.Rows.Sort((a, b) => a.Radius.CompareTo(b.Radius));
        layout.InnerEdge = _innerRadius + _rowPitch * layout.InnerRowCount;
        layout.OuterEdge = _outerRadius - _rowPitch * layout.OuterRowCount;

        // 今の中心に近いビルから内側の列へ詰める。各列は容量に比例した量だけ受け持ち、混み具合をそろえる。
        float fill = required / capacity;
        foreach (Row row in layout.Rows)
        {
            row.Target = row.Capacity * fill;
        }

        List<Unit> byRadius = new List<Unit>(_buildings);
        byRadius.Sort((a, b) => a.OldRadius.CompareTo(b.OldRadius));
        int rowIndex = 0;
        foreach (Unit unit in byRadius)
        {
            float width = unit.TangentWidth + _gap;
            Row row = layout.Rows[rowIndex];
            bool overTarget = row.Used + width * 0.5f > row.Target || row.Used + width > row.Capacity;
            if (overTarget && row.Units.Count > 0 && rowIndex < layout.Rows.Count - 1)
            {
                rowIndex++;
                row = layout.Rows[rowIndex];
            }

            row.Units.Add(unit);
            row.Used += width;
        }

        foreach (Row row in layout.Rows)
        {
            if (row.Used > row.Capacity)
            {
                error = $"半径 {row.Radius:0} m の列に入りきりません。外径を広げるか、隙間を小さくしてください。";
                return null;
            }

            row.Units.Sort((a, b) => FromSouth(a.OldAngle).CompareTo(FromSouth(b.OldAngle)));
        }

        return layout;
    }

    // 南の入口道路で切れた分を除いた、列の使える長さ。
    private float ArcLength(float radius)
    {
        return radius * (2f * Mathf.PI - 2f * EntranceHalfAngle(radius));
    }

    private float EntranceHalfAngle(float radius)
    {
        return Mathf.Asin(Mathf.Clamp01(_entranceWidth * 0.5f / radius));
    }

    // 南（-Z）から反時計回り（上から見て X→Z 方向）に測った角度 0〜2π。
    private static float FromSouth(float angle)
    {
        return Mathf.Repeat(angle - South, 2f * Mathf.PI);
    }

    private void Arrange()
    {
        Detect();
        if (_preview == null)
        {
            Debug.LogError($"ドーナツ配置: {_previewError}");
            return;
        }

        Vector2 oldCenter = OldCenter;
        Vector2 newCenter = _newCenter;
        List<Pose> poses = new List<Pose>();
        Dictionary<Unit, RigidMove> moves = new Dictionary<Unit, RigidMove>();
        Dictionary<Unit, Vector4> polar = new Dictionary<Unit, Vector4>();

        foreach (Row row in _preview.Rows)
        {
            float halfAngle = EntranceHalfAngle(row.Radius);
            float spacing = (row.Capacity - row.Used) / row.Units.Count;
            float cursor = row.Radius * halfAngle + spacing * 0.5f;
            foreach (Unit unit in row.Units)
            {
                float width = unit.TangentWidth + _gap;
                float arc = cursor + width * 0.5f;
                cursor += width + spacing;

                float newAngle = South + arc / row.Radius;
                float y = unit.Transform.position.y;
                Vector3 from = new Vector3(unit.VisibleCenter.x, y, unit.VisibleCenter.y);
                Vector3 to = new Vector3(newCenter.x + Mathf.Cos(newAngle) * row.Radius, y, newCenter.y + Mathf.Sin(newAngle) * row.Radius);

                // 中心から見た向きを保つ。数学の角度（X→Z）とUnityのY回転は向きが逆。
                Quaternion rotation = Quaternion.AngleAxis(-(newAngle - unit.OldAngle) * Mathf.Rad2Deg, Vector3.up);
                RigidMove move = new RigidMove { From = from, To = to, Rotation = rotation };
                moves.Add(unit, move);
                poses.Add(move.Apply(unit.Transform));
                polar.Add(unit, new Vector4(newAngle, unit.TangentWidth / row.Radius, row.Radius, unit.RadialDepth));
            }
        }

        Vector3 shift = new Vector3(newCenter.x - oldCenter.x, 0f, newCenter.y - oldCenter.y);
        foreach (Transform t in _centerObjects)
        {
            poses.Add(new Pose { Transform = t, Position = t.position + shift, Rotation = t.rotation });
        }

        foreach (Transform t in _attachments)
        {
            Unit nearest = FindNearest(t.position);
            poses.Add(moves[nearest].Apply(t));
        }

        Dictionary<Transform, Vector3> scales = new Dictionary<Transform, Vector3>();
        foreach (Pose pose in poses)
        {
            scales[pose.Transform] = pose.Transform.lossyScale;
        }

        // 親を先に動かしてから子を置く（ビルの子にビルがある場合のため）。
        poses.Sort((a, b) => GetDepth(a.Transform).CompareTo(GetDepth(b.Transform)));

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("背景をドーナツ状に並べる");
        foreach (Pose pose in poses)
        {
            Undo.RecordObject(pose.Transform, "背景をドーナツ状に並べる");
            pose.Transform.SetPositionAndRotation(pose.Position, pose.Rotation);
            PrefabUtility.RecordPrefabInstancePropertyModifications(pose.Transform);
        }

        Undo.CollapseUndoOperations(group);

        int scaleChanged = 0;
        foreach (KeyValuePair<Transform, Vector3> pair in scales)
        {
            if ((pair.Key.lossyScale - pair.Value).sqrMagnitude > 1e-8f)
            {
                scaleChanged++;
            }
        }

        List<KeyValuePair<Unit, Unit>> overlaps = FindOverlaps(polar);
        foreach (KeyValuePair<Unit, Unit> pair in overlaps)
        {
            Debug.LogWarning($"ドーナツ配置: 隣の列のビルと重なっています: {pair.Key.Transform.name} と {pair.Value.Transform.name}", pair.Key.Transform);
        }

        Debug.Log(
            $"ドーナツ配置: ビル {_buildings.Count} 棟・中心物 {_centerObjects.Count} 個・付属物 {_attachments.Count} 個を動かしました。" +
            $"列は内側 {_preview.InnerRowCount} / 外側 {_preview.OuterRowCount}、環状道路は半径 {_preview.InnerEdge:0}〜{_preview.OuterEdge:0} m（幅 {_preview.OuterEdge - _preview.InnerEdge:0} m）。" +
            $"スケールが変わった物: {scaleChanged} 個、ビル同士の重なり: {overlaps.Count} 組。");

        Detect();
        SceneView.RepaintAll();
    }

    private Unit FindNearest(Vector3 position)
    {
        Unit best = null;
        float bestDistance = float.MaxValue;
        Vector2 p = new Vector2(position.x, position.z);
        foreach (Unit unit in _buildings)
        {
            float d = (unit.VisibleCenter - p).sqrMagnitude;
            if (d < bestDistance)
            {
                bestDistance = d;
                best = unit;
            }
        }

        return best;
    }

    // 角度の範囲と半径の範囲が両方重なる組を探す（隙間を除いた建物の大きさで判定）。
    private static List<KeyValuePair<Unit, Unit>> FindOverlaps(Dictionary<Unit, Vector4> polar)
    {
        List<KeyValuePair<Unit, Vector4>> items = new List<KeyValuePair<Unit, Vector4>>(polar);
        List<KeyValuePair<Unit, Unit>> overlaps = new List<KeyValuePair<Unit, Unit>>();
        for (int i = 0; i < items.Count; i++)
        {
            for (int j = i + 1; j < items.Count; j++)
            {
                Vector4 a = items[i].Value;
                Vector4 b = items[j].Value;
                float angleDistance = Mathf.Abs(Mathf.DeltaAngle(a.x * Mathf.Rad2Deg, b.x * Mathf.Rad2Deg)) * Mathf.Deg2Rad;
                if (angleDistance >= (a.y + b.y) * 0.5f)
                {
                    continue;
                }

                if (Mathf.Abs(a.z - b.z) < (a.w + b.w) * 0.5f)
                {
                    overlaps.Add(new KeyValuePair<Unit, Unit>(items[i].Key, items[j].Key));
                }
            }
        }

        return overlaps;
    }

    private void OnSceneGui(SceneView view)
    {
        Vector3 center = new Vector3(_newCenter.x, 0f, _newCenter.y);
        Handles.color = Color.cyan;
        Handles.DrawWireDisc(center, Vector3.up, _outerRadius, 3f);
        Handles.DrawWireDisc(center, Vector3.up, _innerRadius, 3f);

        float lineLength = _outerRadius + 60f;
        float halfWidth = _entranceWidth * 0.5f;
        Handles.DrawLine(center + new Vector3(-halfWidth, 0f, -_innerRadius), center + new Vector3(-halfWidth, 0f, -lineLength), 3f);
        Handles.DrawLine(center + new Vector3(halfWidth, 0f, -_innerRadius), center + new Vector3(halfWidth, 0f, -lineLength), 3f);

        if (_preview != null)
        {
            Handles.color = new Color(0f, 1f, 1f, 0.35f);
            foreach (Row row in _preview.Rows)
            {
                Handles.DrawWireDisc(center, Vector3.up, row.Radius);
            }

            Handles.color = Color.yellow;
            Handles.DrawWireDisc(center, Vector3.up, _preview.InnerEdge, 3f);
            Handles.DrawWireDisc(center, Vector3.up, _preview.OuterEdge, 3f);
        }

        if (_tower != null)
        {
            Handles.color = Color.magenta;
            Vector3 old = new Vector3(_tower.position.x, 0f, _tower.position.z);
            Handles.DrawLine(old, center, 3f);
            Handles.Label(old, "今の中心");
        }

        Handles.Label(center, "新しい中心");
    }
}
