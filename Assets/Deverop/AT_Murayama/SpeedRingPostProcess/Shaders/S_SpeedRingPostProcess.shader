Shader "Hidden/AT_Murayama/SpeedRingPostProcess"
{
    Properties
    {
        // すべての動的パラメータは SpeedRingPostProcessGlobals（グローバル変数）から駆動される。
        // ConditionalFullScreenFeature の _strengthProperty に「_SpeedRingPostStrength」を指定する。
        [HideInInspector] _DummyInfo ("Driven by SpeedRingPostProcessEffect Globals", Float) = 0
    }

    HLSLINCLUDE

    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

    // 採用確定：案A（スタンダード・ストリーム）専用構成（分岐ゼロ・最軽量）
    #include "SpeedRingCommon.hlsl"
    #include "SpeedRingPatternA_Stream.hlsl"

    half4 Frag(Varyings input) : SV_Target
    {
        UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

        float2 uv = input.texcoord;
        float strength = saturate(_SpeedRingPostStrength);

        if (strength <= 0.0005)
        {
            return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
        }

        half4 baseSample = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
        half3 col = baseSample.rgb;

        float edgeMask = SR_ComputeEdgeMask(uv, _SpeedRingVignetteParams.y, _SpeedRingVignetteParams.z);

        col = SR_ApplyVignetteAndFeel(col, edgeMask, strength, saturate(_SpeedRingPostImpact));

        SpeedRingPatternOutput pat = SR_EvaluatePatternA(uv, edgeMask);
        col = SR_CompositePattern(col, pat, strength);

        return half4(col, baseSample.a);
    }

    ENDHLSL

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
        }

        ZWrite Off
        ZTest Always
        Cull Off

        Pass
        {
            Name "SpeedRingPostProcessPass"

            HLSLPROGRAM

            #pragma vertex Vert
            #pragma fragment Frag

            ENDHLSL
        }
    }
}
