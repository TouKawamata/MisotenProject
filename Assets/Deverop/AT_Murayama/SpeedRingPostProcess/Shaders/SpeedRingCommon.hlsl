#ifndef SPEED_RING_COMMON_INCLUDED
#define SPEED_RING_COMMON_INCLUDED

// ============================================================================
// SpeedRingPostProcess - Common HLSL Utilities & Shared Layers（案A専用スリム版）
// 案A（スタンダード・ストリーム）で使用する共通関数・ビネット・色調・合成のみを保持。
// ============================================================================

// グローバルシェーダー変数（SpeedRingPostProcessGlobals.cs から制御）
float  _SpeedRingPostStrength;   // 総合強度 [0..1]（ConditionalFullScreenFeature の閾値判定対象）
float  _SpeedRingPostTime;       // 演出用アニメーション時間（ポーズ/EditMode対応）
float  _SpeedRingPostImpact;     // 通過瞬間フラッシュパルス [0..1]
float  _SpeedRingPostMode;       // 0 = 加速 (Buff), 1 = 減速 (Debuff)

half4  _SpeedRingVignetteColor;  // ビネット色（RGBA, a = 基本濃さ）
half4  _SpeedRingPatternColor;   // ストリーク発光色（HDR対応）
half4  _SpeedRingAccentColor;    // ストリーク先端・粒子ハイライト色（HDR対応）

float4 _SpeedRingVignetteParams; // x:Intensity, y:CenterClearRadius, z:EdgeSoftness, w:DarkenEdge
float4 _SpeedRingPatternParams;  // x:PatternIntensity, y:ScrollSpeed, z:FlowDirection(+1上/-1下), w:Scale
float4 _SpeedRingFeelParams;     // x:ImpactFlashIntensity, y:Desaturation, z:SideWidth, w:ContrastBoost

struct SpeedRingPatternOutput
{
    half3 emissiveColor; // 発光色
    half  emissiveAlpha; // 発光合成アルファ
    half3 darkTint;      // 減速時の薄い縁取り色
    half  darkAlpha;     // 縁取り強度
};

SpeedRingPatternOutput SR_EmptyPatternOutput()
{
    SpeedRingPatternOutput o;
    o.emissiveColor = half3(0.0h, 0.0h, 0.0h);
    o.emissiveAlpha = 0.0h;
    o.darkTint      = half3(0.0h, 0.0h, 0.0h);
    o.darkAlpha     = 0.0h;
    return o;
}

// ----------------------------------------------------------------------------
// 決定論的ハッシュ（テクスチャ不要・解像度非依存）
// ----------------------------------------------------------------------------
float SR_Hash11(float p)
{
    p = frac(p * 0.1031);
    p *= p + 33.33;
    p *= p + p;
    return frac(p);
}

float SR_Hash21(float2 p)
{
    float3 p3 = frac(float3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

// ----------------------------------------------------------------------------
// 画面外周マスク群（中央視界クリアを維持）
// ----------------------------------------------------------------------------
float SR_ComputeEdgeMask(float2 uv, float centerClear, float softness)
{
    float2 centered = (uv - 0.5) * 2.0; // -1..1
    float radial = length(centered);
    float boxDist = max(abs(centered.x), abs(centered.y));
    float dist = lerp(radial, boxDist, 0.35);

    float startR = clamp(centerClear, 0.05, 1.15);
    float endR = startR + max(softness, 0.05);
    return smoothstep(startR, endR, dist);
}

float SR_ComputeSideMask(float2 uv, float sideWidth, float feather)
{
    float edgeDistX = min(uv.x, 1.0 - uv.x);
    return 1.0 - smoothstep(max(sideWidth - feather, 0.0), max(sideWidth, 0.01), edgeDistX);
}

// ----------------------------------------------------------------------------
// ビネット・色調補正・通過インパクト合成
// ----------------------------------------------------------------------------
half3 SR_ApplyVignetteAndFeel(half3 baseColor, float edgeMask, float strength, float impact)
{
    float isDecel = step(0.5, _SpeedRingPostMode);

    float vigIntensity = _SpeedRingVignetteParams.x;
    float darkenEdge   = _SpeedRingVignetteParams.w;

    float impactFlash  = _SpeedRingFeelParams.x;
    float desatAmount  = _SpeedRingFeelParams.y;
    float contrastAmt  = _SpeedRingFeelParams.w;

    half3 col = baseColor;

    // 1. 外周限定の色調変化（減速はクール寄りの控えめな彩度低下、加速は明暗と彩度の微強調）
    half luma = dot(col, half3(0.2126h, 0.7152h, 0.0722h));
    if (isDecel > 0.5)
    {
        float desatMask = saturate(edgeMask * desatAmount * strength);
        col = lerp(col, luma.xxx * half3(0.95h, 0.96h, 1.02h), (half)desatMask);
    }
    else if (contrastAmt > 0.001)
    {
        float boostMask = saturate((0.20 + 0.80 * edgeMask) * contrastAmt * strength);
        half3 punch = saturate((col - 0.5h) * (1.0h + (half)(boostMask * 0.35)) + 0.5h);
        half3 sat   = lerp(luma.xxx, punch, 1.0h + (half)(boostMask * 0.28));
        col = lerp(col, sat, (half)saturate(strength));
    }

    // 2. 外周引き締め（昼空でもビネット＆ストリークが浮く程度の軽やかなコントラスト確保）
    float darkFactor = saturate(edgeMask * darkenEdge * strength);
    half3 darkGoal = lerp(col * 0.62h, col * (saturate(_SpeedRingVignetteColor.rgb) * 0.40h + 0.45h), 0.65h);
    col = lerp(col, darkGoal, (half)darkFactor);

    // 3. カスタム色ビネット
    float vigAlpha = saturate(edgeMask * vigIntensity * _SpeedRingVignetteColor.a * strength);
    half3 vigCol = _SpeedRingVignetteColor.rgb;
    if (isDecel > 0.5)
    {
        half3 cleanTint = lerp(col * 0.90h, vigCol, 0.62h);
        col = lerp(col, cleanTint, (half)vigAlpha);
    }
    else
    {
        half3 screenCol = 1.0h - (1.0h - saturate(col)) * (1.0h - saturate(vigCol * 0.80h));
        half3 tintBlend = lerp(col, vigCol, 0.38h);
        col = lerp(col, lerp(tintBlend, screenCol, 0.55h), (half)vigAlpha);
    }

    // 4. 通過瞬間インパクトフラッシュ
    if (impact > 0.001 && impactFlash > 0.001)
    {
        float flashEdge = pow(saturate(edgeMask + 0.08), 1.6);
        float flashAmt = saturate(impact * impactFlash * flashEdge);
        half3 flashColor = lerp(_SpeedRingPatternColor.rgb, _SpeedRingAccentColor.rgb, 0.5h);
        col = lerp(col, saturate(col + flashColor * 0.55h), (half)(flashAmt * 0.60));
    }

    return col;
}

half3 SR_CompositePattern(half3 col, SpeedRingPatternOutput pat, float strength)
{
    float isDecel = step(0.5, _SpeedRingPostMode);

    if (pat.darkAlpha > 0.0005h)
    {
        half da = saturate(pat.darkAlpha * (half)strength * 0.72h);
        col = lerp(col, pat.darkTint, da);
    }

    if (pat.emissiveAlpha > 0.0005h)
    {
        half ea = saturate(pat.emissiveAlpha * (half)strength);
        if (isDecel > 0.5)
        {
            col = lerp(col, pat.emissiveColor, ea * 0.62h) + pat.emissiveColor * (ea * 0.16h);
        }
        else
        {
            col = lerp(col, pat.emissiveColor, ea * 0.55h) + pat.emissiveColor * (ea * 0.24h);
        }
    }

    return max(col, half3(0.0h, 0.0h, 0.0h));
}

#endif // SPEED_RING_COMMON_INCLUDED
