// ゲートのルートに付け、コース上のゴール位置と向き、トンネル半径を合わせる。
using System;
using UnityEngine;

[ExecuteAlways, DefaultExecutionOrder(-50)]
public class GoalGateAnchor : MonoBehaviour
{
    [Header("ゴール位置")]
    [Tooltip("本線のスプライン")]
    [SerializeField] private CourseSpline _courseSpline;
    [Tooltip("終点からゴールまでの距離を読む設定")]
    [SerializeField] private RaceSettings _raceSettings;
    [Tooltip("コースに沿ったずれ（m）。負なら手前")]
    [SerializeField] private float _offset;
    [Tooltip("オフにすると手動で配置できる")]
    [SerializeField] private bool _followCourse = true;
    [Min(0.1f)]
    [Tooltip("コース未指定時の半径（m）")]
    [SerializeField] private float _fallbackRadius = 30f;

    public event Action Moved;
    public float TunnelRadius => _courseSpline != null ? _courseSpline.GetTunnelRadiusByDistance(Distance) : _fallbackRadius;
    private float Distance => _courseSpline.TotalLength - (_raceSettings != null ? _raceSettings.GoalDistanceFromEnd : 0f) + _offset;
    private Vector3 _position;
    private Quaternion _rotation;
    private float _radius;
    private bool _warnedSpline;
    private bool _warnedSettings;

    private void Start()
    {
        Place();
    }

#if UNITY_EDITOR
    private double _nextCheck;

    private void OnEnable()
    {
        UnityEditor.EditorApplication.update += CheckPlacement;
    }

    private void OnDisable()
    {
        UnityEditor.EditorApplication.update -= CheckPlacement;
    }

    private void CheckPlacement()
    {
        double now = UnityEditor.EditorApplication.timeSinceStartup;
        if (!Application.isPlaying && now >= _nextCheck)
        {
            _nextCheck = now + 0.5;
            Place();
        }
    }
#endif

    public void Place()
    {
        if (_courseSpline == null && !_warnedSpline)
        {
            Debug.LogWarning($"GoalGateAnchor: コースが未設定のため手動位置と代替半径を使います", this);
            _warnedSpline = true;
        }
        if (_raceSettings == null && !_warnedSettings)
        {
            Debug.LogWarning($"GoalGateAnchor: レース設定が未指定のため終点をゴールとします", this);
            _warnedSettings = true;
        }

        if (_followCourse && _courseSpline != null)
        {
            float d = Distance;
            Quaternion rotation = Quaternion.LookRotation(_courseSpline.EvaluateForwardByDistance(d), _courseSpline.EvaluateUpByDistance(d));
            Vector3 position = _courseSpline.EvaluatePositionByDistance(d);
            if (transform.position != position || transform.rotation != rotation)
            {
                transform.SetPositionAndRotation(position, rotation);
            }
        }

        float radius = TunnelRadius;
        if (_position != transform.position || _rotation != transform.rotation || !Mathf.Approximately(_radius, radius))
        {
            _position = transform.position;
            _rotation = transform.rotation;
            _radius = radius;
            Moved?.Invoke();
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
            }
#endif
        }
    }
}
