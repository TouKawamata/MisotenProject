using UnityEngine;

// TitleSceneの音の窓口。BGM（SceneAudioBase）と、Enterで決定したときの決定音。
// AudioManagerのプレハブは、このシーンにだけ置く（SceneAudioBaseの説明を参照）。
public sealed class TitleAudio : SceneAudioBase
{
    [Header("シーン")]
    [Tooltip("Enterで決定して次のシーンへ移るTitleSceneFlow")]
    [SerializeField] private TitleSceneFlow _titleFlow;

    [Header("SE")]
    [Tooltip("決定（Enterを押したとき）")]
    [SerializeField] private string _decideSE;

    protected override void Awake()
    {
        base.Awake();
        if (_titleFlow != null)
        {
            _titleFlow.Decided += OnDecided;
        }
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();

        if (_titleFlow != null)
        {
            _titleFlow.Decided -= OnDecided;
        }
    }

    // 決定音を鳴らし、点滅とフェードアウトが終わるまでにBGMを消す。
    private void OnDecided()
    {
        PlaySE(_decideSE);
        StopBGM(_titleFlow.TransitionDuration);
    }
}
