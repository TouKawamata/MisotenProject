Shader "Minakuchi/CloudVolume"
{
    Properties
    {
        _Clouds ("雲量", Float) = 1
        _CloudHeight ("高さ", Float) = -400
        _CloudThickness ("厚み", Float) = 400
        _CloudScale ("模様", Float) = 1200
        _CloudDensity ("濃さ", Float) = 2
        _CloudNoise ("形状ノイズ", 3D) = "white" {}
        _BakedCloudVolume ("雲の形と3方向の影", 3D) = "white" {}
        _DistantCloudImage ("軽量雲の画像", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            // Store light and transmittance separately; the second pass filters then composites them.
            Blend Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local_fragment _ _BAKED_VOLUME_CLOUDS
            #pragma multi_compile_local_fragment _ _FAST_VOLUME_CLOUDS
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            struct Attributes { uint vertexID : SV_VertexID; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS=GetFullScreenTriangleVertexPosition(input.vertexID);
                output.texcoord=GetFullScreenTriangleTexCoord(input.vertexID);
                return output;
            }
            CBUFFER_START(UnityPerMaterial)
            float _Clouds, _CloudHeight, _CloudThickness, _CloudScale, _CloudDensity;
            float4 _CloudOffset, _SunDir, _SunsetColor;
            float _Night, _Twilight, _SunsetAmount, _SunsetIntensity;
            float _CloudShadowStrength;
            float _CloudTopContrast, _CloudTopBlueTint, _CloudPassageStrength;
            float _CloudMorningShadow, _CloudHour, _IllustrationBlend;
            float _LayeredWeight;
            int _CloudSteps;
            CBUFFER_END
            #define DISTANT_SKY_LAYER
            #include "DistantCloud.hlsl"
            #include "LayeredClouds.hlsl"
            TEXTURE3D(_CloudNoise);
            SAMPLER(sampler_CloudNoise);
            TEXTURE3D(_BakedCloudVolume);
            SAMPLER(sampler_BakedCloudVolume);
            float Noise(float3 p)
            {
                return SAMPLE_TEXTURE3D_LOD(_CloudNoise,sampler_CloudNoise,p/8,0).g;
            }
            float Hash(float2 p)
            {
                float3 q=frac(float3(p,0)*0.1031);
                q+=dot(q,q.yzx+33.33);
                return frac((q.x+q.y)*q.z);
            }
            float OriginalNoise(float2 p)
            {
                float2 a=floor(p), f=frac(p); f=f*f*(3-2*f);
                return lerp(lerp(Hash(a),Hash(a+float2(1,0)),f.x),
                    lerp(Hash(a+float2(0,1)),Hash(a+1),f.x),f.y);
            }
            float CloudFootprint(float2 p)
            {
                float n=0, weight=0.55;
                [unroll] for(int k=0;k<5;k++)
                {
                    n+=OriginalNoise(p)*weight;
                    p=p*2.03+7.1;
                    weight*=0.5;
                }
                return n;
            }
            // A single painted layer, anchored to the same wind and silhouettes as the volume.
            float4 IllustratedCloud(float3 origin, float3 direction, float limit)
            {
                if(abs(direction.y)<0.00001) return float4(0,0,0,1);
                float distance=(_CloudHeight-origin.y)/direction.y;
                if(distance<=0 || distance>=limit) return float4(0,0,0,1);
                float2 p=(origin.xz+direction.xz*distance)/max(1,_CloudScale)-_CloudOffset.xy;
                float shape=CloudFootprint(p);
                float edge=shape-lerp(1.05,0.12,_Clouds);
                float alpha=smoothstep(-0.035,0.035,edge)*saturate(_CloudDensity*0.5);
                alpha*=saturate(_Clouds*8)*(1-smoothstep(CloudImageStart,CloudImageEnd,distance));

                // Offset the ink-like shading bands toward the sun for a warm lit rim.
                float3 sun=normalize(_SunDir.xyz);
                float relief=shape-CloudFootprint(p+sun.xz*0.065);
                float above=smoothstep(0,0.5,(origin.y-_CloudHeight)/max(1,_CloudThickness));
                float light=relief+above*0.065;
                float bands=0.48*smoothstep(-0.04,0.01,light)+0.52*smoothstep(0.045,0.085,light);
                float rim=(1-smoothstep(0,0.065,edge))*smoothstep(0,0.06,relief);
                float3 shade=lerp(float3(0.41,0.53,0.71),float3(1,0.98,0.93),bands);
                shade=lerp(shade,_SunsetColor.rgb*(0.55+0.65*bands),
                    saturate(_SunsetAmount*_SunsetIntensity)*0.75);
                shade+=rim*0.24;
                float day=smoothstep(-0.15,0.15,sun.y)*(1-_Night);
                float3 color=lerp(float3(0.035,0.055,0.11)*(0.65+bands),shade,day);
                return float4(color*alpha,1-alpha);
            }
            float CloudField(float3 world, bool detail)
            {
                float thickness=max(1,_CloudThickness);
                float h=(world.y-_CloudHeight)/thickness+0.5;
                float scale=max(1,_CloudScale);
                float2 footprintPosition=world.xz/scale-_CloudOffset.xy;
                float footprint=CloudFootprint(footprintPosition);
                float3 p=float3(footprintPosition.x,h*thickness/scale,footprintPosition.y);
                float turbulence=Noise(p*5.3+float3(2.1,7.3,4.6));
                float wisps=detail ? Noise(p*19.1+19.3) : 0.5;
                float edge=pow(abs(h*2-1),1.6);
                float threshold=lerp(1.05,0.12,_Clouds)+edge*0.65;
                float shape=footprint+(turbulence-0.5)*0.38+(wisps-0.5)*0.16;
                return shape-threshold;
            }
            float Density(float3 world, bool detail)
            {
                float h=(world.y-_CloudHeight)/max(1,_CloudThickness)+0.5;
                if(h<=0 || h>=1) return 0;
                float envelope=smoothstep(0,0.06,h)*(1-smoothstep(0.94,1,h));
                return smoothstep(0,0.15,CloudField(world,detail))*envelope*saturate(_Clouds*8);
            }
            float SunTransmission(float3 position, float3 lightDir)
            {
                float opticalDepth=0;
                // Cover the same sunward distance at either quality level.
                #if defined(_FAST_VOLUME_CLOUDS)
                    const int shadowSteps=2;
                #else
                    const int shadowSteps=5;
                #endif
                float stepLength=max(1,_CloudThickness)*(0.9/shadowSteps);
                [unroll] for(int k=0;k<shadowSteps;k++)
                    opticalDepth+=Density(position+lightDir*((k+0.5)*stepLength),false)*stepLength;
                return exp(-opticalDepth*_CloudDensity*_CloudShadowStrength/140);
            }
            float SurfaceLighting(float3 position, float3 lightDir)
            {
                // Density gradients describe the rounded cloud surface, independently of mesh vertices.
                float e=max(1,min(_CloudThickness*0.04,_CloudScale*0.02));
                // Differentiate the continuous field, not clamped density: flat saturated regions
                // otherwise alternate with nonzero normals and draw contour-like stripes.
                float3 gradient=float3(
                    CloudField(position+float3(e,0,0),false)-CloudField(position-float3(e,0,0),false),
                    CloudField(position+float3(0,e,0),false)-CloudField(position-float3(0,e,0),false),
                    CloudField(position+float3(0,0,e),false)-CloudField(position-float3(0,0,e),false));
                float3 normal=-gradient/max(length(gradient),0.0001);
                return pow(smoothstep(0.45,0.95,dot(normal,lightDir)),1.4);
            }
            float PassageVapor(float3 position, float distance, float passage)
            {
                // A local traversal effect, separate from the distant cloud footprint.
                // It is strongest inside the layer, reaches zero outside, and respects scene depth.
                float size=max(8,min(_CloudThickness*0.15,_CloudScale*0.06));
                float3 p=float3(position.x/size-_CloudOffset.x*_CloudScale/size,
                    (position.y-_CloudHeight)/size,
                    position.z/size-_CloudOffset.y*_CloudScale/size);
                float patches=Noise(p+11.7)*0.7+Noise(p*2.7+31.1)*0.3;
                return (0.16+smoothstep(0.23,0.72,patches)*0.9)*passage*exp(-distance/110)*3;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 uv=i.texcoord;
                float rawDepth=SampleSceneDepth(uv);
                #if UNITY_REVERSED_Z
                    float farDepth=0;
                    bool hasGeometry=rawDepth>0.000001;
                #else
                    rawDepth=lerp(UNITY_NEAR_CLIP_VALUE,1,rawDepth);
                    float farDepth=1;
                    bool hasGeometry=rawDepth<0.999999;
                #endif
                float3 origin=GetCameraPositionWS();
                float3 farPosition=ComputeWorldSpacePosition(uv,farDepth,UNITY_MATRIX_I_VP);
                float3 direction=normalize(farPosition-origin);
                // Orthographic scene/game cameras use parallel rays with per-pixel origins.
                if(unity_OrthoParams.w>0.5)
                {
                    #if UNITY_REVERSED_Z
                        float nearDepth=1;
                    #else
                        float nearDepth=UNITY_NEAR_CLIP_VALUE;
                    #endif
                    origin=ComputeWorldSpacePosition(uv,nearDepth,UNITY_MATRIX_I_VP);
                    direction=normalize(farPosition-origin);
                }
                float limit=24000;
                if(hasGeometry)
                {
                    float3 surface=ComputeWorldSpacePosition(uv,rawDepth,UNITY_MATRIX_I_VP);
                    limit=min(limit,length(surface-origin));
                }
                float thickness=max(1,_CloudThickness);
                float bottom=_CloudHeight-thickness*0.5, top=_CloudHeight+thickness*0.5;
                float entry=0, exit=limit;
                if(abs(direction.y)>0.00001)
                {
                    float a=(bottom-origin.y)/direction.y, b=(top-origin.y)/direction.y;
                    entry=max(0,min(a,b)); exit=min(limit,max(a,b));
                }
                else if(origin.y<bottom || origin.y>top) return half4(0,0,0,1);
                if(exit<=entry || _Clouds<=0) return half4(0,0,0,1);
                if(entry>=CloudImageEnd) return half4(0,0,0,1);
                float blend=_IllustrationBlend*smoothstep(0.18,0.50,abs(origin.y-_CloudHeight)/thickness);
                float4 illustration=float4(0,0,0,1);
                [branch] if(blend>0)
                {
                    illustration=IllustratedCloud(origin,direction,limit);
                    if(blend>=1) return illustration;
                }
                exit=min(exit,CloudImageEnd);
                int steps=clamp(_CloudSteps,16,64);
                #if defined(_FAST_VOLUME_CLOUDS)
                    steps=(steps+1)>>1;
                #endif
                // Grazing rays cross a much longer distance through the layer.
                steps*=abs(direction.y)<0.4 ? 2 : 1;
                float3 sun=normalize(_SunDir.xyz);
                float day=smoothstep(-0.12,0.12,sun.y)*(1-_Night*0.95);
                // Fade the art direction in during ascent so the passage through the cloud stays continuous.
                float upperView=smoothstep(0.05,0.55,(origin.y-_CloudHeight)/thickness);
                float morningShadow=lerp(_CloudMorningShadow,1,smoothstep(10,14,_CloudHour));
                float topContrast=upperView*_CloudTopContrast*morningShadow;
                float facing=pow(saturate(dot(direction,sun)),12);
                float3 sunColor=lerp(float3(0.92,0.97,1),_SunsetColor.rgb,
                    saturate(_SunsetAmount*_SunsetIntensity)*0.6);
                float transmittance=1;
                float3 scattering=0;
                float observerHeight=(origin.y-bottom)/thickness;
                float passage=smoothstep(0,0.18,observerHeight)
                    *(1-smoothstep(0.82,1,observerHeight))*saturate(_Clouds*3)*_CloudPassageStrength;
                // A small, time-independent interleaved offset breaks up midpoint contour bands.
                // Keep it narrower than the original jitter; the existing spatial filter smooths it.
                float jitter=frac(52.9829189*frac(dot(floor(i.positionCS.xy),float2(0.06711056,0.00583715))));
                float sampleOffset=0.5+(jitter-0.5)*0.4;
                #if defined(_BAKED_VOLUME_CLOUDS)
                    // Project onto the same 25-degree sunrise axis as SkyTransitionController.
                    float east=dot(sun.xz,float2(0.422618,0.906308));
                    float noon=saturate(sun.y);
                    float3 weights=float3(max(east,0),noon,max(-east,0))/max(0.001,abs(east)+noon);
                    float threshold=lerp(0.91,0.25,_Clouds);
                    float shadowScale=0.9*thickness*_CloudDensity*_CloudShadowStrength/140;
                    float3 bakedLit,bakedShade;
                    CloudTimePalette(bakedLit,bakedShade);
                #endif
                // Bias samples toward the entry point so nearby fog is not skipped on long horizontal rays.
                [loop] for(int k=0;k<steps;k++)
                {
                    float u0=k/(float)steps, u1=(k+1)/(float)steps;
                    float start=entry+(exit-entry)*u0*u0;
                    float end=entry+(exit-entry)*u1*u1;
                    float stepLength=end-start;
                    float distance=lerp(start,end,sampleOffset);
                    float3 position=origin+direction*distance;
                    float h=saturate((position.y-bottom)/thickness);
                    #if defined(_BAKED_VOLUME_CLOUDS)
                        float2 tile=(position.xz/max(1,_CloudScale)-_CloudOffset.xy)*0.25;
                        float4 baked=SAMPLE_TEXTURE3D_LOD(_BakedCloudVolume,sampler_BakedCloudVolume,
                            float3(tile.x,h,tile.y),0);
                        float envelope=smoothstep(0,0.06,h)*(1-smoothstep(0.94,1,h));
                        float density=smoothstep(threshold,threshold+0.15,baked.r)*envelope*saturate(_Clouds*8);
                    #else
                        float density=Density(position,true);
                    #endif
                    float vapor=passage>0.001 ? PassageVapor(position,distance,passage) : 0;
                    float originalDensity=density;
                    density=max(density,vapor);
                    if(density>0.001)
                    {
                        #if defined(_BAKED_VOLUME_CLOUDS)
                            float occlusion=dot(baked.gba,weights);
                            // The bake uses 60% coverage. Scale its optical depth as the weather changes.
                            float light=exp(-occlusion*shadowScale*(_Clouds/0.6)*day);
                            light=lerp(0.45,light,day);
                            float3 color=lerp(bakedShade,bakedLit,pow(max(0.0001,light),1+topContrast*0.7));
                            color*=lerp(float3(1,1,1),float3(0.78,0.9,1.12),upperView*_CloudTopBlueTint*day);
                            float3 vaporColor=lerp(bakedShade,bakedLit,0.8);
                        #else
                            float light=SunTransmission(position,sun);
                            float3 ambient=lerp(float3(0.22,0.25,0.30),float3(0.34,0.39,0.45),h);
                            ambient=lerp(ambient,float3(0.025,0.035,0.065),_Night);
                            ambient*=lerp(1,lerp(0.05,0.46,light),topContrast*day);
                            // Soft fill prevents black cavities; direct light follows actual intervening density.
                            float direct=pow(light,1+topContrast*0.7)*(1+topContrast*0.2);
                            if(topContrast>0.001 && day>0.001)
                                direct*=lerp(1,0.04+SurfaceLighting(position,sun)*2.1,topContrast);
                            float fill=lerp(0.14,0.025,topContrast);
                            float3 color=ambient+sunColor*day*(direct*(0.68+facing*0.18)+fill);
                            // Deepen only unlit regions above the cloud; keep the cream highlights bright.
                            float shadowLift=lerp(0.42,1,smoothstep(0.08,0.65,direct));
                            color*=lerp(1,shadowLift,topContrast*day);
                            // Cool cloud highlights and shadows instead of the former cream cast.
                            color*=lerp(float3(1,1,1),float3(0.78,0.9,1.12),upperView*_CloudTopBlueTint*day);
                            color*=lerp(1,0.65,_Twilight*(1-_Night));
                            float3 vaporColor=lerp(float3(0.73,0.77,0.81),float3(0.055,0.065,0.09),_Night);
                        #endif
                        color=lerp(color,vaporColor,saturate((vapor-originalDensity)/max(density,0.001)));
                        float fade=1-smoothstep(CloudImageStart,CloudImageEnd,distance);
                        float alpha=1-exp(-density*_CloudDensity*stepLength*fade/140);
                        scattering+=transmittance*alpha*color;
                        transmittance*=1-alpha;
                        if(transmittance<0.01) break;
                    }
                }
                float4 volume=lerp(float4(scattering,transmittance),illustration,blend);
                // Blend premultiplied light and transmittance before the existing depth filter.
                [branch] if(_LayeredWeight>0)
                    return lerp(volume,SampleCloudLayers(origin,direction,limit),_LayeredWeight);
                return volume;
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthAwareComposite"
            Cull Off ZWrite Off ZTest Always
            Blend One SrcAlpha, Zero One
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Composite
            #pragma multi_compile_local_fragment _ _FAST_VOLUME_CLOUDS
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            TEXTURE2D_X(_CloudVolumeBuffer);
            float4 _CloudVolumeBuffer_TexelSize;
            struct Attributes { uint vertexID : SV_VertexID; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS=GetFullScreenTriangleVertexPosition(input.vertexID);
                output.uv=GetFullScreenTriangleTexCoord(input.vertexID);
                return output;
            }
            float DepthAt(float2 uv)
            {
                float raw=SampleSceneDepth(uv);
                if(unity_OrthoParams.w>0.5) return LinearDepthToEyeDepth(raw);
                return LinearEyeDepth(raw,_ZBufferParams);
            }
            half4 Composite(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float centerDepth=DepthAt(i.uv);
                // Gather around actual low-resolution texel centers so the depth test matches the ray sample.
                float2 center=(floor(i.uv*_CloudVolumeBuffer_TexelSize.zw)+0.5)*_CloudVolumeBuffer_TexelSize.xy;
                float4 total=0;
                float weights=0;
                #if defined(_FAST_VOLUME_CLOUDS)
                    const int radius=1;
                #else
                    const int radius=2;
                #endif
                [unroll] for(int y=-radius;y<=radius;y++)
                [unroll] for(int x=-radius;x<=radius;x++)
                {
                    float2 uv=center+float2(x,y)*_CloudVolumeBuffer_TexelSize.xy;
                    float2 offset=(uv-i.uv)/_CloudVolumeBuffer_TexelSize.xy;
                    float spatial=exp(-dot(offset,offset)*0.45);
                    float depthDifference=abs(DepthAt(uv)-centerDepth)/max(1,centerDepth*0.015);
                    float weight=spatial*exp(-depthDifference*depthDifference);
                    total+=SAMPLE_TEXTURE2D_X_LOD(_CloudVolumeBuffer,sampler_PointClamp,uv,0)*weight;
                    weights+=weight;
                }
                // Do not bleed a background cloud onto a foreground silhouette with no matching sample.
                return weights>0.0001 ? total/weights : half4(0,0,0,1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "LayeredClouds"
            Cull Off ZWrite Off ZTest Always
            Blend One SrcAlpha, Zero One
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Layered
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            TEXTURE2D(_DistantCloudImage);
            SAMPLER(sampler_DistantCloudImage);
            float _Clouds, _CloudHeight, _CloudThickness, _CloudScale, _CloudDensity;
            float4 _CloudOffset, _SunDir, _SunsetColor;
            float _Night, _SunsetAmount, _SunsetIntensity, _CloudPassageStrength;
            struct Attributes { uint vertexID : SV_VertexID; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS=GetFullScreenTriangleVertexPosition(input.vertexID);
                output.uv=GetFullScreenTriangleTexCoord(input.vertexID);
                return output;
            }
            #include "LayeredClouds.hlsl"
            half4 Layered(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float raw=SampleSceneDepth(i.uv);
                #if UNITY_REVERSED_Z
                    float nearZ=1, farZ=0;
                #else
                    float nearZ=UNITY_NEAR_CLIP_VALUE, farZ=1;
                    raw=lerp(nearZ,1,raw);
                #endif
                float3 origin=GetCameraPositionWS();
                if(unity_OrthoParams.w>0.5)
                    origin=ComputeWorldSpacePosition(i.uv,nearZ,UNITY_MATRIX_I_VP);
                float3 delta=ComputeWorldSpacePosition(i.uv,raw,UNITY_MATRIX_I_VP)-origin;
                float len=max(0.0001,length(delta));
                float3 ray=delta/len;
                float limit=abs(raw-farZ)<0.000001 ? 6000 : min(6000,len);
                return SampleCloudLayers(origin,ray,limit);
            }
            ENDHLSL
        }
    }
}
