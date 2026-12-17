using UnityEngine;

// EntrySceneの音の窓口。BGM（SceneAudioBase）と、エントリーの流れの各場面の音。
// EntryTrackingFlow（宮田さん作）のイベント（On Entry Started / On Ready / On Triggered / On Abandoned）に、
// Inspectorで下のPlay〇〇をつなぐ（EntryTrackingFlowは変更しない）。
// BGMは、画面トランジション（ScreenTransition）が画面を覆い始めたらフェードアウトする。
public sealed class EntryAudio : SceneAudioBase
{
    [Header("SE")]
    [Tooltip("キャリブレーションと演出を始めたとき（On Entry Started）")]
    [SerializeField] private string _entryStartedSE;

    [Tooltip("キャリブレーションに成功し、合図を待ち始めたとき（On Ready）")]
    [SerializeField] private string _readySE;

    [Tooltip("合図が来て、遷移演出を始めたとき（On Triggered）")]
    [SerializeField] private string _triggeredSE;

    [Tooltip("プレイヤーが去って最初に戻ったとき（On Abandoned）")]
    [SerializeField] private string _abandonedSE;

    private ScreenTransition _screenTransition;

    protected override void Awake()
    {
        base.Awake();
        _screenTransition = FindAnyObjectByType<ScreenTransition>();
    }

    private void Update()
    {
        if (_screenTransition != null && _screenTransition.State == ScreenTransition.TransitionState.Covering)
        {
            StopBGM();
            _screenTransition = null;
        }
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
