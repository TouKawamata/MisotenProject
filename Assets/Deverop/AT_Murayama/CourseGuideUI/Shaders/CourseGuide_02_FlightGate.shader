// Pattern 02: フライトディレクター枠＆ピッチラダー (Flight Gate)
// 戦闘機HUDのターゲット誘導ゲート枠（六角形ネスト）＋橋の下用の下降ピッチラダーで進路を示す（矢印不使用）。
Shader "AT_Murayama/CourseGuideUI/02_FlightGate"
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
            Name "FlightGate"

            CGPROGRAM
            #pragma vertex cg_vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT

            #include "CourseGuideCommon.cginc"

            void AddGateSuite(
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
                float speed = lerp(1.2, 2.2, proximity);

                // 3重に奥へ吸い込まれる六角形フライトゲート枠
                for (int g = 0; g < 3; g++)
                {
                    float phase = frac(time * speed + (float)g * 0.33333);
                    float offsetX = lerp(0.14, 0.62, phase);
                    float gateRadius = lerp(0.30, 0.14, phase);
                    float fade = sin(phase * CG_PI);

                    float2 gp = q - float2(offsetX, 0.0);
                    float hexOutline = abs(cgSdHex(gp, gateRadius)) - (0.015 * thick);

                    // 4隅だけを強調するコーナーカット表現（完全閉鎖より戦闘機HUDらしい軽快さ）
                    float cutMask = smoothstep(0.05, 0.14, abs(gp.y));
                    float rimWeight = lerp(0.32, 1.0, cutMask);

                    float2 sg = cgStrokeAndGlow(hexOutline, aa, 0.04, glowStr);
                    cgAccumulateLayer(accumRgb, accumAlpha, sg.x * rimWeight, sg.y * rimWeight, col, weight * fade * 1.05, 0.45);
                }

                // 目標位置のメインロックオン枠（呼吸脈動）
                float lockX = 0.48 + 0.04 * sin(time * speed * CG_TWO_PI);
                float2 lp = q - float2(lockX, 0.0);
                float mainHex = abs(cgSdHex(lp, 0.21)) - (0.018 * thick);
                float2 lockSG = cgStrokeAndGlow(mainHex, aa, 0.05, glowStr);
                cgAccumulateLayer(accumRgb, accumAlpha, lockSG.x, lockSG.y, col, weight * 1.0, 0.5);

                // 内側の光点（Flight Director ステアリング・ドット）
                float dotSd = cgSdCircle(lp, 0.032 * thick);
                float2 dotSG = cgStrokeAndGlow(dotSd, aa, 0.035, glowStr);
                cgAccumulateLayer(accumRgb, accumAlpha, dotSG.x, dotSG.y, col, weight * 1.15, 0.72);

                // 中心から目標枠への破線エネルギーレール
                float railSd = cgSdSegment(q, float2(0.08, 0.0), float2(lockX - 0.22, 0.0)) - (0.008 * thick);
                float dash = smoothstep(-0.1, 0.2, sin(q.x * 46.0 - time * speed * 14.0));
                float2 railSG = cgStrokeAndGlow(railSd, aa, 0.02, glowStr * 0.65);
                cgAccumulateLayer(accumRgb, accumAlpha, railSG.x * dash, railSG.y * dash, col, weight * 0.8, 0.3);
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

                // 1. 基準ホライズン（水平線ウィング）＆中央ベクターサークル
                float horizL = cgSdSegment(p, float2(-0.24, 0.0), float2(-0.10, 0.0)) - 0.007 * thick;
                float horizR = cgSdSegment(p, float2(0.10, 0.0), float2(0.24, 0.0)) - 0.007 * thick;
                float centerCirc = cgSdRing(p, 0.075, 0.008 * thick);
                float refSd = min(centerCirc, min(horizL, horizR));
                float2 refSG = cgStrokeAndGlow(refSd, aa, 0.02, glowStr * 0.45);
                cgAccumulateLayer(accumRgb, accumAlpha, refSG.x, refSG.y, _GuideSecondaryColor.rgb, 0.65, 0.2);

                // 2. 橋の下（Underpass）または上越え（Overpass）：両脇を流れるピッチラダー＋遮断バー
                if (abs(contextKind - 2.0) < 0.5 || abs(contextKind - 3.0) < 0.5)
                {
                    float2 q = cgToDirSpace(p, primaryDir);
                    float scroll = frac(time * lerp(1.1, 2.0, proximity));

                    // 両サイドの破線ラダー（+X＝進む方向へ向かって目盛りが流れる）
                    for (int r = 0; r < 5; r++)
                    {
                        float t = frac((float)r * 0.2 + scroll);
                        float xPos = lerp(-0.52, 0.68, t);
                        float fade = sin(t * CG_PI);

                        float rungTop = cgSdSegment(q, float2(xPos, 0.42), float2(xPos, 0.62)) - 0.009 * thick;
                        float rungBot = cgSdSegment(q, float2(xPos, -0.62), float2(xPos, -0.42)) - 0.009 * thick;
                        // 進行側へ少しだけ折れ曲がる戦闘機ピッチラダー端
                        float hookTop = cgSdSegment(q, float2(xPos, 0.42), float2(xPos + 0.045, 0.42)) - 0.008 * thick;
                        float hookBot = cgSdSegment(q, float2(xPos, -0.42), float2(xPos + 0.045, -0.42)) - 0.008 * thick;
                        float rungSd = min(min(rungTop, rungBot), min(hookTop, hookBot));

                        float2 rSG = cgStrokeAndGlow(rungSd, aa, 0.03, glowStr * 0.8);
                        cgAccumulateLayer(accumRgb, accumAlpha, rSG.x, rSG.y, _GuidePrimaryColor.rgb, fade * 0.9, 0.3);
                    }

                    // 反対側（橋の天井側）に警告バーを表示
                    float capBar = cgSdRoundedBox(q - float2(-0.62, 0.0), float2(0.028 * thick, 0.52), 0.01);
                    float hatch = 0.5 + 0.5 * sin(q.y * 38.0 + time * 6.0);
                    float2 capSG = cgStrokeAndGlow(capBar, aa, 0.045, glowStr * 0.9);
                    cgAccumulateLayer(accumRgb, accumAlpha, capSG.x * (0.55 + 0.45 * hatch), capSG.y, _GuideWarningColor.rgb, 0.95, 0.25);
                }

                // 3. ゲート本体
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

                AddGateSuite(
                    p, primaryDir, time, proximity, thick, aa, glowStr,
                    primaryCol, primaryWeight, accumRgb, accumAlpha);

                if (isSplit > 0.5)
                {
                    AddGateSuite(
                        p, secondaryDir, time + 0.25, proximity, thick, aa, glowStr,
                        secondaryCol, secondaryWeight, accumRgb, accumAlpha);
                }

                return cgFinalizePremultiplied(accumRgb, accumAlpha, i.color, i.worldPosition);
            }
            ENDCG
        }
    }
}
