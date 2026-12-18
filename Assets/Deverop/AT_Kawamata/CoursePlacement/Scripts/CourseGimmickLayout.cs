using System;
using System.Collections.Generic;
using UnityEngine;

// ギミック（加速リング・減速リング・爆弾）を、コースの距離と断面の位置を1個ずつ指定して置く。
// Inspectorの「生成」ボタンで置く（実行時は何もしない）。位置を変えたら、もう一度「生成」を押す。
// ランダムにまとめて置きたいときは、CourseGimmickPlacerを使う。
public sealed class CourseGimmickLayout : CoursePlacerBase
{
    public enum EGimmickKind
    {
        [InspectorName("加速リング")] Acceleration,
        [InspectorName("減速リング")] Deceleration,
        [InspectorName("爆弾")] Bomb,
    }

    [Serializable]
    public struct GimmickPoint
    {
        [Tooltip("このコースの始点からの距離（m）。分岐なら、分岐の始点から数える")]
        [Min(0f)]
        public float Distance;

        [Tooltip("置くギミックの種類")]
        public EGimmickKind Kind;

        [Tooltip("コースの中心からのずれ（m）。X＝右、Y＝上")]
        public Vector2 Offset;
    }

    [Serializable]
    public sealed class CourseLayout
    {
        [Tooltip("置くコース（本線、または分岐）")]
        [SerializeField] private CourseSpline _course;

        [SerializeField] private GimmickPoint[] _points = new GimmickPoint[0];

        public CourseSpline Course => _course;
        public IReadOnlyList<GimmickPoint> Points => _points;
    }

    [Header("プレハブ")]
    [SerializeField] private GameObject _accelerationPrefab;
    [SerializeField] private GameObject _decelerationPrefab;
    [SerializeField] private GameObject _bombPrefab;

    [Header("配置（コースごと）")]
    [SerializeField] private CourseLayout[] _layouts = new CourseLayout[0];

    private void Reset()
    {
        _containerName = "_GeneratedGimmicks";
    }

    public override bool CanBuild(out string reason)
    {
        if (!base.CanBuild(out reason))
        {
            return false;
        }

        if (_accelerationPrefab == null || _decelerationPrefab == null || _bombPrefab == null)
        {
            reason = "ギミックのプレハブが未設定です";
            return false;
        }

        foreach (CourseLayout layout in _layouts)
        {
            if (layout.Course == null)
            {
                reason = "配置の Course が未設定です";
                return false;
            }
        }

        return true;
    }

    public override List<CoursePlacementItem> BuildPlacements()
    {
        var result = new List<CoursePlacementItem>();
        if (!CanBuild(out _))
        {
            return result;
        }

        foreach (CourseLayout layout in _layouts)
        {
            foreach (GimmickPoint point in layout.Points)
            {
                CoursePlacementUtility.CourseFrame frame = CoursePlacementUtility.GetFrame(layout.Course, point.Distance);
                Vector3 position = frame.Center + frame.Right * point.Offset.x + frame.Up * point.Offset.y;
                result.Add(new CoursePlacementItem(GetPrefab(point.Kind), position, frame.Rotation, 1f, float.NaN, layout.Course.name));
            }
        }

        return result;
    }

    private GameObject GetPrefab(EGimmickKind kind)
    {
        switch (kind)
        {
            case EGimmickKind.Deceleration:
                return _decelerationPrefab;
            case EGimmickKind.Bomb:
                return _bombPrefab;
            default:
                return _accelerationPrefab;
        }
    }

#if UNITY_EDITOR
    protected override Color PreviewColor => new Color(1f, 0.4f, 0.3f, 0.9f);
#endif
}
