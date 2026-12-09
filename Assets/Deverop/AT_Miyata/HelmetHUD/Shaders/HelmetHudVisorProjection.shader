// HUD をバイザーの内側に映したように見せる（uGUI用）。HelmetHudVisorProjection と組み合わせて使う。
// HUD 専用カメラで描いた画像（乗算済みアルファ）を、画面全体に貼る。曲げる計算は軽くするためにやめた（2026-12-09）。
//   1. 大きさ : HUD 全体の大きさを変える（頂点シェーダーで計算する）
//   2. 端の薄まり : 画面の端ほど HUD を薄くする
// 外の景色用のエフェクト（歪み・色収差など）はかからない。
Shader "UI/AT_Miyata/HelmetHudVisorProjection"
{
    Properties
    {
        [PerRendererData] _MainTex ("HUD Texture", 2D) = "black" {}

        _Scale ("Scale", Float) = 1
        _EdgeFade ("Edge Fade", Float) = 0.25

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

            struct appdata_t
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 centered : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;

            float _Scale;
            float _EdgeFade;

            v2f vert(appdata_t v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.vertex = UnityObjectToClipPos(v.vertex);
                // 画面の中心が0、端が±1の座標（端の薄まり用）
                o.centered = (v.texcoord - 0.5) * 2.0;
                // 大きさ：中心を基準に読む範囲を広げる・狭める
                o.uv = o.centered / max(_Scale, 0.01) * 0.5 + 0.5;
                o.color = v.color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // HUD の画像の外（大きさを 1 より小さくしたとき）は何も描かない
                float2 inRange = step(abs(i.uv - 0.5), 0.5);
                fixed4 color = tex2D(_MainTex, i.uv) * (inRange.x * inRange.y);

                // 2. 端の薄まり
                float fade = 1.0 - _EdgeFade * smoothstep(0.5, 1.4, length(i.centered));

                // 乗算済みアルファなので、色とアルファの両方に薄さを掛ける
                color *= fade * i.color.a;
                color.rgb *= i.color.rgb;
                return color;
            }
            ENDCG
        }
    }
}
