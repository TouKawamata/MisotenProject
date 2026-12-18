// 静止した中継映像に帯状の乱れを加え、水平線から中央の一点へ縮める。
Shader "Misoten/Title Signal Cut"
{
    Properties
    {
        [PerRendererData] _MainTex ("画面画像", 2D) = "white" {}
        _Color ("画像の色", Color) = (1,1,1,1)
        _Aspect ("画面の横÷縦", Float) = 1.77778
        _Elapsed ("経過秒数", Float) = 0
        _Strength ("信号の乱れの強さ", Float) = 1
        _GlowColor ("残光の色", Color) = (0.7,0.95,1,1)
        _Glitch ("乱れの進み具合", Range(0,1)) = 0
        _Collapse ("消灯の進み具合", Range(0,1)) = 0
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

            float _Strength, _Glitch, _Collapse;
            float4 _GlowColor;

            float Band(float y, float count, float tick)
            {
                float key = floor(y * count + Hash(tick)) + tick * 43;
                return (Hash(key) - 0.5) * step(0.67, Hash(key + 19));
            }

            half4 DrawEffect(float2 uv)
            {
                float vertical = smoothstep(0, 0.5, _Collapse);
                float horizontal = smoothstep(0.5, 0.94, _Collapse);
                float2 p = (uv - 0.5) * float2(_Aspect, 1);
                float2 extent = lerp(float2(_Aspect, 1) * 0.5, float2(0.003, 0.003),
                                     float2(horizontal, vertical));
                float2 q = p / (2 * extent) + 0.5;
                float2 outside = abs(p) - extent;
                float mask = 1 - smoothstep(0, 0.001, max(outside.x, outside.y));

                float tick = floor(_Elapsed * 29);
                float amount = _Glitch * _Strength;
                float shift = Band(q.y, 13, tick) * 0.18 + Band(q.y, 76, tick + 6) * 0.065;
                q.x += shift * amount / _Aspect;
                float2 offset = float2(0.006 * amount / _Aspect, 0);
                float3 rgb = float3(tex2D(_MainTex, q + offset).r, tex2D(_MainTex, q).g,
                                    tex2D(_MainTex, q - offset).b);
                float gray = dot(rgb, float3(0.299, 0.587, 0.114));
                rgb = lerp(rgb, gray.xxx, saturate(amount * 0.82));
                float2 pixel = floor(p * 720);
                float grain = Hash(pixel.x + pixel.y * 131 + tick * 17) - 0.5;
                float scan = cos(p.y * 1800 + _Elapsed * 8);
                rgb *= 1 + amount * (0.14 * scan + 0.38 * (Hash(tick) - 0.5));
                rgb += grain * amount * 0.19;

                float light = smoothstep(0.7, 1, vertical);
                float halo = exp2(-length(max(outside, 0)) * 110);
                float3 core = lerp(rgb, _GlowColor.rgb * 1.65, light);
                float3 result = core * mask + _GlowColor.rgb * halo * light * 0.65;
                return half4(result * (1 - smoothstep(0.93, 1, _Collapse)), 1);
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
