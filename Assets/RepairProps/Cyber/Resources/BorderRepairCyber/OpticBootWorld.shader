// What the optic sees while it comes back: the rendered frame first spelled out in streaming hex, then as coarse amber
// blocks, then the picture, torn and dragged, healing as _Amount falls to 0. Drawn after the PS2 look and only while the
// boot asks for it (OpticBootPass).
Shader "BorderRepair/OpticBootWorld"
{
    Properties
    {
        _Clock("Clock", Float) = 0
        _Amount("Amount", Range(0, 1)) = 0
        _Mosaic("Cell (px of 360)", Float) = 1
        _Mono("Drain to amber", Range(0, 1)) = 0
        _Code("Spelled in hex", Range(0, 1)) = 0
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
            float _Clock, _Amount, _Mosaic, _Mono, _Code, _Gain;
            float H1(float x) { return frac(sin(x * 12.9898) * 43758.5453); }
            float H2(float2 x) { return frac(sin(dot(x, float2(12.9898, 78.233))) * 43758.5453); }
            float3 Tap(float2 uv) { return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, frac(uv), 0).rgb; }
            static const uint Hex[16] = { 31599, 11415, 29671, 29647, 23497, 31183, 31215, 29257, 31727, 31695, 31725, 27566, 31015, 27502, 31207, 31204 };
            float Digit(uint which, int2 cell)
            {
                if (cell.x > 2 || cell.y > 4 || cell.x < 0 || cell.y < 0) return 0;
                return (float)((Hex[which & 15u] >> (uint)(14 - (cell.y * 3 + cell.x))) & 1u);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float aspect = _ScreenParams.x / _ScreenParams.y;
                float2 uv = i.texcoord;
                float2 size = float2(360 * aspect, 360);
                float slot = floor(_Clock * 20);
                if (_Mosaic > 1.01) uv = (floor(uv * size / _Mosaic) + .5) * _Mosaic / size;

                // rolling raster: the whole picture slips, then catches
                uv.y += step(.80, H1(slot + 2)) * (H1(slot + 4) - .5) * .25 * _Amount * _Amount;
                // torn bands
                float band = floor(uv.y * 14 + H1(slot) * 14), thin = floor(uv.y * 90);
                float tear = step(1 - _Amount * .5, H2(float2(band, slot))) * (H2(float2(band, slot + 7)) - .5) * .22
                           + step(1 - _Amount * .28, H2(float2(thin, slot + 1))) * (H2(float2(thin, slot + 3)) - .5) * .10;
                uv.x += tear * _Amount;
                // dragged rows: past a point the row repeats one column
                float row = floor(i.texcoord.y * 48);
                float from = .15 + .75 * H2(float2(floor(row / 5), slot + 13));
                if (H2(float2(row, slot + 17)) > 1 - _Amount * .30 && uv.x > from) uv.x = from + (uv.x - from) * .05;
                // misplaced macroblocks
                float2 blockId = floor(uv * float2(16 * aspect, 18));
                float hit = step(1 - _Amount * .17, H2(blockId + slot * .31));
                uv += hit * (float2(H2(blockId + 5.1 + slot), H2(blockId + 9.7 + slot)) - .5) * float2(.20, .12);

                float split = (.0012 + .011 * _Amount * (1 + abs(tear) * 14)) * step(.001, _Amount);
                float3 c = float3(Tap(uv - float2(split, 0)).r, Tap(uv).g, Tap(uv + float2(split, 0)).b);

                // drained picture: posterised phosphor
                float l = dot(c, float3(.3, .59, .11));
                float3 phosphor = float3(1, .62, .16) * (floor(l * 2.2 * 9 + H2(floor(i.texcoord * size * .5)) * .9) / 9);
                c = lerp(c, phosphor, _Mono);

                // spelled out: each cell one streaming digit, as bright as what stands behind it; heals cell by cell
                if (_Code > .001)
                {
                    float2 pixel = floor(i.texcoord * size);
                    float2 cell = floor(pixel / float2(5, 7));
                    int2 sub = int2(pixel - cell * float2(5, 7));
                    float stay = step(H2(floor(cell / float2(3, 2)) + 31), _Code * 1.02);
                    float lc = dot(Tap((cell + .5) * float2(5, 7) / size).rgb, float3(.3, .59, .11));
                    float level = saturate(sqrt(lc) * 1.7);
                    float run = floor(_Clock * (6 + 22 * H1(cell.x * 2.3)) + H1(cell.x) * 40);   // the column streams
                    uint which = (uint)(H2(float2(cell.x, cell.y + run)) * 16);
                    float head = step(.93, frac((cell.y + run) * .021 + H1(cell.x * 4.1)));
                    float3 ink = lerp(float3(1, .62, .16), float3(1, .87, .60), saturate(level * 1.2 - .5 + head));
                    float3 code = ink * Digit(which, int2(sub.x, 6 - sub.y)) * (level * 1.15 + .04 + head * .25) + float3(1, .62, .16) * level * level * .10;
                    c = lerp(c, code, stay);
                }

                // dead sectors: a few blocks drop to scan rows
                float2 sector = floor(i.texcoord * float2(9 * aspect, 22));
                float dead = step(1 - _Amount * .13, H2(sector + floor(_Clock * 9) * 1.7));
                c = lerp(c, float3(.10, .05, .01) + float3(.75, .45, .11) * step(.5, frac(i.texcoord.y * 90)) * .22, dead * .85);
                c *= 1 - .30 * _Amount * step(.5, frac(i.texcoord.y * 180));
                return half4(c * _Gain, 1);
            }
            ENDHLSL
        }
    }
}
