Shader "HarbourStudy/WeatheredSurface" {
Properties { _WeatherTex("Surface",2D)="white"{} _Scale("Metres per tile",Float)=3 _Panel("Sign",Float)=0 }
SubShader { Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque"} Pass {
Cull Off
HLSLPROGRAM
#pragma vertex vert
#pragma fragment frag
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
struct V {float4 p:POSITION;float3 n:NORMAL;float2 uv:TEXCOORD0;};
struct F {float4 p:SV_POSITION;float3 w:TEXCOORD0;float3 n:TEXCOORD1;float2 uv:TEXCOORD2;};
TEXTURE2D(_WeatherTex); SAMPLER(sampler_WeatherTex);float _Scale,_Panel;
F vert(V i){F o;o.w=TransformObjectToWorld(i.p.xyz);o.p=TransformWorldToHClip(o.w);o.n=TransformObjectToWorldNormal(i.n);o.uv=i.uv;return o;}
float pool(float3 a,float3 b,float s){return exp(-dot(a-b,a-b)/s);}
half4 frag(F i):SV_Target{
float3 an=abs(normalize(i.n));float2 uv=an.y>max(an.x,an.z)?i.w.xz:(an.x>an.z?i.w.zy:i.w.xy);
float3 albedo=SAMPLE_TEXTURE2D(_WeatherTex,sampler_WeatherTex,_Panel>.5?i.uv:uv/_Scale).rgb;
float3 illum=float3(.38,.46,.54)*(.72+.44*saturate(i.n.y)+.20*abs(i.n.z));
float lamp=pool(i.w,float3(-1.48,2.95,-.6),2.8)+pool(i.w,float3(-.64,1.4,-.7),1.2);
for(int j=0;j<3;j++)lamp+=2.25*pool(i.w,float3(-23-9*j,1.42,-5.42),5.6);
illum+=float3(.96,.50,.19)*lamp;
float3 rgb=albedo*(_Panel>.5?float3(1.5,1.36,1.06):illum);
float dist=length(_WorldSpaceCameraPos-i.w);float fog=1-exp(-dist*dist*.00039);
return half4(lerp(rgb,float3(.057,.077,.097),fog),1);}
ENDHLSL
} } }
