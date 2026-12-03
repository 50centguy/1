// The optic's start-up screen: one full-screen UI quad under the boot HUD. Black until the aperture opens; the iris, its
// dials, the hex stream, the static and the turn-on line are drawn here on a 360-line grid, so they sit with the HUD's
// pixel face. One phosphor (amber; red while the link is down): the visor's palette has no other hue.
// OpticBootView feeds it plain numbers, all functions of the boot clock, so any frame can be reproduced.
Shader "BorderRepair/OpticBootVeil"
{
    Properties
    {
        [PerRendererData] _MainTex("Sprite Texture", 2D) = "white" {}
        _Clock("Clock (s)", Float) = 0
        _Open("Aperture (screen heights)", Float) = 0
        _Dial("Dial drawn", Range(0, 1)) = 0
        _DialFade("Dial brightness", Range(0, 1)) = 0
        _Progress("Progress", Range(0, 1)) = 0
        _Glitch("Glitch", Range(0, 1)) = 0
        _Static("Static", Range(0, 1)) = 0
        _Line("Turn-on line", Range(0, 1)) = 0
        _Fault("Fault tint", Range(0, 1)) = 0
        _Stream("Hex stream", Range(0, 1)) = 0
        _Flood("Hex flood", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Clock, _Open, _Dial, _DialFade, _Progress, _Glitch, _Static, _Line, _Fault, _Stream, _Flood;
            CBUFFER_END
            struct A { float4 v : POSITION; float2 uv : TEXCOORD0; };
            struct V { float4 p : SV_POSITION; float2 uv : TEXCOORD0; };
            V Vert(A i) { V o; o.p = TransformObjectToHClip(i.v.xyz); o.uv = i.uv; return o; }

            #define GRID 360.0
            #define TAU 6.2831853
            float H1(float x) { return frac(sin(x * 12.9898) * 43758.5453); }
            float H2(float2 x) { return frac(sin(dot(x, float2(12.9898, 78.233))) * 43758.5453); }

            // 3 x 5 hex digits, row by row from the top, most significant bit on the left.
            static const uint Hex[16] = { 31599, 11415, 29671, 29647, 23497, 31183, 31215, 29257, 31727, 31695, 31725, 27566, 31015, 27502, 31207, 31204 };
            // cell: integer pixel inside a 4 x 7 cell, origin at its top left
            float Digit(uint which, int2 cell)
            {
                if (cell.x > 2 || cell.y > 4 || cell.x < 0 || cell.y < 0) return 0;
                return (float)((Hex[which & 15u] >> (uint)(14 - (cell.y * 3 + cell.x))) & 1u);
            }

            // How far a row is thrown sideways this slot (screen heights). Few rows move; the ones that do move together.
            float Tear(float y, float slot)
            {
                float big = floor(y * 9 + H1(slot) * 9), small = floor(y * 46);
                float a = step(1 - _Glitch * .42, H2(float2(big, slot))) * (H2(float2(big, slot + 7)) - .5) * .34;
                float b = step(1 - _Glitch * .30, H2(float2(small, slot + 3))) * (H2(float2(small, slot + 11)) - .5) * .16;
                return (a + b) * _Glitch;
            }

            // Eight-bladed iris: distance from the centre measured to the blades' edges.
            float Iris(float2 p, float turn)
            {
                float a = atan2(p.y, p.x) + turn, s = TAU / 8;
                a = abs(frac(a / s) - .5) * s;
                return length(p) * cos(s * .5 - a) ;
            }

            float Stroke(float d, float w) { return step(abs(d), w); }

            float Dial(float2 p)
            {
                float px = 1 / GRID;
                float2 q = p / (1 + max(0, _Open) * 1.5) / .9;
                float r = length(q);
                if (r > .44) return 0;
                float a = frac(atan2(q.x, q.y) / TAU + 1);        // 0 at twelve o'clock, clockwise
                float drawn = step(a, _Dial);
                float hunt = 1 - _Progress;
                float v = 0;
                // minute ring
                v += drawn * step(frac(a * 72), .16) * step(.300, r) * step(r, .312) * .55;
                v += drawn * step(frac(a * 12 + .009), .018) * step(.296, r) * step(r, .328) * .9;
                v += drawn * Stroke(r - .292, px * .75) * .7;
                // progress arc: forty cells
                v += step(.16, frac(a * 40)) * step(.262, r) * step(r, .276) * lerp(.10, 1, step(floor(a * 40) / 40, _Progress - .0001)) * step(.001, _Dial);
                // two arcs hunting for focus, locking as the progress completes
                float a1 = frac(a + _Clock * .21 * hunt), a2 = frac(a - _Clock * .34 * hunt + .5);
                v += step(a1, .20) * Stroke(r - .345, px * 1.1) * step(.5, _Dial) * .9;
                v += step(a2, .13) * Stroke(r - .358, px * .6) * step(.5, _Dial) * .6;
                // iris: the pupil's edge, the blades' edges running out from it
                float turn = _Clock * .35 * hunt + _Progress * .4, s = TAU / 8;
                float hole = .058 + .030 * sin(_Clock * 5.1) * hunt;
                v += Stroke(Iris(q, turn) - hole, px * .9) * step(.35, _Dial);
                float sec = floor((atan2(q.y, q.x) + turn) / s), mid = (sec + .5) * s - turn;
                float2 n = float2(cos(mid), sin(mid)), along = float2(-n.y, n.x);
                float out_ = dot(q, n) - hole;
                v += step(abs(dot(q, along) - hole * .414 + out_ * .30), px * .8) * step(0, out_) * step(r, .236) * step(.35, _Dial) * .45;
                v += Stroke(r - .240, px * .7) * drawn * .5;
                // iris fibres: sparse radial strokes, the collage eye
                float fibre = floor(a * 160);
                v += step(.62, H1(fibre)) * step(.40, frac(a * 160)) * step(hole + .02 + .05 * H1(fibre + 3), r) * step(r, .12 + .10 * H1(fibre + 9)) * step(.6, _Dial) * .22;
                // sweeping cross hair while it hunts
                float2 sweep = float2(sin(_Clock * 2.3), sin(_Clock * 1.7 + 1)) * .21;
                float inside = step(r, .236) * step(.5, _Dial) * saturate(hunt * 8);
                v += (step(abs(q.x - sweep.x), px * .6) + step(abs(q.y - sweep.y), px * .6)) * inside * .5;
                // plumb ticks above and below
                v += step(abs(q.x), px * .7) * step(.378, abs(q.y)) * step(abs(q.y), .41) * step(.8, _Dial) * .8;
                return saturate(v);
            }

            // Columns of hex falling at their own speeds: a head, a fading tail. Flood: every cell alive, rows racing.
            float2 HexField(float2 pixel, float slot)
            {
                float2 cell = floor(pixel / float2(5, 7));
                int2 sub = int2(pixel - cell * float2(5, 7));
                float down = -cell.y;
                float speed = 5 + 16 * H1(cell.x * 1.7), length_ = 9 + 18 * H1(cell.x * 3.1);
                float cycle = 60 + 30 * H1(cell.x + 2);
                float d = fmod(_Clock * speed + H1(cell.x * 7.7) * cycle - down + cycle * 8, cycle);
                float live = step(d, length_) * (1 - d / length_) * step(.45, H1(cell.x * 5.3));
                uint which = (uint)(H2(cell + floor(_Clock * 3 + H2(cell) * 3)) * 16);
                // text rows start at the cell's top
                float rain = Digit(which, int2(sub.x, 6 - sub.y)) * live * (.55 + .9 * step(d, 1));

                float row = cell.y + floor(_Clock * 46);
                float word = H2(float2(floor(cell.x / 3 + floor(_Clock * 30) * (H1(row) - .5) * .4), row));
                uint w2 = (uint)(H2(float2(cell.x, row)) * 16);
                float flood = Digit(w2, int2(sub.x, 6 - sub.y)) * step(.22, word) * step(.10, H1(row * 1.9)) * (.35 + .65 * H1(row * 4.7));
                return float2(rain, flood);
            }

            half4 Frag(V i) : SV_Target
            {
                float aspect = _ScreenParams.x / _ScreenParams.y;
                float slot = floor(_Clock * 22);
                float2 p = (i.uv - .5) * float2(aspect, 1);
                float2 cellP = (floor(p * GRID) + .5) / GRID;
                float2 q = cellP + float2(Tear(cellP.y, slot), 0);
                // a jump of the whole raster
                q.y += step(1 - _Glitch * .35, H1(slot + 5)) * (H1(slot + 9) - .5) * .09 * _Glitch;
                // rows dragged out to the right: everything past a point repeats the column at it
                float drag = step(1 - _Glitch * .26, H2(float2(floor(cellP.y * 30), slot + 21)));
                float from = (H2(float2(floor(cellP.y * 10), slot + 4)) - .6) * .9;
                if (drag > 0 && q.x > from) q.x = from + (q.x - from) * .045;

                float3 amber = lerp(float3(1, .62, .16), float3(1, .24, .16), _Fault);
                float3 ghostA = float3(.85, .13, .05), ghostB = lerp(float3(1, .82, .50), float3(1, .45, .30), _Fault);
                float split = (.0028 + .016 * _Glitch) * step(.04, _Glitch);
                float3 lit = 0;

                // aperture: ragged blade edge, the world behind it
                float open = 0, rim = 0, d = 1;
                if (_Open > .0001)
                {
                    float2 b = floor(q * 45) / 45;
                    d = Iris(q, .35 + _Open * .9) - _Open + (H2(b + slot) - .5) * .09 * (_Glitch + .15);
                    open = step(d, 0);
                    rim = step(0, d) * exp(-d * 60) * .5 + step(abs(d - .006), .0032) * .9;
                }

                // hex behind the instruments: quiet, and kept off the dial
                if (_Stream + _Flood > .001)
                {
                    float2 hexes = HexField(floor(q * GRID) + 4096, slot);
                    float clear = saturate((length(cellP) - .24) * 5);
                    clear *= lerp(1, .22, step(.365, cellP.y));   // and off the header
                    lit += amber * hexes.x * _Stream * (.06 + .24 * clear);
                    lit += amber * hexes.y * _Flood * .55;
                }

                if (_DialFade > .001)
                {
                    float g = Dial(q);
                    float3 dial = amber * g;
                    if (split > 0) dial = max(dial, max(ghostA * Dial(q + float2(split, 0)), ghostB * Dial(q - float2(split, 0)) * .55));
                    float drop = step(1 - _Glitch * .22, H2(float2(floor(q.x * 22), floor(q.y * 34)) + slot));
                    lit += dial * (1 - drop) * _DialFade;
                }

                // turn-on line: a hot thread that widens, then lets the dial in
                if (_Line > .001)
                {
                    float reach = smoothstep(0, .55, _Line) * aspect * .5;
                    float body = step(abs(q.y), (.5 + 5 * _Line * (1 - _Line)) / GRID) * step(abs(q.x), reach);
                    float halo = exp(-abs(q.y) * 70) * step(abs(q.x), reach) * .18;
                    lit += (float3(1, .87, .60) * body + amber * halo) * saturate(4 * (1 - _Line));
                }

                // static: sparse grains, thicker inside torn rows
                float grain = H2(floor(p * GRID * .5) + slot * 3.7);
                float rows = step(.72, H2(float2(floor(cellP.y * 60), slot)));
                float thick = _Static * (.012 + .14 * rows * _Static) + _Glitch * .02;
                lit += amber * step(1 - thick, grain) * (.25 + .55 * H1(grain * 91 + slot));
                // macroblocks: flat slabs along torn bands
                float2 slab = floor(float2(q.x * 12, cellP.y * 40));
                float slabHit = step(1 - _Glitch * _Glitch * .06, H2(slab + slot * 1.3));
                lit = lerp(lit, amber * (.10 + .35 * H2(slab + 2)) * step(.5, frac(cellP.y * GRID * .25)), slabHit);

                // scan lines and a faint hum bar over what is lit
                float bar = frac(cellP.y * .5 + .25 - _Clock * .11);
                lit *= 1 - .22 * step(.5, frac(cellP.y * GRID * .5));
                lit *= 1 + .15 * exp(-abs(bar - .5) * 14);
                lit += amber * .010 * _DialFade * exp(-abs(bar - .5) * 9);

                lit *= 1 - open * saturate(_Open * 1.2);
                lit += amber * rim * saturate(1.6 - _Open);
                return half4(lit, 1 - open);
            }
            ENDHLSL
        }
    }
}
