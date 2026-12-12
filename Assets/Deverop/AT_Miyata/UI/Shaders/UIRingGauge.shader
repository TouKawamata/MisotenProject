// リング状のプログレスゲージ（uGUI用）。RingGaugeGraphic と組み合わせて使う。
// パラメータは頂点データで渡すので、1つのマテリアルを複数のゲージで共有できる。
//   TEXCOORD0    : xy = 四角形内のUV（0～1）, z = 目印の位置(0～1。負なら引かない), w = 目印の太さ(ピクセル)
//   TEXCOORD1    : x = 進捗(0～1), y = 内径, z = 外径（半径1 = 四角形の端）, w = 目印がリングからはみ出す長さ
//   TEXCOORD2    : x = 開始角(rad, 0 = 真下), y = 弧の長さ(rad), z = 向き(+1 = 下→右→上（反時計回り） / -1 = 下→左→上（時計回り）)
//                  w = 目印の色（RGB を 8bit ずつ詰めた数 r*65536 + g*256 + b）
//   TEXCOORD3    : 色が付いた部分の色
//   TANGENT      : 色が付く前の部分の色
//   COLOR        : 全体に掛かる色（Graphic.color と CanvasGroup のアルファ）
// 光（にじみ・芯の明るさ）はマテリアルの値で渡す（頂点データに空きがないため）。RingGaugeGraphic がゲージごとにマテリアルを複製して値を入れる。
//   HUD 専用カメラは HDR・Bloom を使わないので、光はこのシェーダーの中で描く。
Shader "UI/AT_Miyata/RingGauge"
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

        _GlowWidth ("Glow Width", Float) = 0.05
        _GlowStrength ("Glow Strength", Float) = 0
        _CoreBrightness ("Core Brightness", Float) = 0

        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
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
        // アルファは One OneMinusSrcAlpha で重ねる（透明な RenderTexture に描いたとき、乗算済みアルファとして正しい濃さが残るように。ヘルメットHUD用）
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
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
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            #define TWO_PI 6.28318530718

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float4 uv       : TEXCOORD0;
                float4 gauge    : TEXCOORD1;
                float4 arc      : TEXCOORD2;
                float4 fill     : TEXCOORD3;
                float4 empty    : TANGENT;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex        : SV_POSITION;
                fixed4 color         : COLOR;
                float4 uv            : TEXCOORD0;
                float4 gauge         : TEXCOORD1;
                float4 arc           : TEXCOORD2;
                float4 fill          : TEXCOORD3;
                float4 empty         : TEXCOORD4;
                float4 worldPosition : TEXCOORD5;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float4 _ClipRect;
            float _GlowWidth;
            float _GlowStrength;
            float _CoreBrightness;

            v2f vert(appdata_t v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.worldPosition = v.vertex;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                o.uv = v.uv;
                o.gauge = v.gauge;
                o.arc = v.arc;
                o.fill = v.fill;
                o.empty = v.empty;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float progress = saturate(i.gauge.x);
                float innerR = i.gauge.y;
                float outerR = i.gauge.z;
                float startAngle = i.arc.x;
                float arcLength = i.arc.y;
                float direction = i.arc.z;

                // 中心が(0,0)、端が半径1になる座標
                float2 p = i.uv.xy * 2.0 - 1.0;
                float r = length(p);

                // 1ピクセル分の幅（アンチエイリアス用）
                float aa = max(fwidth(r), 1e-5);

                // リングの太さ方向のマスク
                float ringMask = smoothstep(innerR - aa, innerR + aa, r)
                               * (1.0 - smoothstep(outerR - aa, outerR + aa, r));

                // 角度：真下を0とし、向きに沿って0～2πで増える
                float angle = atan2(p.x, -p.y) * direction - startAngle;
                angle -= TWO_PI * floor(angle / TWO_PI);

                // 角度の差を「ピクセル数」に直してアンチエイリアスする
                float pixelScale = r / aa;

                // ゲージとして使う弧の範囲
                float arcMask = saturate((arcLength - angle) * pixelScale + 0.5);

                // 色が付いている範囲
                float fillEnd = arcLength * progress;
                float fillMask = saturate((fillEnd - angle) * pixelScale + 0.5) * step(1e-4, progress);

                // 芯の明るさ：色が付いた部分の、太さの真ん中ほど白に近づける
                float4 fillColor = i.fill;
                float halfWidth = max((outerR - innerR) * 0.5, 1e-4);
                float core = saturate(1.0 - abs(r - (innerR + outerR) * 0.5) / halfWidth);
                fillColor.rgb = lerp(fillColor.rgb, 1.0, saturate(_CoreBrightness) * core * core);

                float4 col = lerp(i.empty, fillColor, fillMask);
                col.a *= ringMask * arcMask;

                // にじみ：色が付いた部分（弧）からの距離に応じて、ゲージの色の光を広げる
                if (_GlowStrength > 0.0 && progress > 1e-4)
                {
                    float radialOut = max(max(innerR - r, r - outerR), 0.0);
                    float angularOut = 0.0;
                    if (angle > fillEnd)
                    {
                        angularOut = min(angle - fillEnd, TWO_PI - angle);
                    }
                    float dist = length(float2(radialOut, angularOut * r));
                    float glow = exp(-dist / max(_GlowWidth, 1e-4)) * _GlowStrength * i.fill.a;
                    glow = saturate(glow) * (1.0 - fillMask * ringMask * arcMask);

                    // 光をリングの下に敷く（色は乗算済みで足してから、アルファで割り戻す）
                    float3 premul = col.rgb * col.a + i.fill.rgb * glow * (1.0 - col.a);
                    col.a = col.a + glow * (1.0 - col.a);
                    col.rgb = premul / max(col.a, 1e-4);
                }

                // 目印の線（弧の上の1か所に、半径方向の線を引く。リングから少しはみ出す）
                float markerPos = i.uv.z;
                if (markerPos >= 0.0)
                {
                    float markerWidth = i.uv.w;
                    float overhang = i.gauge.w;
                    float markerAngle = arcLength * saturate(markerPos);
                    // 角度の差を、円周に沿ったピクセル数に直す
                    float d = abs(angle - markerAngle);
                    d = min(d, TWO_PI - d);
                    float markerMask = saturate(markerWidth * 0.5 - d * pixelScale + 0.5);
                    markerMask *= smoothstep(innerR - overhang - aa, innerR - overhang + aa, r)
                                 * (1.0 - smoothstep(outerR + overhang - aa, outerR + overhang + aa, r));

                    float packed = i.arc.w;
                    float3 markerColor = float3(floor(packed / 65536.0), fmod(floor(packed / 256.0), 256.0), fmod(packed, 256.0)) / 255.0;
                    col = lerp(col, float4(markerColor, 1.0), markerMask);
                }

                col *= i.color;

                #ifdef UNITY_UI_CLIP_RECT
                col.a *= UnityGet2DClipping(i.worldPosition.xy, _ClipRect);
                #endif

                #ifdef UNITY_UI_ALPHACLIP
                clip(col.a - 0.001);
                #endif

                return col;
            }
            ENDCG
        }
    }
}
