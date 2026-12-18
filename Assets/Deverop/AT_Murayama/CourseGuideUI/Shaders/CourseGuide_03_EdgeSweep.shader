// Pattern 03: 周辺視野エッジ光スイープ (Edge Sweep)
// 中央視界を一切塞がず、画面四辺に沿った発光セグメント帯＆周辺光スイープで本能的に方向を伝える（矢印不使用）。
Shader "AT_Murayama/CourseGuideUI/03_EdgeSweep"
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
            Name "EdgeSweep"

            CGPROGRAM
            #pragma vertex cg_vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT

            #include "CourseGuideCommon.cginc"

            // 1辺分の周辺発光帯＋セグメントスキャンを描画
            // distFromEdge: 画面端からの距離（0=端）、alongCoord: 辺に沿った位置（-1..1）
            void EvaluateEdgeBand(
                float distFromEdge,
                float alongCoord,
                float edgeStrength,
                float bandThickness,
                float margin,
                float time,
                float proximity,
                float glowStr,
                float3 col,
                float isWarningCap,
                inout float3 accumRgb,
                inout float accumAlpha)
            {
                if (edgeStrength <= 0.02)
                {
                    return;
                }

                float d = max(distFromEdge - margin, 0.0);
                float endFade = 1.0 - smoothstep(0.42, 0.88, abs(alongCoord));

                // 1. ソフトな周辺バイザー発光グラデーション
                float bleed = exp(-d / max(bandThickness * 0.65, 0.008)) * endFade;
                float breathe = 0.72 + 0.28 * sin(time * lerp(4.0, 9.0, proximity));
                float bleedAmt = bleed * edgeStrength * breathe * (0.45 + 0.35 * glowStr);
                accumRgb += col * bleedAmt * 0.65;
                accumAlpha = saturate(accumAlpha + bleedAmt * 0.38);

                // 2. 画面端に沿ったセグメント・エネルギーバー（中央から外へ広がるスキャン波）
                float barCenter = margin + bandThickness * 0.22;
                float barHalf = bandThickness * 0.10 * _GuideStyle.z;
                float barMask = 1.0 - smoothstep(barHalf, barHalf + 0.006, abs(distFromEdge - barCenter));

                float segCount = isWarningCap > 0.5 ? 24.0 : 18.0;
                float segCell = frac((alongCoord * 0.5 + 0.5) * segCount);
                float segGap = smoothstep(0.08, 0.18, segCell) * (1.0 - smoothstep(0.82, 0.92, segCell));

                float wave;
                if (isWarningCap > 0.5)
                {
                    // 警告天井帯：斜めストロボ脈動
                    wave = 0.55 + 0.45 * sin(alongCoord * 28.0 - time * 10.0);
                }
                else
                {
                    // 進行方向側：中心から両側へリズミカルに走るスイープ波
                    float distFromCenter = abs(alongCoord);
                    float sweep = 0.5 + 0.5 * sin(distFromCenter * 14.0 - time * lerp(5.5, 11.0, proximity));
                    wave = lerp(0.35, 1.0, sweep * sweep);
                }

                float barCore = barMask * segGap * endFade * wave * edgeStrength;
                float3 coreCol = lerp(col, float3(1.0, 1.0, 1.0), 0.45 * barCore);
                accumRgb += coreCol * barCore * 1.1;
                accumAlpha = saturate(accumAlpha + barCore * 0.9);

                // 3. 2本目の細い内側アクセントライン（近接するほど内側へ収束）
                float innerShift = lerp(0.55, 0.34, proximity);
                float linePos = margin + bandThickness * innerShift;
                float lineMask = 1.0 - smoothstep(0.0025 * _GuideStyle.z, 0.006 * _GuideStyle.z, abs(distFromEdge - linePos));
                float lineCore = lineMask * (1.0 - smoothstep(0.3, 0.72, abs(alongCoord))) * edgeStrength * (0.65 + 0.35 * breathe);
                accumRgb += col * lineCore * 0.85;
                accumAlpha = saturate(accumAlpha + lineCore * 0.65);
            }

            fixed4 frag(cg_v2f i) : SV_Target
            {
                float2 uv = i.uv;
                float proximity = saturate(_GuideParams.y);
                float isSplit = step(0.5, _GuideParams.z);
                float contextKind = _GuideParams.w;
                float highlightSide = _GuideFlags.x;
                float glowStr = _GuideFlags.z;
                float bandThick = _GuideStyle.x;
                float margin = _GuideStyle.y;
                float aspect = max(_GuideStyle.w, 0.25);
                float time = _GuideTime.y;

                float2 primaryDir = cgSafeNormalize(_GuideDirs.xy, float2(1.0, 0.0));
                float2 secondaryDir = cgSafeNormalize(_GuideDirs.zw, -primaryDir);

                float pWeight = 1.0;
                float sWeight = 0.9;
                float3 pCol = _GuidePrimaryColor.rgb;
                float3 sCol = _GuideSecondaryColor.rgb;

                if (isSplit > 0.5)
                {
                    if (abs(highlightSide - 1.0) < 0.5)
                    {
                        pWeight = 1.15;
                        sWeight = 0.45;
                        pCol = lerp(_GuidePrimaryColor.rgb, _GuideWarningColor.rgb, 0.25);
                    }
                    else if (abs(highlightSide - 2.0) < 0.5)
                    {
                        pWeight = 0.45;
                        sWeight = 1.15;
                        sCol = lerp(_GuidePrimaryColor.rgb, _GuideWarningColor.rgb, 0.25);
                    }
                }

                // 横幅が広い画面（16:9）で左右エッジと上下エッジの物理太さを揃える
                float thickX = bandThick / aspect;
                float marginX = margin / aspect;

                float alongY = uv.y * 2.0 - 1.0;
                float alongX = uv.x * 2.0 - 1.0;

                float3 accumRgb = 0.0;
                float accumAlpha = 0.0;

                // 主方向の4辺寄与
                EvaluateEdgeBand(1.0 - uv.x, alongY, saturate(primaryDir.x) * pWeight, thickX, marginX, time, proximity, glowStr, pCol, 0.0, accumRgb, accumAlpha);
                EvaluateEdgeBand(uv.x,       alongY, saturate(-primaryDir.x) * pWeight, thickX, marginX, time, proximity, glowStr, pCol, 0.0, accumRgb, accumAlpha);
                EvaluateEdgeBand(1.0 - uv.y, alongX, saturate(primaryDir.y) * pWeight, bandThick, margin, time, proximity, glowStr, pCol, 0.0, accumRgb, accumAlpha);
                EvaluateEdgeBand(uv.y,       alongX, saturate(-primaryDir.y) * pWeight, bandThick, margin, time, proximity, glowStr, pCol, 0.0, accumRgb, accumAlpha);

                // 両ルート分岐時の副方向4辺寄与
                if (isSplit > 0.5)
                {
                    EvaluateEdgeBand(1.0 - uv.x, alongY, saturate(secondaryDir.x) * sWeight, thickX, marginX, time + 0.2, proximity, glowStr, sCol, 0.0, accumRgb, accumAlpha);
                    EvaluateEdgeBand(uv.x,       alongY, saturate(-secondaryDir.x) * sWeight, thickX, marginX, time + 0.2, proximity, glowStr, sCol, 0.0, accumRgb, accumAlpha);
                    EvaluateEdgeBand(1.0 - uv.y, alongX, saturate(secondaryDir.y) * sWeight, bandThick, margin, time + 0.2, proximity, glowStr, sCol, 0.0, accumRgb, accumAlpha);
                    EvaluateEdgeBand(uv.y,       alongX, saturate(-secondaryDir.y) * sWeight, bandThick, margin, time + 0.2, proximity, glowStr, sCol, 0.0, accumRgb, accumAlpha);
                }

                // 橋の下（Underpass）／上越え（Overpass）：反対辺に警告ストロボ帯を表示
                if (abs(contextKind - 2.0) < 0.5 || abs(contextKind - 3.0) < 0.5)
                {
                    float2 blocked = -primaryDir;
                    float3 wCol = _GuideWarningColor.rgb;
                    EvaluateEdgeBand(1.0 - uv.x, alongY, saturate(blocked.x) * 0.9, thickX * 0.85, marginX, time, proximity, glowStr, wCol, 1.0, accumRgb, accumAlpha);
                    EvaluateEdgeBand(uv.x,       alongY, saturate(-blocked.x) * 0.9, thickX * 0.85, marginX, time, proximity, glowStr, wCol, 1.0, accumRgb, accumAlpha);
                    EvaluateEdgeBand(1.0 - uv.y, alongX, saturate(blocked.y) * 0.9, bandThick * 0.85, margin, time, proximity, glowStr, wCol, 1.0, accumRgb, accumAlpha);
                    EvaluateEdgeBand(uv.y,       alongX, saturate(-blocked.y) * 0.9, bandThick * 0.85, margin, time, proximity, glowStr, wCol, 1.0, accumRgb, accumAlpha);
                }

                return cgFinalizePremultiplied(accumRgb, accumAlpha, i.color, i.worldPosition);
            }
            ENDCG
        }
    }
}
