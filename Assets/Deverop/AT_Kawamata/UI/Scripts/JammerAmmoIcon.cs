using UnityEngine;
using UnityEngine.UI;

// 残弾のUIの、弾1発分のアイコン。灰色の画像の上に色付きの画像を重ね、下から色がついていくゲージにする。
// まわりの輪（HUDの飾り）は、回復に合わせて明るくなる。
public class JammerAmmoIcon : MonoBehaviour
{
    [Tooltip("下に敷く、灰色の画像")]
    [SerializeField] private Image _empty;

    [Tooltip("上に重ねる、色付きの画像（Image TypeはFilled）")]
    [SerializeField] private Image _fill;

    [Tooltip("まわりの輪（HUDの飾り）")]
    [SerializeField] private Image[] _rings;

    private RectTransform _rectTransform;

    // fill：色がついている割合（0＝灰色、1＝撃てる）。
    public void Apply(Vector2 position, float size, float fill, Color readyColor, Color reloadingColor, Color emptyColor)
    {
        if (_rectTransform == null)
        {
            _rectTransform = (RectTransform)transform;
        }

        _rectTransform.anchoredPosition = position;
        _rectTransform.sizeDelta = new Vector2(size, size);
        _empty.color = emptyColor;
        _fill.color = fill >= 1f ? readyColor : reloadingColor;
        _fill.fillAmount = fill;
    }

    public void ApplyRings(bool isShown, Color color)
    {
        foreach (Image ring in _rings)
        {
            ring.enabled = isShown;
            ring.color = color;
        }
    }
}
