#ifndef SPEED_RING_PATTERN_A_STREAM_INCLUDED
#define SPEED_RING_PATTERN_A_STREAM_INCLUDED

#include "SpeedRingCommon.hlsl"

// ============================================================================
// 案A：スタンダード・ストリーム（現仕様ベース洗練型）
// ・加速：左右外周を下から上へ高速に駆け上がるシャープな発光ストリーク＆矢じり光線＋微粒子
// ・減速：左右外周を上から下へ重く滴り落ちるデバフ線＆下降ストリーク＋ダークエッジ
// ============================================================================

float SR_StreamLayer(float2 uv, float time, float flowDir, float colCount, float speedMul, float seed, out float headGlow)
{
    float colPos = uv.x * colCount;
    float colId  = floor(colPos);
    float colU   = frac(colPos) - 0.5; // -0.5..0.5

    float rnd1 = SR_Hash11(colId * 13.37 + seed);
    float rnd2 = SR_Hash11(colId * 29.71 + seed + 7.1);
    float rnd3 = SR_Hash11(colId * 53.19 + seed + 19.4);

    // レーンごとに位置を微妙にジッターして機械的な均等並びを回避
    float xOffset = (rnd1 - 0.5) * 0.45;
    float dx = abs(colU - xOffset);

    // flowDir = +1 なら下から上へ移動（uv.y - t）、-1 なら上から下へ移動（uv.y + t）
    float spd = (0.75 + rnd2 * 0.9) * speedMul;
    float scrollY = uv.y * (1.2 + rnd3 * 1.1) - flowDir * time * spd + rnd1 * 10.0;
    float cellY = frac(scrollY);
    float cellIdY = floor(scrollY);
    float spawnRnd = SR_Hash21(float2(colId + seed, cellIdY));

    // スパースにして画面がうるさくならないようにする
    float active = step(0.38, spawnRnd);

    // ストリークの進行方向先端（flowDir>0 なら cellY=1 側、flowDir<0 なら cellY=0 側）
    float prog = (flowDir > 0.0) ? cellY : (1.0 - cellY); // 0=尾, 1=先端

    // 尾が長く先端がシャープに尖る形状
    float tailFade = smoothstep(0.05, 0.72, prog) * (1.0 - smoothstep(0.86, 0.98, prog));
    float headZone = smoothstep(0.70, 0.90, prog) * (1.0 - smoothstep(0.90, 0.99, prog));

    // 矢じり風のわずかな広がり（先端手前で少し太く、先端で鋭く収束）
    float baseWidth = lerp(0.035, 0.095, rnd2);
    float arrowWidth = baseWidth * (0.45 + 0.95 * tailFade) + headZone * 0.065 * (1.0 - smoothstep(0.82, 0.96, prog));

    float core = 1.0 - smoothstep(arrowWidth * 0.35, arrowWidth, dx);
    float halo = 1.0 - smoothstep(arrowWidth * 0.5, arrowWidth * 3.2, dx);

    headGlow = headZone * core * active;
    return (core * 0.85 + halo * 0.35) * tailFade * active;
}

SpeedRingPatternOutput SR_EvaluatePatternA(float2 uv, float edgeMask)
{
    SpeedRingPatternOutput o = SR_EmptyPatternOutput();

    float time       = _SpeedRingPostTime;
    float patInt     = _SpeedRingPatternParams.x;
    float speed      = _SpeedRingPatternParams.y;
    float flowDir    = (_SpeedRingPatternParams.z >= 0.0) ? 1.0 : -1.0;
    float scale      = max(_SpeedRingPatternParams.w, 0.25);
    float isDecel    = step(0.5, _SpeedRingPostMode);

    // 左右外周の幅は _SpeedRingFeelParams.z（初期値 0.19）から調整可能
    float sideWidth = clamp(_SpeedRingFeelParams.z, 0.05, 0.50);
    float sideMask = SR_ComputeSideMask(uv, sideWidth, sideWidth * 0.58);
    float areaMask = saturate(sideMask * smoothstep(0.08, 0.45, edgeMask));

    float head1 = 0.0;
    float head2 = 0.0;
    float head3 = 0.0;

    // 3層パララックス（近景シャープ・中景繊細・遠景極細）
    float layer1 = SR_StreamLayer(uv, time, flowDir, 22.0 * scale, speed * 1.25, 1.0,  head1);
    float layer2 = SR_StreamLayer(uv, time, flowDir, 38.0 * scale, speed * 0.90, 17.3, head2);
    float layer3 = SR_StreamLayer(uv, time, flowDir, 62.0 * scale, speed * 0.62, 43.9, head3);

    float combined = saturate(layer1 * 0.72 + layer2 * 0.55 + layer3 * 0.35);
    float headBoost = saturate(head1 + head2 * 0.70 + head3 * 0.45);

    // 微細な上昇/下降パーティクル粒
    float2 pGrid = float2(uv.x * 46.0 * scale, uv.y * 18.0 * scale - flowDir * time * speed * 1.6);
    float2 pId = floor(pGrid);
    float2 pUv = frac(pGrid) - 0.5;
    float pRnd = SR_Hash21(pId + 91.2);
    float pDot = (1.0 - smoothstep(0.04, 0.18, length(pUv * float2(1.0, 2.2)))) * step(0.84, pRnd);

    float intensity = saturate((combined + pDot * 0.38) * areaMask * patInt);

    if (isDecel > 0.5)
    {
        // 減速：濁りすぎないクリーンな縁取り＋シャープな下降デバフストリーク
        float darkStreak = saturate((layer1 * 0.65 + layer2 * 0.35) * areaMask * patInt);
        o.darkTint  = _SpeedRingVignetteColor.rgb * 0.35h;
        o.darkAlpha = (half)saturate(darkStreak * 0.24);

        half3 lineCol = lerp(_SpeedRingPatternColor.rgb, _SpeedRingAccentColor.rgb, (half)saturate(headBoost * 0.65));
        o.emissiveColor = lineCol;
        o.emissiveAlpha = (half)saturate(intensity * 0.78);
    }
    else
    {
        // 加速：軽やかで爽快なネオン発光ストリーク＋白熱コア先端
        half3 lineCol = lerp(_SpeedRingPatternColor.rgb, _SpeedRingAccentColor.rgb, (half)saturate(headBoost * 0.85 + pDot * 0.45));
        o.emissiveColor = lineCol;
        o.emissiveAlpha = (half)saturate(intensity * 0.82);
    }

    return o;
}

#endif // SPEED_RING_PATTERN_A_STREAM_INCLUDED
