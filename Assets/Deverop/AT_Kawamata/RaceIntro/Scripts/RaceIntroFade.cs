using UnityEngine;

// スタートの演出の暗転。画面いっぱいの黒い画像の濃さを変えるだけ。時間は演出側（FrontViewRaceIntro）が決める。
// 画面トランジション（ScreenTransition）は、シーンの読み込みとセットでしか明けないため、ここでは使わない。
public sealed class RaceIntroFade : MonoBehaviour
{
    [SerializeField] private Canvas _canvas;
    [SerializeField] private CanvasGroup _canvasGroup;

    private void Awake()
    {
        SetAlpha(0f);
    }

    // 0＝何も出さない、1＝真っ黒。
    public void SetAlpha(float alpha)
    {
        // シーンの破棄で、先に無くなっていることがある。
        if (_canvas == null || _canvasGroup == null)
        {
            return;
        }

        _canvasGroup.alpha = alpha;
        _canvas.enabled = alpha > 0f;
    }
}
