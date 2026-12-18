using Minakuchi.Sky;
using UnityEngine;

// タイトルの空の時刻を指定した範囲で繰り返す。タイトルの管理用GameObjectに付ける。
// 空がそのフレームの時刻を反映する前に更新する。
[DefaultExecutionOrder(-100)]
public sealed class TitleTimeOfDayLoop : MonoBehaviour
{
    private enum LoopMode
    {
        Repeat,  // 終了時刻に着いたら開始時刻に戻る
        PingPong // 開始時刻と終了時刻の間を往復する
    }

    [Tooltip("タイトルの空（未設定なら有効なSkyTransitionControllerを使用）")]
    [SerializeField] private SkyTransitionController _sky;

    [Tooltip("ループの開始時刻（時）")]
    [SerializeField] private float _startHour = 6f;

    [Tooltip("ループの終了時刻（時）")]
    [SerializeField] private float _endHour = 19f;

    [Tooltip("タイトルを開いたときの時刻（時）")]
    [SerializeField] private float _firstHour = 14f;

    [Tooltip("1秒に進む時間（時）。0で停止")]
    [Min(0f)]
    [SerializeField] private float _hoursPerSecond = 0.25f;

    [Tooltip("開始時刻に戻るか、範囲内を往復するか")]
    [SerializeField] private LoopMode _loopMode = LoopMode.Repeat;

    private float _elapsedHours;

    private void OnValidate()
    {
        _startHour = Mathf.Clamp(_startHour, 0f, 23.99f);
        _endHour = Mathf.Clamp(_endHour, _startHour + 0.01f, 24f);
        _firstHour = Mathf.Clamp(_firstHour, _startHour, _endHour);
    }

    private void Start()
    {
        if (_sky == null)
        {
            _sky = SkyTransitionController.Active;
        }
        if (_sky == null)
        {
            Debug.LogWarning("タイトルの空が見つかりません。", this);
            enabled = false;
            return;
        }

        _elapsedHours = Mathf.Clamp(_firstHour, _startHour, _endHour) - _startHour;
        _sky.timeOfDay = _startHour + _elapsedHours;
    }

    private void Update()
    {
        if (_sky == null) return;

        float duration = _endHour - _startHour;
        float step = _hoursPerSecond * Time.deltaTime;
        bool pingPong = _loopMode == LoopMode.PingPong;
        if (step > 0f)
        {
            // 往復では帰り道の分も保持し、長時間再生しても経過値が大きくならないようにする。
            _elapsedHours = Mathf.Repeat(_elapsedHours + step, pingPong ? duration * 2f : duration);
        }

        _sky.timeOfDay = _startHour + (pingPong ? Mathf.PingPong(_elapsedHours, duration) : _elapsedHours);
    }
}
