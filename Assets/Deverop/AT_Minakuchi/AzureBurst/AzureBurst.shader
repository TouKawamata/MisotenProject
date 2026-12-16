Shader "Misoten/AzureBurst"
{
    Properties
    {
        [HDR] _Blue("Energy", Color) = (0.01,0.4,1,1)
        _Age("Age", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend One OneMinusSrcAlpha, Zero One
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float _Age;
            float4 _Blue;
            struct InputData
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                float4 seed : TEXCOORD1;
            };
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 seed : TEXCOORD1;
                float3 dir : TEXCOORD2;
                float3 view : TEXCOORD3;
            };

            float ease(float t) { t = saturate(1-t); return 1-t*t*t; }
            float hash(float3 p)
            {
                p = frac(p * float3(.1031,.1030,.0973));
                p += dot(p, p.yxz + 33.33);
                return frac((p.x + p.y) * p.z);
            }
            float field(float3 p)
            {
                float3 a = floor(p), f = frac(p);
                f = f*f*(3-2*f);
                float3 x = float3(1,0,0), y = x.zxy, z = x.yzx;
                return lerp(lerp(lerp(hash(a), hash(a+x), f.x),
                                 lerp(hash(a+y), hash(a+x+y), f.x), f.y),
                            lerp(lerp(hash(a+z), hash(a+x+z), f.x),
                                 lerp(hash(a+y+z), hash(a+x+y+z), f.x), f.y), f.z);
            }

            Varyings vert(InputData v)
            {
                Varyings o;
                float k = v.seed.x, t = _Age;
                float3 d = v.vertex.xyz, s = v.seed.yzw;
                float2 q = v.uv;
                float3 p = 0;
                float2 offset = 0;
                if (k < .5 || k > 5.5) p = float3(q.x*2.2,0,q.y*2.2);
                else if (k < 1.5) p = d*(.12+.88*ease(t*3.8)+.13*t);
                else if (k < 2.5) offset = q*(.55+.95*ease(t*5));
                else if (k < 3.5)
                {
                    float u = saturate((t-.11-s.x*.09)*1.3);
                    float size = (.085+.155*s.y)*ease(u*4);
                    p = d*(.65+(.66+.52*s.z)*ease(u*1.3));
                    offset = size*q;
                    // Delay distant puffs until the shell starts to open.
                    float depth = mul((float3x3)UNITY_MATRIX_MV,d).z;
                    offset *= lerp(smoothstep(.28,.49,t),1,smoothstep(-.4,.1,depth));
                }
                else
                {
                    float streak = 1-step(4.5,k);
                    float u = saturate(t/lerp(.52+.39*s.y,.22+.24*s.y,streak));
                    p = d*(.08+ease(u)*lerp(.6+.95*s.x,1.25+1.65*s.x,streak));
                    p.y -= .26*u*u*(1-streak);
                    float2 axis = mul((float3x3)UNITY_MATRIX_MV,d).xy;
                    axis /= max(length(axis),.0001);
                    float size = (.022+.038*s.z)*(1-u);
                    offset = size*(axis*q.y*lerp(1,4+4*s.x,streak)+float2(-axis.y,axis.x)*q.x);
                }
                // All layers expand from the same center above the prefab pivot.
                p.y += 1.08;
                float3 view = UnityObjectToViewPos(p);
                view.xy += offset*length(unity_ObjectToWorld._m00_m10_m20);
                o.pos = mul(UNITY_MATRIX_P,float4(view,1));
                o.view = -view;
                o.uv = q;
                o.seed = v.seed;
                o.dir = d;
                return o;
            }

            float4 frag(Varyings i) : SV_Target
            {
                float k = i.seed.x, t = _Age;
                float3 s = i.seed.yzw, d = i.dir;
                float2 q = i.uv;
                float r = length(q);
                float hot = 1-smoothstep(.055,.17,t);
                float3 blue = _Blue.rgb;
                float3 energy = lerp(blue,float3(2.5,1.15,.035),hot);
                if (k < .5 || k > 5.5)
                {
                    float distance = r*2.2;
                    float ring = abs(distance - 1.92*ease(t*1.9));
                    float arc = abs(distance - 1.65*ease(t*2.4));
                    float waves = 2*saturate(1-ring*42)+.6*exp(-ring*12)
                                + saturate(1-arc*64)*step(.42,field(float3(q*14,t*3)));
                    float nearArc = step(0,mul((float3x3)UNITY_MATRIX_MV,float3(q.x,0,q.y)).z);
                    waves *= k > 5.5 ? nearArc : 1-nearArc;
                    float glow = k > 5.5 ? 0 : exp(-distance*distance*1.5)*(1-smoothstep(1.55,2.15,distance));
                    return float4(energy*(waves*(1-smoothstep(.16,.54,t))
                        + 1.6*glow*(1-smoothstep(.18,.89,t))),0);
                }
                if (k < 1.5)
                {
                    // Erode from below and leave a bright, broken crown.
                    float facing = dot(normalize(mul((float3x3)UNITY_MATRIX_MV,d)),normalize(i.view));
                    clip(facing);
                    float3 p = d*5.5 - float3(0,t*6,0);
                    float n = .68*field(p)+.25*field(p*2.6)+.07*field(p*6);
                    float edge = n + (d.y+1)*.225 - smoothstep(.18,.61,t)*1.54;
                    clip(edge);
                    float rim = 1-smoothstep(.04,.34,facing);
                    float light = step(.69,n+.12*d.y) + step(.84,n+.16*d.y);
                    float3 col = energy*(.95+.55*step(.41,n)+.65*d.y+rim*2);
                    col += (light + 1-step(.055,edge) + step(.93,rim))*float3(1.4,1.75,2);
                    col += hot*2.4;
                    float alpha = .68+.28*step(.48,n);
                    return float4(col*alpha,alpha);
                }
                if (k < 2.5)
                {
                    float flash = exp(-r*r*6)*hot*4 + exp(-abs(q.y)*65-r*3)*2;
                    float halo = exp(-r*r*3.8)*(1-smoothstep(.17,.59,t));
                    return float4((flash*lerp(float3(.35,.75,1),float3(1,.84,.45),hot)
                        + energy*halo*.55)*(1-smoothstep(.09,.52,t))*saturate(5-5*r),0);
                }
                if (k < 3.5)
                {
                    float u = saturate((t-.11-s.x*.09)*1.3);
                    float3 p = float3(q*2.6-float2(0,u*3),s.z*61);
                    float n = .7*field(p)+.3*field(p*2.9);
                    float edge = n+.52-r-.99*smoothstep(.29,.99,u);
                    clip(edge);
                    float a = smoothstep(0,.12,u)*(1-smoothstep(.72,1,u));
                    float shade = .23+.55*step(.49,n-q.y*.18)+.46*step(edge,.055);
                    return float4(blue*shade*a,a*.95);
                }
                float shape = k < 4.5 ? abs(q.x)+q.y*q.y : r;
                float core = 1-smoothstep(.24,.52,shape);
                float val = 3.5*core+.55*pow(saturate(1-shape),3);
                return float4(val*float3(.95,.98,1),0);
            }
            ENDHLSL
        }
    }
}


