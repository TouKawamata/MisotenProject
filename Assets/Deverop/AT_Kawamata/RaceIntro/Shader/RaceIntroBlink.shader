// スタートの演出の「まばたき」（UI用。画面いっぱいのImageに付ける。RaceIntroBlink.csから値を入れる）。
// 上下のまぶたが弧を描いて閉じる。URPのVignetteは最大にしても画面の中央が残るため、真っ黒にできるこちらを使う。
Shader "RaceIntro/Blink"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("まぶたの色", Color) = (0, 0, 0, 1)
        _Close ("閉じ具合（0：開いている → 1：真っ黒）", Range(0, 1)) = 0
        _Softness ("ふちのぼかし（画面の高さの半分=1）", Range(0.01, 1)) = 0.35
        _Curve ("まぶたの弧の深さ（画面の高さの半分=1）", Range(0, 2)) = 0.6
        _Drop ("閉じる高さ（画面の中央からどれだけ下か。画面の高さの半分=1）", Range(0, 0.9)) = 0.15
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

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            fixed4 _Color;
            float _Close;
            float _Softness;
            float _Curve;
            float _Drop;

            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // 画面の中央を0、端を±1にした座標。
                float2 p = i.uv * 2.0 - 1.0;

                // 目の開いている幅の半分。_Close=0では四隅まで全部開き、1ではどこでもマイナス（全部黒）になる。
                float opening = lerp(1.0 + _Softness + _Curve, -_Softness, _Close) - _Curve * p.x * p.x;
                float fromCenter = abs(p.y + _Drop * _Close);
                float alpha = smoothstep(opening - _Softness, opening + _Softness, fromCenter);
                return fixed4(_Color.rgb, _Color.a * alpha);
            }
            ENDCG
        }
    }
}
