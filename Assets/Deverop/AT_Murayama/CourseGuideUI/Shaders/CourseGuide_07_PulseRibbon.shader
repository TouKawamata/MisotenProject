// Pattern 07: キネティック LED フェザー・アロー (Pulse Ribbon)
// 矢羽根状に配列された発光 LED スラット列が後方から先端へ超高速シーケンシャル点灯し、0.1秒で方向を直感伝達する。
Shader "AT_Murayama/CourseGuideUI/07_PulseRibbon"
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
            Name "PulseRibbon"

            CGPROGRAM
            #pragma vertex cg_vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT

            #include "CourseGuideCommon.cginc"

            void AddFeatherArray(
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
                float speed = lerp(1.6, 3.0, proximity);

                float xMin = isSplit > 0.5 ? 0.14 : -0.52;
                float xMax = isSplit > 0.5 ? 0.78 : 0.64;
                float maxSpan = isSplit > 0.5 ? 0.34 : 0.48;
                float slant = isSplit > 0.5 ? 0.14 : 0.22;

                // 6段の LED 矢羽根スラット列（後方から先端へシーケンシャル・チェイス発光）
                const int Count = 6;
                for (int s = 0; s < Count; s++)
                {
                    float u = (float)s / (float)(Count - 1);
                    float xCenter = lerp(xMin, xMax, u);
                    // 先端に向かって細く収束するシルエット（明確な矢印ポインター感）
                    float spanY = lerp(maxSpan, 0.07, pow(u, 0.9));

                    // シーケンシャル点灯波（走査ヘッドが後ろから前へ駆け抜ける）
                    float waveHead = frac(time * speed);
                    float distWave = frac(waveHead - u);
                    // ヘッド直後が最も明るく、尾を引いて減衰
                    float seqGlow = exp(-distWave * 3.6);
                    float baseLit = 0.24 + 0.92 * seqGlow;

                    float barThick = lerp(0.024, 0.030, seqGlow) * thick;

                    // 矢羽根のように後方へ傾斜した上下スラット（先端セルのみ中央接合ダイヤ）
                    float sd;
                    if (s == Count - 1)
                    {
                        float tipA = cgSdSegment(q, float2(xCenter + 0.09, 0.0), float2(xCenter - 0.08, 0.11));
                        float tipB = cgSdSegment(q, float2(xCenter + 0.09, 0.0), float2(xCenter - 0.08, -0.11));
                        sd = min(tipA, tipB) - barThick;
                    }
                    else
                    {
                        float innerY = lerp(0.09, 0.035, u);
                        float2 aTop = float2(xCenter, innerY);
                        float2 bTop = float2(xCenter - slant * (1.0 - 0.35 * u), spanY);
                        float2 aBot = float2(xCenter, -innerY);
                        float2 bBot = float2(xCenter - slant * (1.0 - 0.35 * u), -spanY);
                        sd = min(cgSdSegment(q, aTop, bTop), cgSdSegment(q, aBot, bBot)) - barThick;
                    }

                    float2 sg = cgStrokeAndGlow(sd, aa, 0.042, glowStr);
                    cgAccumulateLayer(
                        accumRgb, accumAlpha,
                        sg.x, sg.y,
                        col, weight * baseLit, lerp(0.18, 0.72, seqGlow));
                }

                // 中央を貫く極細パルス芯（シームレスな視線誘導）
                float coreDotX = lerp(xMin, xMax + 0.08, frac(time * speed));
                float coreDotSd = cgSdCircle(q - float2(coreDotX, 0.0), 0.032 * thick);
                float2 dotSG = cgStrokeAndGlow(coreDotSd, aa, 0.04, glowStr * 1.1);
                cgAccumulateLayer(accumRgb, accumAlpha, dotSG.x, dotSG.y, col, weight * 1.1, 0.75);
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

                // 橋の下（Underpass）／上越え（Overpass）：反対側にLED警告セグメントバー
                if (abs(contextKind - 2.0) < 0.5 || abs(contextKind - 3.0) < 0.5)
                {
                    float2 bq = cgToDirSpace(p, -primaryDir);
                    float warnBar = cgSdRoundedBox(bq - float2(0.62, 0.0), float2(0.034 * thick, 0.50), 0.01);
                    float seg = smoothstep(0.15, 0.25, frac((bq.y + 0.5) * 8.0)) * (1.0 - smoothstep(0.75, 0.85, frac((bq.y + 0.5) * 8.0)));
                    float blink = 0.7 + 0.3 * sin(time * 9.0);
                    float2 wSG = cgStrokeAndGlow(warnBar, aa, 0.042, glowStr * 0.9);
                    cgAccumulateLayer(accumRgb, accumAlpha, wSG.x * seg, wSG.y * seg, _GuideWarningColor.rgb, blink, 0.3);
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

                AddFeatherArray(
                    p, primaryDir, isSplit, time, proximity, thick, aa, glowStr,
                    pCol, pWeight, accumRgb, accumAlpha);

                if (isSplit > 0.5)
                {
                    AddFeatherArray(
                        p, secondaryDir, isSplit, time + 0.12, proximity, thick, aa, glowStr,
                        sCol, sWeight, accumRgb, accumAlpha);
                }

                return cgFinalizePremultiplied(accumRgb, accumAlpha, i.color, i.worldPosition);
            }
            ENDCG
        }
    }
}
