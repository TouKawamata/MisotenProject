using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// Enterキー（テンキーのEnterも含む）で次のシーンを読み込むだけの仮の遷移。Title・Entry・Resultのシーンに置く。
// GameScene→ResultSceneはRaceGoalDirection（ゴール後のEnter）が受け持つので、GameSceneには置かない。
public class EnterKeySceneLoader : MonoBehaviour
{
    [Tooltip("Enterで読み込むシーンの名前（SceneNamesの値）。Build ProfilesのScene Listに入っている必要がある")]
    [SerializeField] private string _nextSceneName = SceneNames.Title;

    [Tooltip("決定音を鳴らしてから次のシーンを読み込むまでの秒数（ポーズ中でも進む実時間）。0ならすぐ読み込む")]
    [Min(0f)]
    [SerializeField] private float _loadDelay = 0.3f;

    private bool _isLoading;

    // 決定したとき（決定音などの演出用）。このあと_loadDelay秒待ってから読み込む。読み込めないシーンのときは出ない。
    public event System.Action Loading;

    public string NextSceneName => _nextSceneName;

    // 決定してから読み込むまでの秒数（BGMのフェードアウトの長さに使う）。
    public float LoadDelay => _loadDelay;

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return;
        }

        if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
        {
            LoadNext();
        }
    }

    // UIのButtonのOnClickからも呼べる。
    public void LoadNext()
    {
        // 同じフレームに2回押された・続けて押されたときに、二重に読み込まない。
        if (_isLoading)
        {
            return;
        }

        if (!Application.CanStreamedLevelBeLoaded(_nextSceneName))
        {
            Debug.LogError($"EnterKeySceneLoader: シーン '{_nextSceneName}' がBuild ProfilesのScene Listにありません", this);
            return;
        }

        _isLoading = true;

        // ポーズ・ヒットストップでtimeScaleが下がったまま抜けても、次のシーンが止まったままにならないようにする。
        Time.timeScale = 1f;
        Loading?.Invoke();
        StartCoroutine(LoadAfterDelay());
    }

    // 決定音が聞こえてから画面が切り替わるよう、少し待ってから読み込む。
    private IEnumerator LoadAfterDelay()
    {
        if (_loadDelay > 0f)
        {
            yield return new WaitForSecondsRealtime(_loadDelay);
        }

        SceneManager.LoadScene(_nextSceneName);
    }
}
