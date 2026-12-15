void CloudTimePalette(out float3 lit, out float3 shade)
{
    float day=smoothstep(-0.18,0.18,_SunDir.y)*(1-_Night);
    float3 tint=lerp(float3(0.93,0.97,1),_SunsetColor.rgb,
        saturate(_SunsetAmount*_SunsetIntensity)*0.72);
    lit=lerp(float3(0.07,0.10,0.19),tint,day);
    shade=lerp(float3(0.02,0.03,0.07),tint*float3(0.46,0.57,0.73),day);
}

half4 SampleCloudLayers(float3 origin, float3 ray, float limit)
{
    float thickness=max(1,_CloudThickness);
    float height=(_CloudHeight-origin.y)/thickness;
    float3 lit,shade;
    CloudTimePalette(lit,shade);
    float3 color=0;
    float trans=1;
    float strength=saturate(_Clouds*5)*saturate(_CloudDensity*0.5);
    float threshold=lerp(0.91,0.25,_Clouds);
    // Traverse from the nearest sheet to the farthest, on either side of the deck.
    float invY=(ray.y<0 ? -1 : 1)/max(abs(ray.y),0.00001);
    [unroll] for(int k=0;k<3;k++)
    {
        float layer=ray.y<0 ? 1-k : k-1;
        float dy=height+layer*0.28;
        float dist=dy*thickness*invY;
        if(dist<=0 || dist>=limit) continue;
        float2 p=(origin.xz+ray.xz*dist)/max(1,_CloudScale);
        float2 uv=(p*(1+layer*0.18)-_CloudOffset.xy*(1+layer*0.09))/4;
        uv+=layer*float2(0.31,0.43);
        float lod=max(0,log2(max(1,dist/max(1,_CloudScale)*0.5)));
        float shape=SAMPLE_TEXTURE2D_LOD(_DistantCloudImage,sampler_DistantCloudImage,uv,lod).r;
        float alpha=smoothstep(threshold-0.06,threshold+0.09,shape)*strength;
        alpha*=smoothstep(0,0.12,abs(dy))*(1-smoothstep(3000,6000,dist));
        float light=smoothstep(threshold-0.03,threshold+0.18,shape+layer*0.045);
        color+=trans*alpha*lerp(shade,lit,light);
        trans*=1-alpha;
    }
    // Local veil only: leave the scene's time-driven fog untouched.
    float mist=(1-smoothstep(0.05,0.5,abs(height)))*strength;
    mist=saturate(mist*_CloudPassageStrength)*0.92*(1-exp(-limit/75));
    return half4(lerp(color,lit,mist),trans*(1-mist));
}
