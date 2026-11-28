Shader "BorderRepair/B1/LoupeGlass"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            struct Attributes { float3 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float4 centerScreen : TEXCOORD1; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS);
                o.centerScreen = ComputeScreenPos(TransformObjectToHClip(float3(0, 0, 0)));
                o.uv = v.uv;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 radial = i.uv * 2 - 1;
                float r2 = dot(radial, radial);
                clip(1 - r2);
                half rim = smoothstep(.78, .99, r2);
                half3 tint = half3(.79, .90, .91);
                // Cameras without an opaque copy still see through the glass.
                if (_CameraOpaqueTexture_TexelSize.z <= 4) return half4(tint, .035 + rim * .16);
                float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
                float2 center = i.centerScreen.xy / i.centerScreen.w;
                half3 detail = SampleSceneColor(saturate(lerp(center, uv, .65 + .035 * r2)));
                return half4(lerp(detail, tint, .015 + rim * .14), .96);
            }
            ENDHLSL
        }
    }
}
