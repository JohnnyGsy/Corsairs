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
 TEXTURE2D(_Mirror); SAMPLER(sampler_Mirror);
 TEXTURE2D(_Beam); SAMPLER(sampler_Beam);
 float4x4 _ShipLocal;
 float4x4 _MirrorVP;
 float _Reflect;
 float _FoamAmount;
 float _MirrorStrength;
 float _Speed;
 float _Run;
 float4 _Waves[12];
 float _Clock;
 struct V { float4 pos:SV_POSITION; float3 world:TEXCOORD0; float3 n:TEXCOORD1; float crest:TEXCOORD2; };
 V Vert(float3 p:POSITION){
    V o;
    float3 origin=TransformObjectToWorld(p);
    float3 q=origin, tx=float3(1,0,0), tz=float3(0,0,1);
    float crest=0;
    for(int i=0;i<12;i++){
        float4 w=_Waves[i];
        float k=w.z;
        float theta=k*dot(w.xy,origin.xz)-sqrt(9.81*k)*_Clock;
        float s=sin(theta), c=cos(theta);
        w.w*=1-smoothstep(68,270,length(p.xz))*smoothstep(.19,.81,k);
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
    float2 a=SAMPLE_TEXTURE2D(_Ripple,sampler_Ripple,uv*.031+_Clock*float2(.014,-.028)).rg;
    float2 b=SAMPLE_TEXTURE2D(_Ripple,sampler_Ripple,uv.yx*.073+_Clock*float2(-.023,.018)).gr;
    float2 c=SAMPLE_TEXTURE2D(_Ripple,sampler_Ripple,mul(float2x2(.17,.09,-.09,.17),uv)+_Clock*.035).rg;
    float2 jitter=(a+b+c-1.5)*.32;
    float3 n=normalize(i.n+float3(jitter.x,0,jitter.y));
    Light sun=GetMainLight();
    float3 r=reflect(-v,n);
    float fresnel=.035+.965*pow(1-saturate(dot(n,v)),5);
    float3 sky=lerp(float3(.57,.72,.81),float3(.12,.34,.61),saturate(r.y*1.6));
    float4 clipPos=mul(_MirrorVP,float4(i.world.x,0,i.world.z,1));
    float2 st=clipPos.xy/max(clipPos.w,.001)*.5+.5;
    st+=n.xz*float2(.021,.033)*saturate(dist*.025);
    float inside=saturate(20*min(min(st.x,st.y),min(1-st.x,1-st.y)))*_Reflect;
    float3 mirror=SAMPLE_TEXTURE2D(_Mirror,sampler_Mirror,st).rgb;
    float3 water=lerp(float3(.004,.038,.087),float3(.008,.235,.25),saturate(.28+i.world.y*.13+i.crest*.75));
    // Retain water colour between glints and lift dark hull reflections.
    float3 scatter=water*(.66+.48*saturate(dot(n,sun.direction)));
    float3 reflected=lerp(sky,mirror+scatter*.35,inside*_MirrorStrength);
    float3 col=lerp(scatter,reflected,fresnel*(.68+.32*fresnel));
    float shine=saturate(dot(r,sun.direction));
    col+=sun.color*(.10*pow(shine,32)+.88*pow(shine,205));
    float3 hull=mul(_ShipLocal,float4(i.world,1)).xyz;
    float2 lut=(hull.zy+float2(36,10))/float2(90,20);
    float width=16*SAMPLE_TEXTURE2D_LOD(_Beam,sampler_Beam,lut,0).r;
    float gap=abs(hull.x)-width;
    float edge=step(.05,width)*(1-smoothstep(.05,1.5+1.7*a.y,abs(gap)));
    float noise=a.x*.42+b.y*.38+c.x*.2;
    float foam=_FoamAmount*smoothstep(.43,.72,i.crest+.34*(noise-.5))
        *smoothstep(.26,.62,noise)*(1-smoothstep(95,380,dist));
    foam=max(foam,edge*(.37+.46*saturate(_Speed/5))*smoothstep(.24,.72,noise+.09*edge+.14*i.crest));
    float aft=-hull.z-31;
    float wakeBand=abs(abs(hull.x)-(4+max(0,aft)*.155));
    float wake=(1-smoothstep(.3,3.8+.052*max(0,aft),wakeBand))*smoothstep(-3,6,aft);
    wake*=saturate(_Speed/6)*(1-smoothstep(18,110,aft))*saturate((_Run-aft)*.25);
    foam=max(foam,wake*smoothstep(.28,.65,noise));
    col*=1-.26*edge;
    col=lerp(col,float3(.77,.91,.94),foam);
    return float4(lerp(col,float3(.66,.79,.91),smoothstep(240,1250,dist)),1);
 }
 ENDHLSL
 }
 }
}