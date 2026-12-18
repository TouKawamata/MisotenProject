using System.Collections;
using UnityEngine;

// 上下のバイザーを閉じ、合わせ目を左右へ光らせる。
public sealed class TitleVisorCloseTransition : TitleTransitionEffect
{
    private static readonly int PanelColorId = Shader.PropertyToID("_PanelColor");
    private static readonly int HexColorId = Shader.PropertyToID("_HexColor");
    private static readonly int HexScaleId = Shader.PropertyToID("_HexScale");
    private static readonly int HexLineWidthId = Shader.PropertyToID("_HexLineWidth");
    private static readonly int EdgeColorId = Shader.PropertyToID("_EdgeColor");
    private static readonly int PatternStrengthId = Shader.PropertyToID("_PatternStrength");
    private static readonly int CloseId = Shader.PropertyToID("_Close");
    private static readonly int SeamId = Shader.PropertyToID("_Seam");

    [Header("上下のバイザーを閉じ、合わせ目を左右へ光らせる。")]
    [Tooltip("全画面に重ねる演出用シェーダー")]
    [SerializeField] private Shader _shader;

    [Tooltip("板を閉じる秒数")]
    [SerializeField, Min(0f)] private float _closeSeconds = 0.7f;

    [Tooltip("板の色")]
    [SerializeField] private Color _panelColor = new Color(0.093f, 0.097f, 0.123f);

    [Tooltip("六角形の線の色")]
    [SerializeField] private Color _hexColor = new Color(0.19f, 0.57f, 0.65f);

    [Tooltip("画面の高さあたりの六角形の数の目安")]
    [SerializeField, Min(0.001f)] private float _hexScale = 9f;

    [Tooltip("六角形の半径0.5に対する線の太さ")]
    [SerializeField, Range(0.001f, 0.25f)] private float _hexLineWidth = 0.1f;

    [Tooltip("六角形の濃さ")]
    [SerializeField, Range(0f, 1f)] private float _patternStrength = 1f;

    [Tooltip("縁と合わせ目の光の色")]
    [SerializeField] private Color _edgeColor = new Color(0.3f, 0.85f, 1f);

    [Tooltip("合わせ目が光る秒数")]
    [SerializeField, Min(0f)] private float _seamFlashSeconds = 0.25f;

    [Tooltip("発光後に閉じたまま静止する秒数")]
    [SerializeField, Min(0f)] private float _holdSeconds = 0.1f;

    [Tooltip("板から黒にする秒数")]
    [SerializeField, Min(0f)] private float _blackSeconds = 0.15f;

    [Tooltip("画面の描画順と読み込み後の明け方")]
    [SerializeField] private TitleTransitionOverlay.Settings _overlay = new TitleTransitionOverlay.Settings();

    public override float Duration => _closeSeconds + _seamFlashSeconds + _holdSeconds + _blackSeconds;

    public override IEnumerator Play()
    {
        var overlay = _overlay.Create(_shader, this);
        var material = overlay.Material;
        if (material == null)
        {
            yield return overlay.Close(Duration);
            yield break;
        }

        overlay.AddEffect();
        material.SetColor(PanelColorId, _panelColor);
        material.SetColor(HexColorId, _hexColor);
        material.SetFloat(HexScaleId, _hexScale);
        material.SetFloat(HexLineWidthId, _hexLineWidth);
        material.SetColor(EdgeColorId, _edgeColor);
        material.SetFloat(PatternStrengthId, _patternStrength);

        yield return overlay.Close(Duration, time =>
        {
            float t = _closeSeconds > 0f ? Mathf.Clamp01(time / _closeSeconds) : 1f;
            float close = Mathf.SmoothStep(0f, 1f, t / 0.84f);
            if (t > 0.84f)
            {
                float bounce = Mathf.Sin((t - 0.84f) / 0.16f * Mathf.PI);
                close -= 0.018f * bounce * bounce;
            }

            material.SetFloat(CloseId, close);
            material.SetFloat(SeamId, TitleTransitionOverlay.Progress(time - _closeSeconds, _seamFlashSeconds));
            overlay.SetBlack(TitleTransitionOverlay.Progress(time - (Duration - _blackSeconds), _blackSeconds));
        });
    }
}
