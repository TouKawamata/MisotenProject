using System.Collections.Generic;
using UnityEngine;

/// <summary>円と4方向の長方形を合わせた地面の輪郭と扇形の三角形を計算する。</summary>
public static class CityGroundShape
{
    public static float ExitDistance(float bearingRad, float radius, float tabWidth, float tabReach)
    {
        if (tabReach <= radius || tabWidth <= 0f) return radius;
        float x = Mathf.Abs(Mathf.Sin(bearingRad));
        float z = Mathf.Abs(Mathf.Cos(bearingRad));
        float half = tabWidth * 0.5f;
        // 軸に平行なとき、交わらない辺までの距離は正の無限大になる。
        float horizontal = Mathf.Min(tabReach / x, half / z);
        float vertical = Mathf.Min(half / x, tabReach / z);
        return Mathf.Max(radius, Mathf.Max(horizontal, vertical));
    }

    public static List<Vector2> BuildOutline(float radius, float tabWidth, float tabReach, int circleSegments)
    {
        var points = new List<Vector2>();
        int count = Mathf.Max(3, circleSegments);
        for (int i = 0; i < count; i++)
        {
            float b = i * (2f * Mathf.PI / count);
            points.Add(new Vector2(Mathf.Sin(b), Mathf.Cos(b)) * ExitDistance(b, radius, tabWidth, tabReach));
        }

        if (tabReach > radius && tabWidth > 0f)
        {
            float half = tabWidth * 0.5f;
            float side = Mathf.Min(half, tabReach);
            float end = Mathf.Max(half, tabReach);
            // 幅が広いときは円弧が隠れ、長方形同士の交点が内角になる。
            float joint = Mathf.Max(side, Mathf.Sqrt(Mathf.Max(0f, radius * radius - side * side)));
            for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                points.Add(new Vector2(x * end, z * side));
                points.Add(new Vector2(x * side, z * end));
                points.Add(new Vector2(x * joint, z * side));
                points.Add(new Vector2(x * side, z * joint));
            }
        }

        float Angle(Vector2 p) => Mathf.Atan2(p.y, p.x);
        points.Sort((a, b) => Angle(a).CompareTo(Angle(b)));
        var outline = new List<Vector2>();
        foreach (Vector2 p in points)
        {
            if (outline.Count == 0 || Angle(p) - Angle(outline[outline.Count - 1]) > 0.0000005f)
                outline.Add(p);
        }
        return outline;
    }

    public static void BuildGrid(List<Vector2> outline, float maxEdge, List<Vector2> verticesXZ, List<int> triangles)
    {
        if (maxEdge <= 0) throw new System.ArgumentOutOfRangeException(nameof(maxEdge));
        float radius = 0;
        foreach (var p in outline) radius = Mathf.Max(radius, p.magnitude);
        int rings = Mathf.CeilToInt(radius / maxEdge);
        verticesXZ.Clear();
        triangles.Clear();
        verticesXZ.Add(Vector2.zero);
        void Face(int a, int b, int c)
        {
            triangles.Add(a);
            triangles.Add(b);
            triangles.Add(c);
        }
        int count = outline.Count;
        for (int ring = 1; ring <= rings; ring++)
        {
            int first = verticesXZ.Count;
            foreach (var point in outline) verticesXZ.Add(point * ((float)ring / rings));
            for (int i = 0; i < count; i++)
            {
                int a = first + i;
                int b = first + (i + 1) % count;
                int c = a - count;
                int d = b - count;
                // 出っ張りの側面では短い方の対角線を使う。
                if (ring == 1) Face(0, b, a);
                else if ((verticesXZ[a] - verticesXZ[d]).sqrMagnitude < (verticesXZ[b] - verticesXZ[c]).sqrMagnitude)
                {
                    Face(d, b, a);
                    Face(c, d, a);
                }
                else
                {
                    Face(c, b, a);
                    Face(c, d, b);
                }
            }
        }
    }

    public static void BuildFan(List<Vector2> outline, List<Vector2> verticesXZ, List<int> triangles)
    {
        verticesXZ.Clear();
        triangles.Clear();
        verticesXZ.Add(Vector2.zero);
        verticesXZ.AddRange(outline);
        for (int i = 0; i < outline.Count; i++)
        {
            // XZの符号付き面積を負にして、上向きの面を作る。
            triangles.Add(0);
            triangles.Add((i + 1) % outline.Count + 1);
            triangles.Add(i + 1);
        }
    }
}
