using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// リング状のプログレスゲージ（uGUI）。UI/AT_Miyata/RingGauge シェーダーで描く。
/// 真下から円に沿って、角度で色が付いていく。色が付く前の部分は半透明のグレーで表示する。
/// パラメータは頂点データで渡すので、エディタ上でもインスペクターを触るとすぐ見た目に反映される。
/// 四角形のうち、短い辺に合わせた正方形の中に描く。
/// 目印の線（Marker）を1本引ける（ブーストが使えるようになる量など）。
/// 光（Glow：にじみ・芯の明るさ）は頂点データに空きがないので、ゲージごとにマテリアルを複製して値を入れる（保存しない）。
/// </summary>
[RequireComponent(typeof(CanvasRenderer))]
public class RingGaugeGraphic : MaskableGraphic
{
    private const string ShaderName = "UI/AT_Miyata/RingGauge";

    // シェーダーへ渡すのに使う頂点チャンネル
    private const AdditionalCanvasShaderChannels RequiredChannels =
        AdditionalCanvasShaderChannels.TexCoord1 |
        AdditionalCanvasShaderChannels.TexCoord2 |
        AdditionalCanvasShaderChannels.TexCoord3 |
        AdditionalCanvasShaderChannels.Tangent;

    private static Material s_defaultMaterial;

    [Header("Progress")]
    [SerializeField, Range(0f, 1f)] private float _progress = 0.5f;

    [Header("Shape")]
    [Tooltip("リングの外側の半径（1 = 四角形の端）")]
    [SerializeField, Range(0f, 1f)] private float _outerRadius = 0.68f;

    [Tooltip("リングの幅（外側の半径からの厚み）")]
    [SerializeField, Range(0f, 1f)] private float _thickness = 0.08f;

    [Tooltip("色が付き始める角度（度）。0 = 真下")]
    [SerializeField, Range(-180f, 180f)] private float _startAngle = 0f;

    [Tooltip("ゲージとして使う弧の長さ（度）。360で一周")]
    [SerializeField, Range(1f, 360f)] private float _arcAngle = 180f;

    [Tooltip("ON：下→左→上（時計回り） / OFF：下→右→上（反時計回り）")]
    [SerializeField] private bool _clockwise = false;

    [Header("Colors")]
    [Tooltip("色が付いた部分の色")]
    [SerializeField] private Color _fillColor = new Color(0.2f, 0.9f, 1f, 1f);

    [Tooltip("色が付く前の部分の色")]
    [SerializeField] private Color _emptyColor = new Color(0.5f, 0.5f, 0.5f, 0.4f);

    [Header("Marker")]
    [Tooltip("ONなら、ゲージの上に目印の線を1本引く")]
    [SerializeField] private bool _markerEnabled = false;

    [Tooltip("目印の位置（0～1。ゲージの進捗と同じ目盛り）")]
    [SerializeField, Range(0f, 1f)] private float _markerPosition = 0.1f;

    [Tooltip("目印の太さ（ピクセル）")]
    [SerializeField, Range(0.5f, 20f)] private float _markerWidth = 4f;

    [Tooltip("目印がリングの内側・外側にはみ出す長さ（半径1 = 四角形の端）")]
    [SerializeField, Range(0f, 0.3f)] private float _markerOverhang = 0.04f;

    [Tooltip("目印の色（不透明度は使わない。全体の濃さは Graphic の Color に従う）")]
    [SerializeField] private Color _markerColor = Color.white;

    [Header("Glow")]
    [Tooltip("色が付いた部分の周りに広がる光の強さ（0で光らない）")]
    [SerializeField, Range(0f, 2f)] private float _glowStrength = 0f;

    [Tooltip("光が広がる幅（半径1 = 四角形の端）。この幅で約 1/3 まで弱まる")]
    [SerializeField, Range(0.005f, 0.3f)] private float _glowWidth = 0.05f;

    [Tooltip("色が付いた部分の、太さの真ん中を白に近づける強さ（光っている芯に見せる）")]
    [SerializeField, Range(0f, 1f)] private float _coreBrightness = 0f;

    private static readonly int GlowWidthId = Shader.PropertyToID("_GlowWidth");
    private static readonly int GlowStrengthId = Shader.PropertyToID("_GlowStrength");
    private static readonly int CoreBrightnessId = Shader.PropertyToID("_CoreBrightness");

    private Material _glowMaterial;
    private Material _glowSource;

    /// <summary>0～1の進捗。変わったときだけ再描画する。</summary>
    public float Progress
    {
        get => _progress;
        set
        {
            float clamped = Mathf.Clamp01(value);
            if (Mathf.Approximately(clamped, _progress))
            {
                return;
            }

            _progress = clamped;
            SetVerticesDirty();
        }
    }

    public Color FillColor
    {
        get => _fillColor;
        set
        {
            if (_fillColor == value)
            {
                return;
            }

            _fillColor = value;
            SetVerticesDirty();
        }
    }

    public Color EmptyColor
    {
        get => _emptyColor;
        set
        {
            if (_emptyColor == value)
            {
                return;
            }

            _emptyColor = value;
            SetVerticesDirty();
        }
    }

    /// <summary>目印の位置（0～1）。変わったときだけ再描画する。</summary>
    public float MarkerPosition
    {
        get => _markerPosition;
        set
        {
            float clamped = Mathf.Clamp01(value);
            if (Mathf.Approximately(clamped, _markerPosition))
            {
                return;
            }

            _markerPosition = clamped;
            SetVerticesDirty();
        }
    }

    public override Material defaultMaterial
    {
        get
        {
            if (s_defaultMaterial == null)
            {
                // ビルドではシェーダーが含まれない可能性があるので、本番はマテリアルアセットを Material 欄に設定すること
                Shader shader = Shader.Find(ShaderName);
                if (shader == null)
                {
                    return base.defaultMaterial;
                }

                s_defaultMaterial = new Material(shader) { name = "UIRingGauge (Default)" };
            }

            return s_defaultMaterial;
        }
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        EnsureCanvasChannels();
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        DestroyGlowMaterial();
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();
        DestroyGlowMaterial();
    }

    /// <summary>光の値を入れたマテリアル（ゲージごとの複製）を描画に使う</summary>
    public override Material GetModifiedMaterial(Material baseMaterial)
    {
        Material source = base.GetModifiedMaterial(baseMaterial);
        if (_glowStrength <= 0f && _coreBrightness <= 0f)
        {
            return source;
        }

        if (_glowMaterial == null || _glowSource != source)
        {
            DestroyGlowMaterial();
            _glowMaterial = new Material(source)
            {
                name = source.name + " (Glow)",
                hideFlags = HideFlags.HideAndDontSave
            };
            _glowSource = source;
        }

        _glowMaterial.SetFloat(GlowWidthId, _glowWidth);
        _glowMaterial.SetFloat(GlowStrengthId, _glowStrength);
        _glowMaterial.SetFloat(CoreBrightnessId, _coreBrightness);
        return _glowMaterial;
    }

    private void DestroyGlowMaterial()
    {
        if (_glowMaterial == null)
        {
            return;
        }

        if (Application.isPlaying)
        {
            Destroy(_glowMaterial);
        }
        else
        {
            DestroyImmediate(_glowMaterial);
        }

        _glowMaterial = null;
        _glowSource = null;
    }

    protected override void OnCanvasHierarchyChanged()
    {
        base.OnCanvasHierarchyChanged();
        EnsureCanvasChannels();
    }

    private void EnsureCanvasChannels()
    {
        Canvas c = canvas;
        if (c == null)
        {
            return;
        }

        if ((c.additionalShaderChannels & RequiredChannels) != RequiredChannels)
        {
            c.additionalShaderChannels |= RequiredChannels;
        }
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();

        Rect rect = GetPixelAdjustedRect();
        float size = Mathf.Min(rect.width, rect.height);
        Vector2 center = rect.center;
        float half = size * 0.5f;

        float outer = _outerRadius;
        float inner = Mathf.Max(0f, _outerRadius - _thickness);
        float direction = _clockwise ? -1f : 1f;

        Vector4 gauge = new Vector4(_progress, inner, outer, 0f);
        Vector4 arc = new Vector4(_startAngle * Mathf.Deg2Rad, _arcAngle * Mathf.Deg2Rad, direction, 0f);
        // 頂点データで渡す色は自動で色空間変換されないので、Linearのプロジェクトでは自前で変換する
        bool isLinear = QualitySettings.activeColorSpace == ColorSpace.Linear;
        Vector4 fill = isLinear ? _fillColor.linear : _fillColor;
        Vector4 empty = isLinear ? _emptyColor.linear : _emptyColor;
        Color32 tint = color;

        // 目印：位置と太さは uv0.zw（位置が負なら引かない）、はみ出しは gauge.w、色は arc.w（RGB を 8bit ずつ1つの数に詰める）
        // 法線（normal）は UI を回したときに一緒に回されるので使わない
        Vector2 marker = new Vector2(_markerEnabled ? _markerPosition : -1f, _markerWidth);
        gauge.w = _markerOverhang;
        arc.w = PackColor(isLinear ? _markerColor.linear : _markerColor);

        AddVertex(vh, center + new Vector2(-half, -half), new Vector2(0f, 0f), marker, tint, gauge, arc, fill, empty);
        AddVertex(vh, center + new Vector2(-half, half), new Vector2(0f, 1f), marker, tint, gauge, arc, fill, empty);
        AddVertex(vh, center + new Vector2(half, half), new Vector2(1f, 1f), marker, tint, gauge, arc, fill, empty);
        AddVertex(vh, center + new Vector2(half, -half), new Vector2(1f, 0f), marker, tint, gauge, arc, fill, empty);

        vh.AddTriangle(0, 1, 2);
        vh.AddTriangle(2, 3, 0);
    }

    /// <summary>RGB を 8bit ずつ、1つの数（0～16777215。float でずれずに表せる）に詰める</summary>
    private static float PackColor(Color c)
    {
        int r = Mathf.RoundToInt(Mathf.Clamp01(c.r) * 255f);
        int g = Mathf.RoundToInt(Mathf.Clamp01(c.g) * 255f);
        int b = Mathf.RoundToInt(Mathf.Clamp01(c.b) * 255f);
        return r * 65536 + g * 256 + b;
    }

    private static void AddVertex(VertexHelper vh, Vector2 position, Vector2 uv, Vector2 marker, Color32 tint,
        Vector4 gauge, Vector4 arc, Vector4 fill, Vector4 empty)
    {
        UIVertex v = UIVertex.simpleVert;
        v.position = position;
        v.color = tint;
        v.uv0 = new Vector4(uv.x, uv.y, marker.x, marker.y);
        v.uv1 = gauge;
        v.uv2 = arc;
        v.uv3 = fill;
        v.tangent = empty;
        vh.AddVert(v);
    }

#if UNITY_EDITOR
    protected override void OnValidate()
    {
        base.OnValidate();
        EnsureCanvasChannels();
        SetMaterialDirty();
    }
#endif
}
