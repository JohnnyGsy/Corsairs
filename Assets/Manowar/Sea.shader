Shader "Corsairs/OpenSea" {
 Properties { _Ripple("Ripple",2D)="gray"{} }
 SubShader {
 Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
 Pass {
 Cull Off
 HLSLPROGRAM
 #pragma vertex Vert
 #pragma fragment Frag
 #pragma target 3.5
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
 TEXTURE2D(_Ripple); SAMPLER(sampler_Ripple);
 float4 _Waves[4];
 float _Clock;
 struct V { float4 pos:SV_POSITION; float3 world:TEXCOORD0; float3 n:TEXCOORD1; float crest:TEXCOORD2; };
 V Vert(float3 p:POSITION){
    V o;
    float3 origin=TransformObjectToWorld(p);
    float3 q=origin, tx=float3(1,0,0), tz=float3(0,0,1);
    float crest=0;
    for(int i=0;i<4;i++){
        float4 w=_Waves[i];
        float k=w.z;
        float theta=k*dot(w.xy,origin.xz)-sqrt(9.81*k)*_Clock;
        float s=sin(theta), c=cos(theta);
        q+=w.w*float3(.58*w.x*c,s,.58*w.y*c);
        float3 delta=k*w.w*float3(-.58*w.x*s,c,-.58*w.y*s);
        tx+=delta*w.x; tz+=delta*w.y;
        crest+=k*w.w*s;
    }
    o.world=q; o.pos=TransformWorldToHClip(q);
    o.n=normalize(cross(tz,tx)); o.crest=crest; return o;
 }
 float4 Frag(V i):SV_Target{
    float3 eye=GetCameraPositionWS()-i.world;
    float dist=length(eye);
    float3 v=normalize(eye);
    float2 uv=i.world.xz;
    float2 a=SAMPLE_TEXTURE2D(_Ripple,sampler_Ripple,uv*.043+_Clock*float2(.012,-.038)).rg;
    float2 b=SAMPLE_TEXTURE2D(_Ripple,sampler_Ripple,uv.yx*.118+_Clock*float2(-.025,.021)).gr;
    float2 ripple=(a+b-1)*.22;
    float3 n=normalize(i.n+float3(ripple.x,0,ripple.y));
    Light sun=GetMainLight();
    float3 r=reflect(-v,n);
    float fresnel=.035+.965*pow(1-saturate(dot(n,v)),5);
    float3 sky=lerp(float3(.57,.72,.81),float3(.12,.34,.61),saturate(r.y*1.6));
    float3 water=lerp(float3(.006,.055,.1),float3(.012,.27,.29),saturate(.28+i.world.y*.29+n.z*.5));
    float3 col=lerp(water*(.46+.63*saturate(dot(n,sun.direction))),sky,fresnel);
    col+=sun.color*pow(saturate(dot(r,sun.direction)),280)*3;
    float foam=smoothstep(.27,.46,i.crest+.23*(a.x-b.y));
    col=lerp(col,float3(.8,.91,.91),foam);
    return float4(lerp(col,float3(.58,.72,.8),smoothstep(300,1450,dist)),1);
 }
 ENDHLSL
 }
 }
}