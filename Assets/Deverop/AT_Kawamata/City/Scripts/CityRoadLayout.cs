using System.Collections.Generic;
using UnityEngine;

public enum CityBandKind { Green, Sidewalk, Road, Plaza, Lot }
public enum RoadSide { None, Inner, Outer, Both }

public readonly struct CityRoadSection
{
    public readonly float RoadWidth;
    public readonly float SidewalkWidth;

    public CityRoadSection(float roadWidth, float sidewalkWidth)
    {
        RoadWidth = roadWidth;
        SidewalkWidth = sidewalkWidth;
    }
}

public readonly struct CityRingBand
{
    public readonly CityBandKind Kind;
    public readonly float Inner;
    public readonly float Outer;
    public readonly int RoadIndex;
    public readonly RoadSide RoadSide;

    public CityRingBand(CityBandKind kind, float inner, float outer, int roadIndex, RoadSide roadSide = RoadSide.None)
    {
        Kind = kind;
        Inner = inner;
        Outer = outer;
        RoadIndex = roadIndex;
        RoadSide = roadSide;
    }
}

public readonly struct CityRadialSpan
{
    public readonly int RoadIndex;
    public readonly float BearingRad;
    public readonly float Start;
    public readonly float End;

    public CityRadialSpan(int roadIndex, float bearingRad, float start, float end)
    {
        RoadIndex = roadIndex;
        BearingRad = bearingRad;
        Start = start;
        End = end;
    }
}

public readonly struct CityArcSpan
{
    public readonly CityRingBand Band;
    public readonly float StartRadInner;
    public readonly float StartRadOuter;
    public readonly float EndRadInner;
    public readonly float EndRadOuter;

    public CityArcSpan(CityRingBand band, float startRadInner, float startRadOuter, float endRadInner, float endRadOuter)
    {
        Band = band;
        StartRadInner = startRadInner;
        StartRadOuter = startRadOuter;
        EndRadInner = endRadInner;
        EndRadOuter = endRadOuter;
    }
}

/// <summary>街の配置から道路・緑地帯と街路樹の位置を求め、建物との重なりを判定する。</summary>
public sealed class CityRoadLayout
{
    private readonly List<CityRingBand> _ringBands = new();
    public IReadOnlyList<CityRingBand> RingBands => _ringBands;
    private readonly List<CityArcSpan> _ringArcs = new();
    public IReadOnlyList<CityArcSpan> RingArcs => _ringArcs;
    private readonly List<CityArcSpan> _lotArcs = new();
    /// <summary>ビルの帯の敷地。放射道路の緑地帯の外側で切る。</summary>
    public IReadOnlyList<CityArcSpan> LotArcs => _lotArcs;
    private readonly List<CityRadialSpan> _radialRoads = new();
    public IReadOnlyList<CityRadialSpan> RadialRoads => _radialRoads;
    private readonly List<CityRadialSpan> _radialSidewalks = new();
    public IReadOnlyList<CityRadialSpan> RadialSidewalks => _radialSidewalks;
    private readonly List<CityRadialSpan> _crosswalks = new();
    public IReadOnlyList<CityRadialSpan> Crosswalks => _crosswalks;
    private readonly List<CityRadialSpan> _stopLines = new();
    public IReadOnlyList<CityRadialSpan> StopLines => _stopLines;
    public float RingOverflow { get; private set; }
    public float RadialOverflow { get; private set; }

    private readonly float _halfRoad;
    private readonly float _halfTotal;

    private CityRoadLayout(CityRoadSection section)
    {
        _halfRoad = section.RoadWidth / 2;
        _halfTotal = _halfRoad + section.SidewalkWidth;
    }

    private readonly List<CityRadialSpan> _radialGreens = new();
    public IReadOnlyList<CityRadialSpan> RadialGreens => _radialGreens;
    public float GreenInner => _halfTotal;
    public float GreenOuter { get; private set; }
    public bool HasPark { get; private set; }

    public static CityRoadLayout Build(DonutLayoutParams donut, CityRoadSection ringSection, CityRoadSection radialSection,
        float groundRadius, float groundTabWidth, float groundTabReach, float[] radialEndOverrides,
        float buildingClearance, float towerRadius, float plazaWidth)
    {
        var layout = new CityRoadLayout(radialSection);
        float road = ringSection.RoadWidth;
        float walk = ringSection.SidewalkWidth;
        float width = road + 2 * walk;
        layout.GreenOuter = donut.RadialRoadWidth / 2;
        if (donut.RingCount > 1)
            layout.RingOverflow = Mathf.Max(0, width - donut.RingGap + 2 * buildingClearance);
        if (donut.RadialRoadCount > 0)
            layout.RadialOverflow = Mathf.Max(0, layout._halfTotal * 2 - donut.RadialRoadWidth
                + 2 * (donut.RoadMargin + buildingClearance));

        var bands = layout._ringBands;
        void Ring(int index, float left)
        {
            bands.Add(new(CityBandKind.Sidewalk, left, left + walk, index, RoadSide.Outer));
            bands.Add(new(CityBandKind.Road, left + walk, left + walk + road, index));
            bands.Add(new(CityBandKind.Sidewalk, left + walk + road, left + width, index, RoadSide.Inner));
        }

        float plaza = towerRadius + plazaWidth;
        float start = plaza + road;
        float limit = donut.InnerRadius - buildingClearance;
        bands.Add(new(CityBandKind.Plaza, towerRadius, plaza, 0, RoadSide.Outer));
        bands.Add(new(CityBandKind.Road, plaza, start, 0));
        bands.Add(new(CityBandKind.Sidewalk, start, start + walk, 0, RoadSide.Inner));
        layout.HasPark = limit - width > start + walk;
        if (layout.HasPark)
        {
            bands.Add(new(CityBandKind.Green, start + walk, limit - width, 0, RoadSide.Both));
            Ring(1, limit - width);
            bands.Add(new(CityBandKind.Green, limit, donut.InnerRadius, 1, RoadSide.Inner));
        }

        for (int i = 0; i < donut.RingCount - 1; i++)
        {
            float a = donut.GetRing(i).y;
            float b = donut.GetRing(i + 1).x;
            float left = (a + b - width) / 2;
            bands.Add(new(CityBandKind.Green, a, Mathf.Max(a, left), i + 2, RoadSide.Outer));
            Ring(i + 2, left);
            bands.Add(new(CityBandKind.Green, Mathf.Min(left + width, b), b, i + 2, RoadSide.Inner));
        }

        var directions = new List<(float angle, float end)>();
        for (int i = 0; i < donut.RadialRoadCount; i++)
        {
            float angle = (donut.FirstRoadYaw + i * 360f / donut.RadialRoadCount) * Mathf.Deg2Rad;
            float end = radialEndOverrides != null && i < radialEndOverrides.Length ? radialEndOverrides[i] : 0;
            if (end <= 0) end = CityGroundShape.ExitDistance(angle, groundRadius, groundTabWidth, groundTabReach);
            if (end <= start) continue;
            directions.Add((angle, end));
            layout.AddSpans(i, angle, start, end, donut);
        }
        List<float> Bearings(float inner)
        {
            var bearings = new List<float>();
            foreach (var direction in directions)
                if (direction.end > inner) bearings.Add(direction.angle);
            return bearings;
        }
        foreach (var band in layout.RingBands)
            layout.AddArcs(band, Bearings(band.Inner));
        float lotHalf = Mathf.Max(layout.GreenOuter, layout._halfTotal);
        for (int i = 0; i < donut.RingCount; i++)
        {
            var ring = donut.GetRing(i);
            var lot = new CityRingBand(CityBandKind.Lot, ring.x, ring.y, -1);
            var bearings = Bearings(lot.Inner);
            if (bearings.Count == 0) layout._lotArcs.Add(new(lot, 0, 0, 2 * Mathf.PI, 2 * Mathf.PI));
            else layout.AddArcs(lot, bearings, lotHalf, layout._lotArcs);
        }
        return layout;
    }

    private void AddSpans(int index, float angle, float start, float end, DonutLayoutParams donut)
    {
        void Add(List<CityRadialSpan> list, float a, float b)
        {
            a = Mathf.Max(start, a);
            b = Mathf.Min(end, b);
            if (b > a) list.Add(new(index, angle, a, b));
        }

        if (GreenOuter > GreenInner)
        {
            for (int i = 0; i < donut.RingCount; i++)
            {
                var ring = donut.GetRing(i);
                Add(_radialGreens, ring.x, ring.y);
            }
            Add(_radialGreens, donut.RingCount > 0 ? donut.GetRing(donut.RingCount - 1).y : donut.InnerRadius, end);
        }

        float roadStart = start;
        float walkStart = start;
        foreach (var band in RingBands)
        {
            if (band.Kind != CityBandKind.Road) continue;
            Add(_radialRoads, roadStart, band.Inner);
            roadStart = band.Outer;
            float previousWalkEnd = walkStart;

            // 同じ環状道路の歩道だけを探す。ロータリーには内側の歩道がない。
            foreach (var walk in RingBands)
            {
                if (walk.RoadIndex != band.RoadIndex || walk.Kind != CityBandKind.Sidewalk) continue;
                bool approach = walk.RoadSide == RoadSide.Outer;
                if (approach) Add(_radialSidewalks, previousWalkEnd, walk.Inner);
                else walkStart = walk.Outer;
                if (walk.Outer <= walk.Inner) continue;
                Add(_crosswalks, walk.Inner, walk.Outer);
                if (end < walk.Outer) continue;
                if (approach) Add(_stopLines, walk.Inner - 2.6f, walk.Inner - 2);
                else Add(_stopLines, walk.Outer + 2, walk.Outer + 2.6f);
            }
        }
        Add(_radialRoads, roadStart, end);
        Add(_radialSidewalks, walkStart, end);
    }

    private void AddArcs(CityRingBand band, List<float> bearings)
    {
        const float turn = 2 * Mathf.PI;
        if (band.Outer <= band.Inner) return;
        if (band.Kind == CityBandKind.Road || band.Kind == CityBandKind.Plaza || bearings.Count == 0)
        {
            _ringArcs.Add(new(band, 0, 0, turn, turn));
            return;
        }
        AddArcs(band, bearings, band.Kind == CityBandKind.Green ? _halfTotal : _halfRoad, _ringArcs);
    }

    private void AddArcs(CityRingBand band, List<float> bearings, float half, List<CityArcSpan> arcs)
    {
        const float turn = 2 * Mathf.PI;
        if (half >= band.Inner) return;
        float inner = Mathf.Asin(half / band.Inner);
        float outer = Mathf.Asin(half / band.Outer);
        for (int i = 0; i < bearings.Count; i++)
        {
            float a = bearings[i];
            float b = i + 1 < bearings.Count ? bearings[i + 1] : bearings[0] + turn;
            if (b - a > 2 * inner)
                arcs.Add(new(band, a + inner, a + outer, b - inner, b - outer));
        }
    }

    public List<Vector2> PlaceTrees(int rowsPerBelt, float spacing, float rowInset, int seed, float parkSpacing = 0)
    {
        var points = new List<Vector2>();
        if (spacing <= 0 || rowInset <= 0) return points;
        var random = new System.Random(seed);
        foreach (var arc in RingArcs)
        {
            var band = arc.Band;
            if (band.Kind != CityBandKind.Green) continue;
            for (int side = 0; side < 2; side++)
            {
                bool inside = side == 1;
                if (band.RoadSide != RoadSide.Both && band.RoadSide != (inside ? RoadSide.Outer : RoadSide.Inner))
                    continue;
                for (int row = 1; row <= rowsPerBelt; row++)
                {
                    float r = inside ? band.Outer - row * rowInset : band.Inner + row * rowInset;
                    if (r < band.Inner + 4 || r > band.Outer - 4 || r <= _halfTotal + 4) continue;
                    // 放射道路の端から垂直距離で4m確保する。
                    float trim = arc.StartRadInner == arc.StartRadOuter ? 0 :
                        Mathf.Asin((_halfTotal + 4) / r) - Mathf.Asin(_halfTotal / band.Inner);
                    float start = arc.StartRadInner + trim;
                    float length = (arc.EndRadInner - trim - start) * r;
                    int count = Mathf.FloorToInt(length / spacing);
                    for (int i = 0; i < count; i++)
                    {
                        float jitter = ((float)random.NextDouble() - .5f) * .4f;
                        float angle = start + ((length - count * spacing) / 2 + (i + .5f + jitter) * spacing) / r;
                        points.Add(new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * r);
                    }
                }
            }
        }
        if (parkSpacing > 0 && HasPark)
        {
            var park = _ringBands.Find(b => b.RoadSide == RoadSide.Both);
            int cells = Mathf.CeilToInt(park.Outer / parkSpacing);
            float Jitter(int i) => (i + ((float)random.NextDouble() - .5f) * .5f) * parkSpacing;
            int rows = points.Count;
            for (int x = -cells; x <= cells; x++)
            for (int z = -cells; z <= cells; z++)
            {
                var p = new Vector2(Jitter(x), Jitter(z));
                float r = p.magnitude;
                if (r < park.Inner + 4 || r > park.Outer - 4) continue;
                bool clear = true;
                foreach (var span in RadialRoads)
                {
                    if (span.Start > park.Outer || span.End < park.Inner) continue;
                    var dir = new Vector2(Mathf.Sin(span.BearingRad), Mathf.Cos(span.BearingRad));
                    if (Vector2.Dot(p, dir) > 0 && Mathf.Abs(p.x * dir.y - p.y * dir.x) < _halfTotal + 4)
                    {
                        clear = false;
                        break;
                    }
                }
                for (int i = 0; clear && i < rows; i++)
                    clear = (points[i] - p).sqrMagnitude >= 16;
                if (clear) points.Add(p);
            }
        }
        return points;
    }

    public bool OverlapsRoad(Vector2 min, Vector2 max)
    {
        return OverlapsRoad(new[] { min, new Vector2(max.x, min.y), max, new Vector2(min.x, max.y) });
    }

    /// <summary>外周順に並ぶ凸四角形の底面と、道路・歩道の重なりを調べる。</summary>
    public bool OverlapsRoad(IReadOnlyList<Vector2> corners) => OverlapsRoad(corners, 0);

    public bool OverlapsRoad(IReadOnlyList<Vector2> corners, float clearance)
    {
        float near = float.PositiveInfinity;
        float far = 0;
        bool positive = false;
        bool negative = false;
        float area = 0;
        for (int i = 0; i < 4; i++)
        {
            var a = corners[i];
            var b = corners[(i + 1) % 4];
            var edge = b - a;
            float cross = a.x * b.y - a.y * b.x;
            area += cross;
            positive |= cross > 0;
            negative |= cross < 0;
            float t = edge.sqrMagnitude > 0 ? Mathf.Clamp01(-Vector2.Dot(a, edge) / edge.sqrMagnitude) : 0;
            near = Mathf.Min(near, (a + edge * t).magnitude);
            far = Mathf.Max(far, a.magnitude);
        }
        // 原点が全辺の同じ側にあれば底面の内側にある。
        if (area != 0 && !(positive && negative)) near = 0;
        foreach (var band in RingBands)
            if ((band.Kind == CityBandKind.Road || band.Kind == CityBandKind.Sidewalk) &&
                near <= band.Outer + clearance && far >= band.Inner - clearance) return true;

        foreach (var span in RadialSidewalks)
        {
            var dir = new Vector2(Mathf.Sin(span.BearingRad), Mathf.Cos(span.BearingRad));
            var right = new Vector2(dir.y, -dir.x);
            var center = dir * ((span.Start + span.End) / 2);
            float half = (span.End - span.Start) / 2 + clearance;

            bool Separated(Vector2 axis)
            {
                float radius = half * Mathf.Abs(Vector2.Dot(dir, axis))
                    + (_halfTotal + clearance) * Mathf.Abs(Vector2.Dot(right, axis));
                float min = float.PositiveInfinity;
                float max = float.NegativeInfinity;
                for (int j = 0; j < 4; j++)
                {
                    float d = Vector2.Dot(corners[j] - center, axis);
                    min = Mathf.Min(min, d);
                    max = Mathf.Max(max, d);
                }
                return min > radius || max < -radius;
            }

            if (Separated(dir) || Separated(right)) continue;
            // 長方形なら対辺の法線は重複する。一般の凸四角形では残りの辺も必要。
            bool separated = false;
            for (int i = 0; i < 4; i++)
            {
                var edge = corners[(i + 1) % 4] - corners[i];
                if (!Separated(new Vector2(edge.y, -edge.x))) continue;
                separated = true;
                break;
            }
            if (!separated) return true;
        }
        return false;
    }
}
