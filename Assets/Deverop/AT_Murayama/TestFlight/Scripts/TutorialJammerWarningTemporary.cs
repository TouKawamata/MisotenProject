using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AT_Murayama.TestFlight
{
    // 仮の妨害弾の警告（正式な警告UIができるまでのつなぎ。チーム確認 T5）。
    //  ・プレイヤーを狙う妨害弾が撃たれたら、画面上部（説明のパネルの下）に赤い警告を点滅させる
    //  ・弾が届いたら消す（届かずに消えた弾のために、一定時間で自動で消す。すぐ防いでも見えるように、最短の表示時間がある）
    //  ・細かい説明の間は、見本として「ここに警告が出ます」を強調表示する（実時間で点滅・拡大縮小）
    // UIは最初に使うときに自分の子に作る（実行中に付けられたとき、フォントを渡してから作れるように）。
    // Update では値を動かすだけで、文字は表示の種類が変わったときだけ入れ替える（メモリを確保しない）。
    public sealed class TutorialJammerWarningTemporary : TutorialJammerWarningBase
    {
        private enum EMode
        {
            None,
            Incoming,
            Highlight
        }

        [Header("文言")]
        [SerializeField] private string _incomingText = "！ 後ろから妨害弾 ！　シールドで防ごう";
        [SerializeField] private string _highlightText = "妨害弾が飛んでくると、ここに警告が出ます";

        [Header("見た目")]
        [Tooltip("日本語が入ったフォント。未設定なら、進行役の説明UIと同じフォントを使う")]
        [SerializeField] private TMP_FontAsset _font;

        [Tooltip("Canvasの描画順（大きいほど手前）。説明UI（150）より手前、ポーズメニュー（200）より奥にする")]
        [SerializeField] private int _sortingOrder = 155;

        [SerializeField] private Color _panelColor = new Color(0.55f, 0.03f, 0.05f, 0.9f);
        [SerializeField] private Color _accentColor = new Color(1f, 0.85f, 0.2f, 1f);
        [SerializeField] private Color _textColor = Color.white;

        [Header("配置（1920x1080基準。細かい説明のパネルの下）")]
        [SerializeField] private float _topOffset = 320f;
        [SerializeField] private Vector2 _panelSize = new Vector2(1000f, 96f);
        [SerializeField] private float _fontSize = 44f;

        [Header("動き")]
        [Tooltip("点滅の速さ（1秒あたりの回数）")]
        [SerializeField, Min(0f)] private float _blinkFrequency = 4f;

        [Tooltip("点滅で一番薄いときの濃さ")]
        [SerializeField, Range(0f, 1f)] private float _blinkMinAlpha = 0.45f;

        [Tooltip("強調表示のときの拡大の大きさ（1.06なら6%大きくなる）")]
        [SerializeField, Min(1f)] private float _highlightPulseScale = 1.06f;

        [Tooltip("出す・消すときのフェードの秒数（実時間）")]
        [SerializeField, Min(0f)] private float _fadeDuration = 0.1f;

        [Tooltip("警告を出したら、最短でこの秒数は出す（すぐ防いだときも見えるように）")]
        [SerializeField, Min(0f)] private float _minVisibleDuration = 0.8f;

        [Tooltip("弾が届かずに消えたとき用に、最後に警告を出してからこの秒数で自動で消す（撃つ前の予告の秒数＋妨害弾が届くまでより長くする）")]
        [SerializeField, Min(0.1f)] private float _maxIncomingDuration = 5f;

        [Header("音（任意）")]
        [Tooltip("警告を出すときに鳴らす音。未設定なら鳴らさない")]
        [SerializeField] private AudioClip _incomingSound;

        private CanvasGroup _group;
        private RectTransform _panelRect;
        private TMP_Text _text;
        private AudioSource _audioSource;
        private EMode _shownMode = EMode.None;
        private int _incomingCount;
        private float _incomingTimer;
        private float _minVisibleTimer;
        private bool _highlighted;
        private float _visibility;
        private float _blinkPhase;

        public bool IsShowing => _visibility > 0f;

        // 実行中に付けたとき用：フォントが未設定なら入れる（UIを作る前に呼ぶ）。
        public void SetFontIfMissing(TMP_FontAsset font)
        {
            if (_font == null && font != null)
            {
                _font = font;
                if (_text != null)
                {
                    _text.font = font;
                }
            }
        }

        public override void NotifyIncoming(Transform shooter)
        {
            EnsureBuilt();
            _incomingCount++;
            _incomingTimer = _maxIncomingDuration;
            _minVisibleTimer = _minVisibleDuration;
            if (_incomingSound != null)
            {
                if (_audioSource == null)
                {
                    _audioSource = gameObject.AddComponent<AudioSource>();
                    _audioSource.playOnAwake = false;
                }

                _audioSource.PlayOneShot(_incomingSound);
            }
        }

        public override void NotifyResolved()
        {
            if (_incomingCount > 0)
            {
                _incomingCount--;
            }
        }

        public override void ClearAll()
        {
            _incomingCount = 0;
            _incomingTimer = 0f;
            _minVisibleTimer = 0f;
        }

        public override void SetTutorialHighlight(bool highlighted)
        {
            EnsureBuilt();
            _highlighted = highlighted;
        }

        private void Update()
        {
            if (_group == null)
            {
                return;
            }

            // 弾の時間は、ゲームの時間で数える（説明で止めている間は進めない）。
            float gameDelta = Time.deltaTime;
            if (_incomingCount > 0)
            {
                _incomingTimer -= gameDelta;
                if (_incomingTimer <= 0f)
                {
                    _incomingCount = 0;
                }
            }

            if (_minVisibleTimer > 0f)
            {
                _minVisibleTimer -= gameDelta;
            }

            EMode mode = _highlighted ? EMode.Highlight : (_incomingCount > 0 || _minVisibleTimer > 0f ? EMode.Incoming : EMode.None);
            if (mode != EMode.None && mode != _shownMode)
            {
                _text.text = mode == EMode.Highlight ? _highlightText : _incomingText;
                _blinkPhase = 0f;
            }

            if (mode != EMode.None)
            {
                _shownMode = mode;
            }

            // 見た目は実時間で動かす（強調表示は時間が止まっている間に出すため）。
            float realDelta = TutorialRealtime.DeltaTime;
            float target = mode != EMode.None ? 1f : 0f;
            _visibility = _fadeDuration > 0f ? Mathf.MoveTowards(_visibility, target, realDelta / _fadeDuration) : target;
            _blinkPhase += realDelta * _blinkFrequency;
            if (_blinkPhase >= 1f)
            {
                _blinkPhase -= Mathf.Floor(_blinkPhase);
            }

            float wave = 0.5f + 0.5f * Mathf.Cos(_blinkPhase * Mathf.PI * 2f);
            _group.alpha = _visibility * Mathf.Lerp(_blinkMinAlpha, 1f, wave);
            float scale = _shownMode == EMode.Highlight ? Mathf.Lerp(1f, _highlightPulseScale, wave) : 1f;
            _panelRect.localScale = new Vector3(scale, scale, 1f);
        }

        private void EnsureBuilt()
        {
            if (_group != null)
            {
                return;
            }

            GameObject canvasObject = new GameObject("TutorialJammerWarning_Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);

            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = _sortingOrder;

            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            GameObject panelObject = new GameObject("WarningPanel", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            panelObject.transform.SetParent(canvasObject.transform, false);
            _panelRect = (RectTransform)panelObject.transform;
            _panelRect.anchorMin = new Vector2(0.5f, 1f);
            _panelRect.anchorMax = new Vector2(0.5f, 1f);
            _panelRect.pivot = new Vector2(0.5f, 0.5f);
            _panelRect.anchoredPosition = new Vector2(0f, -_topOffset - _panelSize.y * 0.5f);
            _panelRect.sizeDelta = _panelSize;

            Image panelImage = panelObject.GetComponent<Image>();
            panelImage.color = _panelColor;
            panelImage.raycastTarget = false;

            CreateAccent(panelObject.transform, "AccentTop", new Vector2(0.5f, 1f));
            CreateAccent(panelObject.transform, "AccentBottom", new Vector2(0.5f, 0f));

            GameObject textObject = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            textObject.transform.SetParent(panelObject.transform, false);
            RectTransform textRect = (RectTransform)textObject.transform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(24f, 8f);
            textRect.offsetMax = new Vector2(-24f, -8f);

            TextMeshProUGUI tmp = textObject.GetComponent<TextMeshProUGUI>();
            if (_font != null)
            {
                tmp.font = _font;
            }

            tmp.fontSize = _fontSize;
            tmp.color = _textColor;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.raycastTarget = false;
            _text = tmp;

            _group = panelObject.GetComponent<CanvasGroup>();
            _group.interactable = false;
            _group.blocksRaycasts = false;
            _group.alpha = 0f;
        }

        private void CreateAccent(Transform parent, string name, Vector2 pivot)
        {
            GameObject accentObject = new GameObject(name, typeof(RectTransform), typeof(Image));
            accentObject.transform.SetParent(parent, false);
            RectTransform accentRect = (RectTransform)accentObject.transform;
            accentRect.anchorMin = new Vector2(0f, pivot.y);
            accentRect.anchorMax = new Vector2(1f, pivot.y);
            accentRect.pivot = pivot;
            accentRect.anchoredPosition = Vector2.zero;
            accentRect.sizeDelta = new Vector2(0f, 5f);
            Image accentImage = accentObject.GetComponent<Image>();
            accentImage.color = _accentColor;
            accentImage.raycastTarget = false;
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
