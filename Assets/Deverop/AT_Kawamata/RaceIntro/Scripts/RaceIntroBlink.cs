using UnityEngine;
using UnityEngine.UI;

// スタートの演出の「まばたき」。まぶたの形に画面を閉じる・開くだけ。時間は演出側（RearViewRaceIntro）が決める。
public sealed class RaceIntroBlink : MonoBehaviour
{
    private static readonly int CloseId = Shader.PropertyToID("_Close");

    [SerializeField] private Canvas _canvas;
    [SerializeField] private Image _image;

    [Tooltip("まぶたのマテリアル（シェーダーはRaceIntro/Blink）")]
    [SerializeField] private Material _material;

    // アセットのマテリアルを書き換えないように、複製して使う。
    private Material _materialInstance;

    private void Awake()
    {
        if (_image != null && _material != null)
        {
            _materialInstance = new Material(_material);
            _image.material = _materialInstance;
        }

        SetClosed(0f);
    }

    private void OnDestroy()
    {
        if (_materialInstance != null)
        {
            Destroy(_materialInstance);
        }
    }

    // 0＝開いている（何も出さない）、1＝閉じている（真っ黒）。
    public void SetClosed(float rate)
    {
        // シーンの破棄で、先に無くなっていることがある。
        if (_canvas == null || _materialInstance == null)
        {
            return;
        }

        _materialInstance.SetFloat(CloseId, Mathf.Clamp01(rate));
        _canvas.enabled = rate > 0f;
    }
}
