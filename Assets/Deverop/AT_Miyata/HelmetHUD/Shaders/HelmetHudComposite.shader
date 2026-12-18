// HUD 専用カメラで描いた RenderTexture を、画面全体の Overlay の Canvas に重ねるシェーダー。
// RenderTexture の中身は乗算済みアルファ（UI の標準シェーダー・TextMeshPro がそうなる）なので、Blend One OneMinusSrcAlpha で重ねる。
// HUD 全体にかける加工（グリッチ・ちらつき・歪みなど）は、ここに足していく。
// _Boot～ は起動アニメ（HelmetHudBoot が毎フレーム入れる）。初期値のままなら、何もしないのと同じ見た目になる。
Shader "HelmetHud/Composite"
{
    Properties
    {
        [PerRendererData] _MainTex ("HUD Texture", 2D) = "black" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)

        [Header(Boot)]
        _BootOpen ("Boot Open (上下に開く 0-1)", Range(0, 1)) = 1
        _BootLineWidth ("Boot Line Width (横に伸びる 0-1)", Range(0, 1)) = 1
        _BootLine ("Boot Line (光の線の明るさ)", Float) = 0
        _BootLineThickness ("Boot Line Thickness (画面の高さに対する割合)", Float) = 0.004
        _BootLineColor ("Boot Line Color", Color) = (0.6, 0.95, 1, 1)
        _BootAlpha ("Boot Alpha (ちらつき)", Range(0, 1)) = 1
        _BootGlitch ("Boot Glitch (ずれ・色ずれ)", Range(0, 1)) = 0
        _BootScan ("Boot Scanline (横縞)", Range(0, 1)) = 0
        _BootSeed ("Boot Seed", Float) = 0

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

            struct appdata
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            sampler2D _MainTex;
            fixed4 _Color;

            float _BootOpen;
            float _BootLineWidth;
            float _BootLine;
            float _BootLineThickness;
            float4 _BootLineColor;
            float _BootAlpha;
            float _BootGlitch;
            float _BootScan;
            float _BootSeed;

            float Hash(float n)
            {
                return frac(sin(n * 12.9898 + 4.1414) * 43758.5453);
            }

            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color * _Color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 uv = i.uv;
                float4 hud;
                if (_BootGlitch > 0.001)
                {
                    // 横の帯ごとに、ときどき左右へずらす。赤と青を少しずらす（色ずれ）
                    float row = floor(uv.y * 36.0);
                    float n = Hash(row + _BootSeed * 17.0);
                    float shift = n > 0.7 ? (Hash(row * 1.7 + _BootSeed * 31.0) - 0.5) * 0.12 * _BootGlitch : 0.0;
                    float2 shifted = uv + float2(shift, 0.0);
                    float split = 0.008 * _BootGlitch;
                    float4 center = tex2D(_MainTex, shifted);
                    float4 red = tex2D(_MainTex, shifted + float2(split, 0.0));
                    float4 blue = tex2D(_MainTex, shifted - float2(split, 0.0));
                    hud = float4(red.r, center.g, blue.b, max(center.a, max(red.a, blue.a)));
                }
                else
                {
                    hud = tex2D(_MainTex, uv);
                }

                // 電源が入る：真ん中の横の線が横へ伸び、上下に開いて HUD が見える
                float thickness = max(_BootLineThickness, 1e-4);
                float dx = abs(uv.x - 0.5);
                float dy = abs(uv.y - 0.5);
                float halfWidth = _BootLineWidth * 0.535;
                float maskX = 1.0 - smoothstep(halfWidth - 0.03, halfWidth, dx);
                float halfOpen = _BootOpen * (0.5 + thickness);
                float reveal = (1.0 - smoothstep(halfOpen - thickness, halfOpen + thickness, dy)) * maskX;

                // 横縞
                float scan = 1.0 - _BootScan * (0.5 + 0.5 * sin(uv.y * 1400.0));

                // 乗算済みのまま、色と濃さを掛ける
                float4 result = hud * float4(i.color.rgb * i.color.a, i.color.a) * (reveal * scan * _BootAlpha);

                // 光の線（開いている縁で光る）
                float glowLine = _BootLine * exp(-abs(dy - halfOpen) / thickness) * maskX;
                result.rgb += _BootLineColor.rgb * glowLine;
                result.a = saturate(result.a + saturate(glowLine) * 0.5);
                return result;
            }
            ENDCG
        }
    }
}
