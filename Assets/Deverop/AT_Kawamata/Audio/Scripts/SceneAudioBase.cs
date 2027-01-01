using UnityEngine;

// 各シーンの音の窓口（TitleAudio・EntryAudio・GameAudio・ResultAudio）の共通部分。
// ・AudioManager（佐々木さん作）はTitleSceneにだけ置く。DontDestroyOnLoadなので、Titleから通しで遊べば全シーンで同じものが鳴る。
// ・別のシーンを直接再生したとき（開発中）だけ、Audio Manager Prefabから作る。
// ・音はAudioClipのファイル名で指定する（AudioManagerに登録したもの）。空欄の音は鳴らさない（エラーも出さない）ので、決まったものから埋めればよい。
// ・BGMはシーンをまたがない。シーンを移る前に各窓口がフェードアウトさせ、間に合わなくてもシーンを抜けるときに必ず止める。
public abstract class SceneAudioBase : MonoBehaviour
{
    [Header("AudioManager")]
    [Tooltip("このシーンを直接再生したとき、AudioManagerが無ければ作るプレハブ。Titleから来たときは使わない")]
    [SerializeField] private AudioManager _audioManagerPrefab;

    [Header("BGM")]
    [Tooltip("シーンが始まったときに流すBGM。空欄なら何も流さない")]
    [SerializeField] private string _bgmName;

    [Tooltip("BGMを切り替えるときのクロスフェードの秒数")]
    [Min(0f)]
    [SerializeField] private float _bgmFadeDuration = 1f;

    protected virtual void Awake()
    {
        EnsureAudioManager();
    }

    // BGMを流し始める時を変えるとき（GameSceneのGOからなど）は、overrideしてbase.Startを呼ばず、その時にPlaySceneBGMを呼ぶ。
    protected virtual void Start()
    {
        PlaySceneBGM();
    }

    // このシーンのBGM（Inspectorの「BGM」）を流す。fadeDurationを省くと「BGMを切り替えるときのクロスフェードの秒数」を使う。
    protected void PlaySceneBGM(float? fadeDuration = null)
    {
        PlayBGM(_bgmName, fadeDuration ?? _bgmFadeDuration);
    }

    // ポーズメニューからの移動など、フェードアウトせずにシーンを抜けたときも、次のシーンにBGMを残さない。
    protected virtual void OnDestroy()
    {
        StopBGM(0f);
    }

    private void EnsureAudioManager()
    {
        // TitleSceneでは、シーンに置いたAudioManagerのAwakeがまだのこともあるので、Instanceだけでなくシーンも探す。
        if (AudioManager.Instance != null || FindAnyObjectByType<AudioManager>() != null)
        {
            return;
        }

        if (_audioManagerPrefab == null)
        {
            Debug.LogWarning($"{GetType().Name}: AudioManagerが無く、Audio Manager Prefabも未設定なので、音は鳴りません", this);
            return;
        }

        Instantiate(_audioManagerPrefab);
    }

    protected static void PlaySE(string clipName)
    {
        if (string.IsNullOrEmpty(clipName) || AudioManager.Instance == null)
        {
            return;
        }

        AudioManager.Instance.PlaySE(clipName);
    }

    // delay秒後に鳴らす（演出の始まりに合わせるときなど）。
    protected static void PlaySE(string clipName, float delay)
    {
        if (string.IsNullOrEmpty(clipName) || AudioManager.Instance == null)
        {
            return;
        }

        AudioManager.Instance.PlaySE(clipName, delay: delay);
    }

    // 指定位置で鳴らす（3D。離れるほど小さくなる）。
    protected static void PlaySE3D(string clipName, Vector3 position)
    {
        if (string.IsNullOrEmpty(clipName) || AudioManager.Instance == null)
        {
            return;
        }

        AudioManager.Instance.PlaySE3D(clipName, position);
    }

    // 止めるまで繰り返し鳴らす（StopSEで止める）。
    protected static void PlayLoopSE(string clipName)
    {
        if (string.IsNullOrEmpty(clipName) || AudioManager.Instance == null)
        {
            return;
        }

        AudioManager.Instance.PlaySE(clipName, loop: true);
    }

    protected static void StopSE(string clipName)
    {
        if (string.IsNullOrEmpty(clipName) || AudioManager.Instance == null)
        {
            return;
        }

        AudioManager.Instance.StopSE(clipName);
    }

    // 鳴っているSEをすべて止める（前のシーンから鳴り続けているものも）。
    protected static void StopAllSE()
    {
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.StopAllSE();
        }
    }

    // 空欄なら何もしない。
    protected void PlayBGM(string clipName)
    {
        PlayBGM(clipName, _bgmFadeDuration);
    }

    // fadeDuration秒でクロスフェードして流す。0ならすぐ切り替える。空欄なら何もしない。
    protected static void PlayBGM(string clipName, float fadeDuration)
    {
        if (string.IsNullOrEmpty(clipName) || AudioManager.Instance == null)
        {
            return;
        }

        AudioManager.Instance.PlayBGM(clipName, fadeDuration);
    }

    protected void StopBGM()
    {
        StopBGM(_bgmFadeDuration);
    }

    // シーンを移るまでの秒数が決まっているときは、その秒数でフェードアウトさせる。0なら即停止。
    protected static void StopBGM(float fadeDuration)
    {
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.StopBGM(fadeDuration);
        }
    }
}
