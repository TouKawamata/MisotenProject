using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// このオブジェクトの位置を中心に、ビルをドーナツ状に並べる配置ルールを持つ。
/// 実際の生成はEditor（DonutCityGeneratorEditor）から行う。実行時には何もしない。
/// ビルの足元はこのオブジェクトの高さにそろえる。
/// </summary>
public sealed class DonutCityGenerator : MonoBehaviour
{
    public enum FacingMode
    {
        FaceRoad,    // 近い方の環状道路へ正面を向ける
        FaceCenter,  // すべて中心へ向ける
        FaceOutward, // すべて外へ向ける
    }

    [Serializable]
    public sealed class HeightLevel
    {
        [Tooltip("プレハブに対する拡大率（XYZ同じ）")]
        [SerializeField, Min(0.01f)] private float _scale = 1f;
        [SerializeField, Min(0f)] private float _weight = 1f;

        public HeightLevel()
        {
        }

        public HeightLevel(float scale, float weight)
        {
            _scale = scale;
            _weight = weight;
        }

        public float Scale => _scale;
        public float Weight => _weight;
    }

    [Serializable]
    public sealed class BuildingEntry
    {
        [SerializeField] private GameObject _prefab;
        [Tooltip("この種類の出やすさ")]
        [SerializeField, Min(0f)] private float _weight = 1f;
        [Tooltip("高さの段階。段階ごとの出やすさは種類の中での割合")]
        [SerializeField] private HeightLevel[] _levels = { new HeightLevel() };

        public BuildingEntry()
        {
        }

        public BuildingEntry(GameObject prefab, float weight, HeightLevel[] levels)
        {
            _prefab = prefab;
            _weight = weight;
            _levels = levels;
        }

        public GameObject Prefab => _prefab;
        public float Weight => _weight;
        public IReadOnlyList<HeightLevel> Levels => _levels;
    }

    public readonly struct Placement
    {
        public readonly GameObject Prefab;
        public readonly Vector3 LocalPosition;
        public readonly float LocalYaw;
        public readonly float Scale;

        public Placement(GameObject prefab, Vector3 localPosition, float localYaw, float scale)
        {
            Prefab = prefab;
            LocalPosition = localPosition;
            LocalYaw = localYaw;
            Scale = scale;
        }
    }

    // 1種類×1段階ぶんの、拡大後の足元の大きさ
    private sealed class Candidate
    {
        public GameObject Prefab;
        public float Scale;
        public float Weight;
        public float Width;          // 環状方向の幅
        public float Depth;          // 中心方向の奥行き
        public Vector2 CenterOffset; // ピボットから足元の中心まで（正面補正後のローカルXZ）
        public float BottomY;        // ピボットから足元まで
    }

    [Header("建物（重みで出やすさを調整）")]
    [SerializeField] private BuildingEntry[] _buildings = new BuildingEntry[0];

    [Header("ドーナツ")]
    [Tooltip("一番内側のドーナツの内径（m）")]
    [SerializeField, Min(1f)] private float _innerRadius = 400f;
    [SerializeField, Min(1)] private int _ringCount = 2;
    [Tooltip("1本のドーナツの幅（m）")]
    [SerializeField, Min(1f)] private float _ringWidth = 250f;
    [Tooltip("ドーナツ同士の間隔＝環状道路の幅（m）")]
    [SerializeField, Min(0f)] private float _ringGap = 200f;

    [Header("中心へ向かう道")]
    [SerializeField, Min(0)] private int _radialRoadCount = 4;
    [Tooltip("道の幅（m）")]
    [SerializeField, Min(0f)] private float _radialRoadWidth = 80f;
    [Tooltip("1本目の道の向き（Y回転、度）。180で-Z方向")]
    [SerializeField] private float _firstRoadYaw = 180f;

    [Header("ビルの並び")]
    [Tooltip("ビル同士の隙間（m）。道路沿いの列は、余りを均等に配るので少し広がる")]
    [SerializeField, Min(0f)] private float _gap = 6f;
    [Tooltip("中心へ向かう道とビルの間に空ける幅（m）")]
    [SerializeField, Min(0f)] private float _roadMargin = 4f;
    [SerializeField] private FacingMode _facing = FacingMode.FaceRoad;
    [Tooltip("モデルの正面が+Zでない場合の補正（度）")]
    [SerializeField] private float _yawOffset = 0f;

    [Header("乱数")]
    [SerializeField] private int _seed = 0;

    [Header("出力")]
    [SerializeField] private string _containerName = "_Generated";

    public string ContainerName => _containerName;
    public IReadOnlyList<BuildingEntry> Buildings => _buildings;

    public DonutLayoutParams GetLayoutParams()
    {
        return new DonutLayoutParams(_innerRadius, _ringCount, _ringWidth, _ringGap,
            _radialRoadCount, _radialRoadWidth, _firstRoadYaw, _roadMargin);
    }

    public void SetBuildings(BuildingEntry[] buildings)
    {
        _buildings = buildings;
    }

    /// <summary>ドーナツの内径と外径（ローカル、m）。</summary>
    public Vector2 GetRing(int index)
    {
        float inner = _innerRadius + index * (_ringWidth + _ringGap);
        return new Vector2(inner, inner + _ringWidth);
    }

    /// <summary>配置する位置・向き・Prefab・拡大率を計算する（ローカル座標、Transformのスケールは1前提）。</summary>
    public List<Placement> BuildPlacements()
    {
        var result = new List<Placement>();
        List<Candidate> candidates = BuildCandidates();
        if (candidates.Count == 0) return result;

        float maxDepth = 0f;
        foreach (Candidate c in candidates) maxDepth = Mathf.Max(maxDepth, c.Depth);

        var rng = new System.Random(_seed);
        for (int ring = 0; ring < _ringCount; ring++)
        {
            Vector2 range = GetRing(ring);
            float a = range.x;
            float b = range.y;
            var sky = new Skyline(a, b, _gap);

            // 1. 両側の環状道路に面した列。道路沿いにそろえ、列の中の隙間を均等にする
            float innerDepth = PlaceStreetRow(sky, a, b, true, b - a, candidates, rng, result);
            float outerRoom = b - a - (innerDepth > 0f ? innerDepth + _gap : 0f);
            PlaceStreetRow(sky, a, b, false, Mathf.Min(outerRoom, maxDepth), candidates, rng, result);

            // 2. 残りの内側を、1棟ずつ「内側のビルから隙間ぶん離した位置」へ詰める
            for (int pass = 0; pass < 64; pass++)
            {
                if (FillPass(sky, a, b, candidates, rng, result) == 0) break;
            }
        }
        return result;
    }

    // 道路に面した1列を並べ、置いたビルの最大の奥行きを返す
    private float PlaceStreetRow(Skyline sky, float a, float b, bool fromInner, float room, List<Candidate> candidates, System.Random rng, List<Placement> result)
    {
        if (room <= 0f) return 0f;

        // 隣のビルと一番近づくのはビルの内側の角。そこでの半径で角度を測る
        float reference = fromInner ? a : b - room;
        if (reference <= 1f) return 0f;

        float gapAngle = ChordAngle(_gap, reference);
        bool closed = _radialRoadCount <= 0;
        int arcCount = closed ? 1 : _radialRoadCount;
        float roadHalf = closed ? 0f : RoadHalfAngle(reference);
        float sector = Mathf.PI * 2f / arcCount;

        float rowDepth = 0f;
        for (int arc = 0; arc < arcCount; arc++)
        {
            float start = arc * sector + roadHalf;
            float span = sector - roadHalf * 2f;
            if (span <= 0f) continue;

            // 入るだけ選ぶ
            var chosen = new List<Candidate>();
            var angles = new List<float>();
            float sum = 0f;
            while (true)
            {
                Candidate picked = null;
                float pickedAngle = 0f;
                for (int attempt = 0; attempt < 8 && picked == null; attempt++)
                {
                    Candidate c = Pick(candidates, room, rng);
                    if (c == null) break;
                    float angle = 2f * Mathf.Atan(c.Width * 0.5f / reference);
                    int gaps = closed ? chosen.Count + 1 : chosen.Count;
                    if (sum + angle + gapAngle * gaps <= span)
                    {
                        picked = c;
                        pickedAngle = angle;
                    }
                }
                if (picked == null) break;
                chosen.Add(picked);
                angles.Add(pickedAngle);
                sum += pickedAngle;
            }
            if (chosen.Count == 0) continue;

            // 余りを隙間に均等に配る。両端のビルは道路の余白に合わせる
            float cursor;
            float spacing;
            if (closed)
            {
                spacing = (span - sum) / chosen.Count;
                cursor = start + spacing * 0.5f;
            }
            else if (chosen.Count == 1)
            {
                spacing = 0f;
                cursor = start + (span - sum) * 0.5f;
            }
            else
            {
                spacing = (span - sum) / (chosen.Count - 1);
                cursor = start;
            }

            for (int i = 0; i < chosen.Count; i++)
            {
                Candidate c = chosen[i];
                float u0 = cursor;
                float u1 = cursor + angles[i];
                if (fromInner)
                {
                    Place(c, (u0 + u1) * 0.5f, a + c.Depth * 0.5f, a, b, result);
                    sky.RaiseInner(u0, u1, OuterCornerRadius(a, c));
                }
                else
                {
                    Place(c, (u0 + u1) * 0.5f, b - c.Depth * 0.5f, a, b, result);
                    sky.LowerOuter(u0, u1, b - c.Depth);
                }
                cursor = u1 + spacing;
                rowDepth = Mathf.Max(rowDepth, c.Depth);
            }
        }
        return rowDepth;
    }

    // 内側から外へ1周ぶん詰める。置いた棟数を返す
    private int FillPass(Skyline sky, float a, float b, List<Candidate> candidates, System.Random rng, List<Placement> result)
    {
        bool closed = _radialRoadCount <= 0;
        int arcCount = closed ? 1 : _radialRoadCount;
        float sector = Mathf.PI * 2f / arcCount;
        float step = 2f / a; // 置けなかったときに進める角度（内径で2m）

        int placed = 0;
        for (int arc = 0; arc < arcCount; arc++)
        {
            float arcStart = arc * sector;
            float arcEnd = arcStart + sector;
            float cursor = arcStart;
            float prevEnd = 0f;
            float prevRadius = -1f;

            while (cursor < arcEnd)
            {
                bool done = false;
                for (int attempt = 0; attempt < 8 && !done; attempt++)
                {
                    Candidate c = Pick(candidates, b - a, rng);
                    if (c == null) break;
                    if (!TryFit(sky, c, cursor, prevEnd, prevRadius, arcStart, arcEnd, closed, a, b, out float start, out float radius, out float angle)) continue;

                    Place(c, start + angle * 0.5f, radius + c.Depth * 0.5f, a, b, result);
                    sky.RaiseInner(start, start + angle, OuterCornerRadius(radius, c));
                    prevEnd = start + angle;
                    prevRadius = radius;
                    cursor = prevEnd;
                    placed++;
                    done = true;
                }
                if (!done) cursor += step;
            }
        }
        return placed;
    }

    // cursor以降で、内側のビルと隣のビルから隙間ぶん離して置ける位置を探す。radiusはビルの内側の面の半径
    private bool TryFit(Skyline sky, Candidate c, float cursor, float prevEnd, float prevRadius, float arcStart, float arcEnd, bool closed,
        float a, float b, out float start, out float radius, out float angle)
    {
        float halfWidth = c.Width * 0.5f;
        start = cursor;
        radius = Mathf.Max(a, sky.MaxInner(cursor, cursor) + _gap);
        angle = 0f;

        // 半径と角度は互いに影響するので数回まわして落ち着かせる
        for (int i = 0; i < 4; i++)
        {
            angle = 2f * Mathf.Atan(halfWidth / radius);
            float margin = ChordAngle(_gap, radius);
            start = cursor;
            if (prevRadius > 0f) start = Mathf.Max(start, prevEnd + Mathf.Max(margin, ChordAngle(_gap, prevRadius)) + sky.BinAngle);
            if (!closed) start = Mathf.Max(start, arcStart + RoadHalfAngle(radius));
            radius = Mathf.Max(a, sky.MaxInner(start - margin, start + angle + margin) + _gap);
        }

        angle = 2f * Mathf.Atan(halfWidth / radius);
        float finalMargin = ChordAngle(_gap, radius);
        if (sky.MaxInner(start - finalMargin, start + angle + finalMargin) + _gap > radius + 0.01f) return false;
        if (prevRadius > 0f && start < prevEnd + Mathf.Max(finalMargin, ChordAngle(_gap, prevRadius))) return false;
        if (!closed && start < arcStart + RoadHalfAngle(radius)) return false;
        if (!closed && start + angle > arcEnd - RoadHalfAngle(radius)) return false;
        if (closed && start + angle > arcEnd) return false;
        if (radius + c.Depth > Mathf.Min(b, sky.MinOuter(start - finalMargin, start + angle + finalMargin) - _gap)) return false;
        return true;
    }

    // u: 1本目の道から測った角度、radius: 足元の中心の半径
    private void Place(Candidate c, float u, float radius, float a, float b, List<Placement> result)
    {
        float bearing = _firstRoadYaw * Mathf.Deg2Rad + u;
        bool faceCenter = _facing == FacingMode.FaceCenter || (_facing == FacingMode.FaceRoad && radius - a <= b - radius);
        var dir = new Vector3(Mathf.Sin(bearing), 0f, Mathf.Cos(bearing));
        float facingYaw = bearing * Mathf.Rad2Deg + (faceCenter ? 180f : 0f);
        Vector3 offset = Quaternion.Euler(0f, facingYaw, 0f) * new Vector3(c.CenterOffset.x, 0f, c.CenterOffset.y);
        Vector3 position = dir * radius - offset;
        position.y = -c.BottomY;
        result.Add(new Placement(c.Prefab, position, facingYaw + _yawOffset, c.Scale));
    }

    // 内側の面の半径がinnerのとき、外側の角までの半径
    private static float OuterCornerRadius(float inner, Candidate c)
    {
        float outer = inner + c.Depth;
        float half = c.Width * 0.5f;
        return Mathf.Sqrt(outer * outer + half * half);
    }

    private float RoadHalfAngle(float radius)
    {
        return Mathf.Asin(Mathf.Min(1f, (_radialRoadWidth * 0.5f + _roadMargin) / radius));
    }

    // 角度ごとに、内側から埋まった半径と外側から埋まった半径を持つ
    private sealed class Skyline
    {
        private readonly float[] _inner;
        private readonly float[] _outer;

        public Skyline(float innerEdge, float outerEdge, float gap)
        {
            int bins = Mathf.Max(16, Mathf.CeilToInt(Mathf.PI * 2f * innerEdge)); // 内径で約1mごと
            BinAngle = Mathf.PI * 2f / bins;
            _inner = new float[bins];
            _outer = new float[bins];
            for (int i = 0; i < bins; i++)
            {
                _inner[i] = innerEdge - gap;
                _outer[i] = outerEdge + gap;
            }
        }

        public float BinAngle { get; }

        public float MaxInner(float u0, float u1)
        {
            float v = float.MinValue;
            for (int i = First(u0), last = Last(u1); i <= last; i++) v = Mathf.Max(v, _inner[Wrap(i)]);
            return v;
        }

        public float MinOuter(float u0, float u1)
        {
            float v = float.MaxValue;
            for (int i = First(u0), last = Last(u1); i <= last; i++) v = Mathf.Min(v, _outer[Wrap(i)]);
            return v;
        }

        public void RaiseInner(float u0, float u1, float value)
        {
            for (int i = First(u0), last = Last(u1); i <= last; i++) _inner[Wrap(i)] = Mathf.Max(_inner[Wrap(i)], value);
        }

        public void LowerOuter(float u0, float u1, float value)
        {
            for (int i = First(u0), last = Last(u1); i <= last; i++) _outer[Wrap(i)] = Mathf.Min(_outer[Wrap(i)], value);
        }

        private int First(float u) => Mathf.FloorToInt(u / BinAngle);
        private int Last(float u) => Mathf.FloorToInt(u / BinAngle);
        private int Wrap(int i) => ((i % _inner.Length) + _inner.Length) % _inner.Length;
    }

    private List<Candidate> BuildCandidates()
    {
        var list = new List<Candidate>();
        if (_buildings == null) return list;

        Quaternion offsetRotation = Quaternion.Euler(0f, _yawOffset, 0f);
        foreach (BuildingEntry entry in _buildings)
        {
            if (entry == null || entry.Prefab == null || entry.Weight <= 0f || entry.Levels == null) continue;
            if (!TryMeasureLocalBounds(entry.Prefab, out Bounds bounds)) continue;

            // 正面補正を入れた向きで、足元の長方形を測る
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);
            for (int i = 0; i < 4; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? bounds.min.x : bounds.max.x, 0f, (i & 2) == 0 ? bounds.min.z : bounds.max.z);
                Vector3 r = offsetRotation * corner;
                min = Vector2.Min(min, new Vector2(r.x, r.z));
                max = Vector2.Max(max, new Vector2(r.x, r.z));
            }

            float levelTotal = 0f;
            foreach (HeightLevel level in entry.Levels)
            {
                if (level != null) levelTotal += level.Weight;
            }
            if (levelTotal <= 0f) continue;

            foreach (HeightLevel level in entry.Levels)
            {
                if (level == null || level.Weight <= 0f) continue;
                float s = level.Scale;
                list.Add(new Candidate
                {
                    Prefab = entry.Prefab,
                    Scale = s,
                    Weight = entry.Weight * level.Weight / levelTotal,
                    Width = (max.x - min.x) * s,
                    Depth = (max.y - min.y) * s,
                    CenterOffset = (min + max) * 0.5f * s,
                    BottomY = bounds.min.y * s,
                });
            }
        }
        return list;
    }

    private static Candidate Pick(List<Candidate> candidates, float room, System.Random rng)
    {
        float total = 0f;
        foreach (Candidate c in candidates)
        {
            if (c.Depth <= room) total += c.Weight;
        }
        if (total <= 0f) return null;

        double r = rng.NextDouble() * total;
        Candidate last = null;
        foreach (Candidate c in candidates)
        {
            if (c.Depth > room) continue;
            last = c;
            r -= c.Weight;
            if (r <= 0d) return c;
        }
        return last;
    }

    private static float ChordAngle(float length, float radius)
    {
        return 2f * Mathf.Asin(Mathf.Min(1f, length * 0.5f / radius));
    }

    /// <summary>プレハブのルートから見た、全メッシュを囲む箱（ルートのスケールは含まない）。</summary>
    public static bool TryMeasureLocalBounds(GameObject prefab, out Bounds bounds)
    {
        bounds = default;
        bool found = false;
        Matrix4x4 toRoot = prefab.transform.worldToLocalMatrix;
        foreach (MeshFilter filter in prefab.GetComponentsInChildren<MeshFilter>(true))
        {
            Mesh mesh = filter.sharedMesh;
            if (mesh == null) continue;

            Matrix4x4 m = toRoot * filter.transform.localToWorldMatrix;
            Bounds b = mesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3(
                    (i & 1) == 0 ? b.min.x : b.max.x,
                    (i & 2) == 0 ? b.min.y : b.max.y,
                    (i & 4) == 0 ? b.min.z : b.max.z);
                Vector3 p = m.MultiplyPoint3x4(corner);
                if (!found)
                {
                    bounds = new Bounds(p, Vector3.zero);
                    found = true;
                }
                else
                {
                    bounds.Encapsulate(p);
                }
            }
        }
        return found;
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Gizmos.matrix = transform.localToWorldMatrix;

        // ドーナツの縁
        Gizmos.color = new Color(0.2f, 0.8f, 1f, 1f);
        for (int ring = 0; ring < _ringCount; ring++)
        {
            Vector2 range = GetRing(ring);
            DrawCircle(range.x);
            DrawCircle(range.y);
        }

        // 中心へ向かう道
        Gizmos.color = new Color(1f, 0.8f, 0.2f, 1f);
        float outer = GetRing(_ringCount - 1).y + 50f;
        for (int i = 0; i < _radialRoadCount; i++)
        {
            float yaw = (_firstRoadYaw + 360f * i / _radialRoadCount) * Mathf.Deg2Rad;
            var dir = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));
            var side = new Vector3(dir.z, 0f, -dir.x) * (_radialRoadWidth * 0.5f);
            Gizmos.DrawLine(dir * _innerRadius + side, dir * outer + side);
            Gizmos.DrawLine(dir * _innerRadius - side, dir * outer - side);
        }
    }

    private static void DrawCircle(float radius)
    {
        const int segments = 128;
        Vector3 prev = new Vector3(0f, 0f, radius);
        for (int i = 1; i <= segments; i++)
        {
            float a = Mathf.PI * 2f * i / segments;
            var next = new Vector3(Mathf.Sin(a) * radius, 0f, Mathf.Cos(a) * radius);
            Gizmos.DrawLine(prev, next);
            prev = next;
        }
    }
#endif
}
