Shader "BorderRepair/B1/AudioSpectrum"
{
    Properties
    {
        [HDR] _Color ("Projected light", Color) = (0.1, 1, 1, 0.8)
        [HideInInspector] _Reactive ("Audio active", Float) = 0
        [HideInInspector] _BandsLow ("Low bands", Vector) = (0,0,0,0)
        [HideInInspector] _BandsHigh ("High bands", Vector) = (0,0,0,0)
        [HideInInspector] _ProjectorX ("Projector horizontal", Vector) = (1,0,0,0)
        [HideInInspector] _ProjectorY ("Projector vertical", Vector) = (0,1,0,0)
        [HideInInspector] _ProjectorUp ("Projector up", Vector) = (0,1,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float4 _BandsLow, _BandsHigh, _ProjectorX, _ProjectorY, _ProjectorUp;
                float _Reactive;
            CBUFFER_END
            struct Varyings { float4 positionCS : SV_POSITION; half intensity : TEXCOORD0; };
            Varyings Vert(float3 positionOS : POSITION)
            {
                float3 world = TransformObjectToWorld(positionOS);
                float4 worldPoint = float4(world, 1);
                // Imported segment columns are 12 mm apart, suspended 40 mm above the foot.
                int band = (int)clamp(floor(dot(_ProjectorX, worldPoint) / 0.012 + 3.5), 0, 6);
                float level = band < 4 ? _BandsLow[min(band,3)] : _BandsHigh[max(0,band-4)];
                float fromBase = dot(_ProjectorY, worldPoint) - 0.040;
                float stretch = lerp(1.0, 0.055 + 0.945 * level, _Reactive);
                world += _ProjectorUp.xyz * (fromBase * (stretch - 1.0));
                Varyings output;
                output.positionCS = TransformWorldToHClip(world);
                output.intensity = lerp(0.75, 0.25 + level * 0.75, _Reactive);
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                return half4(_Color.rgb, _Color.a * input.intensity);
            }
            ENDHLSL
        }
    }
}
