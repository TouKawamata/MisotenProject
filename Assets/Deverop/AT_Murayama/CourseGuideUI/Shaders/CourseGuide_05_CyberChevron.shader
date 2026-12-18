// Pattern 05: 多層サイバー・シェブロン波 (Cyber Chevron)
// デジタルスリット入りの鋭角Vシェブロンが中央から進行方向へ加速ウェーブ発光する（平凡な矢印ではないSF指向ポインター）。
Shader "AT_Murayama/CourseGuideUI/05_CyberChevron"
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
            Name "CyberChevron"

            CGPROGRAM
            #pragma vertex cg_vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT

            #include "CourseGuideCommon.cginc"

            // 鋭角V字シェブロン（先端が tipX、翼端が tipX - depth、幅 +-spanY）の二重線＋デジタル切れ目SDF
            float SdCyberChevron(float2 q, float tipX, float depth, float spanY, float halfThick)
            {
                float2 tip = float2(tipX, 0.0);
                float2 wingA = float2(tipX - depth, spanY);
                float2 wingB = float2(tipX - depth, -spanY);
                float segA = cgSdSegment(q, tip, wingA);
                float segB = cgSdSegment(q, tip, wingB);
                return min(segA, segB) - halfThick;
            }

            void AddChevronStream(
                float2 p,
                float2 dir,
                float isSplit,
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
                float speed = lerp(1.35, 2.55, proximity);

                // Split時は中央コアの外側から放射、Single時は少し後方から大きく展開
                float startX = isSplit > 0.5 ? 0.16 : -0.34;
                float endX = isSplit > 0.5 ? 0.80 : 0.72;
                float depthBase = isSplit > 0.5 ? 0.22 : 0.34;
                float spanBase = isSplit > 0.5 ? 0.36 : 0.52;

                // 1. 4連の加速サイバー・シェブロン波（奥から先端へ向かって鋭く収束＆発光）
                for (int c = 0; c < 4; c++)
                {
                    float phase = frac(time * speed + (float)c * 0.25);
                    // 進行先へ向かって加速する非線形イージング
                    float eased = phase * (0.65 + 0.35 * phase);
                    float tipX = lerp(startX, endX, eased);
                    float depth = lerp(depthBase * 0.85, depthBase * 1.12, eased);
                    float span = lerp(spanBase * 1.05, spanBase * 0.76, eased);
                    float wThick = lerp(0.016, 0.028, sin(phase * CG_PI)) * thick;

                    float sd = SdCyberChevron(q, tipX, depth, span, wThick);

                    // 翼の途中にサイバー風の微細スリット（デジタルブレイク）を入れて平凡さを消す
                    float slitCoord = abs(q.y) / max(span, 0.01);
                    float slitCut = 1.0 - 0.65 * (smoothstep(0.54, 0.58, slitCoord) * (1.0 - smoothstep(0.66, 0.70, slitCoord)));

                    // 先端ほど鋭く光り、フェードイン/アウトが滑らか
                    float waveAlpha = pow(sin(phase * CG_PI), 0.75) * lerp(0.55, 1.25, eased);
                    float2 sg = cgStrokeAndGlow(sd, aa, 0.048, glowStr);
                    cgAccumulateLayer(
                        accumRgb, accumAlpha,
                        sg.x * slitCut, sg.y * slitCut,
                        col, weight * waveAlpha, lerp(0.25, 0.68, eased));
                }

                // 2. 先端の常設ガイド・スピア（二重細線フレームで常時くっきり方向固定）
                float anchorTip = isSplit > 0.5 ? 0.62 : 0.44;
                float outerFrame = SdCyberChevron(q, anchorTip + 0.05, depthBase * 0.95, spanBase * 0.86, 0.011 * thick);
                float innerFrame = SdCyberChevron(q, anchorTip - 0.07, depthBase * 0.55, spanBase * 0.48, 0.008 * thick);
                float2 frameSG = cgStrokeAndGlow(min(outerFrame, innerFrame), aa, 0.032, glowStr * 0.75);
                cgAccumulateLayer(accumRgb, accumAlpha, frameSG.x, frameSG.y, col, weight * 0.72, 0.35);

                // 3. 中心軸を走る極細レーザーレール＋先端ドット
                float railStart = isSplit > 0.5 ? 0.14 : -0.46;
                float railSd = cgSdSegment(q, float2(railStart, 0.0), float2(anchorTip - 0.06, 0.0)) - 0.007 * thick;
                float railDash = 0.45 + 0.55 * sin(q.x * 36.0 - time * speed * 16.0);
                float2 railSG = cgStrokeAndGlow(railSd, aa, 0.025, glowStr * 0.6);
                cgAccumulateLayer(accumRgb, accumAlpha, railSG.x * railDash, railSG.y * railDash, col, weight * 0.65, 0.25);

                float tipPipSd = cgSdCircle(q - float2(anchorTip + 0.15, 0.0), 0.026 * thick);
                float2 pipSG = cgStrokeAndGlow(tipPipSd, aa, 0.035, glowStr);
                cgAccumulateLayer(accumRgb, accumAlpha, pipSG.x, pipSG.y, col, weight * 0.95, 0.7);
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

                // Split時は中央に小さな六角分岐ノードを置く
                if (isSplit > 0.5)
                {
                    float coreHex = abs(cgSdHex(p, 0.11)) - 0.012 * thick;
                    float2 coreSG = cgStrokeAndGlow(coreHex, aa, 0.03, glowStr * 0.7);
                    cgAccumulateLayer(accumRgb, accumAlpha, coreSG.x, coreSG.y, _GuideSecondaryColor.rgb, 0.85, 0.35);
                }

                // 橋の下（Underpass）／上越え（Overpass）：反対側に警告ハッチング遮断バーを配置
                if (abs(contextKind - 2.0) < 0.5 || abs(contextKind - 3.0) < 0.5)
                {
                    float2 bq = cgToDirSpace(p, -primaryDir);
                    float warnBar = cgSdRoundedBox(bq - float2(0.58, 0.0), float2(0.038 * thick, 0.52), 0.012);
                    float hatch = 0.45 + 0.55 * sin((bq.y * 36.0 + bq.x * 16.0) - time * 6.0);
                    float2 wSG = cgStrokeAndGlow(warnBar, aa, 0.045, glowStr * 0.9);
                    cgAccumulateLayer(accumRgb, accumAlpha, wSG.x * hatch, wSG.y, _GuideWarningColor.rgb, 0.98, 0.25);

                    float subBar = cgSdSegment(bq, float2(0.49, -0.46), float2(0.49, 0.46)) - 0.008 * thick;
                    float2 sSG = cgStrokeAndGlow(subBar, aa, 0.02, glowStr * 0.5);
                    cgAccumulateLayer(accumRgb, accumAlpha, sSG.x, sSG.y, _GuideWarningColor.rgb, 0.75, 0.15);
                }

                float pWeight = 1.05;
                float sWeight = 0.95;
                float3 pCol = _GuidePrimaryColor.rgb;
                float3 sCol = _GuideSecondaryColor.rgb;

                if (isSplit > 0.5)
                {
                    if (abs(highlightSide - 1.0) < 0.5)
                    {
                        pWeight = 1.18;
                        sWeight = 0.40;
                        pCol = lerp(_GuidePrimaryColor.rgb, _GuideWarningColor.rgb, 0.25);
                    }
                    else if (abs(highlightSide - 2.0) < 0.5)
                    {
                        pWeight = 0.40;
                        sWeight = 1.18;
                        sCol = lerp(_GuidePrimaryColor.rgb, _GuideWarningColor.rgb, 0.25);
                    }
                }

                AddChevronStream(
                    p, primaryDir, isSplit, time, proximity, thick, aa, glowStr,
                    pCol, pWeight, accumRgb, accumAlpha);

                if (isSplit > 0.5)
                {
                    AddChevronStream(
                        p, secondaryDir, isSplit, time + 0.16, proximity, thick, aa, glowStr,
                        sCol, sWeight, accumRgb, accumAlpha);
                }

                return cgFinalizePremultiplied(accumRgb, accumAlpha, i.color, i.worldPosition);
            }
            ENDCG
        }
    }
}
