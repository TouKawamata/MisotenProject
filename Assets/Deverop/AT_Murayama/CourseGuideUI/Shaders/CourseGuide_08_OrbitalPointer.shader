// Pattern 08: オービタル・コンパス針＆ロックオン・キャレット (Orbital Pointer)
// HelmetHUD 準拠の二重回転ジャイロリングの外周に、鋭利な中抜き方向キャレット指針＋射出スパイクがロックオンする。
Shader "AT_Murayama/CourseGuideUI/08_OrbitalPointer"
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
            Name "OrbitalPointer"

            CGPROGRAM
            #pragma vertex cg_vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT

            #include "CourseGuideCommon.cginc"

            void AddOrbitalCaret(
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
                float speed = lerp(1.3, 2.4, proximity);
                float kick = 0.045 * sin(time * speed * CG_TWO_PI);

                // 1. ジャイロリング外周を縁取る強調アーク
                float arcSd = cgSdArcX(q, 0.44, 0.56, 0.022 * thick);
                float2 arcSG = cgStrokeAndGlow(arcSd, aa, 0.045, glowStr);
                cgAccumulateLayer(accumRgb, accumAlpha, arcSG.x, arcSG.y, col, weight * 0.95, 0.4);

                // 2. 外周にロックオンする鋭利な中抜きトライアングル・キャレット（方向指針）
                float tipX = 0.80 + kick;
                float baseX = 0.50 + kick * 0.5;
                float halfW = 0.21;
                float c1 = cgSdSegment(q, float2(tipX, 0.0), float2(baseX, halfW));
                float c2 = cgSdSegment(q, float2(tipX, 0.0), float2(baseX, -halfW));
                // 後ろ辺をV字に凹ませた戦闘機キャレット形状
                float notchX = baseX + 0.08;
                float c3 = cgSdSegment(q, float2(baseX, halfW), float2(notchX, 0.0));
                float c4 = cgSdSegment(q, float2(baseX, -halfW), float2(notchX, 0.0));
                float caretSd = min(min(c1, c2), min(c3, c4)) - 0.020 * thick;

                float2 caretSG = cgStrokeAndGlow(caretSd, aa, 0.052, glowStr * 1.1);
                cgAccumulateLayer(accumRgb, accumAlpha, caretSG.x, caretSG.y, col, weight * 1.15, 0.6);

                // 3. キャレット内側の白熱コア三角点
                float innerTip = cgSdSegment(q, float2(tipX - 0.09, 0.0), float2(notchX + 0.04, 0.0)) - 0.018 * thick;
                float2 innerSG = cgStrokeAndGlow(innerTip, aa, 0.038, glowStr);
                cgAccumulateLayer(accumRgb, accumAlpha, innerSG.x, innerSG.y, col, weight * 1.05, 0.78);

                // 4. リング中心からキャレットへ伸びる照準レーザー＋射出パルスシェブロン
                float raySd = cgSdSegment(q, float2(0.12, 0.0), float2(0.46, 0.0)) - 0.008 * thick;
                float2 raySG = cgStrokeAndGlow(raySd, aa, 0.025, glowStr * 0.65);
                cgAccumulateLayer(accumRgb, accumAlpha, raySG.x, raySG.y, col, weight * 0.78, 0.3);

                for (int k = 0; k < 2; k++)
                {
                    float phase = frac(time * speed + (float)k * 0.5);
                    float px = lerp(0.56, 0.94, phase);
                    float span = lerp(0.24, 0.10, phase);
                    float fade = sin(phase * CG_PI);
                    float p1 = cgSdSegment(q, float2(px, 0.0), float2(px - 0.12, span));
                    float p2 = cgSdSegment(q, float2(px, 0.0), float2(px - 0.12, -span));
                    float pSd = min(p1, p2) - 0.011 * thick;
                    float2 pSG = cgStrokeAndGlow(pSd, aa, 0.035, glowStr * 0.85);
                    cgAccumulateLayer(accumRgb, accumAlpha, pSG.x, pSG.y, col, weight * fade * 0.9, 0.45);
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

                // 1. HelmetHUD 系の二重逆回転ジャイロコンパスリング
                float r = length(p);
                float ang = atan2(p.y, p.x);

                // 内リング（36本目盛り・正回転）
                float innerTick = smoothstep(0.55, 0.85, cos((ang + time * 0.45) * 36.0));
                float innerBand = 1.0 - smoothstep(0.016 * thick, 0.016 * thick + aa, abs(r - 0.34));
                float innerLine = 1.0 - smoothstep(-aa, aa, cgSdRing(p, 0.30, 0.006 * thick));
                cgAccumulateLayer(accumRgb, accumAlpha, innerLine * 0.45 + innerTick * innerBand * 0.42, 0.0, _GuideSecondaryColor.rgb, 0.85, 0.15);

                // 外リング（点線・逆回転）
                float outerDash = smoothstep(0.1, 0.35, cos((ang - time * 0.35) * 16.0));
                float outerSd = cgSdRing(p, 0.44, 0.006 * thick);
                float outerCore = (1.0 - smoothstep(-aa, aa, outerSd)) * outerDash * 0.48;
                cgAccumulateLayer(accumRgb, accumAlpha, outerCore, 0.0, _GuideSecondaryColor.rgb, 0.8, 0.1);

                // 中央極小クロスヘア
                float centerSd = cgSdRing(p, 0.09, 0.008 * thick);
                float2 cSG = cgStrokeAndGlow(centerSd, aa, 0.02, glowStr * 0.5);
                cgAccumulateLayer(accumRgb, accumAlpha, cSG.x, cSG.y, _GuideSecondaryColor.rgb, 0.65, 0.25);

                // 2. 橋の下（Underpass）／上越え（Overpass）：反対側の円周に警告ハッチングアーク
                if (abs(contextKind - 2.0) < 0.5 || abs(contextKind - 3.0) < 0.5)
                {
                    float2 bq = cgToDirSpace(p, -primaryDir);
                    float warnArc = cgSdArcX(bq, 0.54, 0.68, 0.032 * thick);
                    float hatch = 0.45 + 0.55 * sin((bq.x + bq.y) * 40.0 - time * 5.5);
                    float2 wSG = cgStrokeAndGlow(warnArc, aa, 0.045, glowStr * 0.9);
                    cgAccumulateLayer(accumRgb, accumAlpha, wSG.x * hatch, wSG.y, _GuideWarningColor.rgb, 0.95, 0.25);
                }

                // 3. オービタル方向キャレット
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

                AddOrbitalCaret(
                    p, primaryDir, time, proximity, thick, aa, glowStr,
                    pCol, pWeight, accumRgb, accumAlpha);

                if (isSplit > 0.5)
                {
                    AddOrbitalCaret(
                        p, secondaryDir, time + 0.2, proximity, thick, aa, glowStr,
                        sCol, sWeight, accumRgb, accumAlpha);
                }

                return cgFinalizePremultiplied(accumRgb, accumAlpha, i.color, i.worldPosition);
            }
            ENDCG
        }
    }
}
