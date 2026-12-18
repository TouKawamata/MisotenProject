// タイトルのスタジアムのモニター（LEDの大型画面）に、ロゴが映っているように見せる。Quad（板）に貼って使う。
// ・光の影響を受けない自発光。明るさをHDRにしてBloomで光らせる
// ・LEDの粒（ドットの格子とRGBの粒）。遠くて細かすぎるときは、ちらつかないよう自動で薄くする
// ・上から下へ流れる明るい帯、わずかなちらつき、ときどき入る横ずれのノイズ
// ・ガラスの映り込み（斜めの光）と、ふちの暗さ
// ロゴの位置と大きさは_LogoRectで画面に対する割合で決める。画面の縦横比は_ScreenAspectに板の横÷縦を入れる。
Shader "Misoten/Title Monitor Screen"
{
    Properties
    {
        [Header(Image)]
        [NoScaleOffset] _LogoTex ("映すロゴ", 2D) = "black" {}
        _LogoRect ("ロゴの位置と大きさ（画面に対する割合。xy：中心、zw：幅と高さ）", Vector) = (0.5, 0.5, 0.8, 0.8)
        [HDR] _LogoTint ("ロゴの色", Color) = (1, 1, 1, 1)
        [HDR] _BackColorTop ("背景の色（上）", Color) = (0.02, 0.05, 0.15, 1)
        [HDR] _BackColorBottom ("背景の色（下）", Color) = (0, 0.01, 0.04, 1)
        _Brightness ("画面の明るさ（HDR。1より大きいとBloomで光る）", Range(0, 10)) = 2

        [Header(LED)]
        _ScreenAspect ("画面の横÷縦（板の大きさに合わせる）", Float) = 1.7778
        _PixelCount ("横に並ぶLEDの数", Range(16, 1024)) = 240
        _GridStrength ("LEDのすき間の濃さ", Range(0, 1)) = 0.6
        _DotSize ("LED1つの大きさ（マスに対する割合）", Range(0.2, 0.8)) = 0.45
        _SubpixelStrength ("RGBの粒の見え方", Range(0, 1)) = 0.3

        [Header(Motion)]
        _RollStrength ("流れる明るい帯の強さ", Range(0, 1)) = 0.15
        _RollSpeed ("流れる帯の速さ（画面の高さ/秒）", Range(-2, 2)) = 0.15
        _RollWidth ("流れる帯の太さ（画面の高さに対する割合）", Range(0.01, 0.5)) = 0.08
        _FlickerStrength ("ちらつき", Range(0, 0.5)) = 0.04
        _GlitchAmount ("横ずれノイズの出やすさ", Range(0, 1)) = 0.03
        _GlitchOffset ("横ずれの大きさ（画面の幅に対する割合）", Range(0, 0.2)) = 0.03

        [Header(Glass)]
        _GlareStrength ("ガラスの映り込み", Range(0, 1)) = 0.12
        _VignetteStrength ("ふちの暗さ", Range(0, 1)) = 0.35
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _LogoTex_TexelSize;
            float4 _LogoRect;
            float4 _LogoTint;
            float4 _BackColorTop;
            float4 _BackColorBottom;
            float _Brightness;
            float _ScreenAspect;
            float _PixelCount;
            float _GridStrength;
            float _DotSize;
            float _SubpixelStrength;
            float _RollStrength;
            float _RollSpeed;
            float _RollWidth;
            float _FlickerStrength;
            float _GlitchAmount;
            float _GlitchOffset;
            float _GlareStrength;
            float _VignetteStrength;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "TitleMonitorScreen"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog

            TEXTURE2D(_LogoTex);
            SAMPLER(sampler_LogoTex);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float fogFactor : TEXCOORD1;
            };

            float Hash(float2 p)
            {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;

                // ときどき、横の帯ごとに映像を横へずらす（信号のノイズ）。
                float glitchTime = floor(_Time.y * 8.0);
                float glitchRow = floor(uv.y * 24.0);
                float glitchOn = step(1.0 - _GlitchAmount, Hash(float2(glitchRow, glitchTime)));
                uv.x += glitchOn * (Hash(float2(glitchTime, glitchRow + 17.0)) - 0.5) * 2.0 * _GlitchOffset;

                // LEDのマス。縦の数は縦横比から決め、マスが正方形になるようにする。
                float2 resolution = float2(_PixelCount, max(1.0, _PixelCount / max(0.01, _ScreenAspect)));
                float2 cell = uv * resolution;
                float2 cellUV = frac(cell);
                float2 snappedUV = (floor(cell) + 0.5) / resolution;

                // ロゴは1マスに1色。マスより細かい部分はミップマップでならす（ミップマップが無い画像ならそのまま）。
                float2 logoUV = (snappedUV - _LogoRect.xy) / max(_LogoRect.zw, 0.0001) + 0.5;
                float inside = step(0.0, logoUV.x) * step(logoUV.x, 1.0) * step(0.0, logoUV.y) * step(logoUV.y, 1.0);
                float logoPixels = max(1.0, _PixelCount * _LogoRect.z);
                float lod = max(0.0, log2(_LogoTex_TexelSize.z / logoPixels));
                half4 logo = SAMPLE_TEXTURE2D_LOD(_LogoTex, sampler_LogoTex, saturate(logoUV), lod) * inside;

                half3 back = lerp(_BackColorBottom.rgb, _BackColorTop.rgb, snappedUV.y);
                half3 color = lerp(back, logo.rgb * _LogoTint.rgb, logo.a);

                // 上から下へ流れる明るい帯と、画面全体のちらつき（どちらもマス単位で、映像の一部に見せる）。
                float rollPos = frac(snappedUV.y + _Time.y * _RollSpeed);
                float rollDistance = (rollPos - 0.5) / max(0.001, _RollWidth);
                float roll = exp(-rollDistance * rollDistance);
                float flicker = 1.0 - _FlickerStrength * Hash(float2(floor(_Time.y * 30.0), 3.1));
                color *= (1.0 + _RollStrength * roll) * flicker;

                // LEDの粒。1画素にマスがいくつも入るほど遠いときは、格子がちらつくので薄くする。
                float cellsPerScreenPixel = max(fwidth(cell.x), fwidth(cell.y));
                float gridFade = 1.0 - smoothstep(0.25, 0.6, cellsPerScreenPixel);
                float dist = length(cellUV - 0.5);
                float edgeSoftness = max(0.05, fwidth(dist));
                float ledDot = 1.0 - smoothstep(_DotSize - edgeSoftness, _DotSize + edgeSoftness, dist);
                color *= lerp(1.0, ledDot, _GridStrength * gridFade);

                // RGBの粒（マスを縦に3つに分け、赤・緑・青の順に並べる）。平均の明るさは変えない。
                float3 subpixel = float3(
                    1.0 - smoothstep(0.30, 0.36, cellUV.x),
                    smoothstep(0.30, 0.36, cellUV.x) * (1.0 - smoothstep(0.64, 0.70, cellUV.x)),
                    smoothstep(0.64, 0.70, cellUV.x)) * 3.0;
                color *= lerp(1.0, subpixel, _SubpixelStrength * gridFade);

                color *= _Brightness;

                // ガラスの映り込み（斜めの光）とふちの暗さ。これは画面の手前のガラスなので、LEDの粒とは関係なく元のUVで計算する。
                float2 centered = input.uv - 0.5;
                float vignette = 1.0 - _VignetteStrength * smoothstep(0.2, 0.75, length(centered * float2(1.0, 1.0 / max(0.01, _ScreenAspect))) * 1.4);
                color *= vignette;
                float diagonal = input.uv.x * 0.6 + input.uv.y;
                float glare = smoothstep(0.95, 1.05, diagonal) * (1.0 - smoothstep(1.05, 1.35, diagonal));
                color += _GlareStrength * glare;

                color = MixFog(color, input.fogFactor);
                return half4(color, 1.0);
            }
            ENDHLSL
        }

        // 深度だけを書く（URPの深度テクスチャを使うポストエフェクトなどのため）。
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma vertex DepthVert
            #pragma fragment DepthFrag

            float4 DepthVert(float4 positionOS : POSITION) : SV_POSITION
            {
                return TransformObjectToHClip(positionOS.xyz);
            }

            half DepthFrag() : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }
}
