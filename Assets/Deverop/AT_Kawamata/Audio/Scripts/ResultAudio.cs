using UnityEngine;

// ResultSceneの音の窓口。BGM（SceneAudioBase）と、Enterでタイトルへ戻るときの決定音。
// ResultPresentationもEnterKeySceneLoader経由で戻るので、Loaderのイベントだけ見ればよい。
public sealed class ResultAudio : SceneAudioBase
{
    [Header("シーン")]
    [Tooltip("次のシーンを読み込むEnterKeySceneLoader（ResultPresentationが使っているもの）")]
    [SerializeField] private EnterKeySceneLoader _sceneLoader;

    [Header("SE")]
    [Tooltip("決定（Enterでタイトルへ戻るとき）")]
    [SerializeField] private string _decideSE;

    protected override void Awake()
    {
        base.Awake();
        if (_sceneLoader != null)
        {
            _sceneLoader.Loading += OnLoading;
        }
    }

    private void OnDestroy()
    {
        if (_sceneLoader != null)
        {
            _sceneLoader.Loading -= OnLoading;
        }
    }

    private void OnLoading()
    {
        PlaySE(_decideSE);
    }
}
