Shader "Corsairs/DuelMist"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Input { float4 vertex : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Output { float4 clipPos : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            Output vert(Input v){
                Output o;
                o.clipPos=TransformObjectToHClip(v.vertex.xyz);
                o.color=v.color;
                o.uv=v.uv*2-1;
                return o;
            }
            half4 frag(Output i):SV_Target{
                float2 p=i.uv;
                float r=dot(p,p);
                half haze=saturate(1-r+.075*sin(p.x*14)*cos(p.y*11));
                i.color.a*=haze*haze;
                return i.color;
            }
            ENDHLSL
        }
    }
}
