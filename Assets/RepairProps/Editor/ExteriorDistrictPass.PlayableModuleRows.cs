using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BorderRepair.RepairProps.EditorTools
{
    // The buildings around the clinic door given upper floors from the City Builder modules. Each module's street face is
    // cut into cells (a window column by a storey, cut midway between windows) and the cells laid out again to the width
    // and height of the block they replace, so the kit's 21.2 m buildings fit the street's bays. The windows come apart
    // into dark, cool-lit and warm-lit rooms (most dark, so the clinic stays the warm light on the street).
    public static partial class ExteriorDistrictPass
    {
        sealed class FacadeStyle
        {
            public string Prefab, Albedo;
            public float Scale, Shade, Glow;
            public float Depth = 1.2f;      // how far behind the face's front the cells reach (module units)
            public int[] MiddleRows;        // the storeys repeated between the first and the last (null: all between)
            public FacadeStyle(string prefab, string albedo, float scale, float shade = .92f, int[] middle = null, float glow = 1)
            { Prefab = prefab; Albedo = albedo; Scale = scale; Shade = shade; MiddleRows = middle; Glow = glow; }
        }

        static readonly Dictionary<string, FacadeStyle> FacadeStyles = new Dictionary<string, FacadeStyle>
        {
            // Glow evens out the rooms' own textures (EX6's pale curtains read lit at half what the darker rooms need).
            ["EX"] = new FacadeStyle("BuildEX_2x2", "BuildEX_Albedo", .76f, glow: 1.3f),                       // brown, arched top storey
            ["EXAlt"] = new FacadeStyle("BuildEXAlt_2x2", "BuildEXAlt_Albedo", .76f, .62f, glow: 1.3f),        // the same in pale stucco, toned down
            ["EX2"] = new FacadeStyle("BuildEX2_2x2", "BuildEX2_Albedo", .72f, glow: 1.6f),                    // brown, plain grid
            ["EX2Alt"] = new FacadeStyle("BuildEX2_2x2Alt", "BuildEX2Alt_Albedo", .72f),           // brick piers
            ["EX6"] = new FacadeStyle("BuildEX6_2X2", "Build4_Albedo", .75f, .92f, new[] { 0 }, .45f),   // two tall arched storeys (pale curtains: lit lower)
            ["EX7"] = new FacadeStyle("BuildEX7_2x2", "BuildEX7_Albedo", .9f, glow: 2f),                     // concrete fins
        };

        struct FV { public Vector3 p, n; public Vector4 t; public Vector2 uv; }
        sealed class FaceTri { public FV a, b, c; public bool window; public int pane; }
        sealed class ModuleFace
        {
            public string Key; public FacadeStyle Style;
            public float Front, WindowDepth;
            public float[] X, Y;                // cell edges, left to right and bottom to top (module units)
            public List<FaceTri>[] Cells;       // [column * rows + row]
            public Material Wall, Dark, Cool, Warm;
        }
        sealed class PlacedFacade { public float Top, Scale, Inset; public int Triangles; }

        static readonly Dictionary<string, ModuleFace> faceCache = new Dictionary<string, ModuleFace>();

        static FV Lerp(FV a, FV b, float f) => new FV
        {
            p = Vector3.LerpUnclamped(a.p, b.p, f), n = Vector3.LerpUnclamped(a.n, b.n, f),
            t = Vector4.LerpUnclamped(a.t, b.t, f), uv = Vector2.LerpUnclamped(a.uv, b.uv, f),
        };

        // Sutherland-Hodgman against one axis-aligned plane, keeping the side below (or above) `bound`.
        static List<FV> Clip(List<FV> poly, int axis, float bound, bool keepBelow)
        {
            var o = new List<FV>(poly.Count + 2);
            for (int i = 0; i < poly.Count; i++)
            {
                FV a = poly[i], b = poly[(i + 1) % poly.Count];
                float da = keepBelow ? bound - a.p[axis] : a.p[axis] - bound;
                float db = keepBelow ? bound - b.p[axis] : b.p[axis] - bound;
                if (da >= 0) o.Add(a);
                if ((da >= 0) != (db >= 0)) o.Add(Lerp(a, b, da / (da - db)));
            }
            return o;
        }

        static float Hash01(int a, int b, int c, int d)
        {
            unchecked
            {
                uint h = (uint)a * 73856093u ^ (uint)b * 19349663u ^ (uint)c * 83492791u ^ (uint)d * 2654435761u;
                h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;
                return (h & 0xffffff) / 16777216f;
            }
        }

        // A module's -z face: its triangles to `Depth` behind the front (faces turned into the building left out), the
        // window panes on it, and the cells cut midway between their columns and rows.
        static ModuleFace LoadFace(string key)
        {
            if (faceCache.TryGetValue(key, out var cached)) return cached;
            var st = FacadeStyles[key];
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(KitRoot + "/CityBuilderUrban/Prefabs/MainPrefabs/" + st.Prefab + ".prefab");
            if (prefab == null) { log.Append("module facades: no ").Append(st.Prefab).Append('\n'); return faceCache[key] = null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            try
            {
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                go.transform.localScale = Vector3.one;
                var rs = Lod0(go).Where(r => r is MeshRenderer).ToArray();
                var mb = rs[0].bounds; foreach (var r in rs) mb.Encapsulate(r.bounds);
                var f = new ModuleFace { Key = key, Style = st, Front = mb.min.z };
                float limit = mb.min.z + st.Depth;
                var tris = new List<FaceTri>();
                var paneBounds = new Dictionary<int, Bounds>();
                Material wallSrc = null, windowSrc = null;
                int paneBase = 0;
                foreach (var r in rs)
                {
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    var mesh = mf.sharedMesh; var M = r.transform.localToWorldMatrix;
                    var vs = mesh.vertices; var ns = mesh.normals; var ts = mesh.tangents; var uvs = mesh.uv;
                    bool hasN = ns.Length == vs.Length, hasT = ts.Length == vs.Length, hasUv = uvs.Length == vs.Length;
                    FV V(int i)
                    {
                        var t = hasT ? ts[i] : new Vector4(1, 0, 0, 1);
                        var t3 = M.MultiplyVector(new Vector3(t.x, t.y, t.z)).normalized;
                        return new FV
                        {
                            p = M.MultiplyPoint3x4(vs[i]), n = hasN ? M.MultiplyVector(ns[i]).normalized : Vector3.zero,
                            t = new Vector4(t3.x, t3.y, t3.z, t.w < 0 ? -1 : 1), uv = hasUv ? uvs[i] : Vector2.zero,
                        };
                    }
                    for (int s = 0; s < mesh.subMeshCount; s++)
                    {
                        var mat = r.sharedMaterials.Length > 0 ? r.sharedMaterials[Mathf.Min(s, r.sharedMaterials.Length - 1)] : null;
                        if (mat == null) continue;
                        bool window = mat.shader != null && mat.shader.name.Contains("InteriorMapping");
                        if (window) { if (windowSrc == null) windowSrc = mat; }
                        else if (wallSrc == null) wallSrc = mat;
                        var tri = mesh.GetTriangles(s);
                        int count = tri.Length / 3;
                        int[] pane = null;
                        if (window)
                        {
                            var parent = Enumerable.Range(0, count).ToArray();
                            int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
                            var byPos = new Dictionary<Vector3Int, int>();
                            for (int k = 0; k < tri.Length; k++)
                            {
                                var p = M.MultiplyPoint3x4(vs[tri[k]]);
                                var keyPos = new Vector3Int(Mathf.RoundToInt(p.x * 200), Mathf.RoundToInt(p.y * 200), Mathf.RoundToInt(p.z * 200));
                                if (byPos.TryGetValue(keyPos, out var other)) parent[Find(k / 3)] = Find(other); else byPos[keyPos] = k / 3;
                            }
                            pane = new int[count];
                            for (int q = 0; q < count; q++) pane[q] = paneBase + Find(q);
                            paneBase += count;
                        }
                        for (int k = 0; k + 2 < tri.Length; k += 3)
                        {
                            FV a = V(tri[k]), b = V(tri[k + 1]), c = V(tri[k + 2]);
                            var gn = Vector3.Cross(b.p - a.p, c.p - a.p);
                            if (gn.sqrMagnitude < 1e-12f) continue;
                            gn.Normalize();
                            if (gn.z > .3f) continue;   // turned into the building: never seen from the street
                            if (!hasN) a.n = b.n = c.n = gn;
                            if (Mathf.Min(a.p.z, b.p.z, c.p.z) > limit) continue;
                            var poly = new List<FV> { a, b, c };
                            if (Mathf.Max(a.p.z, b.p.z, c.p.z) > limit) poly = Clip(poly, 2, limit, true);
                            for (int q = 1; q + 1 < poly.Count; q++)
                                tris.Add(new FaceTri { a = poly[0], b = poly[q], c = poly[q + 1], window = window, pane = window ? pane[k / 3] : -1 });
                            if (window && gn.z < -.5f && a.p.z < mb.min.z + 1.5f)
                            {
                                int id = pane[k / 3];
                                var bb = new Bounds(a.p, Vector3.zero); bb.Encapsulate(b.p); bb.Encapsulate(c.p);
                                if (paneBounds.TryGetValue(id, out var pb)) { pb.Encapsulate(bb); paneBounds[id] = pb; } else paneBounds[id] = bb;
                            }
                        }
                    }
                }
                if (paneBounds.Count == 0 || wallSrc == null || windowSrc == null)
                { log.Append("module facades: ").Append(key).Append(" has no windows on its face, skipped\n"); return faceCache[key] = null; }
                f.WindowDepth = paneBounds.Values.Max(p => p.max.z) - f.Front;
                float[] Cuts(IEnumerable<(float lo, float hi)> spans, float min, float max)
                {
                    var merged = new List<(float lo, float hi)>();
                    foreach (var s in spans.OrderBy(s => s.lo))
                    {
                        if (merged.Count > 0 && s.lo < merged[merged.Count - 1].hi - .01f)
                            merged[merged.Count - 1] = (merged[merged.Count - 1].lo, Mathf.Max(merged[merged.Count - 1].hi, s.hi));
                        else merged.Add(s);
                    }
                    var cuts = new List<float> { min };
                    for (int i = 0; i + 1 < merged.Count; i++) cuts.Add((merged[i].hi + merged[i + 1].lo) * .5f);
                    cuts.Add(max);
                    return cuts.ToArray();
                }
                f.X = Cuts(paneBounds.Values.Select(p => (p.min.x, p.max.x)), mb.min.x, mb.max.x);
                f.Y = Cuts(paneBounds.Values.Select(p => (p.min.y, p.max.y)), mb.min.y, mb.max.y);
                int nx = f.X.Length - 1, ny = f.Y.Length - 1;
                f.Cells = new List<FaceTri>[nx * ny];
                for (int i = 0; i < f.Cells.Length; i++) f.Cells[i] = new List<FaceTri>();
                const float eps = 1e-4f;
                foreach (var t in tris)
                {
                    float x0 = Mathf.Min(t.a.p.x, t.b.p.x, t.c.p.x), x1 = Mathf.Max(t.a.p.x, t.b.p.x, t.c.p.x);
                    float y0 = Mathf.Min(t.a.p.y, t.b.p.y, t.c.p.y), y1 = Mathf.Max(t.a.p.y, t.b.p.y, t.c.p.y);
                    for (int i = 0; i < nx; i++)
                    {
                        if (f.X[i] > x1 + eps || f.X[i + 1] < x0 - eps) continue;
                        for (int j = 0; j < ny; j++)
                            if (f.Y[j] <= y1 + eps && f.Y[j + 1] >= y0 - eps) f.Cells[i * ny + j].Add(t);
                    }
                }
                FacadeMaterials(f, wallSrc, windowSrc);
                log.Append("module ").Append(key).Append(": ").Append(tris.Count).Append(" face triangles, ").Append(paneBounds.Count).Append(" panes, ")
                   .Append(nx).Append(" columns x ").Append(ny).Append(" storeys, windows ").Append(f.WindowDepth.ToString("F2")).Append(" deep\n");
                return faceCache[key] = f;
            }
            finally { Object.DestroyImmediate(go); }
        }

        // Masonry: URP Lit over a cooled, desaturated copy of the module's map (the kit's graph has no tint). Rooms: three
        // copies of the module's window material, dark, lit cool and lit warm, all low.
        static void FacadeMaterials(ModuleFace f, Material wallSrc, Material windowSrc)
        {
            var c = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            var cold = AssetDatabase.LoadAssetAtPath<Texture2D>(KitRoot + "/CityBuilderUrban/Textures/" + f.Style.Albedo + "_cold.png");
            c.SetTexture("_BaseMap", cold != null ? cold : wallSrc.GetTexture("_BaseMap"));
            c.SetColor("_BaseColor", new Color(f.Style.Shade, f.Style.Shade, f.Style.Shade));
            var normal = wallSrc.HasProperty("_NormalMap") ? wallSrc.GetTexture("_NormalMap") : null;
            if (normal != null) { c.SetTexture("_BumpMap", normal); c.EnableKeyword("_NORMALMAP"); }
            var mask = wallSrc.HasProperty("_MaskMap") ? wallSrc.GetTexture("_MaskMap") : null;
            if (mask != null)
            {
                c.SetTexture("_MetallicGlossMap", mask); c.EnableKeyword("_METALLICSPECGLOSSMAP");
                c.SetTexture("_OcclusionMap", mask); c.EnableKeyword("_OCCLUSIONMAP");
            }
            c.SetFloat("_Smoothness", .55f);
            f.Wall = Save("Module facade - " + f.Key + " - masonry, cooled", c);
            Material Rooms(string kind, float emission, Color tint)
            {
                var w = new Material(windowSrc);
                w.SetFloat("_Emission", emission);
                w.SetColor("_WindowTint", tint);
                return Save("Module facade - " + f.Key + " - rooms " + kind, w);
            }
            f.Dark = Rooms("dark", .002f, new Color(.26f, .29f, .34f));
            f.Cool = Rooms("lit cool", .022f * f.Style.Glow, new Color(.55f, .66f, .80f));
            f.Warm = Rooms("lit warm", .06f * f.Style.Glow, new Color(1f, .78f, .56f));
        }

        // One building face: `origin` is its bottom corner on the left as seen from the street, `outward` the way it faces.
        // The storeys are fitted to `height` (count and scale), or `storeys` at the style's scale; the columns to `width`
        // (count, then a small stretch). Rooms go dark by flat (two windows of a storey together), `dark` of them, a few
        // more one by one. Snow on what faces up; the old face it stands in front of is the caller's to hide.
        static PlacedFacade ModuleFacade(Transform parent, string name, string key, Vector3 origin, Vector3 outward, float width,
            float height, int storeys, int seed, Material snow, float dark = .48f)
        {
            var f = LoadFace(key);
            if (f == null) return null;
            int nx = f.X.Length - 1, ny = f.Y.Length - 1;
            var cw = Enumerable.Range(0, nx).Select(i => f.X[i + 1] - f.X[i]).ToArray();
            var rh = Enumerable.Range(0, ny).Select(j => f.Y[j + 1] - f.Y[j]).ToArray();
            var middle = f.Style.MiddleRows ?? Enumerable.Range(1, Mathf.Max(0, ny - 2)).ToArray();
            int[] RowsFor(int c)
            {
                var seq = new List<int> { 0 };
                for (int i = 0; i < c - 2 && middle.Length > 0; i++) seq.Add(middle[i % middle.Length]);
                seq.Add(ny - 1);
                return seq.ToArray();
            }
            int[] rows; float s;
            if (height > 0)
            {
                rows = RowsFor(2); float best = float.MaxValue;
                for (int c = 2; c <= 16; c++)
                {
                    var seq = RowsFor(c);
                    if (seq.Length != c) break;
                    float score = Mathf.Abs(Mathf.Log(height / (seq.Sum(j => rh[j]) * f.Style.Scale)));
                    if (score < best) { best = score; rows = seq; }
                }
                s = height / rows.Sum(j => rh[j]);
            }
            else { rows = RowsFor(Mathf.Max(2, storeys)); s = f.Style.Scale; }
            int inner = nx - 2;
            int[] ColsFor(int k)
            {
                var seq = new List<int> { 0 };
                if (inner > 0)
                {
                    if (k <= inner) { int start = 1 + (inner - k) / 2; for (int i = 0; i < k; i++) seq.Add(start + i); }
                    else for (int i = 0; i < k; i++) seq.Add(1 + i % inner);
                }
                seq.Add(nx - 1);
                return seq.ToArray();
            }
            int[] cols = ColsFor(0); float bestW = float.MaxValue;
            for (int k = 0; k <= (inner > 0 ? 40 : 0); k++)
            {
                var seq = ColsFor(k);
                float score = Mathf.Abs(Mathf.Log(width / (seq.Sum(i => cw[i]) * s)));
                if (score < bestW) { bestW = score; cols = seq; }
            }
            float sx = width / cols.Sum(i => cw[i]);

            var up = Vector3.up; var N = outward.normalized; var R = Vector3.Cross(N, up);
            var verts = new List<Vector3>(); var norms = new List<Vector3>(); var tans = new List<Vector4>(); var uvs = new List<Vector2>();
            var sub = new[] { new List<int>(), new List<int>(), new List<int>(), new List<int>() };   // masonry, dark, cool, warm
            var snowV = new List<Vector3>(); var snowT = new List<int>();
            int[] lit = new int[3];
            float v0 = 0;
            for (int oy = 0; oy < rows.Length; oy++)
            {
                int j = rows[oy];
                float u0 = 0;
                for (int ox = 0; ox < cols.Length; ox++)
                {
                    int i = cols[ox];
                    float cx0 = f.X[i], cy0 = f.Y[j];
                    Vector3 P(Vector3 p) => origin + R * (u0 + (p.x - cx0) * sx) + up * (v0 + (p.y - cy0) * s) + N * ((f.Front - p.z) * s);
                    Vector3 Nrm(Vector3 n) => (R * (n.x / sx) + up * (n.y / s) + N * (-n.z / s)).normalized;
                    Vector4 Tan(Vector4 t)
                    {
                        var v = (R * (t.x * sx) + up * (t.y * s) + N * (-t.z * s)).normalized;
                        return new Vector4(v.x, v.y, v.z, t.w);
                    }
                    foreach (var t in f.Cells[i * ny + j])
                    {
                        var poly = new List<FV> { t.a, t.b, t.c };
                        poly = Clip(poly, 0, f.X[i], false); if (poly.Count < 3) continue;
                        poly = Clip(poly, 0, f.X[i + 1], true); if (poly.Count < 3) continue;
                        poly = Clip(poly, 1, f.Y[j], false); if (poly.Count < 3) continue;
                        poly = Clip(poly, 1, f.Y[j + 1], true); if (poly.Count < 3) continue;
                        int kind = 0; var uvOff = Vector2.zero;
                        if (t.window)
                        {
                            float flat = Hash01(seed, oy, ox / 2, 7), own = Hash01(seed, oy, ox, t.pane);
                            kind = own < .08f || flat < dark ? 1 : flat < dark + (1 - dark) * .4f ? 2 : 3;   // lit: two cool to three warm
                            int room = (int)(Hash01(seed, oy, ox, t.pane + 911) * 6);
                            uvOff = new Vector2(room % 3, room / 3);
                        }
                        for (int q = 1; q + 1 < poly.Count; q++)
                        {
                            Vector3 a = P(poly[0].p), b = P(poly[q].p), c = P(poly[q + 1].p);
                            var gn = Vector3.Cross(b - a, c - a);
                            if (gn.sqrMagnitude < 1e-10f) continue;
                            int i0 = verts.Count;
                            foreach (var v in new[] { poly[0], poly[q], poly[q + 1] })
                            {
                                verts.Add(P(v.p)); norms.Add(Nrm(v.n)); tans.Add(Tan(v.t)); uvs.Add(v.uv + uvOff);
                            }
                            sub[kind].Add(i0); sub[kind].Add(i0 + 1); sub[kind].Add(i0 + 2);
                            if (kind > 0) lit[kind - 1]++;
                            if (kind == 0 && gn.normalized.y > .82f)
                            {
                                int k0 = snowV.Count; var lift = up * .02f;
                                snowV.Add(a + lift); snowV.Add(b + lift); snowV.Add(c + lift);
                                snowT.Add(k0); snowT.Add(k0 + 1); snowT.Add(k0 + 2);
                            }
                        }
                    }
                    u0 += cw[i] * sx;
                }
                v0 += rh[j] * s;
            }
            var mesh = new Mesh { name = "Module facade - " + name };
            if (verts.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetTangents(tans); mesh.SetUVs(0, uvs);
            mesh.subMeshCount = sub.Length;
            for (int k = 0; k < sub.Length; k++) mesh.SetTriangles(sub[k], k);
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, meshDir + "/" + Safe("Module facade " + name) + "_" + (meshCount++) + ".asset");
            var go = MeshObj("Facade - " + name, parent, mesh, f.Wall, Vector3.zero, Quaternion.identity);
            go.GetComponent<MeshRenderer>().sharedMaterials = new[] { f.Wall, f.Dark, f.Cool, f.Warm };
            if (snowT.Count > 0)
                MeshObj("Snow on the facade - " + name, parent, SaveMesh("Module snow " + name, snowV, snowT, snowV.Select(p => new Vector2(p.x + p.z, p.y)).ToList()),
                    snow, Vector3.zero, Quaternion.identity, false);
            int tris = sub.Sum(x => x.Count) / 3;
            log.Append("  ").Append(name).Append(": ").Append(key).Append(", ").Append(cols.Length).Append(" columns x ").Append(rows.Length)
               .Append(" storeys, scale ").Append(s.ToString("F3")).Append(" (across ").Append(sx.ToString("F3")).Append("), top ")
               .Append((origin.y + v0).ToString("F2")).Append(", ").Append(tris).Append(" triangles; rooms dark/cool/warm ")
               .Append(lit[0] / 2).Append('/').Append(lit[1] / 2).Append('/').Append(lit[2] / 2).Append(" (pane halves)\n");
            return new PlacedFacade { Top = origin.y + v0, Scale = s, Inset = (f.WindowDepth + .1f) * s, Triangles = tris };
        }

        // The rows around the clinic door, and the two bays east of the lane (the first trial's module, redone the same way).
        static void ModuleRows(Transform holder, Transform root, Material trim, Material snow)
        {
            faceCache.Clear();
            var stale = AssetDatabase.FindAssets("t:Mesh", new[] { Generated() }).Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => Path.GetFileName(p).StartsWith("Module_", System.StringComparison.Ordinal)).ToList();
            foreach (var path in stale) AssetDatabase.DeleteAsset(path);

            // What the new faces replace: the upper floors (their walls, windows, sills, icicles) above the shops, the setback
            // housing behind them, the apartment windows, cornices and parapets of the north row's upper floors.
            bool In(Bounds b, float x0, float x1, float z0, float z1) => b.center.x > x0 && b.center.x < x1 && b.center.z > z0 && b.center.z < z1;
            var hide = new List<GameObject>();
            foreach (var r in holder.GetComponentsInChildren<Renderer>(true))
            {
                if (r.transform.IsChildOf(root) || HasParent(r.transform, "Kit trial") || !r.gameObject.activeInHierarchy) continue;
                var b = r.bounds; var c = b.center;
                bool southRow = In(b, -24f, 12.4f, -16.8f, -13.9f) && b.min.y > 4.2f
                    && (r.name == "Tenement upper floor" || HasParent(r.transform, "05 Street exterior study") || r.name.StartsWith("Icicles", System.StringComparison.Ordinal));
                bool laneWest = HasParent(r.transform, "Lane west side") && b.min.y > 4.2f;
                bool laneWestIce = r.name.StartsWith("Icicles", System.StringComparison.Ordinal) && In(b, 10f, 12.7f, -29.3f, -14.4f) && b.min.y > 4.2f;
                bool eastBays = c.x > 19.4f && c.x < 34f && c.z > -16.6f && c.z < -14f && b.min.y > 4.2f && b.max.y < 16.5f;
                bool laneEast = HasParent(r.transform, "Lane east side") && b.min.y > 4.2f;
                bool upperNorth = r.name != "Upper floors"
                    && ((BelowNamed(r.transform, "Upper floors - Court infill") && b.max.y > 8.5f)
                     || (BelowNamed(r.transform, "Upper floors - Clinic block") && b.max.y > 9.05f)
                     || (BelowNamed(r.transform, "Upper floors - East neighbour") && b.max.y > 8.5f));
                if (southRow || laneWest || laneWestIce || eastBays || laneEast || upperNorth) hide.Add(r.gameObject);
            }
            foreach (var t in holder.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("Shop housing - ", System.StringComparison.Ordinal) && BelowNamed(t, "Neighbour frontages - Berth 04")
                    && int.TryParse(t.name.Substring("Shop housing - ".Length), out int bay) && bay <= 6)
                    hide.Add(t.gameObject);
            hide = hide.Distinct().ToList();
            foreach (var g in hide) g.SetActive(false);
            log.Append("module rows: hid ").Append(hide.Count).Append(" (")
               .Append(string.Join(", ", hide.GroupBy(g => g.name).OrderByDescending(g => g.Count()).Select(g => g.Count() + "x " + g.Key))).Append(")\n");

            const float southFace = -14.50f, northFace = -3.98f, clinicFace = -3.68f;
            var south = new GameObject("South row - upper floors from modules (x -23.7..12.3 and the lane's west side)").transform; south.SetParent(root, true);
            var east = new GameObject("East of the lane - upper floors from modules (x 19.5..33.9 and the lane's east side)").transform; east.SetParent(root, true);
            var north = new GameObject("North row - upper floors from modules (court infill, clinic block, east neighbour)").transform; north.SetParent(root, true);

            void Mass(Transform parent, string name, float x0, float x1, float z0, float z1, float y0, float y1) =>
                Box("Mass behind - " + name, parent, new Vector3((x0 + x1) * .5f, (y0 + y1) * .5f, (z0 + z1) * .5f), new Vector3(x1 - x0, y1 - y0, Mathf.Abs(z1 - z0)), trim);
            void CourseX(Transform parent, string name, float x0, float x1, float y, float zBack, float zFront) =>
                Box("String course - " + name, parent, new Vector3((x0 + x1) * .5f, y, (zBack + zFront) * .5f), new Vector3(x1 - x0 + .06f, .24f, Mathf.Abs(zFront - zBack)), trim);
            void CourseZ(Transform parent, string name, float z0, float z1, float y, float xBack, float xFront) =>
                Box("String course - " + name, parent, new Vector3((xBack + xFront) * .5f, y, (z0 + z1) * .5f), new Vector3(Mathf.Abs(xFront - xBack), .24f, Mathf.Abs(z1 - z0) + .06f), trim);

            // South row: three buildings over the shops, the corner one round into the lane. The one opposite the clinic stands
            // .23 m proud, in front of the frontage box there (its front at -14.54, its top at 6.85), in the style with the
            // shallowest windows so they clear it.
            const float overFrontage = -14.27f;
            var s1 = ModuleFacade(south, "S1 arched top storey", "EX", new Vector3(-8.0f, 5.15f, southFace), Vector3.forward, 15.7f, 0, 3, 11, snow);
            var s2 = ModuleFacade(south, "S2 opposite the clinic", "EX2Alt", new Vector3(8.0f, 5.15f, overFrontage), Vector3.forward, 16.0f, 0, 3, 23, snow);
            var s3 = ModuleFacade(south, "S3 corner, street", "EX6", new Vector3(12.27f, 5.15f, southFace), Vector3.forward, 4.27f, 0, 2, 37, snow);
            var s3l = ModuleFacade(south, "S3 corner, lane", "EX6", new Vector3(12.3f, 5.15f, -27.4f), Vector3.right, 12.87f, 0, 2, 41, snow);
            if (s1 != null) { Mass(south, "S1", -23.7f, -8.0f, southFace - s1.Inset, -18.5f, 5.15f, s1.Top - .55f * s1.Scale); CourseX(south, "S1", -23.7f, -8.0f, 5.15f, -14.62f, southFace + .05f); }
            if (s2 != null) { Mass(south, "S2", -8.0f, 8.0f, overFrontage - s2.Inset, -18.5f, 6.85f, s2.Top - .55f * s2.Scale); CourseX(south, "S2", -8.0f, 8.0f, 5.15f, -14.62f, overFrontage + .05f); }
            if (s3 != null && s3l != null)
            {
                Mass(south, "S3", 8.0f, 12.3f - s3l.Inset, southFace - s3.Inset, -27.4f, 5.15f, Mathf.Min(s3.Top, s3l.Top) - .55f * s3.Scale);
                CourseX(south, "S3", 8.0f, 12.3f, 5.15f, -14.62f, southFace + .05f);
                CourseZ(south, "S3 lane", -27.4f, -14.5f, 5.15f, 12.2f, 12.35f);
            }

            // East of the lane: the two bays the first trial stood a whole module on.
            var b1 = ModuleFacade(east, "B street", "EX2", new Vector3(33.9f, 5.15f, southFace), Vector3.forward, 14.37f, 0, 3, 53, snow);
            var b2 = ModuleFacade(east, "B lane", "EX2", new Vector3(19.5f, 5.15f, -14.53f), Vector3.left, 14.37f, 0, 3, 59, snow);
            if (b1 != null && b2 != null)
            {
                Mass(east, "B", 19.5f + b2.Inset, 33.9f, southFace - b1.Inset, -28.9f, 5.15f, Mathf.Min(b1.Top, b2.Top) - .55f * b1.Scale);
                CourseX(east, "B", 19.5f, 33.9f, 5.15f, -14.62f, southFace + .05f);
                CourseZ(east, "B lane", -28.9f, -14.5f, 5.15f, 19.6f, 19.44f);
            }

            // North row: the upper floors' street faces, over the street floors (kept with the clinic's own, its signs, the
            // residents' porch and the parcel room). The old masses stay behind as the buildings' bodies.
            // More of them lived in than across the street: the flats over the clinic were lit before and keep the row alive.
            var n1 = ModuleFacade(north, "N1 court infill", "EXAlt", new Vector3(-18.6f, 8.45f, northFace), Vector3.back, 11.6f, 8.55f, 0, 61, snow, .4f);
            var n2 = ModuleFacade(north, "N2 clinic block", "EX2", new Vector3(-7.0f, 9.0f, clinicFace), Vector3.back, 17.1f, 15.6f, 0, 67, snow, .34f);
            var n3 = ModuleFacade(north, "N3 east neighbour", "EX7", new Vector3(10.1f, 8.45f, northFace), Vector3.back, 11.5f, 11.55f, 0, 71, snow, .4f);
            if (n1 != null) CourseX(north, "N1", -18.6f, -7.0f, 8.45f, -3.7f, northFace - .06f);
            if (n3 != null) CourseX(north, "N3", 10.1f, 21.6f, 8.45f, -3.7f, northFace - .06f);
        }
    }
}
