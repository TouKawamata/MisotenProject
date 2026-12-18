// 角度ごとに長さと速度の違う光を、中心の穴から外へ流す。
Shader "Misoten/Title Speed Lines"
{
    Properties
    {
        [PerRendererData] _MainTex ("画面画像", 2D) = "white" {}
        _Color ("画像の色", Color) = (1,1,1,1)
        _Aspect ("画面の横÷縦", Float) = 1.77778
        _Elapsed ("経過秒数", Float) = 0
        _Center ("放射の中心", Vector) = (0.5,0.5,0,0)
        _LineColor1 ("光の色1", Color) = (1,1,1,1)
        _LineColor2 ("光の色2", Color) = (0.4,0.8,1,1)
        _Intensity ("光の明るさ", Float) = 1.5
        _Progress ("加速の進み具合", Range(0,1)) = 0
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

            float4 _Center, _LineColor1, _LineColor2;
            float _Intensity, _Progress;

            half4 DrawEffect(float2 uv)
            {
                float2 p = (uv - _Center.xy) * float2(_Aspect, 1);
                float r = length(p);
                float sector = (atan2(p.y, p.x + 1e-7) / 6.2831853 + 0.5) * 320;
                float id = floor(sector);
                float d = abs(frac(sector) - lerp(0.2, 0.8, Hash(id)));
                float width = lerp(0.025, 0.105, Hash(id + 13));
                float ray = 1 - smoothstep(0, width, d);
                float speed = lerp(0.8, 2.2, Hash(id + 47));
                float phase = frac(r * 1.35 - _Elapsed * speed + Hash(id + 85));
                float tail = smoothstep(0.1, 0.42, phase) * (1 - smoothstep(0.42, 0.48, phase));
                float hole = lerp(0.48, 0.08, _Progress);
                float amount = smoothstep(hole, hole + 0.16, r) * _Progress;
                amount *= smoothstep(0, 0.12, _Progress - Hash(id + 71) * 0.88);
                float3 tint = lerp(_LineColor1.rgb, _LineColor2.rgb, Hash(id + 96));
                // アルファを0にして背景に加算する。
                return half4(tint * ray * tail * amount * _Intensity, 0);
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
