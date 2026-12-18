// ゴールの発光部品に使う。時刻補正、チェッカー、はためきと通過時の波紋を描く。
Shader "Misoten/Goal Hologram"
{
    Properties
    {
        [HDR] _Color ("発光色", Color) = (1,1,1,1)
        _Intensity ("発光倍率", Float) = 1
        _Opacity ("不透明度", Range(0,1)) = 1
        _BodyAlpha ("背景を隠す濃さ", Range(0,1)) = 0.55
        [HDR] _CheckerColor ("暗いマスの色", Color) = (0.025,0.018,0.012,1)
        _CheckerAmount ("チェッカーの強さ", Range(0,1)) = 0
        _CheckerScale ("マス数", Vector) = (1,1,0,0)
        _ScrollSpeed ("流れる速度", Vector) = (0,0,0,0)
        _EdgeWidth ("縁の幅", Range(0,0.5)) = 0.1
        _EdgeGlow ("縁の光", Float) = 0
        _FresnelPower ("フレネル指数", Float) = 3
        _FresnelMin ("正面の明るさ", Range(0,1)) = 1
        _NearFadeStart ("完全に消える距離", Float) = 1
        _NearFadeEnd ("完全に見える距離", Float) = 6
        _WaveAmplitude ("波の振幅", Float) = 0
        _WaveFrequency ("波の数", Float) = 2
        _WaveSpeed ("波の速さ", Float) = 1
        _LampResponse ("ランプ連動率", Range(0,1)) = 0
        _BlinkAmount ("明滅の強さ", Range(0,1)) = 0
        _BlinkSpeed ("明滅の速さ", Float) = 1
        _Phase ("位相", Float) = 0
        [HDR] _RippleColor ("波紋の色", Color) = (4,2.8,1,1)
        _RippleSpeed ("波紋の速さ", Float) = 30
        _RippleWidth ("波紋の幅", Float) = 1.5
        _RippleLifetime ("波紋の寿命", Float) = 2
        [HideInInspector] _TimeIntensity ("時刻の発光倍率", Float) = 1
        [HideInInspector] _TimeTint ("時刻の色味", Color) = (1,1,1,1)
        [HideInInspector] _TimeBody ("時刻の濃さ", Float) = 1
        [HideInInspector] _LampAmount ("点灯率", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Intensity;
                float _Opacity;
                float _BodyAlpha;
                float4 _CheckerColor;
                float _CheckerAmount;
                float4 _CheckerScale;
                float4 _ScrollSpeed;
                float _EdgeWidth;
                float _EdgeGlow;
                float _FresnelPower;
                float _FresnelMin;
                float _NearFadeStart;
                float _NearFadeEnd;
                float _WaveAmplitude;
                float _WaveFrequency;
                float _WaveSpeed;
                float _LampResponse;
                float _BlinkAmount;
                float _BlinkSpeed;
                float _Phase;
                float4 _RippleColor;
                float _RippleSpeed;
                float _RippleWidth;
                float _RippleLifetime;
                float _TimeIntensity;
                float4 _TimeTint;
                float _TimeBody;
                float _LampAmount;
            CBUFFER_END

            float4 _GoalRipples[8];

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float2 localXY : TEXCOORD3;
                half fog : TEXCOORD4;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float wave = sin(TWO_PI * (input.uv.x * _WaveFrequency - _Time.y * _WaveSpeed));
                float3 p = input.positionOS + input.normalOS * (wave * _WaveAmplitude * input.uv.x);
                output.positionWS = TransformObjectToWorld(p);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                output.localXY = p.xy;
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 cell = floor((input.uv + _ScrollSpeed.xy * _Time.y) * _CheckerScale.xy);
                float dark = frac((cell.x + cell.y) * 0.5) * 2;
                float3 color = lerp(_Color.rgb, _CheckerColor.rgb, dark * _CheckerAmount);
                float edge = min(input.uv.y, 1 - input.uv.y);
                float rim = 1 - saturate(abs(dot(normalize(input.normalWS), GetWorldSpaceNormalizeViewDir(input.positionWS))));
                float lamp = lerp(1, _LampAmount, _LampResponse);
                float blink = 1 - _BlinkAmount * (0.5 + 0.5 * sin(TWO_PI * (_Time.y * _BlinkSpeed - _Phase)));
                color *= _Intensity * _TimeIntensity * _TimeTint.rgb * lamp * blink;
                color *= 1 + _EdgeGlow * (1 - smoothstep(0, max(_EdgeWidth, 0.0001), edge));
                color *= lerp(_FresnelMin, 1, pow(rim, max(0.001, _FresnelPower)));

                [unroll]
                for (int i = 0; i < 8; ++i)
                {
                    float4 ripple = _GoalRipples[i];
                    if (ripple.w > 0)
                    {
                        float offset = abs(distance(input.localXY, ripple.xy) - _RippleSpeed * ripple.z);
                        float band = 1 - smoothstep(0, max(_RippleWidth, 0.001), offset);
                        color += _RippleColor.rgb * band * ripple.w * saturate(1 - ripple.z / max(_RippleLifetime, 0.001));
                    }
                }

                float d = distance(_WorldSpaceCameraPos, input.positionWS);
                float fade = smoothstep(_NearFadeStart, max(_NearFadeStart + 0.001, _NearFadeEnd), d);
                float visibility = fade * _Opacity;
                float alpha = saturate(_BodyAlpha * _TimeBody) * lamp * visibility;
                color = MixFogColor(color * visibility, unity_FogColor.rgb * alpha, input.fog);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
