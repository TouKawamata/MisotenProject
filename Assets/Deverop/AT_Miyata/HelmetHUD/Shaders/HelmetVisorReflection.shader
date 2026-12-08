// バイザーの映り込み・汚れ（uGUI用）。HelmetVisorReflection と組み合わせて使う。
// 次の3つを1枚で描く。画面そのものは読まない。
//   1. 色味のグラデーション : 画面の上の方にだけ、うっすら色を重ねる（バイザーのコーティング）
//   2. 汚れ・くもり         : ノイズ（または指定した画像）でまだらな薄い曇りを重ねる。画面の中心は避けられる
//   3. 光の筋               : 斜めのぼんやりした明るい帯を2本、加算で明るくする。位置は HelmetVisorReflection がカメラの動きでずらす
// 「重ねて覆う」と「加算で明るくする」を1枚で描くため、乗算済みアルファ（Blend One OneMinusSrcAlpha）で出力する。
Shader "UI/AT_Miyata/HelmetVisorReflection"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}

        _Aspect ("Aspect (width / height)", Float) = 1.7777

        _TintColor ("Tint Color", Color) = (0.3, 0.8, 1, 0.06)
        _TintStart ("Tint Start (0 = 下端, 1 = 上端)", Float) = 0.6

        _SmudgeColor ("Smudge Color", Color) = (0.85, 0.9, 0.95, 0.08)
        _SmudgeScale ("Smudge Scale", Float) = 3
        _SmudgeThreshold ("Smudge Threshold", Float) = 0.45
        _SmudgeClearRadius ("Smudge Clear Radius", Float) = 0.35
        _SmudgeTex ("Smudge Texture", 2D) = "black" {}
        _SmudgeTexWeight ("Smudge Texture Weight", Float) = 0

        _SheenColor ("Sheen Color", Color) = (1, 1, 1, 0.05)
        _SheenAngle ("Sheen Angle (deg)", Float) = 35
        _SheenWidth ("Sheen Width", Float) = 0.08
        _SheenLength ("Sheen Length", Float) = 0.6
        _Sheen1 ("Sheen 1 (xy = 位置, z = 強さの割合)", Vector) = (-0.45, 0.25, 1, 0)
        _Sheen2 ("Sheen 2 (xy = 位置, z = 強さの割合)", Vector) = (-0.3, 0.3, 0.5, 0)
        _SheenOffset ("Sheen Offset", Vector) = (0, 0, 0, 0)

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

            float _Aspect;

            fixed4 _TintColor;
            float _TintStart;

            fixed4 _SmudgeColor;
            float _SmudgeScale;
            float _SmudgeThreshold;
            float _SmudgeClearRadius;
            sampler2D _SmudgeTex;
            float4 _SmudgeTex_ST;
            float _SmudgeTexWeight;

            fixed4 _SheenColor;
            float _SheenAngle;
            float _SheenWidth;
            float _SheenLength;
            float4 _Sheen1;
            float4 _Sheen2;
            float4 _SheenOffset;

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

            float Hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = Hash(i);
                float b = Hash(i + float2(1, 0));
                float c = Hash(i + float2(0, 1));
                float d = Hash(i + float2(1, 1));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            // 4段重ねたノイズ（0～1）
            float Fbm(float2 p)
            {
                float sum = 0.0;
                float amplitude = 0.5;
                for (int k = 0; k < 4; k++)
                {
                    sum += ValueNoise(p) * amplitude;
                    p = p * 2.03 + float2(17.1, 9.7);
                    amplitude *= 0.5;
                }
                return sum / 0.9375;
            }

            // 1本の光の筋。center を中心に、angle の向きに伸びるぼんやりした帯
            float Sheen(float2 p, float2 center, float2 along, float2 across)
            {
                float2 d = p - center;
                float t = dot(d, across) / max(_SheenWidth, 0.0001);
                float s = dot(d, along) / max(_SheenLength, 0.0001);
                return exp(-t * t) * exp(-s * s);
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // 画面の高さを1とした座標（中心が0、横は縦横比のぶん広い）
                float2 p = (i.uv - 0.5) * float2(_Aspect, 1.0);

                // 1. 色味のグラデーション
                float tintAlpha = smoothstep(_TintStart, 1.0, i.uv.y) * _TintColor.a;
                float3 color = _TintColor.rgb * tintAlpha;
                float alpha = tintAlpha;

                // 2. 汚れ・くもり
                float noise = Fbm(p * _SmudgeScale + float2(3.7, 1.3));
                float procedural = smoothstep(_SmudgeThreshold, 1.0, noise);
                float4 tex = tex2D(_SmudgeTex, TRANSFORM_TEX(i.uv, _SmudgeTex));
                float textured = dot(tex.rgb, float3(0.3333, 0.3333, 0.3334)) * tex.a;
                float smudge = lerp(procedural, textured, saturate(_SmudgeTexWeight));
                float clearMask = smoothstep(_SmudgeClearRadius, _SmudgeClearRadius + 0.4, length((i.uv - 0.5) * 2.0));
                float smudgeAlpha = smudge * clearMask * _SmudgeColor.a;
                color = _SmudgeColor.rgb * smudgeAlpha + color * (1.0 - smudgeAlpha);
                alpha = smudgeAlpha + alpha * (1.0 - smudgeAlpha);

                // 3. 光の筋（加算）
                float angle = radians(_SheenAngle);
                float2 along = float2(cos(angle), sin(angle));
                float2 across = float2(-along.y, along.x);
                float2 offset = _SheenOffset.xy;
                float sheen = Sheen(p, _Sheen1.xy + offset, along, across) * _Sheen1.z
                            + Sheen(p, _Sheen2.xy + offset, along, across) * _Sheen2.z;
                color += _SheenColor.rgb * sheen * _SheenColor.a;

                // 全体の色（Graphic.color）を掛ける。乗算済みアルファなので色にもアルファを掛ける
                color *= i.color.rgb * i.color.a;
                alpha *= i.color.a;
                return fixed4(color, alpha);
            }
            ENDCG
        }
    }
}
