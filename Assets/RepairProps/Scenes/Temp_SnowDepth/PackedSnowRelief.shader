Shader "WinterNight/PackedSnowRelief" {SubShader {Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque"} Pass { Cull Off
HLSLPROGRAM
#pragma vertex vert
#pragma fragment frag
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
struct V{float4 p:POSITION;float3 n:NORMAL;float4 c:COLOR;}; struct F{float4 p:SV_POSITION;float3 n:TEXCOORD0;float3 w:TEXCOORD1;float4 c:COLOR;};
F vert(V v){F o;o.w=TransformObjectToWorld(v.p.xyz);o.n=TransformObjectToWorldNormal(v.n);o.p=TransformWorldToHClip(o.w);o.c=v.c;return o;}
float hash(float2 p){return frac(sin(dot(p,float2(36.1,113.9)))*43758.54);}
float noise2(float2 p){float2 f=frac(p);f=f*f*(3-2*f);p=floor(p);return lerp(lerp(hash(p),hash(p+float2(1,0)),f.x),lerp(hash(p+float2(0,1)),hash(p+1),f.x),f.y);}
half4 frag(F i):SV_Target{float3 n=normalize(i.n);float grit=noise2(i.w.xz*35);float clean=smoothstep(.018,.31,i.c.r);
float3 base=lerp(float3(.049,.054,.059)*(.65+.65*grit),float3(.49,.59,.66)*(.89+.11*grit),clean);
float3 lighting=float3(.30,.35,.43)*(.49+.52*saturate(dot(n,normalize(float3(-.48,.72,.44)))));
for(int j=0;j<3;j++){float3 L=float3(-23-9*j,5.25,-5.42)-i.w;lighting+=float3(1.48,.77,.31)*exp(-dot(L.xz,L.xz)/7)*saturate(dot(n,normalize(L)));}
float3 l=float3(-1.48,3.0,-.65)-i.w;lighting+=float3(.85,.50,.23)*exp(-dot(l,l)/4.4)*saturate(dot(n,normalize(l)));
float fog=1-exp(-dot(i.w-_WorldSpaceCameraPos,i.w-_WorldSpaceCameraPos)*.00039);
return half4(lerp(base*lighting,float3(.043,.059,.081),fog),1);}
ENDHLSL
} } }
