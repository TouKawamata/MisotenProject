using UnityEngine;

// TitleSceneの音の窓口。BGM（SceneAudioBase）と、Enterで次のシーンへ移るときの決定音。
// AudioManagerのプレハブは、このシーンにだけ置く（SceneAudioBaseの説明を参照）。
public sealed class TitleAudio : SceneAudioBase
{
    [Header("シーン")]
    [Tooltip("Enterで次のシーンを読み込むEnterKeySceneLoader")]
    [SerializeField] private EnterKeySceneLoader _sceneLoader;

    [Header("SE")]
    [Tooltip("決定（Enterで次のシーンへ移るとき）")]
    [SerializeField] private string _decideSE;

    protected override void Awake()
    {
        base.Awake();
        if (_sceneLoader != null)
        {
            _sceneLoader.Loading += OnLoading;
        }
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();

        if (_sceneLoader != null)
        {
            _sceneLoader.Loading -= OnLoading;
        }
    }

    private void OnLoading()
    {
        PlaySE(_decideSE);
        StopBGM(_sceneLoader.LoadDelay);
    }
}
