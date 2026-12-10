// ヘルメットHUDの円の飾り（HudRingLayer）を描く uGUI 用シェーダー。
// 形の値は頂点データ（TEXCOORD1・2）で受け取るので、同じマテリアルの円はまとめて描ける。
// 線・点線・目盛りの3種類。中心が (0,0)、四角形の端が半径1の座標で計算する。
// 出力は乗算済みアルファ（ヘルメットHUDの RenderTexture にそのまま重ねられるように）。
Shader "HelmetHud/RingLayer"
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
            Name "Default"

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT

            #define TWO_PI 6.28318530718

            struct appdata_t
            {
                float4 vertex : POSITION;
                float4 color  : COLOR;
                float2 uv     : TEXCOORD0;
                float4 shape  : TEXCOORD1; // x:種類（0線 1点線 2目盛り） y:半径 z:太さ（目盛りは長さ） w:数
                float4 detail : TEXCOORD2; // x:埋める割合 y:始まりの角度（ラジアン） z:長い目盛りの間隔 w:長い目盛りの長さの倍率
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex        : SV_POSITION;
                fixed4 color         : COLOR;
                float2 uv            : TEXCOORD0;
                float4 shape         : TEXCOORD1;
                float4 detail        : TEXCOORD2;
                float4 worldPosition : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float4 _ClipRect;

            v2f vert(appdata_t v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.worldPosition = v.vertex;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                o.uv = v.uv;
                o.shape = v.shape;
                o.detail = v.detail;
                return o;
            }

            // 半径 inner～outer の帯（なめらかな縁）
            float Band(float r, float inner, float outer, float aa)
            {
                return smoothstep(inner - aa, inner + aa, r) * (1.0 - smoothstep(outer - aa, outer + aa, r));
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float type = i.shape.x;
                float radius = i.shape.y;
                float thickness = max(i.shape.z, 1e-4);
                float count = max(i.shape.w, 1.0);
                float fillRatio = saturate(i.detail.x);
                float startAngle = i.detail.y;
                float majorEvery = i.detail.z;
                float majorScale = i.detail.w;

                float2 p = i.uv * 2.0 - 1.0;
                float r = length(p);
                float aa = max(fwidth(r), 1e-5);

                // 角度：真上を0として時計回りに 0～1
                float angle = atan2(p.x, p.y) - startAngle;
                float t = angle / TWO_PI;
                t -= floor(t);

                // 1区切りの長さを、この半径でのピクセル数に直す（角度方向のなめらかな縁に使う）
                float pixelsPerSegment = TWO_PI * r / (count * aa);

                float mask;
                if (type < 0.5)
                {
                    // 線
                    mask = Band(r, radius - thickness * 0.5, radius + thickness * 0.5, aa);
                }
                else if (type < 1.5)
                {
                    // 点線（区切りの最初から fillRatio の分だけ描く）
                    float f = frac(t * count);
                    float inside = min(f, fillRatio - f);
                    float angular = saturate(inside * pixelsPerSegment + 0.5);
                    mask = Band(r, radius - thickness * 0.5, radius + thickness * 0.5, aa) * angular * step(0.001, fillRatio);
                }
                else
                {
                    // 目盛り（区切りの中心に幅 fillRatio の線。半径から内側へ伸ばす）
                    float s = t * count;
                    float index = floor(s + 0.5);
                    float f = s - index;
                    float inside = fillRatio * 0.5 - abs(f);
                    float angular = saturate(inside * pixelsPerSegment + 0.5);

                    float isMajor = 0.0;
                    if (majorEvery >= 1.0)
                    {
                        float m = fmod(index, majorEvery);
                        isMajor = step(m, 0.5) + step(majorEvery - 0.5, m);
                    }
                    float tickLength = thickness * lerp(1.0, majorScale, saturate(isMajor));
                    mask = Band(r, radius - tickLength, radius, aa) * angular;
                }

                fixed4 color = i.color;
                color.a *= mask;

                #ifdef UNITY_UI_CLIP_RECT
                color.a *= UnityGet2DClipping(i.worldPosition.xy, _ClipRect);
                #endif

                // 乗算済みアルファで出す
                color.rgb *= color.a;
                return color;
            }
            ENDCG
        }
    }
}
