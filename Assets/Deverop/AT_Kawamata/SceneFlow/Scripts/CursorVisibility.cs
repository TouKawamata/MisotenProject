using AT_Murayama.PauseMenu;
using UnityEngine;
using UnityEngine.SceneManagement;

// ゲームの4つのシーン（Title・Entry・Game・Result）ではマウスカーソルを消す。ポーズメニューを開いている間だけ出す。
// シーンに置かなくても、ゲームの開始時に自分で作られて、シーンをまたいで残る。
// ほかのシーン（各自のテスト用のシーンなど）では何もしない（カーソルは出したまま）。
public sealed class CursorVisibility : MonoBehaviour
{
    private static readonly string[] HiddenSceneNames =
    {
        SceneNames.Title,
        SceneNames.Entry,
        SceneNames.Game,
        SceneNames.Result,
    };

    private PauseMenu _pauseMenu;
    private bool _isHiddenScene;
    private bool? _isVisible;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CreateInstance()
    {
        GameObject gameObject = new GameObject(nameof(CursorVisibility));
        DontDestroyOnLoad(gameObject);
        gameObject.AddComponent<CursorVisibility>();
    }

    private void Awake()
    {
        SceneManager.activeSceneChanged += OnActiveSceneChanged;
        OnActiveSceneChanged(default, SceneManager.GetActiveScene());
    }

    private void OnDestroy()
    {
        SceneManager.activeSceneChanged -= OnActiveSceneChanged;
        SetVisible(true);
    }

    private void OnActiveSceneChanged(Scene previous, Scene next)
    {
        _isHiddenScene = System.Array.IndexOf(HiddenSceneNames, next.name) >= 0;
        _pauseMenu = _isHiddenScene ? FindAnyObjectByType<PauseMenu>(FindObjectsInactive.Include) : null;
        _isVisible = null;
    }

    // ポーズメニューの開閉（Time.timeScaleが0でも動く）に合わせて、毎フレーム確かめる。
    private void LateUpdate()
    {
        bool isPauseMenuOpen = _pauseMenu != null && _pauseMenu.IsOpen;
        SetVisible(!_isHiddenScene || isPauseMenuOpen);
    }

    private void SetVisible(bool isVisible)
    {
        // 別のウィンドウから戻ったときなどに外から戻されることがあるので、変わったときだけでなく毎フレーム合わせる。
        if (_isVisible == isVisible && Cursor.visible == isVisible)
        {
            return;
        }

        _isVisible = isVisible;
        Cursor.visible = isVisible;
#if UNITY_EDITOR
        // エディタでは固定しない（Game画面の外へ出せば、カーソルが出てInspectorなどを触れる）。
        Cursor.lockState = CursorLockMode.None;
#else
        // ビルドでは画面の中央に固定する（隠れたカーソルでほかのウィンドウを押さないように）。開いたメニューでは中央から出る。
        Cursor.lockState = isVisible ? CursorLockMode.None : CursorLockMode.Locked;
#endif
    }
}
