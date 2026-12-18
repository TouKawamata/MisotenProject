// ゲートのルートから各発光部品へ、同じ時刻の光の設定を渡す。
using UnityEngine;

public struct GoalLightingState
{
    public float Intensity;
    public Color Tint;
    public float Body;
    public float LampAmount;
    public float Hour;
}
