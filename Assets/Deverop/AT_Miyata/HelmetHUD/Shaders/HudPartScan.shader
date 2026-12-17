// 起動アニメ（HudPartBoot）の横縞。UI の写しに使い、元の絵の形（テクスチャのアルファ）の中にだけ、流れる横縞を光らせる。
// 出力は乗算済みアルファ（Blend One OneMinusSrcAlpha）。ミニマップの RT（乗算済み）・普通のスプライトのどちらでも、アルファだけを見る。
Shader "HelmetHud/PartScan"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _LineSpacing ("Line Spacing (px)", Float) = 4
        _ScrollSpeed ("Scroll Speed (px/s)", Float) = 120
        _Sharpness ("Sharpness", Range(1, 8)) = 3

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
            #pragma target 3.0

            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                float4 screen : TEXCOORD1;
            };

            sampler2D _MainTex;
            float4 _Color;
            float _LineSpacing;
            float _ScrollSpeed;
            float _Sharpness;

            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color * _Color;
                o.screen = ComputeScreenPos(o.vertex);
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                float shape = tex2D(_MainTex, i.uv).a;

                // 画面の縦の位置（px）で横縞を作り、下へ流す
                float y = i.screen.y / max(i.screen.w, 1e-5) * _ScreenParams.y;
                float wave = 0.5 + 0.5 * sin((y + _Time.y * _ScrollSpeed) * UNITY_PI * 2.0 / max(_LineSpacing, 1.0));
                float stripe = pow(wave, _Sharpness);

                float alpha = shape * stripe * i.color.a;
                return float4(i.color.rgb * alpha, alpha * 0.5);
            }
            ENDCG
        }
    }
}
