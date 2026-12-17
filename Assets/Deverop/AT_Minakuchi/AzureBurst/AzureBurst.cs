using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
public sealed class AzureBurst : MonoBehaviour
{
    [SerializeField] Shader burstShader;
    [SerializeField, Min(.01f)] float radius = 2.5f;
    [SerializeField, Min(.05f)] float duration = 1.25f;
    [SerializeField] bool loop;
    [SerializeField, ColorUsage(false, true)] Color blue = new Color(.025f, .32f, 1);

    Mesh mesh;
    Material material;
    float elapsed;
    bool playing;

    void OnEnable() => Play();

    [ContextMenu("Replay (Play Mode)")]
    public void Play()
    {
        elapsed = 0;
        playing = true;
        enabled = true;
    }

    void LateUpdate()
    {
        if (!playing || !burstShader) return;
        float length = Mathf.Max(.05f, duration);
        if (elapsed >= length)
        {
            if (!loop) { playing = false; return; }
            elapsed %= length;
        }

        if (!mesh) mesh = BuildMesh();
        if (!material) material = new Material(burstShader) { hideFlags = HideFlags.HideAndDontSave };
        material.SetFloat("_Age", elapsed / length);
        material.SetColor("_Blue", blue);
        var settings = new RenderParams(material)
        {
            layer = gameObject.layer,
            shadowCastingMode = ShadowCastingMode.Off,
            receiveShadows = false
        };
        Graphics.RenderMesh(settings, mesh, 0, transform.localToWorldMatrix * Matrix4x4.Scale(Vector3.one * radius));
        elapsed += Time.deltaTime;
    }

    void OnDestroy()
    {
        if (mesh) Destroy(mesh);
        if (material) Destroy(material);
    }

    // UV0 contains quad coordinates, UV1 contains layer and random variations.
    // Draw the far and near arcs on opposite sides of the shell in one draw call.
    static Mesh BuildMesh()
    {
        var vertices = new List<Vector3>();
        var uv = new List<Vector2>();
        var data = new List<Vector4>();
        var indices = new List<int>();
        var random = new System.Random(143);
        float Rand() => (float)random.NextDouble();

        void Face(int a, int b, int c, int d)
        {
            indices.Add(a); indices.Add(b); indices.Add(c);
            indices.Add(a); indices.Add(c); indices.Add(d);
        }

        void Quad(int layer, Vector3 anchor)
        {
            int start = vertices.Count;
            Vector4 seed = layer == 6 ? new Vector4(layer, 0, 0, 0) : new Vector4(layer, Rand(), Rand(), Rand());
            for (int i = 0; i < 4; i++)
            {
                vertices.Add(anchor);
                uv.Add(new Vector2(i == 1 || i == 2 ? 1 : -1, i >= 2 ? 1 : -1));
                data.Add(seed);
            }
            Face(start, start + 1, start + 2, start + 3);
        }

        Quad(0, Vector3.zero);
        const int slices = 64, rows = 40;
        for (int y = 0; y <= rows; y++)
        {
            float pitch = ((float)y / rows - .5f) * Mathf.PI;
            for (int x = 0; x < slices; x++)
            {
                float yaw = x * Mathf.PI * 2 / slices;
                int i = vertices.Count;
                vertices.Add(new Vector3(Mathf.Cos(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch),
                    Mathf.Sin(yaw) * Mathf.Cos(pitch)));
                uv.Add(Vector2.zero);
                data.Add(new Vector4(1, 0, 0, 0));
                int next = x == slices - 1 ? i - x : i + 1;
                if (y < rows) Face(i, next, next + slices, i + slices);
            }
        }

        Quad(2, Vector3.zero);
        Quad(6, Vector3.zero);
        for (int i = 0; i < 38; i++)
        {
            float angle = (i + Rand()) * 2 * Mathf.PI / 38;
            Quad(3, new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)));
        }
        for (int i = 0; i < 148; i++)
        {
            float angle = Rand() * Mathf.PI * 2;
            float h = 2f * Rand() - 1f;
            float r = Mathf.Sqrt(1 - h * h);
            Quad(i < 58 ? 4 : 5, new Vector3(r * Mathf.Cos(angle), h, r * Mathf.Sin(angle)));
        }

        var result = new Mesh { name = "Azure Burst", hideFlags = HideFlags.HideAndDontSave };
        result.SetVertices(vertices);
        result.SetUVs(0, uv);
        result.SetUVs(1, data);
        result.SetTriangles(indices, 0);
        result.bounds = new Bounds(Vector3.up, Vector3.one * 8);
        return result;
    }
}

