// ヘルメット内から見ている感じを出す、画面全体に重ねるオーバーレイ（uGUI用）。HelmetVisorOverlay と組み合わせて使う。
// 次の3つを1枚で描く。どれも画面の上に暗さ（または色）を重ねるだけで、画面そのものは読まない。
//   1. ビネット      : 画面の縁を楕円状に暗くする。上下を左右より強くできる
//   2. バイザーの縁   : 角の丸い四角の「のぞき窓」の外側を暗い色で覆う（ヘルメットのフレーム）
//   3. 縁の光        : のぞき窓の内側の縁に沿って細く光る線（バイザーのふち）
// パラメータは HelmetVisorOverlay が毎フレーム マテリアルに書き込む。
Shader "UI/AT_Miyata/HelmetVisorOverlay"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}

        _Aspect ("Aspect (width / height)", Float) = 1.7777

        _VignetteColor ("Vignette Color", Color) = (0, 0, 0, 1)
        _VignetteIntensity ("Vignette Intensity", Range(0, 1)) = 0.6
        _VignetteRadius ("Vignette Radius", Float) = 0.75
        _VignetteSoftness ("Vignette Softness", Float) = 0.6
        _VignetteScale ("Vignette Scale (x = 左右, y = 上下)", Vector) = (0.85, 1.15, 0, 0)

        _FrameColor ("Frame Color", Color) = (0.02, 0.02, 0.03, 0.9)
        _FrameInset ("Frame Inset (x = 左右, y = 上下。画面の高さ基準)", Vector) = (0.02, 0.03, 0, 0)
        _FrameCornerRadius ("Frame Corner Radius", Float) = 0.35
        _FrameSoftness ("Frame Softness", Float) = 0.04

        _RimColor ("Rim Color", Color) = (0.4, 0.85, 1, 0.25)
        _RimWidth ("Rim Width", Float) = 0.006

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
        Blend SrcAlpha OneMinusSrcAlpha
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

            float _Aspect;

            fixed4 _VignetteColor;
            float _VignetteIntensity;
            float _VignetteRadius;
            float _VignetteSoftness;
            float4 _VignetteScale;

            fixed4 _FrameColor;
            float4 _FrameInset;
            float _FrameCornerRadius;
            float _FrameSoftness;

            fixed4 _RimColor;
            float _RimWidth;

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

            // 角の丸い四角までの距離（内側が負）
            float RoundedBoxDistance(float2 p, float2 halfSize, float radius)
            {
                radius = min(radius, min(halfSize.x, halfSize.y));
                float2 q = abs(p) - halfSize + radius;
                return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - radius;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // 1. ビネット：中心が0、上下左右の端が1になる座標で楕円の距離を取る
                float2 centered = (i.uv - 0.5) * 2.0;
                float vignetteDistance = length(centered * _VignetteScale.xy);
                float vignette = smoothstep(_VignetteRadius, _VignetteRadius + max(_VignetteSoftness, 0.0001), vignetteDistance);
                vignette *= _VignetteIntensity * _VignetteColor.a;

                // 2. バイザーの縁：画面の高さを1とした座標（横は縦横比のぶん広い）で、のぞき窓までの距離を取る
                float2 screenPos = (i.uv - 0.5) * float2(_Aspect, 1.0);
                float2 halfSize = max(float2(_Aspect * 0.5, 0.5) - _FrameInset.xy, 0.001);
                float frameDistance = RoundedBoxDistance(screenPos, halfSize, _FrameCornerRadius);
                float softness = max(_FrameSoftness, 0.0001);
                float frame = smoothstep(-softness, softness, frameDistance) * _FrameColor.a;

                // 暗い層をまとめる（ビネットとフレームを重ねる）
                float darkAlpha = 1.0 - (1.0 - vignette) * (1.0 - frame);
                float frameWeight = frame / max(vignette + frame, 0.0001);
                float3 darkColor = lerp(_VignetteColor.rgb, _FrameColor.rgb, frameWeight);

                // 3. 縁の光：のぞき窓の内側、縁から少し入ったところに細い線
                float rimCenter = frameDistance + softness + _RimWidth;
                float rim = 1.0 - smoothstep(0.0, max(_RimWidth, 0.0001), abs(rimCenter));
                rim *= _RimColor.a;

                // 縁の光を暗い層の上に重ねる
                float outAlpha = rim + darkAlpha * (1.0 - rim);
                float3 outColor = (_RimColor.rgb * rim + darkColor * darkAlpha * (1.0 - rim)) / max(outAlpha, 0.0001);

                fixed4 color = fixed4(outColor, outAlpha);
                color *= i.color;
                return color;
            }
            ENDCG
        }
    }
}
