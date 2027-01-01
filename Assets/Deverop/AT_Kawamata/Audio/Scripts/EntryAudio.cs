using UnityEngine;

// EntrySceneの音の窓口。BGM（SceneAudioBase）と、エントリーの流れの各場面の音。
// EntryTrackingFlow（宮田さん作）のイベント（On Entry Started / On Ready / On Triggered / On Abandoned）に、
// Inspectorで下のPlay〇〇をつなぐ（EntryTrackingFlowは変更しない）。
// ENTRY COMPLETEの文字（EntryCanvasController）と画面トランジション（ScreenTransition）は、ここで様子を見て鳴らす（どちらも変更しない）。
// ・ENTRY COMPLETEの文字が入り込んだら、エントリーコンプリートの音を鳴らす（プレイヤーが去ってやり直したときも、また鳴る）。
// ・画面トランジションが画面を覆い始めたら（シーンを移り始めたら）、遷移の音を鳴らし、BGMをフェードアウトする。
public sealed class EntryAudio : SceneAudioBase
{
    [Header("SE：演出に合わせる")]
    [Tooltip("ENTRY COMPLETEの文字が入り込んだとき")]
    [SerializeField] private string _entryCompleteSE;

    [Tooltip("画面トランジションが画面を覆い始めたとき（次のシーンへ移り始めたとき）")]
    [SerializeField] private string _sceneTransitionSE;

    [Header("SE：EntryTrackingFlowのイベントにつなぐ")]
    [Tooltip("キャリブレーションと演出を始めたとき（On Entry Started）")]
    [SerializeField] private string _entryStartedSE;

    [Tooltip("キャリブレーションに成功し、合図を待ち始めたとき（On Ready）")]
    [SerializeField] private string _readySE;

    [Tooltip("合図が来て、遷移演出を始めたとき（On Triggered）")]
    [SerializeField] private string _triggeredSE;

    [Tooltip("プレイヤーが去って最初に戻ったとき（On Abandoned）")]
    [SerializeField] private string _abandonedSE;

    private EntryCanvasController _canvasController;
    private ScreenTransition _screenTransition;
    private bool _wasTextArrived;
    private bool _hasStartedSceneTransition;

    protected override void Awake()
    {
        base.Awake();
        _canvasController = FindAnyObjectByType<EntryCanvasController>();
    }

    private void Update()
    {
        UpdateEntryComplete();
        UpdateSceneTransition();
    }

    private void UpdateEntryComplete()
    {
        if (_canvasController == null)
        {
            return;
        }

        bool isTextArrived = _canvasController.IsTextArrived;
        if (isTextArrived && !_wasTextArrived)
        {
            PlaySE(_entryCompleteSE);
        }

        _wasTextArrived = isTextArrived;
    }

    // シーンを移るのは1回だけなので、覆い始めたのを見たら後は見ない。
    private void UpdateSceneTransition()
    {
        if (_hasStartedSceneTransition)
        {
            return;
        }

        // EntryTrackingFlowが実行時に作ることもあるので、見つかるまで探す。
        if (_screenTransition == null)
        {
            _screenTransition = FindSceneTransition();
            if (_screenTransition == null)
            {
                return;
            }
        }

        if (_screenTransition.State == ScreenTransition.TransitionState.Covering)
        {
            _hasStartedSceneTransition = true;
            PlaySE(_sceneTransitionSE);
            StopBGM();
        }
    }

    // 前のシーンから明けている途中のもの（DontDestroyOnLoadで残っている）と取り違えないように、このシーンのものを探す。
    private ScreenTransition FindSceneTransition()
    {
        foreach (ScreenTransition transition in FindObjectsByType<ScreenTransition>(FindObjectsSortMode.None))
        {
            if (transition.gameObject.scene == gameObject.scene)
            {
                return transition;
            }
        }

        return null;
    }

    public void PlayEntryStarted()
    {
        PlaySE(_entryStartedSE);
    }

    public void PlayReady()
    {
        PlaySE(_readySE);
    }

    public void PlayTriggered()
    {
        PlaySE(_triggeredSE);
    }

    public void PlayAbandoned()
    {
        PlaySE(_abandonedSE);
    }
}
