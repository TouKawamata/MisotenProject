using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using VContainer.Unity;

// RaceManagerのCountdownChangedを購読し、3, 2, 1, GO! を表示する。
// Countdown Imageが設定されていれば画像の演出で、なければテキストだけの簡易表示で出す（演出を入れていないシーン用）。
// Initialize/DisposeはGameLifetimeScope（VContainer）から呼び出される。
public class CountdownUI : MonoBehaviour, IInitializable, IDisposable
{
    [SerializeField] private RaceManager _raceManager;

    [Tooltip("画像で出すカウントダウン。設定するとCountdown Textは使わない")]
    [SerializeField] private CountdownImageView _countdownImage;

    [Header("テキストの簡易表示（Countdown Imageが未設定のとき）")]
    [SerializeField] private TMP_Text _countdownText;

    [Tooltip("GOを表示し続ける秒数")]
    [SerializeField] private float _goDisplayDuration = 1f;

    private CancellationTokenSource _cancellationTokenSource;
    private bool _isShowingResumeCount;

    public void Initialize()
    {
        if (_raceManager == null || (_countdownImage == null && _countdownText == null))
        {
            Debug.LogError("CountdownUI: RaceManager か、Countdown Image / Countdown Text が未設定です", this);
            return;
        }

        _cancellationTokenSource = new CancellationTokenSource();
        Hide();
        _raceManager.CountdownChanged += OnCountdownChanged;
    }

    public void Dispose()
    {
        if (_raceManager != null)
        {
            _raceManager.CountdownChanged -= OnCountdownChanged;
        }

        if (_cancellationTokenSource == null)
        {
            return;
        }

        _cancellationTokenSource.Cancel();
        _cancellationTokenSource.Dispose();
        _cancellationTokenSource = null;
    }

    private void Update()
    {
        // 再開のカウントダウンが途中で中止されたら（ポーズ画面が開き直されたとき）、数字を残さずすぐ消す。
        if (_isShowingResumeCount && !_raceManager.IsResumeCountdownRunning)
        {
            _isShowingResumeCount = false;
            Hide();
        }
    }

    private void OnCountdownChanged(int count)
    {
        // GOはこの直後にゲームの時間が動き出すので、再開のときも通常の時間で動かす。
        _isShowingResumeCount = count > 0 && _raceManager.IsResumeCountdownRunning;

        if (_countdownImage != null)
        {
            _countdownImage.Play(count, _isShowingResumeCount);
            return;
        }

        ShowText(count);
    }

    private void Hide()
    {
        if (_countdownImage != null)
        {
            _countdownImage.Hide();
            return;
        }

        _countdownText.gameObject.SetActive(false);
    }

    private void ShowText(int count)
    {
        _countdownText.gameObject.SetActive(true);

        if (count > 0)
        {
            _countdownText.text = count.ToString();
            return;
        }

        _countdownText.text = "GO!";
        HideTextAfterDelayAsync(_cancellationTokenSource.Token).Forget();
    }

    private async UniTaskVoid HideTextAfterDelayAsync(CancellationToken token)
    {
        bool isCanceled = await UniTask.Delay(TimeSpan.FromSeconds(_goDisplayDuration), cancellationToken: token).SuppressCancellationThrow();
        if (isCanceled)
        {
            return;
        }

        _countdownText.gameObject.SetActive(false);
    }
}
