using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace BorderRepair.RepairProps
{
    // The snow as geometry. A flat grid over the street's ground (what Berth04SnowGround lists), one vertex a map texel
    // (7 cm), in chunks of 64 x 64 texels (4.5 m), drawn coarser with distance: every 2nd texel past 14 m, every 4th past
    // 34 m. The grid meshes are shared; the Surface shader's layer variant stands each vertex on the ground map (made here
    // from the listed meshes: the highest ground at each texel, its kind, and the packed-snow relief's thickness over it)
    // at the snow's depth there, less what the track map says feet and the blade took. So nothing is rebuilt when the
    // snow changes: the track map, already sent for the ground's shading, is all the layer reads. The relief's own mesh is
    // put away while the layer draws it; manholes, drains and the like are kept clear of snow.
    public sealed partial class Berth04Snow
    {
        static readonly int GroundMapId = Shader.PropertyToID("_SnowGroundMap"), GroundSizeId = Shader.PropertyToID("_SnowGroundSize");
        static readonly int LayerStepId = Shader.PropertyToID("_LayerStep");
        const int Chunk = 64;
        static readonly int[] Steps = { 1, 2, 4 };
        static readonly float[] StepFrom = { 14f, 34f };

        Texture2D groundMap;
        float[] groundY;
        Transform layerRoot;
        readonly Mesh[] layerMesh = new Mesh[3];
        readonly Material[] layerMat = new Material[3];
        readonly List<LayerChunk> layerChunks = new List<LayerChunk>();
        readonly List<Renderer> replaced = new List<Renderer>();
        struct LayerChunk { public MeshFilter f; public MeshRenderer r; public Rect xz; public int lod; }

        /// <summary>Chunks of the snow layer (0 without the district's ground list).</summary>
        public int LayerChunkCount => layerChunks.Count;
        /// <summary>Chunks drawn now at every texel, every 2nd, every 4th.</summary>
        public Vector3Int LayerDetailCounts
        {
            get { var n = Vector3Int.zero; foreach (var c in layerChunks) n[c.lod]++; return n; }
        }

        /// <summary>The snow ground's height at a world point as the layer stands on it (NaN where there is none).</summary>
        public float LayerGroundAt(Vector3 world)
        {
            if (groundY == null) return float.NaN;
            int x = Mathf.FloorToInt((world.x - corner.x) / Texel), z = Mathf.FloorToInt((world.z - corner.y) / Texel);
            if (x < 0 || z < 0 || x >= w || z >= h) return float.NaN;
            float y = groundY[z * w + x];
            return float.IsNegativeInfinity(y) ? float.NaN : y;
        }

        void BuildLayer(Berth04SnowGround g, Scene district)
        {
            if (g.layer == null || g.meshes == null || g.toWorld == null || g.kinds == null)
            {
                Debug.LogWarning("[Berth04Snow] the ground list has no layer material or meshes; no snow layer");
                return;
            }
            // The ground (pavements, steps, road, quay: the highest at each texel) and the relief over it, apart.
            int n = w * h;
            var baseY = new float[n]; var reliefY = new float[n];
            var baseKind = new byte[n]; var clean = new byte[n]; var baseClean = new byte[n];
            for (int i = 0; i < n; i++) baseY[i] = reliefY[i] = float.NegativeInfinity;
            int faces = 0, unread = 0;
            for (int s = 0; s < g.meshes.Length && s < g.toWorld.Length && s < g.kinds.Length; s++)
            {
                var mesh = g.meshes[s];
                if (mesh == null || !mesh.isReadable) { unread++; continue; }
                faces += g.kinds[s] > 3 ? Raster(mesh, g.toWorld[s], reliefY, clean, null, 0) : Raster(mesh, g.toWorld[s], baseY, baseClean, baseKind, (byte)g.kinds[s]);
            }
            // Where the relief is the top, the layer stands on the ground under it as deep as the relief is thick (with
            // nothing under it within 1.2 m, the relief's top is its ground); elsewhere, as deep as the fresh snow.
            groundY = new float[n];
            var info = new ushort[n * 4];
            int cells = 0, relief = 0, floors = 0;
            for (int i = 0; i < n; i++)
            {
                float gy, extra = 0, c = 1, code;
                bool hasBase = !float.IsNegativeInfinity(baseY[i]), hasRelief = !float.IsNegativeInfinity(reliefY[i]);
                if (hasRelief && (!hasBase || reliefY[i] > baseY[i] - .005f))
                {
                    c = clean[i] / 255f;
                    if (hasBase && reliefY[i] - baseY[i] < 1.2f) { gy = baseY[i]; extra = Mathf.Max(0, reliefY[i] - baseY[i]); code = 4 + .1f * baseKind[i]; }
                    else { gy = reliefY[i]; code = 5; floors++; }
                    relief++;
                }
                else if (hasBase) { gy = baseY[i]; code = baseKind[i]; c = baseClean[i] / 255f; }
                else { groundY[i] = float.NegativeInfinity; continue; }
                groundY[i] = gy;
                info[i * 4] = Mathf.FloatToHalf(gy); info[i * 4 + 1] = Mathf.FloatToHalf(extra);
                info[i * 4 + 2] = Mathf.FloatToHalf(c); info[i * 4 + 3] = Mathf.FloatToHalf(code);
                cells++;
            }
            // Kept clear: manholes, drains and their meltwater, the door mat, the stair nose (round ones as ellipses).
            int bare = 0;
            if (g.bare != null)
                foreach (var b in g.bare)
                {
                    bool round = b.z < 0;
                    float hx = Mathf.Abs(b.z), hz = b.w;
                    int x0 = Mathf.Max(0, Mathf.FloorToInt((b.x - hx - corner.x) / Texel)), x1 = Mathf.Min(w - 1, Mathf.CeilToInt((b.x + hx - corner.x) / Texel));
                    int z0 = Mathf.Max(0, Mathf.FloorToInt((b.y - hz - corner.y) / Texel)), z1 = Mathf.Min(h - 1, Mathf.CeilToInt((b.y + hz - corner.y) / Texel));
                    for (int z = z0; z <= z1; z++)
                        for (int x = x0; x <= x1; x++)
                        {
                            float u = (corner.x + (x + .5f) * Texel - b.x) / hx, v = (corner.y + (z + .5f) * Texel - b.y) / hz;
                            if (round ? u * u + v * v > 1 : Mathf.Abs(u) > 1 || Mathf.Abs(v) > 1) continue;
                            int i = (z * w + x) * 4 + 3;
                            float code = Mathf.HalfToFloat(info[i]);
                            if (code < .5f || code > 9.5f) continue;
                            info[i] = Mathf.FloatToHalf(code + 10);
                            bare++;
                        }
                }
            groundMap = new Texture2D(w, h, TextureFormat.RGBAHalf, false, true)
            {
                name = "Snow ground (runtime)", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point, anisoLevel = 0,
            };
            groundMap.SetPixelData(info, 0); groundMap.Apply(false, true);
            Shader.SetGlobalTexture(GroundMapId, groundMap);
            Shader.SetGlobalVector(GroundSizeId, new Vector4(w, h, Texel, 1f / Texel));

            for (int k = 0; k < Steps.Length; k++)
            {
                layerMesh[k] = Grid(Steps[k]);
                layerMat[k] = new Material(g.layer) { name = "Snow layer, every " + Steps[k] + " texels (runtime)" };
                layerMat[k].SetFloat(LayerStepId, Steps[k]);
            }
            layerRoot = new GameObject("Snow layer (runtime)").transform;
            SceneManager.MoveGameObjectToScene(layerRoot.gameObject, district);
            var renderers = new List<Renderer>();
            float size = Chunk * Texel;
            for (int cz = 0; cz * Chunk < h; cz++)
                for (int cx = 0; cx * Chunk < w; cx++)
                {
                    float lo = float.PositiveInfinity, hi = float.NegativeInfinity;
                    for (int z = cz * Chunk; z <= Mathf.Min(h - 1, cz * Chunk + Chunk); z++)
                        for (int x = cx * Chunk; x <= Mathf.Min(w - 1, cx * Chunk + Chunk); x++)
                        {
                            float y = groundY[z * w + x];
                            if (float.IsNegativeInfinity(y)) continue;
                            if (y < lo) lo = y;
                            if (y > hi) hi = y;
                        }
                    if (hi < lo) continue;
                    var go = new GameObject("Snow layer " + cx + "," + cz, typeof(MeshFilter), typeof(MeshRenderer));
                    go.transform.SetParent(layerRoot, false);
                    var origin = new Vector3(corner.x + (cx * Chunk + .5f) * Texel, 0, corner.y + (cz * Chunk + .5f) * Texel);
                    go.transform.position = origin;
                    var mf = go.GetComponent<MeshFilter>();
                    var mr = go.GetComponent<MeshRenderer>();
                    mf.sharedMesh = layerMesh[Steps.Length - 1];
                    mr.sharedMaterial = layerMat[Steps.Length - 1];
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = true;
                    mr.lightProbeUsage = LightProbeUsage.Off;
                    mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                    mr.localBounds = new Bounds(new Vector3(size * .5f, (lo + hi) * .5f + .05f, size * .5f), new Vector3(size + Texel, hi - lo + .3f, size + Texel));
                    layerChunks.Add(new LayerChunk { f = mf, r = mr, xz = new Rect(origin.x, origin.z, size, size), lod = Steps.Length - 1 });
                    renderers.Add(mr);
                }
            if (join != null) join.AddDistrictRenderers(renderers);
            // The relief is drawn by the layer now (its shape is the layer's depth there), so its own mesh is put away.
            if (g.replaced != null) foreach (var r in g.replaced) if (r != null && r.enabled) { r.enabled = false; replaced.Add(r); }
            LayerDetail(true);
            Debug.Log("[Berth04Snow] snow layer: " + layerChunks.Count + " chunks over " + w + " x " + h + " texels, " + cells + " on ground ("
                      + (cells * Texel * Texel).ToString("F0") + " m2, relief " + (relief * Texel * Texel).ToString("F0") + " m2 (" + (floors * Texel * Texel).ToString("F1") + " with nothing under it), kept clear " + (bare * Texel * Texel).ToString("F1")
                      + " m2) from " + faces + " upward faces" + (unread > 0 ? ", " + unread + " meshes unreadable" : ""));
        }

        // The highest of these faces at each texel centre (a face within 45 degrees of level, either way up), with its
        // kind (ground) or, for the relief, its vertex colour's clean snow.
        int Raster(Mesh mesh, Matrix4x4 m, float[] top, byte[] clean, byte[] kinds, byte kind)
        {
            var v = mesh.vertices; var tri = mesh.triangles; var col = mesh.colors32;
            bool hasCol = col != null && col.Length == v.Length;
            var wv = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++) wv[i] = m.MultiplyPoint3x4(v[i]);
            float inv = 1f / Texel;
            int up = 0;
            for (int k = 0; k + 2 < tri.Length; k += 3)
            {
                int ia = tri[k], ib = tri[k + 1], ic = tri[k + 2];
                Vector3 a = wv[ia], b = wv[ib], c = wv[ic];
                var nrm = Vector3.Cross(b - a, c - a);
                float len = nrm.magnitude;
                if (len < 1e-9f || Mathf.Abs(nrm.y) < .7f * len) continue;
                float det = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                if (Mathf.Abs(det) < 1e-12f) continue;
                up++;
                int x0 = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - corner.x) * inv - .5f - 1e-3f));
                int x1 = Mathf.Min(w - 1, Mathf.FloorToInt((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - corner.x) * inv - .5f + 1e-3f));
                int z0 = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.z, Mathf.Min(b.z, c.z)) - corner.y) * inv - .5f - 1e-3f));
                int z1 = Mathf.Min(h - 1, Mathf.FloorToInt((Mathf.Max(a.z, Mathf.Max(b.z, c.z)) - corner.y) * inv - .5f + 1e-3f));
                for (int z = z0; z <= z1; z++)
                {
                    float pz = corner.y + (z + .5f) * Texel;
                    for (int x = x0; x <= x1; x++)
                    {
                        float px = corner.x + (x + .5f) * Texel;
                        float l1 = ((b.z - c.z) * (px - c.x) + (c.x - b.x) * (pz - c.z)) / det;
                        float l2 = ((c.z - a.z) * (px - c.x) + (a.x - c.x) * (pz - c.z)) / det;
                        float l3 = 1 - l1 - l2;
                        if (l1 < -1e-4f || l2 < -1e-4f || l3 < -1e-4f) continue;
                        float y = l1 * a.y + l2 * b.y + l3 * c.y;
                        int i = z * w + x;
                        if (y <= top[i]) continue;
                        top[i] = y;
                        if (kinds != null) kinds[i] = kind;
                        if (clean != null) clean[i] = hasCol ? (byte)Mathf.Clamp(Mathf.RoundToInt(l1 * col[ia].r + l2 * col[ib].r + l3 * col[ic].r), 0, 255) : (byte)255;
                    }
                }
            }
            return up;
        }

        // A chunk's flat grid, a vertex every `step` texels (the shader puts each on its texel's ground).
        static Mesh Grid(int step)
        {
            int n = Chunk / step + 1;
            var v = new Vector3[n * n];
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++) v[z * n + x] = new Vector3(x * step * Texel, 0, z * step * Texel);
            var t = new int[(n - 1) * (n - 1) * 6];
            int k = 0;
            for (int z = 0; z + 1 < n; z++)
                for (int x = 0; x + 1 < n; x++)
                {
                    int a = z * n + x, b = a + 1, c = a + n, d = c + 1;
                    t[k++] = a; t[k++] = c; t[k++] = b; t[k++] = b; t[k++] = c; t[k++] = d;
                }
            var m = new Mesh { name = "Snow layer grid, every " + step + " texels (runtime)", indexFormat = IndexFormat.UInt16 };
            m.vertices = v; m.triangles = t;
            m.UploadMeshData(true);
            return m;
        }

        // Finer near the eye; a metre's grace either side of a change so a chunk does not flicker between two.
        void LayerDetail(bool force = false)
        {
            if (layerChunks.Count == 0 || walker == null || walker.Eye == null) return;
            var eye = walker.Eye.position;
            for (int i = 0; i < layerChunks.Count; i++)
            {
                var c = layerChunks[i];
                if (!c.f || !c.r) continue; // The additive district may unload before the clinic.
                float dx = Mathf.Max(0, Mathf.Max(c.xz.xMin - eye.x, eye.x - c.xz.xMax));
                float dz = Mathf.Max(0, Mathf.Max(c.xz.yMin - eye.z, eye.z - c.xz.yMax));
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                int lod = d < StepFrom[0] ? 0 : d < StepFrom[1] ? 1 : 2;
                if (lod == c.lod && !force) continue;
                if (!force && Mathf.Abs(d - StepFrom[Mathf.Min(lod, c.lod)]) < 1f) continue;
                c.lod = lod;
                c.f.sharedMesh = layerMesh[lod];
                c.r.sharedMaterial = layerMat[lod];
                layerChunks[i] = c;
            }
        }

        void DestroyLayer()
        {
            foreach (var r in replaced) if (r != null) r.enabled = true;
            replaced.Clear();
            if (layerRoot != null) Destroy(layerRoot.gameObject);
            for (int k = 0; k < layerMesh.Length; k++)
            {
                if (layerMesh[k] != null) Destroy(layerMesh[k]);
                if (layerMat[k] != null) Destroy(layerMat[k]);
            }
            if (groundMap != null) Destroy(groundMap);
            Shader.SetGlobalVector(GroundSizeId, Vector4.zero);
        }
    }
}
