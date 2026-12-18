using UnityEngine;
using UnityEngine.UI;

// 妨害弾の警告の吹き出し1つ。JammerWarningViewが位置・大きさ・中身を決める。
public class JammerWarningMarker : MonoBehaviour
{
    // 出た瞬間に、小さい状態から広がるまでの秒数。
    private const float PopDuration = 0.12f;

    [Tooltip("吹き出しの中（背景）の画像")]
    [SerializeField] private Image _fill;

    [Tooltip("警告の色にする画像（枠・！・照準の輪）")]
    [SerializeField] private Graphic[] _accents;

    [Tooltip("弾が来ているときに出すもの")]
    [SerializeField] private GameObject _jammerIcon;

    [Tooltip("CPUが撃とうとしているときに出すもの（！）")]
    [SerializeField] private GameObject _exclamation;

    [SerializeField] private CanvasGroup _canvasGroup;

    private RectTransform _rectTransform;
    private float _shownTime;

    // size：吹き出しの一辺の長さ。
    public void Show(Vector2 position, float size, bool isExclamation, Color accentColor, Color fillColor, float alpha)
    {
        if (_rectTransform == null)
        {
            _rectTransform = (RectTransform)transform;
        }

        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
            _shownTime = 0f;
        }

        _shownTime += Time.deltaTime;
        float pop = Mathf.SmoothStep(0.3f, 1f, _shownTime / PopDuration);

        // 中身も一緒に大きさが変わるよう、枠の大きさではなく倍率で変える。
        _rectTransform.anchoredPosition = position;
        _rectTransform.localScale = Vector3.one * (size / _rectTransform.sizeDelta.x * pop);
        _fill.color = fillColor;
        foreach (Graphic accent in _accents)
        {
            accent.color = accentColor;
        }

        _canvasGroup.alpha = alpha;

        if (_exclamation.activeSelf != isExclamation)
        {
            _exclamation.SetActive(isExclamation);
        }

        if (_jammerIcon.activeSelf == isExclamation)
        {
            _jammerIcon.SetActive(!isExclamation);
        }
    }

    public void Hide()
    {
        if (gameObject.activeSelf)
        {
            gameObject.SetActive(false);
        }
    }
}
