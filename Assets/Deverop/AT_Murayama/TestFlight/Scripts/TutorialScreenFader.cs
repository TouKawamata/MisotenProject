using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace AT_Murayama.TestFlight
{
    // チュートリアルの暗転（画面全体を単色で覆う）。時間は実時間（TutorialRealtime。1フレームの上限付き）で進めるので、Time.timeScale = 0 の間も動く。
    // UIはAwakeで自分の子に作る（シーンに置くのはこのコンポーネントだけでよい）。
    // 描画順は、ポーズメニュー（200）より手前・トラッキングの見失い警告（1000）と画面トランジション（1100）より奥にする（暗転中も警告は見えるように）。
    public sealed class TutorialScreenFader : MonoBehaviour
    {
        [Tooltip("Canvasの描画順（大きいほど手前）")]
        [SerializeField] private int _sortingOrder = 950;

        [Tooltip("暗転の色")]
        [SerializeField] private Color _color = Color.black;

        private CanvasGroup _group;

        // 今の覆い具合（0＝見えない～1＝覆い切った）。
        public float Alpha => _group != null ? _group.alpha : 0f;

        private void Awake()
        {
            EnsureBuilt();
            SetAlpha(0f);
        }

        public void SetAlpha(float alpha)
        {
            EnsureBuilt();
            _group.alpha = Mathf.Clamp01(alpha);
        }

        // 今の覆い具合から target まで、duration 秒（実時間）かけて変える。
        public async UniTask FadeAsync(float target, float duration, CancellationToken token)
        {
            EnsureBuilt();
            float from = _group.alpha;
            if (duration <= 0f)
            {
                SetAlpha(target);
                return;
            }

            float elapsed = 0f;
            while (elapsed < duration)
            {
                await UniTask.Yield(PlayerLoopTiming.Update, token);
                elapsed += TutorialRealtime.DeltaTime;
                SetAlpha(Mathf.Lerp(from, target, elapsed / duration));
            }

            SetAlpha(target);
        }

        private void EnsureBuilt()
        {
            if (_group != null)
            {
                return;
            }

            GameObject canvasObject = new GameObject("TutorialFader_Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
            canvasObject.transform.SetParent(transform, false);

            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = _sortingOrder;

            _group = canvasObject.GetComponent<CanvasGroup>();
            _group.interactable = false;
            _group.blocksRaycasts = false;

            GameObject imageObject = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            imageObject.transform.SetParent(canvasObject.transform, false);
            RectTransform rect = (RectTransform)imageObject.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            Image image = imageObject.GetComponent<Image>();
            image.color = _color;
            image.raycastTarget = false;
        }
    }
}
