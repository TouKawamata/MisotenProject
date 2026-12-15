// Pattern 06: ホログラム・プリズムスピア (Prism Spear)
// 中抜き幾何学クリスタル矛先（二重ひし形スピアヘッド）＋残像ゴースト＋ジャイロリングで鋭く方向を突き刺す。
Shader "AT_Murayama/CourseGuideUI/06_PrismSpear"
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
            Name "PrismSpear"

            CGPROGRAM
            #pragma vertex cg_vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT

            #include "CourseGuideCommon.cginc"

            // 非対称スピアヘッド（先端 tipX、翼 (midX, +-halfW)、後尾切欠き tailX）の輪郭線 SDF
            float SdSpearOutline(float2 q, float tipX, float midX, float tailX, float halfW, float halfThick)
            {
                float2 tip = float2(tipX, 0.0);
                float2 wingU = float2(midX, halfW);
                float2 wingD = float2(midX, -halfW);
                float2 tail = float2(tailX, 0.0);

                float e1 = cgSdSegment(q, tip, wingU);
                float e2 = cgSdSegment(q, tip, wingD);
                float e3 = cgSdSegment(q, wingU, tail);
                float e4 = cgSdSegment(q, wingD, tail);
                return min(min(e1, e2), min(e3, e4)) - halfThick;
            }

            // 内部コア用の鋭角ひし形（塗りつぶしSDF）
            float SdInnerCrystal(float2 q, float centerX, float lenX, float halfW)
            {
                float2 d = float2(q.x - centerX, q.y);
                float v = abs(d.x) / max(lenX, 0.01) + abs(d.y) / max(halfW, 0.01) - 1.0;
                return v * min(lenX, halfW);
            }

            void AddSpearSuite(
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
                float speed = lerp(1.3, 2.4, proximity);
                float lunge = 0.055 * sin(time * speed * CG_TWO_PI);

                float scale = isSplit > 0.5 ? 0.68 : 1.0;
                float shift = (isSplit > 0.5 ? 0.36 : 0.14) + lunge;

                // 1. メイン・中抜きプリズムスピア外枠（シャープな切欠き付き）
                float tipX = shift + 0.44 * scale;
                float midX = shift - 0.18 * scale;
                float tailX = shift - 0.02 * scale;
                float halfW = 0.36 * scale;

                float outerSd = SdSpearOutline(q, tipX, midX, tailX, halfW, 0.022 * thick);
                // 外枠の中央付近に小さなスリットギャップを入れて SF 感を強調
                float gapMask = 1.0 - 0.7 * (smoothstep(0.14 * scale, 0.17 * scale, abs(q.y)) * (1.0 - smoothstep(0.21 * scale, 0.24 * scale, abs(q.y))) * step(midX, q.x));
                float2 outerSG = cgStrokeAndGlow(outerSd, aa, 0.052, glowStr);
                cgAccumulateLayer(accumRgb, accumAlpha, outerSG.x * gapMask, outerSG.y * gapMask, col, weight * 1.1, 0.5);

                // 2. 内部エネルギー・クリスタル芯（白熱する鋭角コア）
                float crystalSd = SdInnerCrystal(q, shift + 0.13 * scale, 0.20 * scale, 0.11 * scale);
                float corePulse = 0.8 + 0.2 * sin(time * speed * CG_TWO_PI + 0.6);
                float2 crystalSG = cgStrokeAndGlow(crystalSd, aa, 0.045, glowStr * 1.15);
                cgAccumulateLayer(accumRgb, accumAlpha, crystalSG.x, crystalSG.y, col, weight * corePulse * 1.05, 0.72);

                // 3. 前方へ弾け飛ぶ2段ゴースト矛先（方向ベクトルの強い推進感）
                for (int g = 0; g < 2; g++)
                {
                    float phase = frac(time * speed + (float)g * 0.5);
                    float gOffset = lerp(0.06, 0.36, phase) * scale;
                    float gFade = sin(phase * CG_PI) * (1.0 - 0.35 * phase);
                    float gTip = tipX + gOffset;
                    float gMid = gTip - 0.26 * scale * (1.0 - 0.3 * phase);
                    float gSpan = halfW * lerp(0.85, 0.48, phase);

                    float gEdgeA = cgSdSegment(q, float2(gTip, 0.0), float2(gMid, gSpan));
                    float gEdgeB = cgSdSegment(q, float2(gTip, 0.0), float2(gMid, -gSpan));
                    float gSd = min(gEdgeA, gEdgeB) - 0.013 * thick;

                    float2 gSG = cgStrokeAndGlow(gSd, aa, 0.038, glowStr * 0.9);
                    cgAccumulateLayer(accumRgb, accumAlpha, gSG.x, gSG.y, col, weight * gFade * 0.95, 0.45);
                }

                // 4. 後方ブースター・テールフィン（Single時のみバランスよく配置）
                if (isSplit < 0.5)
                {
                    float tailFinA = cgSdSegment(q, float2(shift - 0.24, 0.16), float2(shift - 0.46, 0.24)) - 0.011 * thick;
                    float tailFinB = cgSdSegment(q, float2(shift - 0.24, -0.16), float2(shift - 0.46, -0.24)) - 0.011 * thick;
                    float tailCenter = cgSdSegment(q, float2(shift - 0.14, 0.0), float2(shift - 0.52, 0.0)) - 0.012 * thick;
                    float tailSd = min(tailCenter, min(tailFinA, tailFinB));
                    float2 tSG = cgStrokeAndGlow(tailSd, aa, 0.03, glowStr * 0.7);
                    cgAccumulateLayer(accumRgb, accumAlpha, tSG.x, tSG.y, _GuideSecondaryColor.rgb, weight * 0.75, 0.25);
                }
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

                // 背景の極細回転ジャイロリング（HelmetHUDとの親和性）
                float ringR = isSplit > 0.5 ? 0.20 : 0.46;
                float angle = atan2(p.y, p.x) + time * 0.55;
                float dash = smoothstep(0.15, 0.35, cos(angle * 12.0));
                float ringSd = cgSdRing(p, ringR, 0.007 * thick);
                float2 rSG = cgStrokeAndGlow(ringSd, aa, 0.02, glowStr * 0.4);
                cgAccumulateLayer(accumRgb, accumAlpha, rSG.x * dash, rSG.y * dash, _GuideSecondaryColor.rgb, 0.48, 0.15);

                // 橋の下（Underpass）／上越え（Overpass）：背後に警告シールドライン
                if (abs(contextKind - 2.0) < 0.5 || abs(contextKind - 3.0) < 0.5)
                {
                    float2 bq = cgToDirSpace(p, -primaryDir);
                    float shieldBar = cgSdRoundedBox(bq - float2(0.56, 0.0), float2(0.036 * thick, 0.50), 0.012);
                    float hatch = 0.5 + 0.5 * sin(bq.y * 34.0 - time * 6.0);
                    float2 wSG = cgStrokeAndGlow(shieldBar, aa, 0.045, glowStr * 0.9);
                    cgAccumulateLayer(accumRgb, accumAlpha, wSG.x * hatch, wSG.y, _GuideWarningColor.rgb, 0.95, 0.25);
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

                AddSpearSuite(
                    p, primaryDir, isSplit, time, proximity, thick, aa, glowStr,
                    pCol, pWeight, accumRgb, accumAlpha);

                if (isSplit > 0.5)
                {
                    AddSpearSuite(
                        p, secondaryDir, isSplit, time + 0.22, proximity, thick, aa, glowStr,
                        sCol, sWeight, accumRgb, accumAlpha);
                }

                return cgFinalizePremultiplied(accumRgb, accumAlpha, i.color, i.worldPosition);
            }
            ENDCG
        }
    }
}
