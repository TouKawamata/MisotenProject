// HUD をバイザーの内側の曲面に映したように見せる（uGUI用）。HelmetHudVisorProjection と組み合わせて使う。
// HUD 専用カメラで描いた画像（乗算済みアルファ）を、画面全体に曲げて貼る。
//   1. 曲面 : 画面の端ほど HUD が縮み、顔のまわりに回り込んでいるように見せる。端は端のまま（はみ出さない）
//   2. 横の奥行き : 左右の端ほど縦にも縮め、横の表示が奥へ向いているように見せる
//   3. 端の薄まり : 画面の端ほど HUD を薄くする
// 外の景色用のエフェクト（歪み・色収差など）はかからない。
Shader "UI/AT_Miyata/HelmetHudVisorProjection"
{
    Properties
    {
        [PerRendererData] _MainTex ("HUD Texture", 2D) = "black" {}

        _CurveX ("Curve X", Float) = 0.12
        _CurveY ("Curve Y", Float) = 0.06
        _SideShrink ("Side Shrink", Float) = 0.08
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
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;

            float _CurveX;
            float _CurveY;
            float _SideShrink;
            float _Scale;
            float _EdgeFade;

            v2f vert(appdata_t v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord;
                o.color = v.color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // 画面の中心が0、端が±1の座標
                float2 n = (i.uv - 0.5) * 2.0;
                float2 s = n / max(_Scale, 0.01);

                // 1. 曲面：端ほど広い範囲を読む＝端ほど縮む。(1 + curve) で割って、端は端のまま
                float2 q;
                q.x = s.x * (1.0 + _CurveX * s.x * s.x) / (1.0 + _CurveX);
                q.y = s.y * (1.0 + _CurveY * s.y * s.y) / (1.0 + _CurveY);

                // 2. 横の奥行き：左右の端ほど縦にも縮める
                q.y *= 1.0 + _SideShrink * s.x * s.x;

                // HUD の画像の外は何も描かない
                float inside = step(abs(q.x), 1.0) * step(abs(q.y), 1.0);
                fixed4 color = tex2D(_MainTex, q * 0.5 + 0.5) * inside;

                // 3. 端の薄まり
                float fade = 1.0 - _EdgeFade * smoothstep(0.5, 1.4, length(n));

                // 乗算済みアルファなので、色とアルファの両方に薄さを掛ける
                color *= fade * i.color.a;
                color.rgb *= i.color.rgb;
                return color;
            }
            ENDCG
        }
    }
}
