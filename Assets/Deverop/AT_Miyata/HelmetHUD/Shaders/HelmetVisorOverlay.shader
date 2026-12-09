// ヘルメット内から見ている感じを出す、画面全体に重ねるオーバーレイ（uGUI用）。HelmetVisorOverlay と組み合わせて使う。
// 次の3つを1枚で描く。どれも画面の上に暗さ（または色）を重ねるだけで、画面そのものは読まない。
//   1. ビネット      : 画面の縁を楕円状に暗くする。上下を左右より強くできる
//   2. バイザーの縁   : 「のぞき窓」の外側を暗い色で覆う（ヘルメットのフレーム）。
//                      のぞき窓の形は「角の丸い四角」と「キャラの形」（上の真ん中がV字に食い込み、下がすぼまる盾形）から選ぶ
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
        _FrameShape ("Frame Shape (0 = 角の丸い四角, 1 = キャラの形)", Float) = 0
        _ShapeTop ("Shape Top (x = Vの先端の高さ, y = 上の角の高さ)", Vector) = (0.32, 0.64, 0, 0)
        _ShapeSide ("Shape Side (x = 横の辺の位置, y = すぼまり始める高さ)", Vector) = (0.80, -0.10, 0, 0)
        _ShapeBottom ("Shape Bottom (x = 底の幅の半分, y = 底の高さ)", Vector) = (0.50, -0.50, 0, 0)
        _ShapeCornerRadius ("Shape Corner Radius", Float) = 0.04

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
            #pragma target 3.0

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
            float _FrameShape;
            float4 _ShapeTop;
            float4 _ShapeSide;
            float4 _ShapeBottom;
            float _ShapeCornerRadius;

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

            // 多角形までの距離（内側が負）。へこんだ形（V字の食い込み）でも正しく出る
            #define VISOR_VERTEX_COUNT 7
            float PolygonDistance(float2 p, float2 v[VISOR_VERTEX_COUNT])
            {
                float d = dot(p - v[0], p - v[0]);
                float s = 1.0;
                [unroll]
                for (int i = 0, j = VISOR_VERTEX_COUNT - 1; i < VISOR_VERTEX_COUNT; j = i, i++)
                {
                    float2 e = v[j] - v[i];
                    float2 w = p - v[i];
                    float2 b = w - e * saturate(dot(w, e) / dot(e, e));
                    d = min(d, dot(b, b));
                    // 横に伸ばした線が辺をまたぐ回数で内側かを判定する
                    bool c1 = p.y >= v[i].y;
                    bool c2 = p.y < v[j].y;
                    bool c3 = e.x * w.y > e.y * w.x;
                    if ((c1 && c2 && c3) || (!c1 && !c2 && !c3))
                    {
                        s = -s;
                    }
                }
                return s * sqrt(d);
            }

            // キャラのバイザーの形までの距離（内側が負）。左右対称
            //   上 : 真ん中のVの先端から、左右の上の角へ斜めに上がる
            //   横 : 上の角からまっすぐ下り、すぼまり始める高さから底へ斜めに内側へ入る
            float CharacterVisorDistance(float2 p)
            {
                float2 v[VISOR_VERTEX_COUNT];
                v[0] = float2(0.0, _ShapeTop.x);
                v[1] = float2(_ShapeSide.x, _ShapeTop.y);
                v[2] = float2(_ShapeSide.x, _ShapeSide.y);
                v[3] = float2(_ShapeBottom.x, _ShapeBottom.y);
                v[4] = float2(-_ShapeBottom.x, _ShapeBottom.y);
                v[5] = float2(-_ShapeSide.x, _ShapeSide.y);
                v[6] = float2(-_ShapeSide.x, _ShapeTop.y);
                // 外側に丸みの分だけ広げて、出っ張った角を丸める（Vの先端はとがったまま）
                return PolygonDistance(p, v) - _ShapeCornerRadius;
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
                float frameDistance = _FrameShape > 0.5
                    ? CharacterVisorDistance(screenPos)
                    : RoundedBoxDistance(screenPos, halfSize, _FrameCornerRadius);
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
