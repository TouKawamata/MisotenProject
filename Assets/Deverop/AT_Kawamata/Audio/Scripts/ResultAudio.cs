using System.Collections;
using UnityEngine;

// ResultSceneの音の窓口。BGM（SceneAudioBase）と、タイムランク別の観客の音、Enterでタイトルへ戻るときの決定音。
// ResultPresentationもEnterKeySceneLoader経由で戻るので、Loaderのイベントだけ見ればよい。
// タイムランク（S・A・B）はResultViewの秒数の基準で決まる（基準はResultViewのInspectorで変える）。
public sealed class ResultAudio : SceneAudioBase
{
    [Header("シーン")]
    [Tooltip("次のシーンを読み込むEnterKeySceneLoader（ResultPresentationが使っているもの）")]
    [SerializeField] private EnterKeySceneLoader _sceneLoader;

    [Tooltip("タイムランクを読むResultView。未設定ならシーン内から探す")]
    [SerializeField] private ResultView _resultView;

    [Header("SE")]
    [Tooltip("決定（Enterでタイトルへ戻るとき）")]
    [SerializeField] private string _decideSE;

    [Header("SE：観客（タイムランク別）")]
    [Tooltip("タイムランクSのときの観客の音")]
    [SerializeField] private string _crowdSRankSE;

    [Tooltip("タイムランクAのときの観客の音")]
    [SerializeField] private string _crowdARankSE;

    [Tooltip("タイムランクBのときの観客の音")]
    [SerializeField] private string _crowdBRankSE;

    [Tooltip("シーンが始まってから観客の音を鳴らすまでの秒数（結果が出てくるのに合わせる）")]
    [Min(0f)]
    [SerializeField] private float _crowdDelay = 0.3f;

    // 鳴らした観客の音（シーンを抜けるときに止める）
    private string _playingCrowdSE;

    protected override void Awake()
    {
        base.Awake();
        if (_sceneLoader != null)
        {
            _sceneLoader.Loading += OnLoading;
        }

        if (_resultView == null)
        {
            _resultView = FindAnyObjectByType<ResultView>();
        }
    }

    protected override void Start()
    {
        base.Start();
        StartCoroutine(PlayCrowdAfterDelay());
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();

        // AudioManagerは次のシーンにも残るので、長い観客の音がタイトルまで続かないよう止める。
        StopSE(_playingCrowdSE);

        if (_sceneLoader != null)
        {
            _sceneLoader.Loading -= OnLoading;
        }
    }

    private IEnumerator PlayCrowdAfterDelay()
    {
        if (_crowdDelay > 0f)
        {
            yield return new WaitForSecondsRealtime(_crowdDelay);
        }

        // 結果が無いとき（ResultSceneを直接再生したときなど）は鳴らさない。
        _playingCrowdSE = GetCrowdSE(_resultView != null ? _resultView.TimeRank : ETimeRank.None);
        PlaySE(_playingCrowdSE);
    }

    private string GetCrowdSE(ETimeRank rank)
    {
        switch (rank)
        {
            case ETimeRank.S:
                return _crowdSRankSE;
            case ETimeRank.A:
                return _crowdARankSE;
            case ETimeRank.B:
                return _crowdBRankSE;
            default:
                return null;
        }
    }

    private void OnLoading()
    {
        PlaySE(_decideSE);
        StopBGM(_sceneLoader.LoadDelay);
    }
}
