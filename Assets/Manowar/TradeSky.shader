Shader "Corsairs/TradeSky" {
 SubShader {
 Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
 Cull Off ZWrite Off
 Pass {
 HLSLPROGRAM
 #pragma vertex Vert
 #pragma fragment Frag
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
 struct V {float4 pos:SV_POSITION;float3 ray:TEXCOORD0;};
 V Vert(float3 p:POSITION){
    V o; o.pos=TransformObjectToHClip(p); o.ray=p; return o;
 }
 float hash21(float2 p){
    float3 q=frac(p.xyx*float3(.1031,.103,.0973));
    q+=dot(q,q.yzx+33.33);
    return frac((q.x+q.y)*q.z);
 }
 float mist(float2 p){
    float2 a=floor(p),f=frac(p);
    f=f*f*(3-2*f);
    return lerp(lerp(hash21(a),hash21(a+float2(1,0)),f.x),
                lerp(hash21(a+float2(0,1)),hash21(a+1),f.x),f.y);
 }
 float4 Frag(V i):SV_Target{
    float3 d=normalize(i.ray);
    Light sun=GetMainLight();
    float g=saturate(dot(d,sun.direction));
    float h=saturate(d.y);
    float3 sky=lerp(float3(.66,.79,.91),float3(.045,.22,.54),pow(h,.51));
    float2 p=d.xz/(h+.055)*1.45+_Time.y*float2(.012,.004);
    float f=0,amp=.52;
    for(int n=0;n<5;n++){
        f+=amp*mist(p);
        p=mul(float2x2(1.62,1.29,-1.29,1.62),p)+7.8;
        amp*=.5;
    }
    float coverage=smoothstep(.48,.68,f)*smoothstep(0,.14,h);
    sky=lerp(sky,lerp(float3(1.25,1.22,1.15),float3(.54,.65,.77),smoothstep(.52,.84,f)),coverage);
    sky+=sun.color*(.35*pow(g,16)+1.4*pow(g,350)+6*smoothstep(.99989,.99998,g))*(1-.86*coverage);
    return float4(sky,1);
 }
 ENDHLSL
 }
 }
}