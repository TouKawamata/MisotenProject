// Pattern 01: バイザー軌道アーク＆収束ブラケット (Visor Arc)
// HelmetHUD と同系統の分割同心円弧・目盛り・収束キャリパーブラケット[ ]・光パルスで方向を示す（矢印不使用）。
Shader "AT_Murayama/CourseGuideUI/01_VisorArc"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "VisorArc"

            CGPROGRAM
            #pragma vertex cg_vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT

            #include "CourseGuideCommon.cginc"

            void AddDirectionalArcSuite(
                float2 p,
                float2 dir,
                float time,
                float proximity,
                float thick,
                float aa,
                float glowStr,
                float3 col,
                float weight,
                inout float3 accumRgb,
                inout float accumAlpha)
            {
                float2 q = cgToDirSpace(p, dir);
                float pulseSpeed = lerp(1.35, 2.5, proximity);

                // 主アーク（厚めの発光円弧）
                float mainArcSd = cgSdArcX(q, 0.56, 0.62, 0.028 * thick);
                float2 mainSG = cgStrokeAndGlow(mainArcSd, aa, 0.055, glowStr);
                cgAccumulateLayer(accumRgb, accumAlpha, mainSG.x, mainSG.y, col, weight * 1.05, 0.42);

                // 外側へ流れる3重収束ブラケット波（矢印を使わず、開いた円弧ブラケットの連続進行で方向を強く示す）
                for (int i = 0; i < 3; i++)
                {
                    float phase = frac(time * pulseSpeed + (float)i * 0.33333);
                    float waveR = lerp(0.36, 0.88, phase);
                    float waveSpan = lerp(0.58, 0.24, phase);
                    float waveFade = sin(phase * CG_PI);
                    float waveThick = lerp(0.022, 0.011, phase) * thick;

                    float arcSd = cgSdArcX(q, waveR, waveSpan, waveThick);
                    // 両端に小さな内向きキャリパー角を添える
                    float endAngle = waveSpan;
                    float2 tipA = float2(cos(endAngle), sin(endAngle)) * waveR;
                    float2 tipB = float2(cos(endAngle), -sin(endAngle)) * waveR;
                    float2 inward = float2(-0.045, 0.0);
                    float calA = cgSdSegment(q, tipA, tipA + inward) - 0.008 * thick;
                    float calB = cgSdSegment(q, tipB, tipB + inward) - 0.008 * thick;
                    float combined = min(arcSd, min(calA, calB));

                    float2 sg = cgStrokeAndGlow(combined, aa, 0.045, glowStr);
                    cgAccumulateLayer(accumRgb, accumAlpha, sg.x, sg.y, col, weight * waveFade * (0.85 + 0.35 * proximity), 0.38);
                }

                // 目標方向側の外側ターゲットドット（ステアリング・ピップ）
                float pipOsc = 0.72 + 0.07 * sin(time * pulseSpeed * CG_TWO_PI);
                float pipSd = cgSdCircle(q - float2(pipOsc, 0.0), 0.032 * thick);
                float2 pipSG = cgStrokeAndGlow(pipSd, aa, 0.04, glowStr);
                cgAccumulateLayer(accumRgb, accumAlpha, pipSG.x, pipSG.y, col, weight * 1.1, 0.65);

                // 中心から目標方向への細い誘導ベクターライン
                float tetherSd = cgSdSegment(q, float2(0.18, 0.0), float2(0.46, 0.0)) - 0.008 * thick;
                float2 tetherSG = cgStrokeAndGlow(tetherSd, aa, 0.025, glowStr * 0.7);
                cgAccumulateLayer(accumRgb, accumAlpha, tetherSG.x, tetherSG.y, col, weight * 0.72, 0.25);
            }

            fixed4 frag(cg_v2f i) : SV_Target
            {
                float2 p = cgCenteredCoords(i.uv);
                float aa = max(fwidth(length(p)), 0.004);
                float proximity = saturate(_GuideParams.y);
                float isSplit = step(0.5, _GuideParams.z);
                float contextKind = _GuideParams.w;
                float highlightSide = _GuideFlags.x;
                float glowStr = _GuideFlags.z;
                float thick = _GuideStyle.z;
                float time = _GuideTime.y;

                float2 primaryDir = cgSafeNormalize(_GuideDirs.xy, float2(1.0, 0.0));
                float2 secondaryDir = cgSafeNormalize(_GuideDirs.zw, -primaryDir);

                float3 accumRgb = 0.0;
                float accumAlpha = 0.0;

                // 1. ベース同心円目盛りリング（HelmetHUDとのデザイン統一）
                float r = length(p);
                float baseRingSd = cgSdRing(p, 0.44, 0.006 * thick);
                float angle = atan2(p.y, p.x);
                float rotAngle = angle + time * 0.35;
                float tickWave = smoothstep(0.55, 0.85, cos(rotAngle * 36.0));
                float tickBand = 1.0 - smoothstep(0.015 * thick, 0.015 * thick + aa, abs(r - 0.48));
                float baseRingCore = (1.0 - smoothstep(-aa, aa, baseRingSd)) * 0.42 + tickWave * tickBand * 0.35;
                cgAccumulateLayer(accumRgb, accumAlpha, baseRingCore, 0.0, _GuideSecondaryColor.rgb, 0.85, 0.1);

                // 中央の極小基準レティクル（開いた4点クロス）
                float centerRingSd = cgSdRing(p, 0.12, 0.008 * thick);
                float2 centerSG = cgStrokeAndGlow(centerRingSd, aa, 0.02, glowStr * 0.5);
                cgAccumulateLayer(accumRgb, accumAlpha, centerSG.x, centerSG.y, _GuideSecondaryColor.rgb, 0.55, 0.2);

                // 2. 橋の下（Underpass）または上越え（Overpass）：反対側に警告ハッチング天井/床アークを表示
                if (abs(contextKind - 2.0) < 0.5 || abs(contextKind - 3.0) < 0.5)
                {
                    float2 blockedDir = -primaryDir;
                    float2 bq = cgToDirSpace(p, blockedDir);
                    float warnArcSd = cgSdArcX(bq, 0.60, 0.72, 0.036 * thick);
                    // 斜めストライプの警告ハッチング
                    float hatch = smoothstep(0.0, 0.25, sin((bq.x + bq.y) * 42.0 - time * 5.0));
                    float warnCore = (1.0 - smoothstep(-aa, aa, warnArcSd)) * (0.45 + 0.55 * hatch);
                    float warnGlow = exp(-max(warnArcSd, 0.0) / 0.05) * glowStr * 0.85;
                    float warnBlink = 0.78 + 0.22 * sin(time * 8.0);
                    cgAccumulateLayer(accumRgb, accumAlpha, warnCore, warnGlow, _GuideWarningColor.rgb, warnBlink, 0.25);

                    // 遮断を示す細い外縁フレーム
                    float capSd = cgSdArcX(bq, 0.68, 0.76, 0.008 * thick);
                    float2 capSG = cgStrokeAndGlow(capSd, aa, 0.025, glowStr * 0.6);
                    cgAccumulateLayer(accumRgb, accumAlpha, capSG.x, capSG.y, _GuideWarningColor.rgb, 0.8, 0.15);
                }

                // 3. 主方向アーク＆収束ブラケット
                float primaryWeight = 1.0;
                float secondaryWeight = 0.9;
                float3 primaryCol = _GuidePrimaryColor.rgb;
                float3 secondaryCol = _GuideSecondaryColor.rgb;

                if (isSplit > 0.5)
                {
                    if (abs(highlightSide - 1.0) < 0.5)
                    {
                        primaryWeight = 1.15;
                        secondaryWeight = 0.42;
                        primaryCol = lerp(_GuidePrimaryColor.rgb, _GuideWarningColor.rgb, 0.25);
                    }
                    else if (abs(highlightSide - 2.0) < 0.5)
                    {
                        primaryWeight = 0.42;
                        secondaryWeight = 1.15;
                        secondaryCol = lerp(_GuidePrimaryColor.rgb, _GuideWarningColor.rgb, 0.25);
                    }
                }

                AddDirectionalArcSuite(
                    p, primaryDir, time, proximity, thick, aa, glowStr,
                    primaryCol, primaryWeight, accumRgb, accumAlpha);

                if (isSplit > 0.5)
                {
                    AddDirectionalArcSuite(
                        p, secondaryDir, time + 0.18, proximity, thick, aa, glowStr,
                        secondaryCol, secondaryWeight, accumRgb, accumAlpha);
                }

                return cgFinalizePremultiplied(accumRgb, accumAlpha, i.color, i.worldPosition);
            }
            ENDCG
        }
    }
}
