using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AT_Murayama.TestFlight
{
    // チュートリアルの説明を画面上部に出すUI。
    //  ・細かい説明：区間の最初に1回だけ出す、大きめのパネル
    //  ・簡単な説明：細かい説明の後（やり直しのときはここから）に出し、走っている間も出し続ける、小さめのパネル
    // UIはAwakeで自分の子に作る。表示の切り替えは実時間（TutorialRealtime。1フレームの上限付き）でフェードするので、Time.timeScale = 0 の間も動く。
    // 文字を変えるのは表示を切り替えたときだけで、Updateではフェードの値を動かすだけ（メモリを確保しない）。
    public sealed class TutorialInstructionUI : MonoBehaviour
    {
        [Header("見た目")]
        [Tooltip("日本語が入ったフォント。未設定ならTextMeshProの既定のフォント")]
        [SerializeField] private TMP_FontAsset _font;

        [Tooltip("Canvasの描画順（大きいほど手前）。ポーズメニュー（200）より奥にする")]
        [SerializeField] private int _sortingOrder = 150;

        [SerializeField] private Color _panelColor = new Color(0.02f, 0.05f, 0.12f, 0.82f);
        [SerializeField] private Color _accentColor = new Color(0.25f, 0.85f, 1f, 1f);
        [SerializeField] private Color _textColor = Color.white;

        [Header("配置（1920x1080基準）")]
        [SerializeField] private float _topMargin = 40f;
        [SerializeField] private float _panelWidth = 1500f;
        [SerializeField] private float _detailedPanelHeight = 260f;
        [SerializeField] private float _shortPanelHeight = 110f;
        [SerializeField] private float _detailedFontSize = 44f;
        [SerializeField] private float _shortFontSize = 42f;

        [Header("フェード")]
        [Tooltip("表示を切り替えるときのフェードの秒数（実時間）")]
        [SerializeField, Min(0f)] private float _fadeDuration = 0.25f;

        private CanvasGroup _detailedGroup;
        private CanvasGroup _shortGroup;
        private TMP_Text _detailedText;
        private TMP_Text _shortText;
        private float _detailedTarget;
        private float _shortTarget;

        // 日本語のフォント（ほかのチュートリアルUIを実行中に作るときに、同じフォントを使う）。
        public TMP_FontAsset Font => _font;

        public bool IsDetailedVisible => _detailedTarget > 0f;

        public bool IsShortVisible => _shortTarget > 0f;

        private void Awake()
        {
            EnsureBuilt();
            HideAll(true);
        }

        private void Update()
        {
            float step = _fadeDuration > 0f ? TutorialRealtime.DeltaTime / _fadeDuration : 1f;
            _detailedGroup.alpha = Mathf.MoveTowards(_detailedGroup.alpha, _detailedTarget, step);
            _shortGroup.alpha = Mathf.MoveTowards(_shortGroup.alpha, _shortTarget, step);
        }

        // 細かい説明を出す（簡単な説明は隠す）。
        public void ShowDetailed(string text)
        {
            EnsureBuilt();
            _detailedText.text = text ?? string.Empty;
            _detailedTarget = 1f;
            _shortTarget = 0f;
        }

        // 簡単な説明を出す（細かい説明は隠す）。
        public void ShowShort(string text)
        {
            EnsureBuilt();
            _shortText.text = text ?? string.Empty;
            _detailedTarget = 0f;
            _shortTarget = string.IsNullOrEmpty(text) ? 0f : 1f;
        }

        public void HideAll(bool immediate = false)
        {
            EnsureBuilt();
            _detailedTarget = 0f;
            _shortTarget = 0f;
            if (immediate)
            {
                _detailedGroup.alpha = 0f;
                _shortGroup.alpha = 0f;
            }
        }

        private void EnsureBuilt()
        {
            if (_detailedGroup != null)
            {
                return;
            }

            GameObject canvasObject = new GameObject("TutorialInstruction_Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);

            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = _sortingOrder;

            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            _detailedGroup = CreatePanel(canvasObject.transform, "DetailedPanel", _detailedPanelHeight, _detailedFontSize, out _detailedText);
            _shortGroup = CreatePanel(canvasObject.transform, "ShortPanel", _shortPanelHeight, _shortFontSize, out _shortText);
        }

        private CanvasGroup CreatePanel(Transform parent, string name, float height, float fontSize, out TMP_Text text)
        {
            GameObject panelObject = new GameObject(name, typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            panelObject.transform.SetParent(parent, false);
            RectTransform panelRect = (RectTransform)panelObject.transform;
            panelRect.anchorMin = new Vector2(0.5f, 1f);
            panelRect.anchorMax = new Vector2(0.5f, 1f);
            panelRect.pivot = new Vector2(0.5f, 1f);
            panelRect.anchoredPosition = new Vector2(0f, -_topMargin);
            panelRect.sizeDelta = new Vector2(_panelWidth, height);

            Image panelImage = panelObject.GetComponent<Image>();
            panelImage.color = _panelColor;
            panelImage.raycastTarget = false;

            GameObject accentObject = new GameObject("Accent", typeof(RectTransform), typeof(Image));
            accentObject.transform.SetParent(panelObject.transform, false);
            RectTransform accentRect = (RectTransform)accentObject.transform;
            accentRect.anchorMin = new Vector2(0f, 1f);
            accentRect.anchorMax = new Vector2(1f, 1f);
            accentRect.pivot = new Vector2(0.5f, 1f);
            accentRect.anchoredPosition = Vector2.zero;
            accentRect.sizeDelta = new Vector2(0f, 4f);
            Image accentImage = accentObject.GetComponent<Image>();
            accentImage.color = _accentColor;
            accentImage.raycastTarget = false;

            GameObject textObject = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            textObject.transform.SetParent(panelObject.transform, false);
            RectTransform textRect = (RectTransform)textObject.transform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(40f, 16f);
            textRect.offsetMax = new Vector2(-40f, -16f);

            TextMeshProUGUI tmp = textObject.GetComponent<TextMeshProUGUI>();
            if (_font != null)
            {
                tmp.font = _font;
            }

            tmp.fontSize = fontSize;
            tmp.color = _textColor;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.raycastTarget = false;
            text = tmp;

            CanvasGroup group = panelObject.GetComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;
            return group;
        }

#if UNITY_EDITOR
        // 追加したときに、日本語フォントを自動で入れる。チュートリアル専用のフォント（ビルダーの ④ で作る）があればそれ、無ければ共有のフォント。
        // 共有のフォントは約100文字で一杯になるため、チュートリアルの説明文で使うと、ほかのUIの文字が □ になることがある。
        private void Reset()
        {
            _font = UnityEditor.AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Deverop/AT_Murayama/TestFlight/Fonts/TF_NotoSerifJP-Bold SDF.asset");
            if (_font == null)
            {
                _font = UnityEditor.AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TeamResources/Art/Fonts/NotoSerifJP-Bold SDF.asset");
            }
        }
#endif
    }
}
