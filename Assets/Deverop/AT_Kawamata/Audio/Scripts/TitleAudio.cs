using UnityEngine;

// TitleSceneの音の窓口。BGM（SceneAudioBase）と、Enterで決定したときの決定音、切り替え演出の音。
// シーンが始まったら、前のシーンから鳴り続けているSEをすべて止める。
// AudioManagerのプレハブは、このシーンにだけ置く（SceneAudioBaseの説明を参照）。
// このGameObjectはプレハブなので、シーンのTitleSceneFlowと演出の選択は、未設定ならシーンから探す。
public sealed class TitleAudio : SceneAudioBase
{
    [Header("シーン")]
    [Tooltip("Enterで決定して次のシーンへ移るTitleSceneFlow。未設定ならシーンから探す")]
    [SerializeField] private TitleSceneFlow _titleFlow;

    [Tooltip("切り替え演出の選択。未設定ならシーンから探す")]
    [SerializeField] private TitleTransitionSelector _transition;

    [Header("SE")]
    [Tooltip("決定（Enterを押したとき）")]
    [SerializeField] private string _decideSE;

    [Header("切り替え演出の音（選ばれた演出の分だけ鳴る）")]
    [Tooltip("バイザー装着")]
    [SerializeField] private string _visorCloseSE;

    [Tooltip("中継切り替え")]
    [SerializeField] private string _signalCutSE;

    [Tooltip("演出の音を鳴らす時刻のずれ（秒）。0で演出の始まり（STARTの点滅の後）。マイナスで早める")]
    [SerializeField] private float _transitionSEOffset;

    protected override void Awake()
    {
        base.Awake();

        // リザルトから戻ったとき、ゴールの曲などの長いSEがタイトルまで鳴り続けないように、ここで全部止める。
        // （BGMは前のシーンを抜けるときに止まっている。初めて起動したときは何も鳴っていないので影響なし）
        StopAllSE();

        if (_titleFlow == null)
        {
            _titleFlow = FindAnyObjectByType<TitleSceneFlow>();
        }

        if (_transition == null)
        {
            _transition = FindAnyObjectByType<TitleTransitionSelector>();
        }

        if (_titleFlow != null)
        {
            _titleFlow.Decided += OnDecided;
        }
        else
        {
            Debug.LogWarning("TitleAudio: TitleSceneFlowが見つからないので、決定音と演出の音は鳴りません", this);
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

    // 決定音を鳴らし、点滅と演出が終わるまでにBGMを消す。演出の音は、演出が始まる時刻に合わせて予約する。
    private void OnDecided()
    {
        PlaySE(_decideSE);
        StopBGM(_titleFlow.TransitionDuration);
        PlayTransitionSE();
    }

    private void PlayTransitionSE()
    {
        TitleTransitionEffect effect = _transition != null ? _transition.Selected : null;
        if (effect == null)
        {
            return;
        }

        string clipName = effect switch
        {
            TitleVisorCloseTransition => _visorCloseSE,
            TitleSignalCutTransition => _signalCutSE,
            _ => null
        };

        // 決定から演出が始まるまでの秒数は、STARTの点滅の分（全体の秒数から演出の秒数を引いた分）。
        float startDelay = _titleFlow.TransitionDuration - effect.Duration;
        PlaySE(clipName, Mathf.Max(0f, startDelay + _transitionSEOffset));
    }
}
