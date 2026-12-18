using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using TMPro;

// Enterキーでタイトルの文字を点滅させた後、
// フェードアウトして次のシーンへ遷移する。
public class TitleSceneFlow : MonoBehaviour
{
    [Header("シーン遷移設定")]
    [Tooltip("Enterで読み込むシーンの名前")]
    [SerializeField] private string _nextSceneName = SceneNames.Title;

    [Header("スタート文字の点滅設定")]
    [Tooltip("点滅させるTextMeshProのラベル")]
    [SerializeField] private TMP_Text _startLabel;

    [Tooltip("点滅回数")]
    [SerializeField] private int _blinkCount = 3;

    [Tooltip("1回の点滅にかける時間（秒）")]
    [SerializeField] private float _blinkInterval = 0.15f;

    [Header("切り替え演出")]
    [Tooltip("決定後の演出。未設定なら黒へのフェード")]
    [SerializeField] private TitleTransitionEffect _transitionEffect;

    [Header("フェード設定")]
    [Tooltip("フェードアウト用のCanvasGroup")]
    [SerializeField] private CanvasGroup _fadeCanvasGroup;

    [Tooltip("フェードアウトにかける時間（秒）")]
    [SerializeField] private float _fadeDuration = 1.0f;

    private bool _isLoading;

    // 次のシーンを読み込む直前のイベント
    public event System.Action Loading;

    // Enterで決定した瞬間のイベント（決定音・BGMのフェードアウト・待機中の明滅を止めるなど）。
    // このあとTransitionDuration秒で次のシーンを読み込む。
    public event System.Action Decided;

    public string NextSceneName => _nextSceneName;

    // 決定してから次のシーンを読み込むまでの秒数（点滅＋フェードアウト）
    public float TransitionDuration =>
        Mathf.Max(0, _blinkCount) * Mathf.Max(0f, _blinkInterval) * 2f +
        (_transitionEffect != null ? _transitionEffect.Duration : Mathf.Max(0f, _fadeDuration));

    private void Start()
    {
        // フェード初期化
        if (_fadeCanvasGroup != null)
        {
            _fadeCanvasGroup.alpha = 0f;
            _fadeCanvasGroup.blocksRaycasts = false;
            _fadeCanvasGroup.interactable = false;
        }

        // スタート文字を表示状態にする
        if (_startLabel != null)
        {
            _startLabel.enabled = true;
        }
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;

        if (keyboard == null)
        {
            return;
        }

        if (keyboard.enterKey.wasPressedThisFrame ||
            keyboard.numpadEnterKey.wasPressedThisFrame)
        {
            LoadNext();
        }
    }

    // UIのButtonのOnClickからも呼べる
    public void LoadNext()
    {
        // 二重入力防止
        if (_isLoading)
        {
            return;
        }

        // シーン存在確認
        if (!Application.CanStreamedLevelBeLoaded(_nextSceneName))
        {
            Debug.LogError(
                $"TitleSceneFlow: シーン '{_nextSceneName}' がBuild ProfilesのScene Listにありません",
                this
            );
            return;
        }

        _isLoading = true;

        // ポーズ解除
        Time.timeScale = 1f;

        if (_transitionEffect != null)
        {
            _transitionEffect.Prepare();
        }

        Decided?.Invoke();

        // 点滅 → フェードアウト → シーン遷移
        StartCoroutine(TransitionSequence());
    }

    private IEnumerator TransitionSequence()
    {
        // ① スタート文字の点滅
        yield return StartCoroutine(BlinkStartLabel());

        // ② フェードアウト
        if (_transitionEffect != null)
        {
            yield return StartCoroutine(_transitionEffect.Play());
        }
        else
        {
            yield return StartCoroutine(FadeOut());
        }

        // ③ シーン遷移
        Loading?.Invoke();

        SceneManager.LoadScene(_nextSceneName);
    }

    // スタート文字を点滅させる
    private IEnumerator BlinkStartLabel()
    {
        if (_startLabel == null)
        {
            yield break;
        }

        int count = Mathf.Max(0, _blinkCount);
        float interval = Mathf.Max(0f, _blinkInterval);

        for (int i = 0; i < count; i++)
        {
            // 非表示
            _startLabel.enabled = false;

            yield return new WaitForSecondsRealtime(interval);

            // 表示
            _startLabel.enabled = true;

            yield return new WaitForSecondsRealtime(interval);
        }

        // 点滅終了後は表示状態にする
        _startLabel.enabled = true;
    }

    // フェードアウト処理
    private IEnumerator FadeOut()
    {
        if (_fadeCanvasGroup == null)
        {
            Debug.LogWarning(
                "TitleSceneFlow: Fade Canvas Groupが設定されていません",
                this
            );

            yield break;
        }

        // フェード中のUI操作を防止
        _fadeCanvasGroup.blocksRaycasts = true;

        float elapsedTime = 0f;
        float duration = Mathf.Max(0f, _fadeDuration);

        while (elapsedTime < duration)
        {
            elapsedTime += Time.unscaledDeltaTime;

            _fadeCanvasGroup.alpha =
                Mathf.Clamp01(elapsedTime / duration);

            yield return null;
        }

        // 完全に黒くする
        _fadeCanvasGroup.alpha = 1f;
    }
}