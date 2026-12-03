using UnityEngine;

namespace AT_Murayama.SpeedRingPostProcess
{
    /// <summary>
    /// S_SpeedRingPostProcess.shader（案A専用）へグローバル変数を 0 GC Alloc で渡す橋渡しクラス。
    /// ConditionalFullScreenFeature は StrengthPropertyName ("_SpeedRingPostStrength") を参照し、
    /// 0.001 以下のときはレンダーパス自体をスキップするため非使用時の GPU 負荷は 0 になる。
    /// </summary>
    public static class SpeedRingPostProcessGlobals
    {
        public const string ShaderName = "Hidden/AT_Murayama/SpeedRingPostProcess";
        public const string StrengthPropertyName = "_SpeedRingPostStrength";

        private static readonly int StrengthId       = Shader.PropertyToID("_SpeedRingPostStrength");
        private static readonly int TimeId           = Shader.PropertyToID("_SpeedRingPostTime");
        private static readonly int ImpactId         = Shader.PropertyToID("_SpeedRingPostImpact");
        private static readonly int ModeId           = Shader.PropertyToID("_SpeedRingPostMode");
        private static readonly int VignetteColorId  = Shader.PropertyToID("_SpeedRingVignetteColor");
        private static readonly int PatternColorId   = Shader.PropertyToID("_SpeedRingPatternColor");
        private static readonly int AccentColorId    = Shader.PropertyToID("_SpeedRingAccentColor");
        private static readonly int VignetteParamsId = Shader.PropertyToID("_SpeedRingVignetteParams");
        private static readonly int PatternParamsId  = Shader.PropertyToID("_SpeedRingPatternParams");
        private static readonly int FeelParamsId     = Shader.PropertyToID("_SpeedRingFeelParams");

        public static void Push(
            in SpeedRingVisualConfig config,
            bool isDecel,
            float strength,
            float animTime,
            float impact)
        {
            Shader.SetGlobalFloat(StrengthId, Mathf.Clamp01(strength));
            Shader.SetGlobalFloat(TimeId, animTime);
            Shader.SetGlobalFloat(ImpactId, Mathf.Clamp01(impact));
            Shader.SetGlobalFloat(ModeId, isDecel ? 1f : 0f);

            Shader.SetGlobalColor(VignetteColorId, config.vignetteColor);
            Shader.SetGlobalColor(PatternColorId, config.patternColor);
            Shader.SetGlobalColor(AccentColorId, config.accentColor);

            Shader.SetGlobalVector(
                VignetteParamsId,
                new Vector4(
                    Mathf.Max(0f, config.vignetteIntensity),
                    Mathf.Clamp(config.centerClearRadius, 0.05f, 1.1f),
                    Mathf.Max(0.05f, config.edgeSoftness),
                    Mathf.Clamp01(config.darkenEdge)));

            Shader.SetGlobalVector(
                PatternParamsId,
                new Vector4(
                    Mathf.Max(0f, config.patternIntensity),
                    Mathf.Max(0.05f, config.scrollSpeed),
                    config.flowDirection == SpeedRingFlowDirection.Downward ? -1f : 1f,
                    Mathf.Max(0.25f, config.patternScale)));

            float sideWidth = config.sideWidth <= 0.001f ? 0.19f : Mathf.Clamp(config.sideWidth, 0.05f, 0.50f);
            Shader.SetGlobalVector(
                FeelParamsId,
                new Vector4(
                    Mathf.Max(0f, config.impactFlashIntensity),
                    Mathf.Clamp01(config.peripheralDesaturation),
                    sideWidth,
                    Mathf.Clamp(config.contrastBoost, 0f, 0.5f)));
        }

        public static void Reset()
        {
            Shader.SetGlobalFloat(StrengthId, 0f);
            Shader.SetGlobalFloat(ImpactId, 0f);
        }

        public static float GetCurrentStrength()
        {
            return Shader.GetGlobalFloat(StrengthId);
        }

        public static float GetCurrentMode()
        {
            return Shader.GetGlobalFloat(ModeId);
        }

        public static float GetCurrentImpact()
        {
            return Shader.GetGlobalFloat(ImpactId);
        }
    }
}
