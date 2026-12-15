#ifndef AT_MURAYAMA_COURSE_GUIDE_COMMON_INCLUDED
#define AT_MURAYAMA_COURSE_GUIDE_COMMON_INCLUDED

#include "UnityCG.cginc"
#include "UnityUI.cginc"

#define CG_PI 3.14159265359
#define CG_TWO_PI 6.28318530718

sampler2D _MainTex;
float4 _ClipRect;

// x: visibility (0..1), y: proximity (0..1), z: displayMode (0=Single, 1=Split), w: contextKind (0=Generic,1=Branch,2=Underpass,3=Overpass,4=Turn)
float4 _GuideParams;
// xy: primaryDir (normalized), zw: secondaryDir (normalized)
float4 _GuideDirs;
// x: highlightSide (0=None,1=Primary,2=Secondary), y: isCardinalPrimary (0/1), z: glowStrength, w: animSpeed
float4 _GuideFlags;
// x: edgeThickness, y: edgeMargin, z: lineThicknessScale, w: aspect (width/height)
float4 _GuideStyle;
float4 _GuidePrimaryColor;
float4 _GuideSecondaryColor;
float4 _GuideWarningColor;
// x: rawTime, y: animTime
float4 _GuideTime;

struct cg_appdata
{
    float4 vertex : POSITION;
    float4 color  : COLOR;
    float2 uv     : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct cg_v2f
{
    float4 vertex        : SV_POSITION;
    fixed4 color         : COLOR;
    float2 uv            : TEXCOORD0;
    float4 worldPosition : TEXCOORD1;
    UNITY_VERTEX_OUTPUT_STEREO
};

cg_v2f cg_vert(cg_appdata v)
{
    cg_v2f o;
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.worldPosition = v.vertex;
    o.vertex = UnityObjectToClipPos(v.vertex);
    o.uv = v.uv;
    o.color = v.color;
    return o;
}

float2 cgSafeNormalize(float2 v, float2 fallback)
{
    float len = length(v);
    return len > 1e-4 ? (v / len) : fallback;
}

// 点 p を「+X = dir、+Y = 左90度」のローカル座標へ変換する
float2 cgToDirSpace(float2 p, float2 dir)
{
    float2 d = cgSafeNormalize(dir, float2(1.0, 0.0));
    float2 perp = float2(-d.y, d.x);
    return float2(dot(p, d), dot(p, perp));
}

// アスペクト補正済みの [-1, 1] 座標（短辺が -1..1）
float2 cgCenteredCoords(float2 uv)
{
    float2 p = uv * 2.0 - 1.0;
    float aspect = max(_GuideStyle.w, 0.25);
    if (aspect >= 1.0)
    {
        p.x *= aspect;
    }
    else
    {
        p.y /= aspect;
    }
    return p;
}

float cgSdSegment(float2 p, float2 a, float2 b)
{
    float2 pa = p - a;
    float2 ba = b - a;
    float denom = max(dot(ba, ba), 1e-6);
    float h = saturate(dot(pa, ba) / denom);
    return length(pa - ba * h);
}

float cgSdBox(float2 p, float2 b)
{
    float2 d = abs(p) - b;
    return length(max(d, 0.0)) + min(max(d.x, d.y), 0.0);
}

float cgSdRoundedBox(float2 p, float2 b, float r)
{
    float2 q = abs(p) - b + r;
    return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r;
}

float cgSdCircle(float2 p, float r)
{
    return length(p) - r;
}

float cgSdRing(float2 p, float r, float halfWidth)
{
    return abs(length(p) - r) - halfWidth;
}

// +X 方向を中心とした対称円弧（halfAngle はラジアン、0..PI）
float cgSdArcX(float2 p, float radius, float halfAngle, float halfThick)
{
    float2 q = float2(p.x, abs(p.y));
    float scx = cos(halfAngle);
    float scy = sin(halfAngle);
    float distCenter;
    if (scy * q.x > scx * q.y)
    {
        distCenter = abs(length(q) - radius);
    }
    else
    {
        distCenter = length(q - float2(scx, scy) * radius);
    }
    return distCenter - halfThick;
}

// 正六角形 SDF
float cgSdHex(float2 p, float r)
{
    const float3 k = float3(-0.866025404, 0.5, 0.577350269);
    p = abs(p);
    p -= 2.0 * min(dot(k.xy, p), 0.0) * k.xy;
    p -= float2(clamp(p.x, -k.z * r, k.z * r), r);
    return length(p) * sign(p.y);
}

// SDF から (シャープ本体, ソフトグロー) を生成する
float2 cgStrokeAndGlow(float sd, float aa, float glowWidth, float glowStrength)
{
    float core = 1.0 - smoothstep(-aa, aa, sd);
    float glow = exp(-max(sd, 0.0) / max(glowWidth, 0.004)) * glowStrength;
    return float2(core, glow);
}

// 色加算ヘルパー（白芯＋にじみ発光を乗算済みアルファ向けに合成）
void cgAccumulateLayer(
    inout float3 accumRgb,
    inout float accumAlpha,
    float core,
    float glow,
    float3 baseColor,
    float intensity,
    float coreWhiteness)
{
    float c = saturate(core) * intensity;
    float g = saturate(glow) * intensity * 0.55;
    float3 coreCol = lerp(baseColor, float3(1.0, 1.0, 1.0), coreWhiteness * saturate(core));
    accumRgb += coreCol * c + baseColor * g;
    accumAlpha = saturate(accumAlpha + c * 0.95 + g * 0.48);
}

float cgGetClipAlpha(float4 worldPos)
{
#ifdef UNITY_UI_CLIP_RECT
    return UnityGet2DClipping(worldPos.xy, _ClipRect);
#else
    return 1.0;
#endif
}

// HelmetHUD の RenderTexture と Screen Space Overlay の両方で一致する乗算済みアルファ出力
fixed4 cgFinalizePremultiplied(float3 accumRgb, float accumAlpha, float4 vertexColor, float4 worldPos)
{
    float vis = saturate(_GuideParams.x) * vertexColor.a * cgGetClipAlpha(worldPos);
    float outAlpha = saturate(accumAlpha) * vis;
    float3 outRgb = accumRgb * vertexColor.rgb * vis;
    // 極端に白飛びしないようソフトクランプしつつ、乗算済みアルファ規則（rgb <= alpha 前提の穏やかな発光）を保つ
    outRgb = min(outRgb, float3(1.8, 1.8, 1.8) * max(outAlpha, 0.001));
    return fixed4(outRgb, outAlpha);
}

#endif
