Shader "BorderRepair/ReceiverFloodPatina"
{
    Properties
    {
        _BaseMap("Salt and silt", 2D) = "black" {}
        _WipeMask("Wiped salt and silt", 3D) = "" {}
        _UnitMin("Closed receiver origin", Vector) = (0,0,0,0)
        _UnitSize("Closed receiver size", Vector) = (1,1,1,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-10" "IgnoreProjector"="True" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Back ZWrite Off ZTest LEqual
            Offset 0, -1
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex PatinaVertex
            #pragma fragment PatinaFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4x4 _ClosedToReceiver;
                float4 _UnitMin, _UnitSize;
            CBUFFER_END
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE3D(_WipeMask);
            SAMPLER(sampler_WipeMask);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float3 closedPosition : TEXCOORD2;
                half fog : TEXCOORD3;
            };

            Varyings PatinaVertex(Attributes input)
            {
                Varyings output;
                VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positions.positionCS;
                output.positionWS = positions.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.closedPosition = mul(_ClosedToReceiver, input.positionOS).xyz;
                output.fog = ComputeFogFactor(positions.positionCS.z);
                return output;
            }

            half4 PatinaFragment(Varyings input) : SV_Target
            {
                float3 unit = (input.closedPosition - _UnitMin.xyz) / max(_UnitSize.xyz, 1e-5);
                float across = saturate(dot(unit.xz, float2(.74, .26)));
                // Undo the texture's baked diagonal slope while keeping its ragged mineral edge.
                float height = .235 + .105 * across + (unit.y - .36) * .64;
                half4 residue = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, saturate(float2(across, height)));
                half clear = SAMPLE_TEXTURE3D(_WipeMask, sampler_WipeMask, saturate(unit)).r;
                residue.a *= 1 - smoothstep(0.02h, .93h, clear);
                clip(residue.a - .004h);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = residue.rgb;
                surface.smoothness = .13h;
                surface.normalTS = half3(0, 0, 1);
                surface.occlusion = 1;
                surface.alpha = 1;

                InputData lighting = (InputData)0;
                lighting.positionWS = input.positionWS;
                lighting.positionCS = input.positionCS;
                lighting.normalWS = NormalizeNormalPerPixel(input.normalWS);
                lighting.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                lighting.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                lighting.fogCoord = input.fog;
                lighting.vertexLighting = VertexLighting(input.positionWS, lighting.normalWS);
                lighting.bakedGI = SampleSH(lighting.normalWS);
                lighting.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                lighting.shadowMask = 1;
                half4 color = UniversalFragmentPBR(lighting, surface);
                return half4(MixFog(color.rgb, input.fog), residue.a * .76h);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
