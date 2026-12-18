using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 照準の四角い部品を1つ描く uGUI の Graphic（標準の UI シェーダーで描く）。
/// 四角形（RectTransform の短い辺に合わせた正方形）の中に、種類ごとの形を四角形の組み合わせで作る。
/// 線の下に、同じ色の太くて薄い線（にじみ）を敷いて少し光らせる。
/// 動き（大きさ・回転・濃さ）は RectTransform・CanvasRenderer で付ける。メッシュは形の値を変えたときだけ作り直す。
/// </summary>
[RequireComponent(typeof(CanvasRenderer))]
public class HudSquareReticle : MaskableGraphic
{
    public enum EShape
    {
        /// <summary>四隅のカギ括弧</summary>
        Corners,
        /// <summary>四角の枠</summary>
        Outline,
        /// <summary>四辺の真ん中から内向きの短い線</summary>
        SideTicks,
        /// <summary>真ん中を塗った正方形（点）</summary>
        Dot,
        /// <summary>右（+x）を指す三角</summary>
        Triangle,
    }

    [SerializeField] private EShape _shape = EShape.Corners;

    [Tooltip("線の太さ（px）")]
    [Min(0.5f)]
    [SerializeField] private float _thickness = 3f;

    [Tooltip("カギ括弧の1辺の長さ（正方形の1辺に対する割合）")]
    [Range(0.05f, 0.5f)]
    [SerializeField] private float _cornerLength = 0.28f;

    [Tooltip("四辺の短い線の長さ（px）")]
    [Min(0f)]
    [SerializeField] private float _tickLength = 8f;

    [Tooltip("にじみの幅（px）。0 でにじみなし")]
    [Min(0f)]
    [SerializeField] private float _glowWidth = 3f;

    [Tooltip("にじみの濃さ（線の色に対する割合）")]
    [Range(0f, 1f)]
    [SerializeField] private float _glowAlpha = 0.25f;

    public EShape Shape
    {
        get => _shape;
        set { _shape = value; SetVerticesDirty(); }
    }

    public float Thickness
    {
        get => _thickness;
        set { _thickness = Mathf.Max(0.5f, value); SetVerticesDirty(); }
    }

    public float CornerLength
    {
        get => _cornerLength;
        set { _cornerLength = Mathf.Clamp(value, 0.05f, 0.5f); SetVerticesDirty(); }
    }

    public float TickLength
    {
        get => _tickLength;
        set { _tickLength = Mathf.Max(0f, value); SetVerticesDirty(); }
    }

    public void SetGlow(float width, float alpha)
    {
        _glowWidth = Mathf.Max(0f, width);
        _glowAlpha = Mathf.Clamp01(alpha);
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();

        Rect rect = rectTransform.rect;
        float half = Mathf.Min(rect.width, rect.height) * 0.5f;
        if (half <= 0f)
        {
            return;
        }
        Vector2 center = rect.center;

        // にじみ（下に敷く）→ 線の順に描く
        if (_glowWidth > 0f && _glowAlpha > 0f)
        {
            Color32 glow = color;
            glow.a = (byte)Mathf.RoundToInt(glow.a * _glowAlpha);
            AddShape(vh, center, half, _glowWidth, glow);
        }
        AddShape(vh, center, half, 0f, color);
    }

    /// <summary>形を描く。grow：四角形を外へ広げる幅（にじみ用）</summary>
    private void AddShape(VertexHelper vh, Vector2 c, float half, float grow, Color32 col)
    {
        float t = Mathf.Min(_thickness, half);
        switch (_shape)
        {
            case EShape.Corners:
            {
                float length = Mathf.Max(t, half * 2f * _cornerLength);
                for (int i = 0; i < 4; i++)
                {
                    float sx = i % 2 == 0 ? -1f : 1f;
                    float sy = i < 2 ? -1f : 1f;
                    Vector2 corner = c + new Vector2(sx * half, sy * half);
                    // 横の線と縦の線（角で重ならないよう、縦は太さの分だけ短くする）
                    AddBox(vh, corner, corner + new Vector2(-sx * length, -sy * t), grow, col);
                    AddBox(vh, corner + new Vector2(0f, -sy * t), corner + new Vector2(-sx * t, -sy * length), grow, col);
                }
                break;
            }
            case EShape.Outline:
            {
                AddBox(vh, c + new Vector2(-half, half - t), c + new Vector2(half, half), grow, col);
                AddBox(vh, c + new Vector2(-half, -half), c + new Vector2(half, -half + t), grow, col);
                AddBox(vh, c + new Vector2(-half, -half + t), c + new Vector2(-half + t, half - t), grow, col);
                AddBox(vh, c + new Vector2(half - t, -half + t), c + new Vector2(half, half - t), grow, col);
                break;
            }
            case EShape.SideTicks:
            {
                float length = Mathf.Min(_tickLength, half);
                float h = t * 0.5f;
                AddBox(vh, c + new Vector2(-h, half - length), c + new Vector2(h, half), grow, col);
                AddBox(vh, c + new Vector2(-h, -half), c + new Vector2(h, -half + length), grow, col);
                AddBox(vh, c + new Vector2(-half, -h), c + new Vector2(-half + length, h), grow, col);
                AddBox(vh, c + new Vector2(half - length, -h), c + new Vector2(half, h), grow, col);
                break;
            }
            case EShape.Dot:
            {
                AddBox(vh, c - new Vector2(half, half), c + new Vector2(half, half), grow, col);
                break;
            }
            case EShape.Triangle:
            {
                float g = grow * 1.5f;
                AddTriangle(vh,
                    c + new Vector2(half + g, 0f),
                    c + new Vector2(-half - g, half + g),
                    c + new Vector2(-half - g, -half - g),
                    col);
                break;
            }
        }
    }

    /// <summary>2つの角で決まる四角形を足す（向きはどちらでもよい）</summary>
    private static void AddBox(VertexHelper vh, Vector2 a, Vector2 b, float grow, Color32 col)
    {
        Vector2 min = Vector2.Min(a, b) - new Vector2(grow, grow);
        Vector2 max = Vector2.Max(a, b) + new Vector2(grow, grow);
        int start = vh.currentVertCount;
        vh.AddVert(new Vector3(min.x, min.y), col, Vector4.zero);
        vh.AddVert(new Vector3(min.x, max.y), col, Vector4.zero);
        vh.AddVert(new Vector3(max.x, max.y), col, Vector4.zero);
        vh.AddVert(new Vector3(max.x, min.y), col, Vector4.zero);
        vh.AddTriangle(start, start + 1, start + 2);
        vh.AddTriangle(start + 2, start + 3, start);
    }

    private static void AddTriangle(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Color32 col)
    {
        int start = vh.currentVertCount;
        vh.AddVert(a, col, Vector4.zero);
        vh.AddVert(b, col, Vector4.zero);
        vh.AddVert(c, col, Vector4.zero);
        vh.AddTriangle(start, start + 1, start + 2);
    }

#if UNITY_EDITOR
    protected override void OnValidate()
    {
        base.OnValidate();
        SetVerticesDirty();
    }
#endif
}
