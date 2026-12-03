// The start menu's picture: the B1's street front, photographed in the game twice from the same spot (gate drawn and dark,
// gate open and lit), with snow falling in front of it. Everything that happens to it is here: the change between the two,
// the tubes under the canopy, the rows that slip, and the way it breaks up and folds into a line when a night begins.
// The snow and the damage sit on the same 360-line grid as the HUD's pixel face. StartMenuView feeds it plain numbers.
Shader "BorderRepair/StartMenuPlate"
{
    Properties
    {
        [PerRendererData] _MainTex("Closed", 2D) = "black" {}
        [NoScaleOffset] _OpenTex("Open", 2D) = "black" {}
        _View("uv window (xy, zw size)", Vector) = (0, 0, 1, 1)
        _Clock("Clock (s)", Float) = 0
        _Aspect("Screen aspect", Float) = 1.778
        _Open("Lit", Range(0, 1)) = 0
        _Gain("Gain", Float) = 1
        _Surge("Door light surge", Range(0, 1)) = 0
        _Glitch("Glitch", Range(0, 1)) = 0
        _Red("Red", Range(0, 1)) = 0
        _Line("Fold to a line", Range(0, 1)) = 0
        _Black("Black", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend One Zero
            ZWrite Off
            ZTest Always
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            TEXTURE2D(_OpenTex); SAMPLER(sampler_OpenTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _View;
                float _Clock, _Aspect, _Open, _Gain, _Surge, _Glitch, _Red, _Line, _Black;
            CBUFFER_END
            struct A { float4 v : POSITION; float2 uv : TEXCOORD0; };
            struct V { float4 p : SV_POSITION; float2 uv : TEXCOORD0; };
            V Vert(A i) { V o; o.p = TransformObjectToHClip(i.v.xyz); o.uv = i.uv; return o; }

            float H1(float x) { return frac(sin(x * 12.9898) * 43758.5453); }
            float H2(float2 x) { return frac(sin(dot(x, float2(12.9898, 78.233))) * 43758.5453); }
            float Spot(float2 p, float2 at, float2 size) { float2 d = (p - at) / size; return exp(-dot(d, d)); }

            float Tear(float y, float slot)
            {
                float big = floor(y * 9 + H1(slot) * 9), small = floor(y * 46);
                float a = step(1 - _Glitch * .46, H2(float2(big, slot))) * (H2(float2(big, slot + 7)) - .5) * .40;
                float b = step(1 - _Glitch * .34, H2(float2(small, slot + 3))) * (H2(float2(small, slot + 11)) - .5) * .20;
                return (a + b) * _Glitch;
            }

            float Snow(float2 s)
            {
                float sum = 0;
                for (int i = 0; i < 3; i++)
                {
                    float cells = i == 0 ? 26.0 : i == 1 ? 15.0 : 8.0;
                    float fall = i == 0 ? .050 : i == 1 ? .085 : .150;
                    float size = i == 0 ? .026 : i == 1 ? .021 : .016;
                    float2 p = float2(s.x * _Aspect, s.y + _Clock * fall);
                    p.x -= _Clock * fall * .34;
                    p *= cells;
                    float2 c = floor(p);
                    float n = H2(c + i * 37.0);
                    if (n < (i == 2 ? .72 : .52)) continue;
                    float2 at = .18 + .64 * float2(H2(c + 5.1), H2(c + 9.7));
                    at.x += .13 * sin(_Clock * (.5 + n) + n * 40);
                    float2 d = abs(frac(p) - at);
                    float wide = size * (.6 + .7 * n);
                    sum = max(sum, step(max(d.x, d.y), wide) * (i == 0 ? .16 : i == 1 ? .30 : .42));
                }
                return sum;
            }

            half4 Frag(V i) : SV_Target
            {
                float2 s = (i.uv - _View.xy) / _View.zw;
                float slot = floor(_Clock * 22);
                float tall = max(1 - _Line * 1.02, .004);
                float fold = step(abs(s.y - .5), tall * .5);
                if (_Line > 0) s.y = .5 + (s.y - .5) / tall;
                float2 q = s;
                q.x += Tear(q.y, slot);
                float2 uv = _View.xy + saturate(q) * _View.zw;
                float3 shut = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, uv, 0).rgb;
                float3 lit = SAMPLE_TEXTURE2D_LOD(_OpenTex, sampler_OpenTex, uv, 0).rgb;
                float n = H2(floor(uv * float2(192, 108)) + 3.7);
                float3 c = lerp(shut, lit, step(n + .0001, _Open));
                float turning = step(.001, _Open) * step(_Open, .999);
                float door = Spot(uv, float2(.658, .40), float2(.16, .30));
                c += turning * step(abs(n - _Open), .07) * door * float3(.20, .10, .025);

                // the tubes under the canopy are old
                float bad = step(.90, H1(floor(_Clock * 13))) * step(.74, H1(floor(_Clock * .41) + 5));
                c *= 1 - .50 * bad * Spot(uv, float2(.675, .60), float2(.13, .13));
                c *= 1 + _Surge * 2.6 * Spot(uv, float2(.658, .40), float2(.13, .22));
                c += _Surge * float3(.55, .34, .12) * Spot(uv, float2(.658, .40), float2(.10, .20));

                // the HUD's side of the street stays dark
                c *= 1 - .90 * pow(saturate(1 - q.x / .62), .62);
                c *= 1 - .55 * saturate((.22 - q.y) / .22);
                float2 grid = (floor(s * float2(360 * _Aspect, 360)) + .5) / float2(360 * _Aspect, 360);
                c += Snow(grid) * float3(.50, .58, .66) * (1 - .8 * _Red) * lerp(.35, 1, smoothstep(.10, .48, s.x));
                c *= _Gain;

                float lum = dot(c, float3(.30, .59, .11));
                c = lerp(c, sqrt(saturate(lum)) * float3(.52, .050, .030), _Red);
                float2 cell = floor(s * float2(32, 45));
                float block = step(1 - _Glitch * _Glitch * .13, H2(cell * float2(.5, 1) + slot * 1.7));
                float3 tone = lerp(float3(1, .34, .023), float3(1, .07, .04), _Red);
                c = lerp(c, tone * (.10 + .50 * H2(cell + slot)), block * step(.02, _Glitch) * step(.34, frac(s.y * 180)));

                // folding: the picture thins to a line, hotter as it goes
                c = lerp(c, float3(1, .72, .32), smoothstep(.72, .98, _Line));
                c *= fold;
                c *= 1 - _Black;
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
