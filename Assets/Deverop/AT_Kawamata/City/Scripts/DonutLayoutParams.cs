using UnityEngine;

/// <summary>ドーナツ状の街の配置設定を保持し、各輪の内径と外径を求める。</summary>
public readonly struct DonutLayoutParams
{
    public float InnerRadius { get; }
    public int RingCount { get; }
    public float RingWidth { get; }
    public float RingGap { get; }
    public int RadialRoadCount { get; }
    public float RadialRoadWidth { get; }
    public float FirstRoadYaw { get; }
    public float RoadMargin { get; }

    public DonutLayoutParams(float innerRadius, int ringCount, float ringWidth, float ringGap,
        int radialRoadCount, float radialRoadWidth, float firstRoadYaw, float roadMargin)
    {
        InnerRadius = innerRadius;
        RingCount = ringCount;
        RingWidth = ringWidth;
        RingGap = ringGap;
        RadialRoadCount = radialRoadCount;
        RadialRoadWidth = radialRoadWidth;
        FirstRoadYaw = firstRoadYaw;
        RoadMargin = roadMargin;
    }

    public Vector2 GetRing(int index)
    {
        float inner = InnerRadius + index * (RingWidth + RingGap);
        return new Vector2(inner, inner + RingWidth);
    }
}
