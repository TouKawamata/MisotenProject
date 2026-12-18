using System.Collections.Generic;
using UnityEngine;

public enum CityUvMode { Road, World }

/// <summary>環状・放射状の帯を頂点、UV、三角形のデータに変換する。</summary>
public sealed class CityRoadMeshData
{
    public List<Vector3> Vertices { get; } = new();
    public List<Vector2> Uvs { get; } = new();
    public List<int> Triangles { get; } = new();

    private void Add(Vector2 point, float y, CityUvMode mode, float u, float v, float tile)
    {
        Vertices.Add(new Vector3(point.x, y, point.y));
        Uvs.Add(mode == CityUvMode.World ? point / tile : new Vector2(u, v));
    }

    private void Quad(int a, int b, int c, int d)
    {
        Triangles.Add(a);
        Triangles.Add(b);
        Triangles.Add(c);
        Triangles.Add(c);
        Triangles.Add(b);
        Triangles.Add(d);
    }

    public void AddArc(CityArcSpan span, float y, float maxChord, CityUvMode uvMode,
        float across, float tileLength, float worldTile)
    {
        float inner = span.Band.Inner;
        float outer = span.Band.Outer;
        float angle = span.EndRadOuter - span.StartRadOuter;
        if (outer <= inner || maxChord <= 0 || angle <= 0) return;
        int steps = Mathf.Max(1, Mathf.CeilToInt(angle * outer / maxChord));
        float length = (inner + outer) * .25f * (angle + span.EndRadInner - span.StartRadInner);
        Vector2 Direction(float a) => new(Mathf.Sin(a), Mathf.Cos(a));
        for (int i = 0; i <= steps; i++)
        {
            float t = (float)i / steps;
            float v = length * t / tileLength;
            int n = Vertices.Count;
            Add(Direction(Mathf.Lerp(span.StartRadInner, span.EndRadInner, t)) * inner, y, uvMode, 0, v, worldTile);
            Add(Direction(Mathf.Lerp(span.StartRadOuter, span.EndRadOuter, t)) * outer, y, uvMode, 1, v, worldTile);
            if (i > 0) Quad(n - 2, n - 1, n, n + 1);
        }
    }

    // 環状道路に接する辺を円弧にし、地面の端では輪郭の弦までに収める。
    public void AddFittedRadial(CityRadialSpan span, float width, float y, CityUvMode mode,
        float tile, float offset, bool roundStart, bool roundEnd, IReadOnlyList<Vector2> outline)
    {
        if (width <= 0) return;
        var dir = new Vector2(Mathf.Sin(span.BearingRad), Mathf.Cos(span.BearingRad));
        var right = new Vector2(dir.y, -dir.x);
        int steps = Mathf.CeilToInt(width / 3);
        for (int i = 0; i <= steps; i++)
        {
            float u = (float)i / steps;
            float x = offset + width * (u - .5f);
            float Along(float radius) => Mathf.Sqrt(Mathf.Max(0, radius * radius - x * x));
            float start = roundStart ? Along(span.Start) : span.Start;
            float end = roundEnd ? Along(span.End) : span.End;
            if (outline != null)
            {
                // 中心線に平行な直線と各辺の交点を調べる。
                float exit = 0;
                for (int j = 0; j < outline.Count; j++)
                {
                    var a = outline[j];
                    var b = outline[(j + 1) % outline.Count];
                    float dx = Vector2.Dot(b - a, right);
                    if (Mathf.Abs(dx) < .00001f) continue;
                    float t = (x - Vector2.Dot(a, right)) / dx;
                    if (t >= 0 && t <= 1) exit = Mathf.Max(exit, Vector2.Dot(a + (b - a) * t, dir));
                }
                end = Mathf.Min(end, exit);
            }
            int n = Vertices.Count;
            Add(dir * start + right * x, y, mode, u, start / tile, tile);
            Add(dir * end + right * x, y, mode, u, end / tile, tile);
            if (i > 0) Quad(n - 2, n - 1, n, n + 1);
        }
    }

    public void AddRadial(CityRadialSpan span, float width, float y, CityUvMode uvMode,
        float tileLength, float worldTile, float offset = 0)
    {
        if (width <= 0 || span.End <= span.Start) return;
        var dir = new Vector2(Mathf.Sin(span.BearingRad), Mathf.Cos(span.BearingRad));
        var right = new Vector2(dir.y, -dir.x);
        int n = Vertices.Count;
        void Pair(float distance)
        {
            var center = dir * distance + right * offset;
            Add(center - right * (width / 2), y, uvMode, 0, distance / tileLength, worldTile);
            Add(center + right * (width / 2), y, uvMode, 1, distance / tileLength, worldTile);
        }
        Pair(span.Start);
        Pair(span.End);
        Quad(n, n + 2, n + 1, n + 3);
    }
}
