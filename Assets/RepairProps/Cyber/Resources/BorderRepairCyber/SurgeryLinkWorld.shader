// The picture while the player links into the operating table: the socket takes the colour from its own side and the
// eyes lose focus; then the table camera's amber, finding focus and exposure. Drawn after the PS2 look and only while
// the link asks for it (SurgeryLinkPass).
Shader "BorderRepair/SurgeryLinkWorld"
{
    Properties
    {
        _Grey("Colour taken", Range(0, 1)) = 0
        _Bleed("Spread from the right", Range(0, 1)) = 0
        _Blur("Blur (of the height)", Float) = 0
        _BlurEdge("Blur gathers at the edges", Range(0, 1)) = 0
        _Seat("Contact", Range(0, 1)) = 0
        _Tone("Table camera amber", Range(0, 1)) = 0
        _Gain("Gain", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            ZWrite Off ZTest Always Cull Off Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            float _Grey, _Bleed, _Blur, _BlurEdge, _Seat, _Tone, _Gain;
            float3 Tap(float2 uv) { return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, saturate(uv), 0).rgb; }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float aspect = _ScreenParams.x / _ScreenParams.y;
                float2 uv = i.texcoord, p = (uv - .5) * float2(aspect, 1);
                float radius = _Blur * lerp(1, .35 + .65 * length(p), _BlurEdge);
                float3 c = 0;
                if (radius < .0004) c = Tap(uv);
                else
                {
                    for (int n = 0; n < 22; n++)
                    {
                        float f = n + .5, q = f * 2.39996;
                        c += Tap(uv + float2(cos(q) / aspect, sin(q)) * sqrt(f / 22) * radius * 1.78);
                    }
                    c /= 22;
                }
                float l = dot(c, float3(.3, .59, .11));
                float taken = _Grey * smoothstep(0, 1, _Bleed * 1.9 - (1 - uv.x) * .9);
                c = lerp(c, l * float3(.92, 1, .98), taken) * (1 - .55 * taken);
                c += float3(1, .60, .22) * _Seat * .22 * smoothstep(.75, 0, length((uv - float2(1.02, .46)) * float2(aspect, 1)));
                c = lerp(c, float3(1, .58, .18) * pow(max(l, 0), .92) * 1.12, _Tone);
                return half4(c * _Gain, 1);
            }
            ENDHLSL
        }
    }
}
