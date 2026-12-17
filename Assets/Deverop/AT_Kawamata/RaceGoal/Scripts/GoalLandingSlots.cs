using System.Collections.Generic;
using UnityEngine;

// 誰がどの着地点に降りるかの割り当て。
public static class GoalLandingSlots
{
    // 点の数より人数が多いときに、最後の点から横へずらす間隔（m）。
    private const float OverflowSpacing = 4f;

    // 人が操作しているレーサーどうしの順番（0始まり）。CPUの順位は関係しない。
    public static int GetHumanIndex(int rank, IReadOnlyList<int> humanRanks)
    {
        int index = 0;
        foreach (int other in humanRanks)
        {
            if (other < rank)
            {
                index++;
            }
        }

        return index;
    }

    // index番目の着地点の位置・向き。点が足りなければ、最後の点の横に並べる。
    public static bool TryGetPose(GoalLandingPoint[] points, int index, out Vector3 position, out Quaternion rotation)
    {
        position = Vector3.zero;
        rotation = Quaternion.identity;
        if (points == null || points.Length == 0 || index < 0)
        {
            return false;
        }

        int pointIndex = Mathf.Min(index, points.Length - 1);
        GoalLandingPoint point = points[pointIndex];
        if (point == null)
        {
            return false;
        }

        rotation = point.Rotation;
        position = point.Position + rotation * Vector3.right * (OverflowSpacing * (index - pointIndex));
        return true;
    }
}
