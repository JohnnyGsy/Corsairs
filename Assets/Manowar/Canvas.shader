Shader "Corsairs/Sailcloth" {
 Properties { _Tint("Tint",Color)=(1,1,1,1) }
 SubShader {
 Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
 Pass {
 Cull Off
 HLSLPROGRAM
 #pragma multi_compile_fog
 #pragma vertex Vert
 #pragma fragment Frag
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
 float4 _Tint;
 struct V { float4 pos:SV_POSITION; float3 n:TEXCOORD0; float2 uv:TEXCOORD1; float fog:TEXCOORD2; };
 V Vert(float3 p:POSITION,float3 n:NORMAL,float2 uv:TEXCOORD0){
    V o; o.pos=TransformObjectToHClip(p); o.n=TransformObjectToWorldNormal(n);
    o.uv=uv; o.fog=ComputeFogFactor(o.pos.z); return o;
 }
 float4 Frag(V i, FRONT_FACE_TYPE face:FRONT_FACE_SEMANTIC):SV_Target{
    float3 n=SafeNormalize(i.n)*IS_FRONT_VFACE(face,1.0,-1.0);
    Light sun=GetMainLight();
    float d=dot(n,sun.direction);
    float2 p=i.uv*float2(14,3);
    float2 width=max(fwidth(p),0.001);
    float2 seam=saturate((.025+width*.5-abs(frac(p+.5)-.5))/width);
    float fold=.045*sin(p.x*6.283+.8*sin(p.y*3))+.028*sin(p.x*12.566+p.y);
    float thread=sin(p.x*72)*sin(p.y*106)*saturate(1-45*max(width.x,width.y));
    float3 albedo=_Tint.rgb*(1+fold-.13*max(seam.x,seam.y)+.065*thread+.03*sin(p.x*6.283));
    float3 lightColor=float3(.32,.355,.39)+sun.color*(.61*saturate(d)+.52*saturate(-d)*float3(1,.96,.9));
    return float4(MixFog(albedo*lightColor,i.fog),1);
 }
 ENDHLSL
 }
 }
}