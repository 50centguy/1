// The district's large surfaces (walls, ground snow, the packed-snow relief, harbour water), lit by the scene's real
// lights and fogged with the scene fog. Textures (CC0 scans, see Docs/Art/EXTERIOR_BERTH04_PASS.md) are mapped in world
// space on the dominant axis, so a 54 m wall and a 0.3 m sill share one texel density, with a matching normal map.
// Ground is three layers blended by a snow-depth field: full snow, a thin speckled layer, and the wet ground under it.
// Feet and tyres thin the snow; the edges are broken by the thin layer's own grain so they fade instead of cutting.
// Blinn-Phong (Simple Lit) to stay in the PS2 register.
// _Kind: 0 solid (texture x tint, optional snow on upward faces), 1 trodden pavement and steps, 2 road and quay with
//        tyre tracks, 3 water, 4 packed-snow relief (vertex colour R = clean snow), 5 interior wall (the B1 clinic):
//        the base above a painted dado (the ground layer is the paint, _Dado its height over the floor at y 0), a dark
//        line along the top of the paint and grime along the foot of the wall.
// Snow tracks (Berth04Snow, global): a map over the street, R trodden, G shovelled; kinds 1, 2 and 4 thin under it, the
// shovelled strips with a rim of pushed snow at their edges. Lit snow catches the light in a few grains that change as
// the eye moves.
// Snow layer (_SNOW_LAYER, Berth04Snow's runtime grid): the snow itself as geometry over the street's ground, as deep as
// the ground's own shading has it (the same depth field, so it shades exactly as the ground under it would) and less
// where feet packed it down and the blade took it off. Each vertex stands on a texel of the ground map (height, kind,
// relief clean); at an edge or a step down the layer goes under the ground, so kerbs and slab edges keep their faces.
Shader "BorderRepair/Exterior/Surface"
{
    Properties
    {
        _BaseMap ("Texture (world mapped, mid-grey mean)", 2D) = "grey" {}
        [Normal] _NormalMap ("Normal map", 2D) = "bump" {}
        _NormalScale ("Normal strength", Float) = 1
        _BaseColor ("Tint (albedo at texture mean)", Color) = (.4, .45, .48, 1)
        _Scale ("Metres per tile", Float) = 3
        _Kind ("Surface kind", Float) = 0
        [HideInInspector] _PortPaving ("Port street pavement layout", Float) = 0
        _SnowColor ("Snow", Color) = (.6, .66, .7, 1)
        _SnowMap ("Snow texture", 2D) = "grey" {}
        [Normal] _SnowNormal ("Snow normal", 2D) = "bump" {}
        _SnowScale ("Snow metres per tile", Float) = 2.2
        _SnowDetail ("Snow texture strength", Range(0, 1)) = .7
        _ThinMap ("Thin snow over ground", 2D) = "grey" {}
        _ThinScale ("Thin metres per tile", Float) = 1.6
        _GroundMap ("Ground under the snow", 2D) = "grey" {}
        [Normal] _GroundNormal ("Ground normal", 2D) = "bump" {}
        _GroundColor ("Wet ground", Color) = (.12, .13, .14, 1)
        _GroundScale ("Ground metres per tile", Float) = 2.5
        _Cover ("Snow cover (higher = less ground shows)", Range(0, 1.5)) = .7
        _TopSnow ("Snow on upward faces (solid)", Range(0, 1)) = 0
        _SnowSlope ("Snow also on steeper faces (solid)", Range(0, .6)) = 0
        _Smoothness ("Smoothness", Range(0, 1)) = .2
        _Specular ("Specular strength", Range(0, 1)) = .15
        _WetSmoothness ("Wet ground smoothness", Range(0, 1)) = .5
        _Dado ("Interior: painted dado height (m)", Float) = 1.15
        _FootGrime ("Interior: grime along the wall foot", Range(0, 1)) = .35
        _GlossVar ("Interior: gloss follows the texture (darker = damper)", Range(0, 1)) = 0
        _Peel ("Interior: dado paint peeled back to the concrete", Range(0, 1)) = 0
        _Puddle ("Interior: scattered damp patches on floors", Range(0, 1)) = 0
        _WetZone ("Interior: wet patch on floors (x, z, radius, amount)", Vector) = (0, 0, 1, 0)
        [HideInInspector] _LayerCover ("Snow layer: cover of kinds 1, 2, 4; full depth (m)", Vector) = (.7, .7, .7, .09)
        [HideInInspector] _LayerGround1 ("Snow layer: wet ground, kind 1", Color) = (.2, .2, .2, 1)
        [HideInInspector] _LayerGround2 ("Snow layer: wet ground, kind 2", Color) = (.2, .2, .2, 1)
        [HideInInspector] _LayerGround4 ("Snow layer: wet ground, kind 4", Color) = (.2, .2, .2, 1)
        [HideInInspector] _LayerStep ("Snow layer: texels per vertex", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float4 _BaseMap_ST, _NormalMap_ST, _SnowMap_ST, _SnowNormal_ST, _ThinMap_ST, _GroundMap_ST, _GroundNormal_ST, _WetZone;
        half4 _BaseColor, _SnowColor, _GroundColor;
        float _Scale, _Kind, _SnowScale, _ThinScale, _GroundScale;
        half _NormalScale, _SnowDetail, _Cover, _TopSnow, _Smoothness, _Specular, _WetSmoothness, _Dado, _FootGrime, _GlossVar, _Peel, _Puddle, _SnowSlope;
        float4 _LayerCover;
        half4 _LayerGround1, _LayerGround2, _LayerGround4;
        float _LayerStep, _PortPaving;
        CBUFFER_END
        TEXTURE2D(_SnowTrackMap); SAMPLER(sampler_SnowTrackMap);
        float4 _SnowTrackRect;   // corner x, z, 1 / size x, 1 / size z; z 0 = no map
        half2 SnowTrack(float3 w)
        {
            if (_SnowTrackRect.z <= 0) return 0;
            float2 uv = (w.xz - _SnowTrackRect.xy) * _SnowTrackRect.zw;
            if (uv.x < 0 || uv.y < 0 || uv.x > 1 || uv.y > 1) return 0;
            return SAMPLE_TEXTURE2D_LOD(_SnowTrackMap, sampler_SnowTrackMap, uv, 0).rg;
        }

        float hash2(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.545); }
        float noise2(float2 p)
        {
            float2 a = floor(p), f = frac(p);
            f = f * f * (3 - 2 * f);
            return lerp(lerp(hash2(a), hash2(a + float2(1, 0)), f.x), lerp(hash2(a + float2(0, 1)), hash2(a + 1), f.x), f.y);
        }

        float PortPavement(float2 p)
        {
            float along = smoothstep(-21, -18, p.x) * (1 - smoothstep(21, 25, p.x));
            float nearSide = smoothstep(-10.25, -10.02, p.y) * (1 - smoothstep(-4.1, -3.86, p.y));
            float farSide = smoothstep(-14.58, -14.37, p.y) * (1 - smoothstep(-13.2, -12.91, p.y));
            return _PortPaving * along * max(nearSide, farSide);
        }

        // Where people and tyres went before the player: the walking lines on the pavements, the tyre tracks on the road
        // and quay, the relief's dirty snow (clean = its vertex colour R).
        float Worn(float kind, float2 p, half clean)
        {
            if (kind < 1.5)
            {
                float pathX = -1.49 + .13 * sin(p.y * 1.6);
                float worn = lerp(.75, .56, PortPavement(p)) * (1 - smoothstep(.3, 1.0, abs(p.x - pathX)));
                float oldPath = .4 * (1 - smoothstep(.25, .8, abs(p.y + 6.05 + .12 * sin(p.x * .7))));
                float pathZ = p.y < -11 ? -13.72 : -8.65;
                float edge = abs(p.y - pathZ) + .14 * sin(p.x * 1.4) + .26 * (noise2(p * 2) - .5);
                float walk = .62 * (1 - smoothstep(.42, 1.22, edge));
                float service = .52 * (1 - smoothstep(.18, .56, abs(p.y + 4.62))) * smoothstep(-14, -12, p.x) * (1 - smoothstep(-4, -2.5, p.x));
                return max(worn, lerp(oldPath, max(walk, service), PortPavement(p)));
            }
            if (kind < 2.5)
            {
                float med = noise2(p * 1.3);
                float drift = lerp(-.08, .09, med);
                float quay = p.y + 4.15 + .13 * sin(p.x * .53);
                float road = p.y + 8.15 + .1 * sin(p.x * .37);
                float tq = min(abs(quay - .68 + drift), abs(quay + .68 + drift));
                float tr = min(abs(road - .72 + drift), abs(road + .72 + drift));
                return .62 * (1 - smoothstep(.08, .38, min(tq, tr))) * (.75 + .25 * noise2(p * float2(.9, 2.1)));
            }
            return .55 * (1 - smoothstep(.018, .31, clean));
        }

        // Snow depth (the shading's field, before the player's tracks and the grain): broad drifts and smaller scallops,
        // thinned where worn.
        float SnowField(float cover, float kind, float2 p, half clean)
        {
            float depth = cover + .34 * (noise2(p * .19) - .5) + .22 * (noise2(p * .63 + 7.3) - .5) + .1 * (noise2(p * 1.9 + 3.1) - .5);
            // At the B1 stair foot, tracked-in snow thins into wet paving under the sheltered doorway.
            // Use the same field for the ground and the raised snow layer so they meet without a cutoff.
            if (kind < 1.5 && p.x > -1.10 && p.x < 1.20 && p.y > -5.96 && p.y < -3.65)
            {
                float stairwell = 1 - smoothstep(.74, 1.13, abs(p.x - .045));
                float thaw = smoothstep(-5.96, -4.05, p.y + .24 * (noise2(p * 3.6) - .5));
                float gate = 1 - smoothstep(-3.72, -3.65, p.y);
                depth -= .94 * stairwell * thaw * gate;
            }
            return depth - Worn(kind, p, clean) * .95;
        }

        #if defined(_SNOW_LAYER)
        TEXTURE2D(_SnowGroundMap);
        float4 _SnowGroundSize;   // texels x, z; texel (m); 1 / texel. Shares the track map's rect.
        // The ground map (half floats): R the ground's height, G the relief's thickness over it, B the clean snow (vertex
        // colour), A a code: 1 pavement, 2 road, 4.1 / 4.2 relief over pavement / road, 5 relief with nothing under it
        // (the layer is its top); 10 more where the snow is kept off (a manhole, a drain and its meltwater, a door mat).
        struct LayerTexel { float ground; float extra; float kind; float under; float clean; float ok; float bare; float relief; float floorOnly; };
        LayerTexel LayerAt(int2 t)
        {
            LayerTexel l;
            l.ground = -5; l.extra = 0; l.kind = 1; l.under = 1; l.clean = 1; l.ok = 0; l.bare = 0; l.relief = 0; l.floorOnly = 0;
            if (t.x < 0 || t.y < 0 || t.x >= (int)_SnowGroundSize.x || t.y >= (int)_SnowGroundSize.y) return l;
            float4 g = LOAD_TEXTURE2D_LOD(_SnowGroundMap, t, 0);
            if (g.a < .5) return l;
            float code = g.a;
            l.ok = 1;
            l.bare = code > 9.5 ? 1 : 0;
            code -= 10 * l.bare;
            l.relief = code > 3 ? 1 : 0;
            l.floorOnly = code > 4.5 ? 1 : 0;
            l.kind = code > 3 ? 4 : (code > 1.5 ? 2 : 1);
            l.under = code > 4.5 ? 1 : (code > 3 ? clamp(round((code - 4) * 10), 1, 2) : l.kind);
            l.ground = g.r; l.extra = g.g; l.clean = g.b;
            return l;
        }
        float LayerCoverOf(float kind) { return kind > 3 ? _LayerCover.z : (kind > 1.5 ? _LayerCover.y : _LayerCover.x); }
        // How deep the snow stood before the player (m): the fresh snow, full where the ground's shading has full snow
        // and none on the worn lines; the relief stands out of it (where it is thinner, the fresh snow is the top, so the
        // two meet without a seam).
        float LayerDepth0(LayerTexel l, float2 p)
        {
            if (l.ok < .5 || l.bare > .5 || l.floorOnly > .5) return 0;
            float fresh = _LayerCover.w * smoothstep(.2, .75, SnowField(LayerCoverOf(l.under), l.under, p, l.relief > .5 ? 1 : l.clean));
            return l.relief > .5 ? max(l.extra, fresh) : fresh;
        }
        // Less what the player did: the blade takes what is under its height (the fresh snow, a bank's foot); a foot
        // presses down up to 5 cm of it; the blade's edges leave a low ridge of what spilled past them.
        float LayerCut(float d0, half2 track, float rim)
        {
            float d = d0 - min(d0, .12) * track.g;
            d -= .9 * min(d, .06) * track.r;
            return d + .04 * rim * (1 - track.g) * saturate(d0 / .03);
        }
        // Its top. Fresh snow that runs out dips just under the ground, so thin snow is the ground's own shading; the
        // relief (which the layer draws instead of its mesh) keeps a skin over the ground.
        float LayerTop(LayerTexel l, float d)
        {
            if (l.relief > .5 && l.bare < .5) return l.ground + max(d, .004);
            return l.ground + d - .02 * (1 - saturate(d / .012));
        }
        // A drop from c to o: an edge, a kerb, a step, the ground lower and the snow on it too (the relief is one
        // surface; a drain's or a manhole's hole in the snow is not a drop).
        bool LayerCliff(LayerTexel c, float topC, LayerTexel o, float topO)
        {
            if (o.ok < .5) return true;
            if (c.relief > .5 && o.relief > .5) return false;
            return c.ground - o.ground > .03 && topC - topO > .04;
        }

        // A layer vertex (the grid's vertices stand on texel centres, _LayerStep texels apart): its world position and
        // normal, and (the ground's kind, clean, ok, relief) for the fragment.
        void LayerVertex(float3 objPos, out float3 w, out float3 n, out float4 kc)
        {
            w = TransformObjectToWorld(objPos);
            int s = max(1, (int)(_LayerStep + .5));
            int2 t = (int2)floor((w.xz - _SnowTrackRect.xy) * _SnowGroundSize.w);
            float ds = s * _SnowGroundSize.z;
            float2 p = _SnowTrackRect.xy + (t + .5) * _SnowGroundSize.z;
            float2 pE = p + float2(ds, 0), pW = p - float2(ds, 0), pN = p + float2(0, ds), pS = p - float2(0, ds);
            LayerTexel c = LayerAt(t), e = LayerAt(t + int2(s, 0)), x = LayerAt(t - int2(s, 0)), nn = LayerAt(t + int2(0, s)), so = LayerAt(t - int2(0, s));
            float d0C = LayerDepth0(c, p), d0E = LayerDepth0(e, pE), d0W = LayerDepth0(x, pW), d0N = LayerDepth0(nn, pN), d0S = LayerDepth0(so, pS);
            float sC = c.ground + d0C, sE = e.ground + d0E, sW = x.ground + d0W, sN = nn.ground + d0N, sS = so.ground + d0S;
            half2 gC = SnowTrack(float3(p.x, 0, p.y)), gE = SnowTrack(float3(pE.x, 0, pE.y)), gW = SnowTrack(float3(pW.x, 0, pW.y));
            half2 gN = SnowTrack(float3(pN.x, 0, pN.y)), gS = SnowTrack(float3(pS.x, 0, pS.y));
            float hC = LayerTop(c, LayerCut(d0C, gC, saturate((abs(gE.g - gW.g) + abs(gN.g - gS.g)) * .8)));
            bool cE = LayerCliff(c, sC, e, sE), cW = LayerCliff(c, sC, x, sW), cN = LayerCliff(c, sC, nn, sN), cS = LayerCliff(c, sC, so, sS);
            // (for the normal, a neighbour across a drop either way stands at this one's height)
            float hE = cE || LayerCliff(e, sE, c, sC) ? hC : LayerTop(e, LayerCut(d0E, gE, saturate(abs(gE.g - gC.g) * 1.6)));
            float hW = cW || LayerCliff(x, sW, c, sC) ? hC : LayerTop(x, LayerCut(d0W, gW, saturate(abs(gW.g - gC.g) * 1.6)));
            float hN = cN || LayerCliff(nn, sN, c, sC) ? hC : LayerTop(nn, LayerCut(d0N, gN, saturate(abs(gN.g - gC.g) * 1.6)));
            float hS = cS || LayerCliff(so, sS, c, sC) ? hC : LayerTop(so, LayerCut(d0S, gS, saturate(abs(gS.g - gC.g) * 1.6)));
            // At an edge or the top of a step, under the ground (where there is ground under it to show).
            bool edge = (cE || cW || cN || cS) && c.relief < .5;
            w.y = edge ? c.ground - .02 : hC;
            n = normalize(float3(hW - hE, 2 * ds, hS - hN));
            kc = float4(c.under, c.clean, c.ok, c.relief);
        }
        // Clip space; a vertex with no ground under it is dropped with every triangle it is in (a NaN position, which
        // the GPU culls before rasterising), so the grid's empty cells cost nothing past the vertex.
        float4 LayerClip(float3 w, float ok) { return ok > .5 ? TransformWorldToHClip(w) : asfloat(uint4(~0u, ~0u, ~0u, ~0u)); }
        #endif
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fog
            #pragma shader_feature_local _SNOW_LAYER
            #define _SPECULAR_COLOR 1
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_NormalMap); TEXTURE2D(_SnowMap); TEXTURE2D(_SnowNormal);
            TEXTURE2D(_ThinMap); TEXTURE2D(_GroundMap); TEXTURE2D(_GroundNormal);
            #define SAMPLE(t, uv) SAMPLE_TEXTURE2D(t, sampler_BaseMap, uv)

            struct A { float4 p : POSITION; float3 n : NORMAL; float4 c : COLOR; };
            struct V
            {
                float4 cs : SV_POSITION; float3 w : TEXCOORD0; float3 n : TEXCOORD1; half4 c : COLOR; half fog : TEXCOORD2;
            #if defined(_SNOW_LAYER)
                float4 kc : TEXCOORD3;   // the ground's kind (under the relief too), clean, ok, relief
            #endif
            };

            V vert(A a)
            {
                V o;
            #if defined(_SNOW_LAYER)
                LayerVertex(a.p.xyz, o.w, o.n, o.kc);
                o.cs = LayerClip(o.w, o.kc.z);
            #else
                o.w = TransformObjectToWorld(a.p.xyz);
                o.n = TransformObjectToWorldNormal(a.n);
                o.cs = TransformWorldToHClip(o.w);
            #endif
                o.c = a.c;
                o.fog = ComputeFogFactor(o.cs.z);
                return o;
            }

            float3 Perturb(float3 nt, float3 T, float3 B, float3 N) { return normalize(T * nt.x + B * nt.y + N * nt.z); }

            half4 frag(V i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
            #if defined(_SNOW_LAYER)
                float kind = i.kc.w > .5 ? 4 : (i.kc.x < 1.5 ? 1 : 2);   // (a blend of relief and pavement never passes through road)
                half clean = i.kc.y;
                float cover = LayerCoverOf(kind);
                half3 groundCol = kind > 3 ? _LayerGround4.rgb : (kind > 1.5 ? _LayerGround2.rgb : _LayerGround1.rgb);
            #else
                float kind = _Kind;
                half clean = i.c.r;
                float cover = _Cover;
                half3 groundCol = _GroundColor.rgb;
            #endif
            #if defined(_SNOW_LAYER)
                float3 N = normalize(i.n);   // the layer's normal is its surface's, seen from either side
            #else
                float3 N = normalize(i.n) * (IS_FRONT_VFACE(face, true, false) ? 1 : -1);
            #endif
                float3 an = abs(N);
                float2 uv; float3 T;
                if (an.y > max(an.x, an.z)) { uv = i.w.xz; T = float3(1, 0, 0); }
                else if (an.x > an.z) { uv = i.w.zy; T = float3(0, 0, 1); }
                else { uv = i.w.xy; T = float3(1, 0, 0); }
                T = normalize(T - N * dot(T, N));
                float3 B = cross(N, T);

                half3 albedo = SAMPLE(_BaseMap, uv / _Scale).rgb * _BaseColor.rgb * 2;
                float3 n = Perturb(UnpackNormalScale(SAMPLE(_NormalMap, uv / _Scale), _NormalScale), T, B, N);
                float2 p = i.w.xz;
                // Snow, thin snow and ground use the same dominant-axis mapping as the base, so kerb faces and slab edges
                // are not smeared by a top-down projection.
                half3 snowTex = lerp(half3(.5, .5, .5), SAMPLE(_SnowMap, uv / _SnowScale).rgb, _SnowDetail);
                half3 snow = _SnowColor.rgb * snowTex * 2 * (.95 + .08 * noise2(p * .17));
                float3 nSnow = Perturb(UnpackNormalScale(SAMPLE(_SnowNormal, uv / _SnowScale), _SnowDetail), T, B, N);
                half up = saturate((N.y - .6) / .25);
                half smooth = _Smoothness;
                half snowW = 0;   // how much of this is lit snow (for the glints)

                if (kind < .5)
                {
                    half s = saturate((N.y - .6 + _SnowSlope) / .25) * _TopSnow;
                    albedo = lerp(albedo, snow, s);
                    n = normalize(lerp(n, nSnow, s));
                    snowW = s;
                }
                else if (kind > 4.5)
                {
                    // Interior (walls, floor, ceiling, tile), lit as PBR below so the room's reflection probe shows in it.
                    // Gloss follows the texture: darker = damper = glossier.
                    half lum = dot(albedo, half3(.2126, .7152, .0722)) / max(2 * dot(_BaseColor.rgb, half3(.2126, .7152, .0722)), .001);
                    smooth = saturate(_Smoothness * (1 + _GlossVar * 1.6 * (1 - lum)));
                    half wall = 1 - step(.5, an.y);
                    float y = i.w.y;
                    if (_Dado > 0)
                    {
                        // Smoked-green painted dado with a dark line on top, flaked back to the concrete in places
                        // (more near the top edge, where chairs and shoulders rub).
                        float edge = y - _Dado + .012 * (noise2(float2(i.w.x + i.w.z, y) * 9) - .5);
                        half3 paintTex = SAMPLE(_GroundMap, uv / _GroundScale).rgb;
                        half pl = dot(paintTex, half3(.2126, .7152, .0722));
                        half chip = pl + .3 * (noise2(uv * 2.3) - .5) - .12 * smoothstep(-.3, 0, edge);
                        half peel = _Peel * smoothstep(.36, .31, chip);
                        half dado = wall * step(edge, 0);
                        half paintOn = dado * (1 - peel);
                        half3 paint = _GroundColor.rgb * lerp(1, paintTex * 2, .35);
                        float3 nPaint = Perturb(UnpackNormalScale(SAMPLE(_GroundNormal, uv / _GroundScale), .6), T, B, N);
                        albedo = lerp(albedo, paint, paintOn);
                        albedo *= 1 - .35 * dado * _Peel * saturate(1 - abs(chip - .37) / .025);   // the paint's broken edge
                        n = normalize(lerp(n, nPaint, paintOn));
                        smooth = lerp(smooth, _WetSmoothness * (.8 + .4 * pl), paintOn);
                        albedo *= 1 - .5 * wall * (1 - smoothstep(0, .022, abs(edge + .024)));  // the painted line on top
                    }
                    half foot = wall * (1 - smoothstep(0, .35, y)) * (.7 + .3 * noise2(float2(i.w.x + i.w.z, y) * 3));
                    albedo *= 1 - _FootGrime * foot;                                         // damp and dust at the foot
                    smooth = lerp(smooth, .55, .5 * _FootGrime * foot);
                    // Floors: one wet patch (the entrance) and scattered damp, darker and glossy.
                    float2 q = i.w.xz;
                    half zone = _WetZone.w * (1 - smoothstep(_WetZone.z * .35, _WetZone.z, length(q - _WetZone.xy) + .35 * (noise2(q * 2.1) - .5)));
                    half damp = _Puddle * smoothstep(.6, .75, noise2(q * .8 + 4.1) + .2 * (noise2(q * 4.3) - .5));
                    half wet = step(.5, N.y) * saturate(max(zone, damp));
                    albedo *= 1 - .4 * wet;
                    smooth = lerp(smooth, .9, wet);
                    n = normalize(lerp(n, N, wet * .85));
                }
                else if (kind < 2.5 || kind > 3.5)
                {
                #if !defined(_SNOW_LAYER)
                    if (kind > 3.5) up = max(up, .6);
                #endif
                    // Snow depth: broad drifts and smaller scallops, thinned where people and tyres went; the thin layer's
                    // grain breaks the edges.
                    half3 thinTex = SAMPLE(_ThinMap, uv / _ThinScale).rgb;
                    half grit = dot(thinTex, half3(.333, .333, .333)) - .5;
                    float depth = SnowField(cover, kind, p, clean);
                    // The player's tracks: feet thin it; the shovel scrapes it down to a film over the wet ground (patchy, as a
                    // blade leaves it) and leaves a rim of pushed snow along the strip's edge.
                    half2 track = SnowTrack(i.w);
                    depth -= track.r * .42;
                    depth = lerp(depth, min(depth, .34 + .22 * (noise2(p * 2.7) - .5)), track.g);
                    // The rim of pushed snow sits where the cleared channel changes (one map texel, 7 cm, to each side),
                    // so a strip filling back in evenly loses its rim with it rather than turning into one.
                    half gx = SnowTrack(i.w + float3(.07, 0, 0)).g, gz = SnowTrack(i.w + float3(0, 0, .07)).g;
                    half edge = saturate((abs(gx - track.g) + abs(gz - track.g)) * 1.6);
                    depth += .25 * edge * (1 - track.g);
                    float d = depth + grit * .45;
                    half wThin = smoothstep(.06, .38, d);
                    half wSnow = smoothstep(.34, .68, d);
                    half3 groundTex = SAMPLE(_GroundMap, uv / _GroundScale).rgb;
                    half3 ground = groundCol * groundTex * 2;
                    if (kind < 1.5 && _PortPaving > .5)
                    {
                        float2 tile = float2(p.x / .94, (p.y + .04) / .66);
                        tile.x += .5 * fmod(abs(floor(tile.y)), 2);
                        float2 gap = abs(frac(tile + .5) - .5);
                        float2 blur = max(fwidth(tile), .006);
                        float joint = 1 - min(smoothstep(.012, .022 + blur.x, gap.x), smoothstep(.014, .024 + blur.y, gap.y));
                        half stone = lerp(.90, 1.16, hash2(floor(tile)));
                        half joints = lerp(stone, .56, joint);
                        ground *= lerp(1, joints * 1.26, PortPavement(p));
                    }
                    half3 thin = lerp(groundCol, _SnowColor.rgb, .55) * thinTex * 2;
                    half3 top = lerp(lerp(ground, thin, wThin), snow, wSnow);
                    float3 nGround = Perturb(UnpackNormalScale(SAMPLE(_GroundNormal, uv / _GroundScale), 1), T, B, N);
                    float3 nTop = normalize(lerp(nGround, nSnow, wSnow));
                #if defined(_SNOW_LAYER)
                    half3 side = snow * .86;                           // the cut faces of the snow itself
                    albedo = lerp(side, top, up);
                    n = nSnow;
                #else
                    half3 side = ground * 1.4;                         // kerbs and slab edges: wet, darker than the snow
                    albedo = lerp(kind > 3.5 ? lerp(thin, snow, .5) : side, top, up);
                #endif
                    n = normalize(lerp(n, nTop, up));
                    smooth = lerp(smooth, lerp(_WetSmoothness, .35, wThin), (1 - wSnow) * up);
                    snowW = wSnow * up;
                }
                else
                {
                    smooth = _Smoothness;
                }

                InputData id = (InputData)0;
                id.positionWS = i.w;
                id.positionCS = i.cs;
                id.normalWS = n;
                id.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.w);
                id.shadowCoord = TransformWorldToShadowCoord(i.w);
                id.fogCoord = i.fog;
                id.bakedGI = SampleSH(n);
                id.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.cs);
                id.shadowMask = half4(1, 1, 1, 1);

                SurfaceData sd = (SurfaceData)0;
                sd.albedo = albedo;
                sd.specular = _Specular.xxx;
                sd.smoothness = smooth;
                sd.occlusion = 1;
                sd.alpha = 1;
                half4 c;
                if (kind > 4.5)
                {
                    SurfaceData sp = (SurfaceData)0;
                    sp.albedo = albedo;
                    sp.smoothness = smooth;
                    sp.occlusion = 1;
                    sp.alpha = 1;
                    c = UniversalFragmentPBR(id, sp);
                }
                else c = UniversalFragmentBlinnPhong(id, sd);
                if (snowW > 0)
                {
                    // Glints: one grain in ~70 (2 cm grains) flares where the snow is already lit; which ones changes with
                    // the view, so they twinkle as the player moves. Faded out with distance before they would shimmer.
                    float3 V = id.viewDirectionWS;
                    float g = hash2(floor(uv * 50) + floor(dot(V, float3(13.1, 7.7, 17.3)) * 4) * float2(1.7, 3.1));
                    half near = saturate(1.6 - length(i.w - _WorldSpaceCameraPos) / 9);
                    c.rgb += c.rgb * (snowW * near * step(.986, g) * 2.2);
                }
                c.rgb = MixFog(c.rgb, id.fogCoord);
                return half4(c.rgb, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0 Cull Off
            HLSLPROGRAM
            #pragma vertex sv
            #pragma fragment sf
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;
            struct A { float4 p : POSITION; float3 n : NORMAL; };
            float4 sv(A a) : SV_POSITION
            {
                float3 w = TransformObjectToWorld(a.p.xyz);
                float3 n = TransformObjectToWorldNormal(a.n);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 l = normalize(_LightPosition - w);
            #else
                float3 l = _LightDirection;
            #endif
                float4 c = TransformWorldToHClip(ApplyShadowBias(w, n, l));
            #if UNITY_REVERSED_Z
                c.z = min(c.z, UNITY_NEAR_CLIP_VALUE);
            #else
                c.z = max(c.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                return c;
            }
            half4 sf() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex dv
            #pragma fragment df
            #pragma shader_feature_local _SNOW_LAYER
            float4 dv(float4 p : POSITION) : SV_POSITION
            {
            #if defined(_SNOW_LAYER)
                float3 w, n; float4 kc;
                LayerVertex(p.xyz, w, n, kc);
                return LayerClip(w, kc.z);
            #else
                return TransformObjectToHClip(p.xyz);
            #endif
            }
            half df() : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            // Normals for the renderer's SSAO; without this pass these surfaces were missing from it.
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex nv
            #pragma fragment nf
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma shader_feature_local _SNOW_LAYER
            struct A { float4 p : POSITION; float3 n : NORMAL; };
            struct V { float4 cs : SV_POSITION; float3 n : TEXCOORD0; };
            V nv(A a)
            {
                V o;
            #if defined(_SNOW_LAYER)
                float3 w; float4 kc;
                LayerVertex(a.p.xyz, w, o.n, kc);
                o.cs = LayerClip(w, kc.z);
            #else
                o.cs = TransformObjectToHClip(a.p.xyz);
                o.n = TransformObjectToWorldNormal(a.n);
            #endif
                return o;
            }
            half4 nf(V i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
            #if defined(_SNOW_LAYER)
                float3 n = normalize(i.n);
            #else
                float3 n = normalize(i.n) * (IS_FRONT_VFACE(face, true, false) ? 1 : -1);
            #endif
            #if defined(_GBUFFER_NORMALS_OCT)
                float2 o = PackNormalOctQuadEncode(n);
                return half4(PackFloat2To888(saturate(o * .5 + .5)), 0);
            #else
                return half4(n, 0);
            #endif
            }
            ENDHLSL
        }
    }
}
