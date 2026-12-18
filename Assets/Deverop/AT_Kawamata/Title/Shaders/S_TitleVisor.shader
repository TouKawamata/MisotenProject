// 上下の板に沿って六角形と走査線を動かし、閉じた合わせ目を発光させる。
Shader "Misoten/Title Visor"
{
    Properties
    {
        [PerRendererData] _MainTex ("画面画像", 2D) = "white" {}
        _Color ("画像の色", Color) = (1,1,1,1)
        _Aspect ("画面の横÷縦", Float) = 1.77778
        _Elapsed ("経過秒数", Float) = 0
        _PanelColor ("板の色", Color) = (0.093,0.097,0.123,1)
        _HexColor ("六角形の線の色", Color) = (0.19,0.57,0.65,1)
        _HexScale ("画面の高さあたりの六角形の数の目安", Float) = 9
        _HexLineWidth ("六角形の線の太さ", Range(0.001,0.25)) = 0.1
        _EdgeColor ("縁の色", Color) = (0.3,0.85,1,1)
        _PatternStrength ("六角形の濃さ", Range(0,1)) = 1
        _Close ("閉じ具合", Range(0,1)) = 0
        _Seam ("合わせ目の発光の進み具合", Range(0,1)) = 0
        [HideInInspector] _StencilComp ("ステンシル比較", Float) = 8
        [HideInInspector] _Stencil ("ステンシル値", Float) = 0
        [HideInInspector] _StencilOp ("ステンシル操作", Float) = 0
        [HideInInspector] _StencilWriteMask ("書き込みマスク", Float) = 255
        [HideInInspector] _StencilReadMask ("読み取りマスク", Float) = 255
        [HideInInspector] _ColorMask ("色マスク", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("透明部分を除外", Float) = 0
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" }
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
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 localPos : TEXCOORD1;
                half4 color : COLOR;
            };

            sampler2D _MainTex;
            float4 _ClipRect;
            half4 _Color;
            float _Aspect, _Elapsed;

            Varyings vert(appdata_full v)
            {
                Varyings o;
                o.position = UnityObjectToClipPos(v.vertex);
                o.localPos = v.vertex.xy;
                o.uv = v.texcoord.xy;
                o.color = v.color * _Color;
                return o;
            }

            float Hash(float x)
            {
                x = frac(x * 0.1031);
                x *= x + 33.33;
                return frac(x * (x + x));
            }

            float4 _PanelColor, _HexColor, _EdgeColor;
            float _HexScale, _HexLineWidth;
            float _PatternStrength, _Close, _Seam;

            float HexDist(float2 p)
            {
                p = abs(p);
                return max(dot(p, normalize(float2(1.0, 1.7320508))), p.x);
            }

            // Entryの背景と同じく、半周期ずらした2つの格子から近い中心を選ぶ。
            float GetHexEdge(float2 uv)
            {
                float2 s = float2(1.0, 1.7320508);
                float2 p1 = (frac(uv / s) - 0.5) * s;
                float2 p2 = (frac((uv - 0.5 * s) / s) - 0.5) * s;
                float2 p = dot(p1, p1) < dot(p2, p2) ? p1 : p2;
                return 0.5 - HexDist(p);
            }

            half4 DrawEffect(float2 uv)
            {
                float2 p = abs(uv - 0.5) * float2(_Aspect, 1);
                float d = p.y - (1 - _Close) * 0.53;
                float mask = smoothstep(-0.0007, 0.0007, d);
                float edge = GetHexEdge(float2(p.x, d) * _HexScale);
                float hexLine = 1 - smoothstep(0, max(_HexLineWidth, fwidth(edge)), edge);
                float scan = pow(saturate(0.5 + 0.5 * cos(d * 80 - _Elapsed * 5)), 12);
                float3 panel = lerp(_PanelColor.rgb, _HexColor.rgb, hexLine * _PatternStrength);
                panel += _EdgeColor.rgb * scan * 0.045 * (1 - _Close);

                float rim = exp2(-abs(d) * 760) + 0.24 * exp2(-abs(d) * 105);
                float reach = smoothstep(0, 0.55, _Seam) * 0.55;
                float spread = 1 - smoothstep(reach, reach + 0.025, abs(uv.x - 0.5));
                float pulse = smoothstep(0, 0.035, _Seam) * spread * (1 - smoothstep(0.38, 1, _Seam));
                float glow = rim * (1 - _Seam) + pulse *
                    (2.8 * exp2(-p.y * 350) + 0.65 * exp2(-p.y * 48));
                return half4(panel * mask + _EdgeColor.rgb * glow, mask);
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 c = DrawEffect(i.uv);
                c.rgb *= i.color.rgb;
                c *= i.color.a;
                #ifdef UNITY_UI_CLIP_RECT
                    c *= UnityGet2DClipping(i.localPos, _ClipRect);
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                    clip(max(c.a, max(c.r, max(c.g, c.b))) - 0.001);
                #endif
                return c;
            }
            ENDCG
        }
    }
}
