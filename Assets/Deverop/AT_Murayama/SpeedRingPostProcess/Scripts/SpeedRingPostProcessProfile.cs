using UnityEngine;

namespace AT_Murayama.SpeedRingPostProcess
{
    /// <summary>
    /// 加速・減速リングのポストプロセス（案A）調整値を保存・共有するための ScriptableObject。
    /// </summary>
    public sealed class SpeedRingPostProcessProfile : ScriptableObject
    {
        [Header("加速リング演出設定")]
        public SpeedRingVisualConfig accelConfig =
            SpeedRingVisualConfig.CreateDefaultAccel(SpeedRingColorPreset.RingSynced_GreenRed);

        [Header("減速リング演出設定")]
        public SpeedRingVisualConfig decelConfig =
            SpeedRingVisualConfig.CreateDefaultDecel(SpeedRingColorPreset.RingSynced_GreenRed);

        [Header("フェード・インパクト時間（秒）")]
        [Min(0.01f)] public float attackDuration = 0.08f;
        [Min(0.01f)] public float releaseDuration = 0.28f;
        [Min(0.01f)] public float impactDuration = 0.18f;
    }
}
