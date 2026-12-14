Shader "Corsairs/Timber" {
 Properties { [MainTexture] _BaseMap("Wood",2D)="white"{} _BaseColor("Color",Color)=(1,1,1,1) _Cull("Cull",Float)=2 }
 SubShader {
 Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
 Pass {
 HLSLPROGRAM
 #pragma vertex Vert
 #pragma fragment Frag
 #pragma multi_compile_fog
 #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
 #pragma multi_compile_fragment _ _SHADOWS_SOFT
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
 TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
 float4 _Waves[12];
 float _Clock;
 struct V {float4 pos:SV_POSITION;float3 world:TEXCOORD0;float3 n:TEXCOORD1;float2 uv:TEXCOORD2;float2 data:TEXCOORD3;};
 V Vert(float3 p:POSITION,float3 n:NORMAL,float2 uv:TEXCOORD0){
    V o; o.world=TransformObjectToWorld(p);o.pos=TransformWorldToHClip(o.world);
    o.n=TransformObjectToWorldNormal(n);o.uv=uv;
    float h=0;
    for(int j=0;j<12;j++){
        float4 w=_Waves[j];
        h+=w.w*sin(w.z*dot(w.xy,o.world.xz)-sqrt(9.81*w.z)*_Clock);
    }
    o.data=float2(h-o.world.y,ComputeFogFactor(o.pos.z));return o;
 }
 float4 Frag(V i):SV_Target{
    // The sea reflection camera is below the mean water plane.
    if (GetCameraPositionWS().y < 0.0) clip(i.world.y + .15);
    float3 wood=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb;
    float3 n=normalize(i.n), v=SafeNormalize(GetCameraPositionWS()-i.world);
    Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
    float wet=smoothstep(-2.3,.2,i.data.x);
    float3 col=wood*(float3(.48,.54,.62)+sun.color*sun.shadowAttenuation*saturate(dot(n,sun.direction)))*(1-.26*wet);
    col+=wet*(.13*pow(1-saturate(dot(n,v)),4)+sun.color*.55*pow(saturate(dot(n,SafeNormalize(v+sun.direction))),72));
    return float4(MixFog(col,i.data.y),1);
 }
 ENDHLSL
 }
 UsePass "Universal Render Pipeline/Lit/ShadowCaster"
 UsePass "Universal Render Pipeline/Lit/DepthOnly"
 }
}