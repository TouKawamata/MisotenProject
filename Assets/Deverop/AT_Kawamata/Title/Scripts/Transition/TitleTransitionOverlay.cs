using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// タイトルから次のシーンへ黒い幕を持ち越し、明けたら描画用の資源ごと片付ける。
public sealed class TitleTransitionOverlay : MonoBehaviour
{
    [System.Serializable]
    public sealed class Settings
    {
        [Tooltip("画面を覆うCanvasの描画順")]
        [SerializeField, Range(-32768, 32767)] private int _sortingOrder = 1100;

        [Tooltip("読み込み後に黒を保つ秒数")]
        [SerializeField, Min(0f)] private float _revealDelay = 0.2f;

        [Tooltip("黒から明ける秒数")]
        [SerializeField, Min(0f)] private float _revealDuration = 0.5f;

        [Tooltip("長いフレームでも一度に進めるのはこの秒数まで")]
        [SerializeField, Min(0.001f)] private float _maxDeltaTime = 0.05f;

        public TitleTransitionOverlay Create(Shader shader, MonoBehaviour owner)
        {
            var root = new GameObject("Title Transition", typeof(Canvas), typeof(GraphicRaycaster));
            DontDestroyOnLoad(root);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = _sortingOrder;

            var overlay = root.AddComponent<TitleTransitionOverlay>();
            overlay._delay = _revealDelay;
            overlay._duration = _revealDuration;
            overlay._step = Mathf.Max(0.001f, _maxDeltaTime);
            overlay._cover = overlay.AddImage("Black");
            overlay._cover.raycastTarget = true;
            overlay.SetBlack(0f);

            if (shader != null && shader.isSupported)
                overlay.Material = new Material(shader);
            else
                Debug.LogWarning($"{owner.GetType().Name} のシェーダーが未設定または非対応のため、黒へフェードします。", owner);

            return overlay;
        }
    }

    private static readonly int AspectId = Shader.PropertyToID("_Aspect");
    private static readonly int ElapsedId = Shader.PropertyToID("_Elapsed");

    private RawImage _cover;
    private Texture2D _capture;
    private float _delay;
    private float _duration;
    private float _step;

    public Material Material { get; private set; }
    private float Delta => Mathf.Min(Time.unscaledDeltaTime, _step);

    public RawImage AddImage(string label, Vector2 position, Vector2 size)
    {
        var image = new GameObject(label, typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
        var rect = image.rectTransform;
        rect.SetParent(transform, false);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        image.raycastTarget = false;
        if (_cover != null) _cover.transform.SetAsLastSibling();
        return image;
    }

    public RawImage AddImage(string label)
    {
        var image = AddImage(label, Vector2.zero, Vector2.zero);
        image.rectTransform.anchorMin = Vector2.zero;
        image.rectTransform.anchorMax = Vector2.one;
        return image;
    }

    public void AddEffect(Texture2D capture = null)
    {
        _capture = capture;
        var image = AddImage("Effect");
        image.texture = capture;
        image.material = Material;
    }

    public void SetBlack(float alpha)
    {
        _cover.color = new Color(0f, 0f, 0f, Mathf.Clamp01(alpha));
    }

    public static float Progress(float time, float seconds)
    {
        if (seconds <= 0f) return time >= 0f ? 1f : 0f;
        return Mathf.SmoothStep(0f, 1f, time / seconds);
    }

    // 描画処理を渡さなかった場合も、音に合わせて同じ秒数で暗転する。
    public IEnumerator Close(float seconds, System.Action<float> draw = null)
    {
        for (float time = 0f; time < seconds; time += Delta)
        {
            if (draw == null)
            {
                SetBlack(Progress(time, seconds));
            }
            else
            {
                Material.SetFloat(AspectId, (float)Screen.width / Mathf.Max(1, Screen.height));
                Material.SetFloat(ElapsedId, time);
                draw(time);
            }
            yield return null;
        }

        SetBlack(1f);
        foreach (Transform child in transform)
        {
            if (child != _cover.transform) child.gameObject.SetActive(false);
        }
        SceneManager.sceneLoaded += OnSceneLoaded;
        yield return null;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        StartCoroutine(Reveal());
    }

    private IEnumerator Reveal()
    {
        for (float time = 0f; time < _delay; time += Delta)
            yield return null;

        for (float time = 0f; time < _duration; time += Delta)
        {
            SetBlack(1f - Progress(time, _duration));
            yield return null;
        }

        SetBlack(0f);
        Destroy(gameObject);
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (Material != null) Destroy(Material);
        if (_capture != null) Destroy(_capture);
    }
}
