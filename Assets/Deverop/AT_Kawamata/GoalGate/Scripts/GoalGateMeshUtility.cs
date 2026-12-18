// ゲートの表示部品に使う、一時的なメッシュを作る。
using System;
using UnityEngine;

public static class GoalGateMeshUtility
{
    public static Mesh Torus(float radius, float tube, int segments, int sides = 16)
    {
        return Grid("光輪", segments, sides, (u, v) =>
        {
            float angle = v * 2 * Mathf.PI;
            Vector3 radial = Direction(u);
            Vector3 normal = radial * Mathf.Cos(angle) + Vector3.forward * Mathf.Sin(angle);
            return (radial * radius + normal * tube, normal, new Vector2(u, v));
        });
    }

    public static Mesh Annulus(float inner, float outer, int segments)
    {
        return Grid("円環", segments, 1, (u, v) =>
            (Direction(u) * Mathf.Lerp(inner, outer, v), Vector3.back, new Vector2(u, v)));
    }

    public static Mesh Strip(float length, float width, int segments)
    {
        return Grid("帯", segments, 1, (u, v) =>
            (new Vector3(u * length, (v - .5f) * width, 0), Vector3.forward, new Vector2(u, v)));
    }

    public static Mesh Disc(float radius, int segments, int rings, float cellSize)
    {
        return Grid("光の幕", segments, rings, (u, v) =>
        {
            Vector3 point = Direction(u) * (radius * v);
            return (point, Vector3.back, (Vector2)point / cellSize);
        });
    }

    private static Vector3 Direction(float u)
    {
        float angle = u * 2 * Mathf.PI;
        return new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0);
    }

    // 継ぎ目は同じ位置にUVの異なる頂点を置く。
    private static Mesh Grid(string name, int columns, int rows,
        Func<float, float, (Vector3 position, Vector3 normal, Vector2 uv)> sample)
    {
        int stride = columns + 1;
        Vector3[] positions = new Vector3[stride * (rows + 1)];
        Vector3[] normals = new Vector3[positions.Length];
        Vector2[] uv = new Vector2[positions.Length];
        int[] indices = new int[columns * rows * 6];
        int next = 0;
        for (int y = 0; y <= rows; y++)
        {
            for (int x = 0; x <= columns; x++)
            {
                int i = y * stride + x;
                (positions[i], normals[i], uv[i]) = sample((float)x / columns, (float)y / rows);
                if (x == columns || y == rows)
                {
                    continue;
                }
                indices[next++] = i;
                indices[next++] = i + 1;
                indices[next++] = i + stride;
                indices[next++] = i + stride;
                indices[next++] = i + 1;
                indices[next++] = i + stride + 1;
            }
        }

        return new Mesh
        {
            name = name,
            hideFlags = HideFlags.DontSave,
            vertices = positions,
            normals = normals,
            uv = uv,
            triangles = indices
        };
    }
}
