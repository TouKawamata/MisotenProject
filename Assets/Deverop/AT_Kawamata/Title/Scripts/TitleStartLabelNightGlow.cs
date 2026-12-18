using Minakuchi.Sky;
using TMPro;
using UnityEngine;

// タイトルの空が暗くなると「START」を淡く光らせる。STARTのTextMeshProと同じGameObjectに付ける。
// TitleStartLabelPulseの明滅と併用するため、文字の透明度は変えず専用のマテリアルを使う。
[RequireComponent(typeof(TMP_Text))]
public sealed class TitleStartLabelNightGlow : MonoBehaviour
{
    [Tooltip("タイトルの空（未設定なら有効なSkyTransitionControllerを使用）")]
    [SerializeField] private SkyTransitionController _sky;

    [Tooltip("光り始める暗さ（X）と最大まで光る暗さ（Y）")]
    [SerializeField] private Vector2 _nightRange = new Vector2(0.12f, 0.45f);

    [Tooltip("文字の周りに広がる光の色")]
    [ColorUsage(false)]
    [SerializeField] private Color _glowColor = new Color(0.45f, 0.8f, 1f, 1f);

    [Tooltip("最大まで光ったときの光の濃さ")]
    [Range(0f, 1f)]
    [SerializeField] private float _maxGlowAlpha = 0.6f;

    [Tooltip("文字の外側への光の広がり")]
    [Range(0f, 1f)]
    [SerializeField] private float _glowOuter = 0.35f;

    [Tooltip("文字の周りの光の強さ")]
    [Range(0f, 1f)]
    [SerializeField] private float _glowPower = 0.6f;

    [Tooltip("最大まで光ったときの文字の明るさ（倍率）")]
    [Min(1f)]
    [SerializeField] private float _maxFaceBrightness = 1.15f;

    [Tooltip("光り具合が0から最大まで変わる秒数。0で即時反映")]
    [Min(0f)]
    [SerializeField] private float _followSeconds = 0.5f;

    private Material _material;
    private float _glow;

    private void Start()
    {
        if (_sky == null)
        {
            _sky = SkyTransitionController.Active;
        }
        if (_sky == null)
        {
            Debug.LogWarning("タイトルの空が見つかりません。", this);
            enabled = false;
            return;
        }

        TMP_Text label = GetComponent<TMP_Text>();
        _material = label.fontMaterial;
        _material.EnableKeyword("GLOW_ON");
        _material.SetFloat(ShaderUtilities.ID_GlowOuter, _glowOuter);
        _material.SetFloat(ShaderUtilities.ID_GlowPower, _glowPower);
        _material.SetFloat(ShaderUtilities.ID_GlowInner, 0.05f);
        _material.SetFloat(ShaderUtilities.ID_GlowOffset, 0f);
        label.UpdateMeshPadding();
        ApplyGlow();
    }

    // 空のUpdateで計算された暗さを使う。
    private void LateUpdate()
    {
        if (_sky == null || _material == null) return;

        float night = Mathf.InverseLerp(_nightRange.x, _nightRange.y, _sky.night);
        float target = Mathf.SmoothStep(0f, 1f, night);
        _glow = _followSeconds > 0f
            ? Mathf.MoveTowards(_glow, target, Time.deltaTime / _followSeconds)
            : target;
        ApplyGlow();
    }

    private void ApplyGlow()
    {
        Color color = _glowColor;
        color.a = _maxGlowAlpha * _glow;
        _material.SetColor(ShaderUtilities.ID_GlowColor, color);

        float brightness = Mathf.Lerp(1f, _maxFaceBrightness, _glow);
        _material.SetColor(ShaderUtilities.ID_FaceColor, new Color(brightness, brightness, brightness, 1f));
    }
}
