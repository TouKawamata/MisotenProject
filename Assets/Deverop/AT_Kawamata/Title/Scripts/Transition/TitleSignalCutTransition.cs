using System.Collections;
using UnityEngine;

// 中継映像を静止させ、信号の乱れから線と点へ縮める。
public sealed class TitleSignalCutTransition : TitleTransitionEffect
{
    private static readonly int StrengthId = Shader.PropertyToID("_Strength");
    private static readonly int GlowColorId = Shader.PropertyToID("_GlowColor");
    private static readonly int GlitchId = Shader.PropertyToID("_Glitch");
    private static readonly int CollapseId = Shader.PropertyToID("_Collapse");

    [Header("中継映像を静止させ、信号の乱れから線と点へ縮める。")]
    [Tooltip("全画面に重ねる演出用シェーダー")]
    [SerializeField] private Shader _shader;

    [Tooltip("映像の乱れが強まる秒数")]
    [SerializeField, Min(0f)] private float _glitchSeconds = 0.6f;

    [Tooltip("横ずれやノイズの強さ")]
    [SerializeField, Range(0f, 2f)] private float _strength = 1f;

    [Tooltip("線と点の光の色")]
    [SerializeField] private Color _glowColor = new Color(0.7f, 0.95f, 1f);

    [Tooltip("線から点へ縮む秒数")]
    [SerializeField, Min(0f)] private float _collapseSeconds = 0.45f;

    [Tooltip("最後に黒にする秒数")]
    [SerializeField, Min(0f)] private float _blackSeconds = 0.15f;

    [Tooltip("画面の描画順と読み込み後の明け方")]
    [SerializeField] private TitleTransitionOverlay.Settings _overlay = new TitleTransitionOverlay.Settings();

    public override float Duration => _glitchSeconds + _collapseSeconds + _blackSeconds;

    public override IEnumerator Play()
    {
        var overlay = _overlay.Create(_shader, this);
        var material = overlay.Material;
        if (material == null)
        {
            yield return overlay.Close(Duration);
            yield break;
        }

        yield return new WaitForEndOfFrame();
        Texture2D capture = null;
        try
        {
            capture = ScreenCapture.CaptureScreenshotAsTexture();
        }
        catch (System.Exception exception)
        {
            Debug.LogWarning(exception.Message, this);
        }

        if (capture == null)
        {
            Debug.LogWarning("画面を取得できなかったため、黒へフェードします。", this);
            yield return overlay.Close(Duration);
            yield break;
        }

        capture.wrapMode = TextureWrapMode.Clamp;
        overlay.AddEffect(capture);
        material.SetFloat(StrengthId, _strength);
        material.SetColor(GlowColorId, _glowColor);

        yield return overlay.Close(Duration, time =>
        {
            float collapseTime = time - _glitchSeconds;
            material.SetFloat(GlitchId, TitleTransitionOverlay.Progress(time, _glitchSeconds));
            material.SetFloat(CollapseId, _collapseSeconds > 0f
                ? Mathf.Clamp01(collapseTime / _collapseSeconds)
                : TitleTransitionOverlay.Progress(collapseTime, 0f));
            overlay.SetBlack(TitleTransitionOverlay.Progress(collapseTime - _collapseSeconds, _blackSeconds));
        });
    }
}
