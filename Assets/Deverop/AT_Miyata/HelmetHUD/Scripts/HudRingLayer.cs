using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// ヘルメットHUDの円の飾り1枚（uGUI）。HelmetHud/RingLayer シェーダーで描く。
/// 形（線・点線・目盛り）は頂点データで渡すので、インスペクターを触るとすぐ見た目に反映される。
/// 軸まわりの回転・軸に沿った奥行き・明滅は Transform と CanvasRenderer で動かす（メッシュは作り直さない）。
/// 傾き（軸の向き）は円ごとには持たず、親の HudRingStack が組全体（1本の軸を持つ立体）として決める。
/// 四角形のうち、短い辺に合わせた正方形の中に描く。
/// </summary>
[ExecuteAlways]
public class HudRingLayer : MaskableGraphic
{
    /// <summary>円の種類</summary>
    public enum RingShape
    {
        [InspectorName("線")]
        Solid = 0,

        [InspectorName("点線・円弧")]
        Dashed = 1,

        [InspectorName("目盛り")]
        Ticks = 2,
    }

    private const string ShaderName = "HelmetHud/RingLayer";
    private const AdditionalCanvasShaderChannels RequiredChannels =
        AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.TexCoord2;

    private static Material s_defaultMaterial;

    [Header("形")]
    [Tooltip("線：ふつうの円。点線・円弧：途切れた円（数を少なく、割合を小さくすると円弧になる）。目盛り：短い線を並べる")]
    [SerializeField] private RingShape _shape = RingShape.Solid;

    [Tooltip("半径（四角形の半分を1とした割合）")]
    [SerializeField, Range(0f, 1f)] private float _radius = 0.8f;

    [Tooltip("太さ（半径と同じ単位）。目盛りでは、半径から内側へ伸ばす長さ")]
    [SerializeField, Range(0.001f, 0.5f)] private float _thickness = 0.01f;

    [Tooltip("点線・円弧・目盛りの数")]
    [SerializeField, Range(1, 360)] private int _count = 60;

    [Tooltip("点線・円弧：1区切りのうち描く割合。目盛り：1区切りのうちの線の幅の割合")]
    [SerializeField, Range(0f, 1f)] private float _fillRatio = 0.5f;

    [Tooltip("始まりの角度（度）。真上が0で、時計回り")]
    [SerializeField, Range(-180f, 180f)] private float _startAngle = 0f;

    [Tooltip("目盛り：何本ごとに長い目盛りにするか（0で長い目盛りなし）")]
    [SerializeField, Range(0, 60)] private int _majorEvery = 5;

    [Tooltip("目盛り：長い目盛りの長さの倍率")]
    [SerializeField, Range(1f, 4f)] private float _majorScale = 2f;

    [Header("回転")]
    [Tooltip("1秒あたりの回転角度（度）。プラスで反時計回り、マイナスで時計回り")]
    [SerializeField] private float _spinSpeed = 0f;

    [Header("奥行き")]
    [Tooltip("軸に沿って奥へずらす量（Canvas のピクセル単位）。プラスで奥（UI_ring など元の UI は 0 の面）。HUD カメラの透視投影で、奥ほど小さく見える")]
    [SerializeField] private float _depth = 0f;

    /// <summary>軸に沿った奥行き（倍率を掛ける前）。プラスで奥</summary>
    public float Depth => _depth;

    /// <summary>1秒あたりの回転角度（度）</summary>
    public float SpinSpeed => _spinSpeed;

    /// <summary>起動アニメ（HelmetHudBoot）が掛ける濃さ（0～1）。再生中だけ使う</summary>
    public float BootAlpha { get; set; } = 1f;

    /// <summary>起動アニメ（HelmetHudBoot）が足す回転（度）。再生中だけ使う</summary>
    public float BootSpinOffset { get; set; }

    [Header("明滅")]
    [Tooltip("明滅の強さ（0で明滅しない）")]
    [SerializeField, Range(0f, 1f)] private float _pulseAmount = 0f;

    [Tooltip("明滅の速さ（1秒あたりの回数）")]
    [SerializeField, Range(0f, 5f)] private float _pulseSpeed = 0.5f;

    [Header("時間")]
    [Tooltip("ONならポーズ中（Time.timeScale = 0）も動かす")]
    [SerializeField] private bool _useUnscaledTime = false;

    private HudRingStack _stack;
    private float _time;
    private float _spinAngle;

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

                s_defaultMaterial = new Material(shader) { name = "HudRingLayer (Default)" };
            }

            return s_defaultMaterial;
        }
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        _stack = GetComponentInParent<HudRingStack>();
        EnsureCanvasChannels();
        ApplyMotion();
    }

    protected override void OnCanvasHierarchyChanged()
    {
        base.OnCanvasHierarchyChanged();
        EnsureCanvasChannels();
    }

    protected override void OnTransformParentChanged()
    {
        base.OnTransformParentChanged();
        _stack = GetComponentInParent<HudRingStack>();
    }

    private void Update()
    {
        if (Application.isPlaying)
        {
            float deltaTime = _useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
            float speedScale = _stack != null ? _stack.SpeedScale : 1f;
            _time += deltaTime * speedScale;
            _spinAngle = Mathf.Repeat(_spinAngle + _spinSpeed * deltaTime * speedScale, 360f);
        }
        ApplyMotion();
    }

    /// <summary>軸まわりの回転・奥行き・明滅を Transform と CanvasRenderer に反映する</summary>
    private void ApplyMotion()
    {
        // 編集中は回転・明滅なしの姿を見せる
        bool animate = Application.isPlaying;

        // 傾けず、軸（親の Z 軸）まわりに回すだけ。軸の向きは HudRingStack が決める
        float bootSpin = animate ? BootSpinOffset : 0f;
        Quaternion rotation = Quaternion.Euler(0f, 0f, _spinAngle + bootSpin);
        if (rectTransform.localRotation != rotation)
        {
            rectTransform.localRotation = rotation;
        }

        Vector3 position = rectTransform.localPosition;
        float depth = _depth * (_stack != null ? _stack.DepthScale : 1f);
        if (!Mathf.Approximately(position.z, depth))
        {
            position.z = depth;
            rectTransform.localPosition = position;
        }

        float alpha = 1f;
        if (animate && _pulseAmount > 0f)
        {
            float wave = 0.5f + 0.5f * Mathf.Sin(_time * _pulseSpeed * Mathf.PI * 2f);
            alpha = 1f - _pulseAmount * wave;
        }
        if (animate)
        {
            alpha *= Mathf.Clamp01(BootAlpha);
        }
        if (canvasRenderer != null && !Mathf.Approximately(canvasRenderer.GetAlpha(), alpha))
        {
            canvasRenderer.SetAlpha(alpha);
        }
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

        Vector4 shape = new Vector4((float)_shape, _radius, _thickness, _count);
        Vector4 detail = new Vector4(_fillRatio, _startAngle * Mathf.Deg2Rad, _majorEvery, _majorScale);
        Color32 tint = color;

        AddVertex(vh, center + new Vector2(-half, -half), new Vector2(0f, 0f), tint, shape, detail);
        AddVertex(vh, center + new Vector2(-half, half), new Vector2(0f, 1f), tint, shape, detail);
        AddVertex(vh, center + new Vector2(half, half), new Vector2(1f, 1f), tint, shape, detail);
        AddVertex(vh, center + new Vector2(half, -half), new Vector2(1f, 0f), tint, shape, detail);

        vh.AddTriangle(0, 1, 2);
        vh.AddTriangle(2, 3, 0);
    }

    private static void AddVertex(VertexHelper vh, Vector2 position, Vector2 uv, Color32 tint, Vector4 shape, Vector4 detail)
    {
        UIVertex v = UIVertex.simpleVert;
        v.position = position;
        v.color = tint;
        v.uv0 = uv;
        v.uv1 = shape;
        v.uv2 = detail;
        vh.AddVert(v);
    }

#if UNITY_EDITOR
    protected override void OnValidate()
    {
        base.OnValidate();
        EnsureCanvasChannels();
        ApplyMotion();
    }
#endif
}
