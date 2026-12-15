// Pattern 04: ホログラフィック状況グリフ (Holo Glyph)
// 矢印を一切使わず、「Y字分岐フォーク」「橋アーチ潜り軌跡」「バンク傾きウィングバー」の
// 幾何学ネオン線画＋流れる光粒子で初見プレイヤーにも直感的に伝える（4方向最優先・斜め回転フォールバック）。
Shader "AT_Murayama/CourseGuideUI/04_HoloGlyph"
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
            Name "HoloGlyph"

            CGPROGRAM
            #pragma vertex cg_vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT

            #include "CourseGuideCommon.cginc"

            // 四隅の極細ホログラム・コーナーフレーム
            void AddCornerBrackets(float2 p, float thick, float aa, float glowStr, float3 col, inout float3 accumRgb, inout float accumAlpha)
            {
                float2 q = abs(p);
                float c = 0.78;
                float arm = 0.15;
                float hSeg = cgSdSegment(q, float2(c - arm, c), float2(c, c)) - 0.008 * thick;
                float vSeg = cgSdSegment(q, float2(c, c - arm), float2(c, c)) - 0.008 * thick;
                float sd = min(hSeg, vSeg);
                float2 sg = cgStrokeAndGlow(sd, aa, 0.025, glowStr * 0.5);
                cgAccumulateLayer(accumRgb, accumAlpha, sg.x, sg.y, col, 0.55, 0.2);
            }

            // 分岐フォーク（Y字軌道＋流れるエネルギー光点）
            void RenderBranchGlyph(
                float2 p,
                float2 primaryDir,
                float isSplit,
                float highlightSide,
                float time,
                float proximity,
                float thick,
                float aa,
                float glowStr,
                inout float3 accumRgb,
                inout float accumAlpha)
            {
                // 上下分岐か左右分岐かを判定し、見やすい軸へ整列する
                // ローカル座標 b: +X が主方向（右または上側）、+Y が前方（奥行き）
                float2 b;
                if (abs(primaryDir.y) > abs(primaryDir.x))
                {
                    // 上下分岐：左から右へ進み上下に枝分かれする表現
                    float sideSign = primaryDir.y >= 0.0 ? 1.0 : -1.0;
                    b = float2(p.y * sideSign, p.x);
                }
                else
                {
                    // 左右分岐（および斜めフォールバック）：下から上へ進み左右に枝分かれする表現
                    float sideSign = primaryDir.x >= 0.0 ? 1.0 : -1.0;
                    b = float2(p.x * sideSign, p.y);
                }

                float speed = lerp(1.1, 2.0, proximity);

                // 手前の幹ライン
                float trunkSd = cgSdSegment(b, float2(0.0, -0.58), float2(0.0, -0.08)) - 0.024 * thick;
                float2 trunkSG = cgStrokeAndGlow(trunkSd, aa, 0.045, glowStr * 0.85);
                cgAccumulateLayer(accumRgb, accumAlpha, trunkSG.x, trunkSG.y, _GuideSecondaryColor.rgb, 0.85, 0.35);

                // 主枝（+X側）と副枝（-X側）の2セグメント折れ軌道
                float2 forkOrigin = float2(0.0, -0.08);
                float2 pMid = float2(0.36, 0.24);
                float2 pEnd = float2(0.52, 0.52);
                float2 sMid = float2(-0.36, 0.24);
                float2 sEnd = float2(-0.52, 0.52);

                float pBranchSd = min(
                    cgSdSegment(b, forkOrigin, pMid),
                    cgSdSegment(b, pMid, pEnd)) - 0.026 * thick;

                float sBranchSd = min(
                    cgSdSegment(b, forkOrigin, sMid),
                    cgSdSegment(b, sMid, sEnd)) - 0.022 * thick;

                float pWeight = 1.1;
                float sWeight = isSplit > 0.5 ? 0.95 : 0.24;
                float3 pCol = _GuidePrimaryColor.rgb;
                float3 sCol = _GuideSecondaryColor.rgb;

                if (isSplit > 0.5)
                {
                    if (abs(highlightSide - 1.0) < 0.5)
                    {
                        pWeight = 1.2;
                        sWeight = 0.4;
                        pCol = lerp(_GuidePrimaryColor.rgb, _GuideWarningColor.rgb, 0.28);
                    }
                    else if (abs(highlightSide - 2.0) < 0.5)
                    {
                        pWeight = 0.4;
                        sWeight = 1.2;
                        sCol = lerp(_GuidePrimaryColor.rgb, _GuideWarningColor.rgb, 0.28);
                    }
                }

                float2 pSG = cgStrokeAndGlow(pBranchSd, aa, 0.055, glowStr);
                cgAccumulateLayer(accumRgb, accumAlpha, pSG.x, pSG.y, pCol, pWeight, 0.48);

                float2 sSG = cgStrokeAndGlow(sBranchSd, aa, 0.045, glowStr * (isSplit > 0.5 ? 1.0 : 0.4));
                cgAccumulateLayer(accumRgb, accumAlpha, sSG.x, sSG.y, sCol, sWeight, isSplit > 0.5 ? 0.42 : 0.15);

                // 分岐点ノードリング
                float nodeSd = cgSdRing(b - forkOrigin, 0.085, 0.014 * thick);
                float2 nodeSG = cgStrokeAndGlow(nodeSd, aa, 0.03, glowStr * 0.7);
                cgAccumulateLayer(accumRgb, accumAlpha, nodeSG.x, nodeSG.y, _GuidePrimaryColor.rgb, 0.9, 0.45);

                // 幹から枝先へ流れ込む3連光パケット（矢印なしで進行方向を明確に伝える）
                for (int k = 0; k < 3; k++)
                {
                    float t = frac(time * speed + (float)k * 0.33333);
                    float2 posP;
                    if (t < 0.35)
                    {
                        posP = lerp(float2(0.0, -0.58), forkOrigin, t / 0.35);
                    }
                    else if (t < 0.72)
                    {
                        posP = lerp(forkOrigin, pMid, (t - 0.35) / 0.37);
                    }
                    else
                    {
                        posP = lerp(pMid, pEnd, (t - 0.72) / 0.28);
                    }

                    float fade = sin(t * CG_PI);
                    float beadP = cgSdCircle(b - posP, 0.042 * thick);
                    float2 bPSG = cgStrokeAndGlow(beadP, aa, 0.045, glowStr * 1.1);
                    cgAccumulateLayer(accumRgb, accumAlpha, bPSG.x, bPSG.y, pCol, fade * pWeight * 1.15, 0.75);

                    if (isSplit > 0.5)
                    {
                        float2 posS = float2(-posP.x, posP.y);
                        float beadS = cgSdCircle(b - posS, 0.038 * thick);
                        float2 bSSG = cgStrokeAndGlow(beadS, aa, 0.04, glowStr * 1.0);
                        cgAccumulateLayer(accumRgb, accumAlpha, bSSG.x, bSSG.y, sCol, fade * sWeight * 1.1, 0.7);
                    }
                }
            }

            // 橋の下くぐり（アーチ桁シルエット＋その下を潜り抜ける光流線＆光点）
            void RenderUnderpassGlyph(
                float2 p,
                float2 primaryDir,
                float isOverpass,
                float time,
                float proximity,
                float thick,
                float aa,
                float glowStr,
                inout float3 accumRgb,
                inout float accumAlpha)
            {
                // +Y が橋（障害物）側、-Y がくぐり抜ける側になる座標へ整列
                // 既定の Down=(0,-1) ならそのまま正立、Up=(0,1) の上越えなら上下反転、左右なら90度回転
                float2 downAxis = cgSafeNormalize(primaryDir, float2(0.0, -1.0));
                float2 upAxis = -downAxis;
                float2 rightAxis = float2(upAxis.y, -upAxis.x);
                float2 u = float2(dot(p, rightAxis), dot(p, upAxis));

                if (isOverpass > 0.5)
                {
                    // 上越えの場合も「障害物が下・抜ける側が上」となるため、同じローカル定義で自然に成立する
                }

                float speed = lerp(1.15, 2.1, proximity);

                // 1. 上部の橋桁・アーチ構造シルエット（警告カラー＋ハッチング）
                float deckSd = cgSdRoundedBox(u - float2(0.0, 0.36), float2(0.58, 0.068 * thick), 0.02);
                float pillarL = cgSdSegment(u, float2(-0.50, 0.31), float2(-0.52, 0.02)) - 0.025 * thick;
                float pillarR = cgSdSegment(u, float2(0.50, 0.31), float2(0.52, 0.02)) - 0.025 * thick;
                float archUnder = cgSdArcX(float2(u.y + 0.12, u.x), 0.44, 1.12, 0.016 * thick);
                float bridgeSd = min(min(deckSd, archUnder), min(pillarL, pillarR));

                float hatch = 0.55 + 0.45 * sin((u.x - u.y) * 34.0 + time * 4.5);
                float2 bridgeSG = cgStrokeAndGlow(bridgeSd, aa, 0.045, glowStr * 0.85);
                cgAccumulateLayer(accumRgb, accumAlpha, bridgeSG.x * hatch, bridgeSG.y, _GuideWarningColor.rgb, 0.95, 0.25);

                // 2. 橋の下の安全通過エリアへ沈み込む3連スキャンウェーブ（矢印なしで「下へ潜る」を直感表現）
                for (int w = 0; w < 3; w++)
                {
                    float phase = frac(time * speed + (float)w * 0.33333);
                    float yPos = lerp(0.10, -0.56, phase);
                    float halfW = lerp(0.40, 0.22, phase);
                    float fade = sin(phase * CG_PI);

                    // 少し下へたわむ流線シェイプ（中央が少し低いU字カーブ）
                    float curveY = yPos - 0.08 * (1.0 - saturate((u.x * u.x) / max(halfW * halfW, 0.01)));
                    float inRange = step(abs(u.x), halfW);
                    float distCurve = abs(u.y - curveY);
                    float capDist = length(u - float2(clamp(u.x, -halfW, halfW), yPos));
                    float ribbonSd = (inRange > 0.5 ? distCurve : capDist) - (0.018 * thick);

                    float2 rSG = cgStrokeAndGlow(ribbonSd, aa, 0.045, glowStr);
                    cgAccumulateLayer(accumRgb, accumAlpha, rSG.x, rSG.y, _GuidePrimaryColor.rgb, fade * 1.1, 0.48);
                }

                // 3. くぐり抜け目標のコア・オーブ（下側安全帯で収束脈動）
                float orbY = -0.34 - 0.05 * sin(time * speed * CG_TWO_PI);
                float orbSd = cgSdRing(u - float2(0.0, orbY), 0.11, 0.016 * thick);
                float coreDot = cgSdCircle(u - float2(0.0, orbY), 0.036 * thick);
                float2 orbSG = cgStrokeAndGlow(min(orbSd, coreDot), aa, 0.045, glowStr * 1.1);
                cgAccumulateLayer(accumRgb, accumAlpha, orbSG.x, orbSG.y, _GuidePrimaryColor.rgb, 1.1, 0.65);
            }

            // 汎用・急カーブ（バンク傾斜する機体ウィングバー＋流線スリップストリーム）
            void RenderWingBankGlyph(
                float2 p,
                float2 primaryDir,
                float time,
                float proximity,
                float thick,
                float aa,
                float glowStr,
                inout float3 accumRgb,
                inout float accumAlpha)
            {
                float2 q = cgToDirSpace(p, primaryDir);
                float speed = lerp(1.3, 2.4, proximity);

                // スライドする機体ウィング（滑らかな翼シルエット、矢印ではなく翼の傾き＋流線）
                float slideX = 0.08 * sin(time * speed * CG_TWO_PI);
                float2 wp = q - float2(slideX, 0.0);

                float bodySd = cgSdRing(wp, 0.11, 0.018 * thick);
                float wingTop = cgSdSegment(wp, float2(0.04, 0.12), float2(-0.18, 0.46)) - 0.022 * thick;
                float wingBot = cgSdSegment(wp, float2(0.04, -0.12), float2(-0.18, -0.46)) - 0.022 * thick;
                float nosePip = cgSdCircle(wp - float2(0.24, 0.0), 0.032 * thick);
                float wingSd = min(min(bodySd, nosePip), min(wingTop, wingBot));

                float2 wingSG = cgStrokeAndGlow(wingSd, aa, 0.05, glowStr);
                cgAccumulateLayer(accumRgb, accumAlpha, wingSG.x, wingSG.y, _GuidePrimaryColor.rgb, 1.1, 0.55);

                // 進行方向へ飛び出す3本のスリップストリーム光線
                for (int s = 0; s < 3; s++)
                {
                    float phase = frac(time * speed + (float)s * 0.33333);
                    float yOff = ((float)s - 1.0) * 0.22;
                    float xStart = lerp(-0.48, 0.18, phase);
                    float xEnd = xStart + 0.38;
                    float fade = sin(phase * CG_PI);

                    float streamSd = cgSdSegment(q, float2(xStart, yOff), float2(xEnd, yOff)) - 0.012 * thick;
                    float2 sSG = cgStrokeAndGlow(streamSd, aa, 0.035, glowStr * 0.9);
                    cgAccumulateLayer(accumRgb, accumAlpha, sSG.x, sSG.y, _GuidePrimaryColor.rgb, fade * 0.95, 0.4);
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

                float3 accumRgb = 0.0;
                float accumAlpha = 0.0;

                // 四隅ホログラムブラケット
                AddCornerBrackets(p, thick, aa, glowStr, _GuideSecondaryColor.rgb, accumRgb, accumAlpha);

                if (abs(contextKind - 1.0) < 0.5 || isSplit > 0.5)
                {
                    RenderBranchGlyph(
                        p, primaryDir, isSplit, highlightSide,
                        time, proximity, thick, aa, glowStr,
                        accumRgb, accumAlpha);
                }
                else if (abs(contextKind - 2.0) < 0.5 || abs(contextKind - 3.0) < 0.5)
                {
                    float isOverpass = abs(contextKind - 3.0) < 0.5 ? 1.0 : 0.0;
                    RenderUnderpassGlyph(
                        p, primaryDir, isOverpass,
                        time, proximity, thick, aa, glowStr,
                        accumRgb, accumAlpha);
                }
                else
                {
                    RenderWingBankGlyph(
                        p, primaryDir,
                        time, proximity, thick, aa, glowStr,
                        accumRgb, accumAlpha);
                }

                return cgFinalizePremultiplied(accumRgb, accumAlpha, i.color, i.worldPosition);
            }
            ENDCG
        }
    }
}
