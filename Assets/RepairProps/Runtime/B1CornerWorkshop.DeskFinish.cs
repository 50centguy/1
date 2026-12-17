using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace BorderRepair.RepairProps
{
    public sealed partial class B1CornerWorkshop
    {
        // The desk dressing had no surface detail: no material carried a normal map, the steel parts ran on Simple Lit
        // (which has no metallic, so they read as grey paint), and the plain-colour parts (tray steel, rolled edges,
        // grips) had no texture at all. Each desk material near the mat now gets a private copy with:
        //   - a normal map derived from its own colour texture (grain, wear, moulding), or a procedural smudge / brushed
        //     pattern when it has none;
        //   - for metals, the Lit shader with real metallic, and a gloss map so worn and dirty areas go rougher.
        // Nothing is added to the desk and no asset changes; prints, labels, screens, glass and the repair item are left alone.
        //
        // Cost: the colour maps are read back asynchronously, the pixel work runs on a worker thread, and the main thread
        // only uploads and compresses (DXT) the results, within a small per-frame budget. The renderer sweep that finds the
        // desk materials is spread over frames and repeats every few seconds for props that appear later.
        public static bool DeskFinishEnabled = true;
        public const float DeskFinishRadius = 1.6f;
        const int NormalSize = 512, GlossSize = 256, ProceduralSize = 256;
        const int SweepPerFrame = 1500;
        const float SweepInterval = 5f;
        const double DeskFrameBudgetMs = 1.2;

        static readonly Regex DeskSkip = new Regex(
            "photo|portrait|print|label|paper|screen|glass|water|terminal|phosphor|lcd|lens|grime|tape|decal|sticker|led|lining|afterimage|poster",
            RegexOptions.IgnoreCase);
        static readonly Regex DeskMetal = new Regex("steel|metal|stainless|chrome|nickel|brass|wire|polished|caliper|rolled", RegexOptions.IgnoreCase);

        sealed class DeskTexJob
        {
            public Texture source;            // null for a procedural pattern
            public bool brushed;
            public float strength;
            public int w, h, gw, gh;
            public bool started;
            public Task<DeskBake> work;
            public DeskBake bake;
            public Texture2D normal, baseMap;
            public readonly Dictionary<int, Texture2D> gloss = new Dictionary<int, Texture2D>();
            public bool done, failed;
        }

        // What the worker hands back. Compressed: full BC1 mip chains, and the BC3 alpha blocks of the gloss chain.
        // Otherwise level 0 only (RGB24 / luminance), and the main thread builds the mips.
        sealed class DeskBake
        {
            public bool compressed;
            public byte[] normal, baseMap, glossAlpha;
        }

        sealed class DeskMatJob
        {
            public Material original;
            public bool simple, metal;
            public float metallic, smooth;
            public DeskTexJob tex;
            public readonly HashSet<Renderer> users = new HashSet<Renderer>();
        }

        readonly Dictionary<Material, Material> deskCopies = new Dictionary<Material, Material>();   // original -> copy, or null to leave alone
        readonly HashSet<Material> deskOwned = new HashSet<Material>();
        readonly Dictionary<Material, DeskMatJob> deskQueued = new Dictionary<Material, DeskMatJob>();
        readonly List<DeskMatJob> deskPending = new List<DeskMatJob>();
        readonly Dictionary<Texture, DeskTexJob> deskTexJobs = new Dictionary<Texture, DeskTexJob>();
        readonly List<DeskTexJob> deskTexActive = new List<DeskTexJob>();
        DeskTexJob smudgeJob, brushedJob;
        MeshRenderer[] deskSweep;
        bool deskSweepGlobal;
        int deskGlobalSweeps;
        const int DeskGlobalSweeps = 2;
        readonly HashSet<MeshRenderer> deskCandidates = new HashSet<MeshRenderer>();
        int deskSweepIndex;
        float nextDeskSweep;
        Vector3 deskCentre;
        bool deskCentreKnown;
        Shader litShader;
        readonly Stopwatch deskClock = new Stopwatch();

        public int DeskFinished => deskOwned.Count;
        public int DeskPending => deskPending.Count + deskTexActive.Count;
        public int DeskGeneratedTextures { get; private set; }

        void TickDesk()
        {
            if (!DeskFinishEnabled || !deskCentreKnown) return;
            deskClock.Restart();
            SweepDesk();
            PumpDesk();
        }

        // ---- finding desk materials ----------------------------------------------------------------------------

        // Finding the desk needs a scene-wide renderer search (thousands of renderers, several ms), so it runs only twice:
        // at the start and once more for props that spawn a little later. After that only the renderers already found
        // near the mat are re-checked, which is cheap, to catch anything that swapped their materials back.
        void SweepDesk()
        {
            if (deskSweep == null)
            {
                if (Time.unscaledTime < nextDeskSweep) return;
                if (deskGlobalSweeps < DeskGlobalSweeps)
                {
                    deskSweep = FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
                    deskSweepGlobal = true;
                    deskGlobalSweeps++;
                }
                else
                {
                    deskCandidates.RemoveWhere(r => r == null);
                    deskSweep = new MeshRenderer[deskCandidates.Count];
                    deskCandidates.CopyTo(deskSweep);
                    deskSweepGlobal = false;
                }
                deskSweepIndex = 0;
                return;   // the search itself is this frame's share
            }
            float r2 = DeskFinishRadius * DeskFinishRadius;
            int end = Mathf.Min(deskSweep.Length, deskSweepIndex + SweepPerFrame);
            for (; deskSweepIndex < end; deskSweepIndex++)
            {
                var r = deskSweep[deskSweepIndex];
                if (r == null || !r.enabled) continue;
                if (deskSweepGlobal)
                {
                    if ((r.bounds.center - deskCentre).sqrMagnitude > r2) continue;
                    if (r.GetComponentInParent<RepairPropFlow>() != null || r.GetComponentInParent<RepairPropParkedPart>() != null) continue;
                    deskCandidates.Add(r);
                }
                Adopt(r);
            }
            if (deskSweepIndex >= deskSweep.Length)
            {
                deskSweep = null;
                nextDeskSweep = Time.unscaledTime + (deskGlobalSweeps < DeskGlobalSweeps ? 15f : SweepInterval);
            }
        }

        void Adopt(Renderer r)
        {
            var materials = r.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < materials.Length; i++)
            {
                var m = materials[i];
                if (m == null || deskOwned.Contains(m)) continue;
                if (deskCopies.TryGetValue(m, out var copy))
                {
                    if (copy != null) { materials[i] = copy; changed = true; }
                    continue;
                }
                if (!deskQueued.TryGetValue(m, out var job)) job = Queue(m);
                if (job != null) job.users.Add(r);
            }
            if (changed) r.sharedMaterials = materials;
        }

        DeskMatJob Queue(Material m)
        {
            var shader = m.shader != null ? m.shader.name : "";
            bool lit = shader == "Universal Render Pipeline/Lit", simple = shader == "Universal Render Pipeline/Simple Lit";
            if (!(lit || simple) || DeskSkip.IsMatch(m.name) || m.name.Contains("(") || m.name.EndsWith("_Runtime"))
            {
                deskCopies[m] = null;
                return null;
            }
            float metallic = m.HasProperty("_Metallic") ? m.GetFloat("_Metallic") : 0f;
            var job = new DeskMatJob
            {
                original = m, simple = simple, metallic = metallic,
                smooth = m.HasProperty("_Smoothness") ? m.GetFloat("_Smoothness") : .3f,
                metal = DeskMetal.IsMatch(m.name) || metallic >= .3f,
            };
            var baseTex = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : null;
            job.tex = baseTex != null ? TexJobFor(baseTex) : ProceduralJob(job.metal);
            deskQueued[m] = job;
            deskPending.Add(job);
            return job;
        }

        DeskTexJob TexJobFor(Texture source)
        {
            if (deskTexJobs.TryGetValue(source, out var job)) return job;
            float scale = Mathf.Min(1f, (float)NormalSize / Mathf.Max(source.width, source.height));
            job = new DeskTexJob
            {
                source = source, strength = 8f,
                w = Mathf.Max(8, Mathf.RoundToInt(source.width * scale)),
                h = Mathf.Max(8, Mathf.RoundToInt(source.height * scale)),
            };
            job.gw = Mathf.Max(4, job.w * GlossSize / NormalSize);
            job.gh = Mathf.Max(4, job.h * GlossSize / NormalSize);
            deskTexJobs[source] = job;
            deskTexActive.Add(job);
            return job;
        }

        DeskTexJob ProceduralJob(bool brushed)
        {
            var job = brushed ? brushedJob : smudgeJob;
            if (job != null) return job;
            job = new DeskTexJob { brushed = brushed, strength = brushed ? 3.5f : 5.5f, w = ProceduralSize, h = ProceduralSize, gw = ProceduralSize, gh = ProceduralSize };
            if (brushed) brushedJob = job; else smudgeJob = job;
            deskTexActive.Add(job);
            return job;
        }

        // ---- the pipeline ---------------------------------------------------------------------------------------

        bool DeskOverBudget => deskClock.Elapsed.TotalMilliseconds > DeskFrameBudgetMs;

        void PumpDesk()
        {
            int starts = 0;
            for (int i = 0; i < deskTexActive.Count && !DeskOverBudget; i++)
            {
                var t = deskTexActive[i];
                if (!t.started) { if (starts++ < 2) StartTextureJob(t); }
                else if (t.work != null && t.work.IsCompleted) Upload(t);
                if (t.done || t.failed) { deskTexActive.RemoveAt(i); i--; }
            }
            for (int i = 0; i < deskPending.Count && !DeskOverBudget; i++)
            {
                var job = deskPending[i];
                if (!job.tex.done && !job.tex.failed) continue;
                var copy = job.tex.failed ? null : BuildDeskCopy(job);
                deskCopies[job.original] = copy;
                deskQueued.Remove(job.original);
                deskPending.RemoveAt(i); i--;
                if (copy == null) continue;
                deskOwned.Add(copy);
                owned.Add(copy);
                foreach (var r in job.users)
                {
                    if (r == null) continue;
                    var materials = r.sharedMaterials;
                    bool changed = false;
                    for (int s = 0; s < materials.Length; s++) if (materials[s] == job.original) { materials[s] = copy; changed = true; }
                    if (changed) r.sharedMaterials = materials;
                }
            }
        }

        static bool? deskCanCompress;
        static bool DeskCanCompress => deskCanCompress ??=
            SystemInfo.SupportsTextureFormat(TextureFormat.DXT1) && SystemInfo.SupportsTextureFormat(TextureFormat.DXT5);

        void StartTextureJob(DeskTexJob t)
        {
            t.started = true;
            bool compress = DeskCanCompress && t.w % 4 == 0 && t.h % 4 == 0 && t.gw % 4 == 0 && t.gh % 4 == 0;
            int w = t.w, h = t.h, gw = t.gw, gh = t.gh; float strength = t.strength;
            if (t.source == null)
            {
                bool brushed = t.brushed;
                t.work = Task.Run(() =>
                {
                    var value = brushed ? BrushedPattern(w) : SmudgePattern(w);
                    var rgb = new byte[w * h * 3];
                    for (int i = 0; i < value.Length; i++) rgb[i * 3] = rgb[i * 3 + 1] = rgb[i * 3 + 2] = (byte)(value[i] * 255f);
                    return Finish(compress, NormalBytes(value, w, h, strength), w, h, GlossBytes(value, w, h, gw, gh), gw, gh, rgb);
                });
                return;
            }
            if (!SystemInfo.supportsAsyncGPUReadback) { t.failed = true; return; }
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Graphics.Blit(t.source, rt);
            AsyncGPUReadback.Request(rt, 0, TextureFormat.RGBA32, request =>
            {
                RenderTexture.ReleaseTemporary(rt);
                if (request.hasError || this == null) { t.failed = true; return; }
                var rgba = request.GetData<byte>().ToArray();
                t.work = Task.Run(() =>
                {
                    var lum = new float[w * h];
                    for (int i = 0; i < lum.Length; i++)
                        lum[i] = (.299f * rgba[i * 4] + .587f * rgba[i * 4 + 1] + .114f * rgba[i * 4 + 2]) * (1f / 255f);
                    return Finish(compress, NormalBytes(lum, w, h, strength), w, h, GlossBytes(lum, w, h, gw, gh), gw, gh, null);
                });
            });
        }

        static DeskBake Finish(bool compress, byte[] normal, int w, int h, byte[] glossLum, int gw, int gh, byte[] baseRgb)
        {
            if (!compress) return new DeskBake { normal = normal, baseMap = baseRgb, glossAlpha = glossLum };
            return new DeskBake
            {
                compressed = true,
                normal = EncodeChain(normal, w, h, 3, false),
                baseMap = baseRgb != null ? EncodeChain(baseRgb, w, h, 3, false) : null,
                glossAlpha = EncodeChain(glossLum, gw, gh, 1, true),
            };
        }

        // One texture upload per call. With the encoding done on the worker, an upload is a copy, not a compress.
        void Upload(DeskTexJob t)
        {
            if (t.work.IsFaulted || t.work.IsCanceled) { t.failed = true; return; }
            var bake = t.bake = t.work.Result;
            if (t.baseMap == null && bake.baseMap != null)
            {
                t.baseMap = Upload(bake.baseMap, t.w, t.h, bake.compressed, TextureFormat.DXT1, TextureFormat.RGB24, false,
                    t.brushed ? "Desk brushed metal" : "Desk smudge");
                return;
            }
            if (t.normal == null)
                t.normal = Upload(bake.normal, t.w, t.h, bake.compressed, TextureFormat.DXT1, TextureFormat.RGB24, true,
                    (t.source != null ? t.source.name : "Desk pattern") + " (desk normal)");
            t.done = true;
        }

        Texture2D Upload(byte[] data, int w, int h, bool compressed, TextureFormat packed, TextureFormat raw, bool linear, string name)
        {
            var tex = new Texture2D(w, h, compressed ? packed : raw, true, linear)
            {
                name = name, hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear, anisoLevel = 4,
            };
            if (compressed) { tex.LoadRawTextureData(data); tex.Apply(false, true); }
            else { tex.SetPixelData(data, 0); tex.Apply(true, true); }
            owned.Add(tex);
            DeskGeneratedTextures++;
            return tex;
        }

        // The gloss map is metallic (constant, in R) and smoothness (A). The alpha blocks come from the worker; per
        // metallic value only the constant colour blocks are filled in here.
        Texture2D GlossFor(DeskTexJob t, float metallic)
        {
            int m8 = Mathf.RoundToInt(Mathf.Clamp01(metallic) * 255f);
            if (t.gloss.TryGetValue(m8, out var cached)) return cached;
            var bake = t.bake;
            if (bake == null || bake.glossAlpha == null) return null;
            byte[] data;
            if (bake.compressed)
            {
                int blocks = bake.glossAlpha.Length / 8;
                data = new byte[blocks * 16];
                ushort c = (ushort)((m8 >> 3) << 11);
                for (int b = 0; b < blocks; b++)
                {
                    Buffer.BlockCopy(bake.glossAlpha, b * 8, data, b * 16, 8);
                    data[b * 16 + 8] = (byte)c; data[b * 16 + 9] = (byte)(c >> 8);
                    data[b * 16 + 10] = (byte)c; data[b * 16 + 11] = (byte)(c >> 8);
                }
            }
            else
            {
                data = new byte[t.gw * t.gh * 4];
                for (int i = 0; i < bake.glossAlpha.Length; i++) { data[i * 4] = (byte)m8; data[i * 4 + 3] = bake.glossAlpha[i]; }
            }
            var gloss = Upload(data, t.gw, t.gh, bake.compressed, TextureFormat.DXT5, TextureFormat.RGBA32, true,
                (t.source != null ? t.source.name : "Desk pattern") + " (desk gloss)");
            t.gloss[m8] = gloss;
            return gloss;
        }

        Material BuildDeskCopy(DeskMatJob job)
        {
            var m = job.original;
            if (m == null) return null;
            bool simple = job.simple;
            float metallic = job.metallic;
            var copy = new Material(m) { name = m.name + " (desk finish)", hideFlags = HideFlags.DontSave };
            if (simple && job.metal)
            {
                // Simple Lit ignores metallic: the steel needs the Lit shader to read as steel.
                if (litShader == null) litShader = Shader.Find("Universal Render Pipeline/Lit");
                if (litShader == null) { Destroy(copy); return null; }
                copy.shader = litShader;
                simple = false;
                metallic = Mathf.Max(metallic, .6f);
                copy.SetFloat("_WorkflowMode", 1f);
                copy.SetFloat("_Metallic", metallic);
                copy.SetFloat("_Smoothness", Mathf.Clamp(job.smooth, .38f, .58f));
            }
            if (job.tex.baseMap != null) copy.SetTexture("_BaseMap", job.tex.baseMap);
            if (!(m.HasProperty("_BumpMap") && m.GetTexture("_BumpMap") != null) && job.tex.normal != null)
            {
                copy.SetTexture("_BumpMap", job.tex.normal);
                copy.EnableKeyword("_NORMALMAP");
                if (!simple) copy.SetFloat("_BumpScale", 1f);
            }
            // Lit without a gloss map: worn and dirty areas (darker in the colour map) go rougher.
            if (!simple && copy.HasProperty("_MetallicGlossMap") && copy.GetTexture("_MetallicGlossMap") == null)
            {
                var gloss = GlossFor(job.tex, metallic);
                if (gloss != null)
                {
                    copy.SetTexture("_MetallicGlossMap", gloss);
                    copy.EnableKeyword("_METALLICSPECGLOSSMAP");
                    copy.SetFloat("_Smoothness", Mathf.Clamp(copy.GetFloat("_Smoothness") * 1.6f, .3f, .8f));
                }
            }
            return copy;
        }

        // ---- pixel work (worker thread: no Unity API) -----------------------------------------------------------

        static byte[] NormalBytes(float[] height, int w, int h, float strength)
        {
            var blurred = BoxBlur(height, w, h);
            var rgb = new byte[w * h * 3];
            float s = strength * Math.Max(w, h) / 512f;
            for (int y = 0; y < h; y++)
            {
                int row = y * w, up = (y + 1 == h ? 0 : y + 1) * w, down = (y == 0 ? h - 1 : y - 1) * w;
                for (int x = 0; x < w; x++)
                {
                    int right = x + 1 == w ? 0 : x + 1, left = x == 0 ? w - 1 : x - 1;
                    float nx = -(blurred[row + right] - blurred[row + left]) * s;
                    float ny = -(blurred[up + x] - blurred[down + x]) * s;
                    float inv = 1f / (float)Math.Sqrt(nx * nx + ny * ny + 1f);
                    int o = (row + x) * 3;
                    rgb[o] = (byte)(nx * inv * 127.5f + 127.5f);
                    rgb[o + 1] = (byte)(ny * inv * 127.5f + 127.5f);
                    rgb[o + 2] = (byte)(inv * 127.5f + 127.5f);
                }
            }
            return rgb;
        }

        // Luminance box-downsampled to the gloss size, stretched to its own range: dark (worn, dirty) is rough.
        static byte[] GlossBytes(float[] lum, int w, int h, int gw, int gh)
        {
            var small = new float[gw * gh];
            float lo = float.MaxValue, hi = float.MinValue;
            for (int y = 0; y < gh; y++)
            for (int x = 0; x < gw; x++)
            {
                int x0 = x * w / gw, x1 = Math.Max(x0 + 1, (x + 1) * w / gw), y0 = y * h / gh, y1 = Math.Max(y0 + 1, (y + 1) * h / gh);
                float sum = 0f;
                for (int yy = y0; yy < y1; yy++) for (int xx = x0; xx < x1; xx++) sum += lum[yy * w + xx];
                float v = sum / ((x1 - x0) * (y1 - y0));
                small[y * gw + x] = v;
                if (v < lo) lo = v;
                if (v > hi) hi = v;
            }
            float span = Math.Max(hi - lo, .001f);
            var bytes = new byte[small.Length];
            for (int i = 0; i < small.Length; i++) bytes[i] = (byte)((.3f + .7f * (small[i] - lo) / span) * 255f);
            return bytes;
        }

        static float[] BoxBlur(float[] src, int w, int h)
        {
            var tmp = new float[src.Length];
            var dst = new float[src.Length];
            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                for (int x = 0; x < w; x++)
                    tmp[row + x] = (src[row + (x == 0 ? w - 1 : x - 1)] + src[row + x] + src[row + (x + 1 == w ? 0 : x + 1)]) * (1f / 3f);
            }
            for (int y = 0; y < h; y++)
            {
                int row = y * w, up = (y + 1 == h ? 0 : y + 1) * w, down = (y == 0 ? h - 1 : y - 1) * w;
                for (int x = 0; x < w; x++) dst[row + x] = (tmp[down + x] + tmp[row + x] + tmp[up + x]) * (1f / 3f);
            }
            return dst;
        }

        static float[] SmudgePattern(int n)
        {
            var v = new float[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (float)x / n, w = (float)y / n;
                float f = .55f * ValueNoise(u, w, 4, 11) + .3f * ValueNoise(u, w, 16, 37) + .15f * ValueNoise(u, w, 64, 71);
                v[y * n + x] = .72f + .28f * f;
            }
            return v;
        }

        static float[] BrushedPattern(int n)
        {
            var rng = new System.Random(5);
            var rows = new float[n];
            for (int y = 0; y < n; y++) rows[y] = (float)rng.NextDouble();
            var v = new float[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (float)x / n, w = (float)y / n;
                // Long streaks along U, broken up by a slow smudge.
                float streak = .6f * rows[y] + .4f * rows[(y + 1) % n] * ValueNoise(u, w, 2, 5);
                v[y * n + x] = .76f + .24f * (.65f * streak + .35f * ValueNoise(u, w, 6, 19));
            }
            return v;
        }

        // ---- block compression (worker thread) ------------------------------------------------------------------
        // Full mip chain, each level box-filtered from the one above, encoded as BC1 colour blocks (channels = 3) or as
        // BC3 alpha blocks only (channels = 1, alphaOnly). Levels below 4x4 still take one block, as the GPU expects.

        static byte[] EncodeChain(byte[] level, int w, int h, int channels, bool alphaOnly)
        {
            var output = new List<byte>(w * h);
            while (true)
            {
                int bw = (w + 3) / 4, bh = (h + 3) / 4;
                for (int by = 0; by < bh; by++)
                for (int bx = 0; bx < bw; bx++)
                {
                    if (alphaOnly) AlphaBlock(level, w, h, bx * 4, by * 4, output);
                    else ColourBlock(level, w, h, bx * 4, by * 4, output);
                }
                if (w == 1 && h == 1) break;
                int nw = Math.Max(1, w / 2), nh = Math.Max(1, h / 2);
                var next = new byte[nw * nh * channels];
                for (int y = 0; y < nh; y++)
                for (int x = 0; x < nw; x++)
                {
                    int x0 = Math.Min(x * 2, w - 1), x1 = Math.Min(x * 2 + 1, w - 1), y0 = Math.Min(y * 2, h - 1), y1 = Math.Min(y * 2 + 1, h - 1);
                    for (int c = 0; c < channels; c++)
                        next[(y * nw + x) * channels + c] = (byte)((level[(y0 * w + x0) * channels + c] + level[(y0 * w + x1) * channels + c] +
                                                                     level[(y1 * w + x0) * channels + c] + level[(y1 * w + x1) * channels + c] + 2) >> 2);
                }
                level = next; w = nw; h = nh;
            }
            return output.ToArray();
        }

        static void ColourBlock(byte[] rgb, int w, int h, int ox, int oy, List<byte> output)
        {
            var px = new int[48];
            int[] lo = { 255, 255, 255 }, hi = { 0, 0, 0 };
            float mr = 0, mg = 0, mb = 0;
            for (int i = 0; i < 16; i++)
            {
                int x = Math.Min(ox + (i & 3), w - 1), y = Math.Min(oy + (i >> 2), h - 1), o = (y * w + x) * 3;
                for (int c = 0; c < 3; c++)
                {
                    int v = px[i * 3 + c] = rgb[o + c];
                    if (v < lo[c]) lo[c] = v;
                    if (v > hi[c]) hi[c] = v;
                }
                mr += px[i * 3]; mg += px[i * 3 + 1]; mb += px[i * 3 + 2];
            }
            mr /= 16; mg /= 16; mb /= 16;
            float crg = 0, crb = 0;
            for (int i = 0; i < 16; i++) { crg += (px[i * 3] - mr) * (px[i * 3 + 1] - mg); crb += (px[i * 3] - mr) * (px[i * 3 + 2] - mb); }
            // The box diagonal that follows the colours: flip G or B when they fall as R rises.
            int[] e0 = { hi[0], crg < 0 ? lo[1] : hi[1], crb < 0 ? lo[2] : hi[2] };
            int[] e1 = { lo[0], crg < 0 ? hi[1] : lo[1], crb < 0 ? hi[2] : lo[2] };
            for (int c = 0; c < 3; c++)
            {
                int inset = (e0[c] - e1[c]) / 16;
                e0[c] -= inset; e1[c] += inset;
            }
            int c0 = To565(e0), c1 = To565(e1);
            if (c0 < c1) { int t = c0; c0 = c1; c1 = t; }
            uint indices = 0;
            if (c0 != c1)
            {
                var pal = new int[12];
                From565(c0, pal, 0); From565(c1, pal, 3);
                for (int c = 0; c < 3; c++) { pal[6 + c] = (2 * pal[c] + pal[3 + c]) / 3; pal[9 + c] = (pal[c] + 2 * pal[3 + c]) / 3; }
                for (int i = 0; i < 16; i++)
                {
                    int best = 0, bestD = int.MaxValue;
                    for (int k = 0; k < 4; k++)
                    {
                        int dr = px[i * 3] - pal[k * 3], dg = px[i * 3 + 1] - pal[k * 3 + 1], db = px[i * 3 + 2] - pal[k * 3 + 2];
                        int d = dr * dr + dg * dg + db * db;
                        if (d < bestD) { bestD = d; best = k; }
                    }
                    indices |= (uint)best << (i * 2);
                }
            }
            output.Add((byte)c0); output.Add((byte)(c0 >> 8));
            output.Add((byte)c1); output.Add((byte)(c1 >> 8));
            output.Add((byte)indices); output.Add((byte)(indices >> 8)); output.Add((byte)(indices >> 16)); output.Add((byte)(indices >> 24));
        }

        static int To565(int[] c) => ((c[0] * 31 + 127) / 255 << 11) | ((c[1] * 63 + 127) / 255 << 5) | ((c[2] * 31 + 127) / 255);

        static void From565(int c, int[] into, int at)
        {
            int r = (c >> 11) & 31, g = (c >> 5) & 63, b = c & 31;
            into[at] = (r << 3) | (r >> 2); into[at + 1] = (g << 2) | (g >> 4); into[at + 2] = (b << 3) | (b >> 2);
        }

        static void AlphaBlock(byte[] a, int w, int h, int ox, int oy, List<byte> output)
        {
            var v = new int[16];
            int lo = 255, hi = 0;
            for (int i = 0; i < 16; i++)
            {
                int x = Math.Min(ox + (i & 3), w - 1), y = Math.Min(oy + (i >> 2), h - 1);
                v[i] = a[y * w + x];
                if (v[i] < lo) lo = v[i];
                if (v[i] > hi) hi = v[i];
            }
            ulong bits = 0;
            if (hi != lo)
            {
                var pal = new int[8];
                pal[0] = hi; pal[1] = lo;
                for (int k = 2; k < 8; k++) pal[k] = ((8 - k) * hi + (k - 1) * lo) / 7;
                for (int i = 0; i < 16; i++)
                {
                    int best = 0, bestD = int.MaxValue;
                    for (int k = 0; k < 8; k++) { int d = Math.Abs(v[i] - pal[k]); if (d < bestD) { bestD = d; best = k; } }
                    bits |= (ulong)best << (i * 3);
                }
            }
            output.Add((byte)hi); output.Add((byte)lo);
            for (int k = 0; k < 6; k++) output.Add((byte)(bits >> (k * 8)));
        }

        // Smooth value noise on a lattice that wraps at the tile edge, so the pattern repeats without a seam.
        static float ValueNoise(float u, float v, int cells, int seed)
        {
            float x = u * cells, y = v * cells;
            int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            float Corner(int cx, int cy)
            {
                cx = ((cx % cells) + cells) % cells; cy = ((cy % cells) + cells) % cells;
                uint hsh = (uint)(cx * 73856093 ^ cy * 19349663 ^ seed * 83492791);
                hsh ^= hsh >> 13; hsh *= 0x5bd1e995; hsh ^= hsh >> 15;
                return (hsh & 0xffff) / 65535f;
            }
            float a = Corner(x0, y0), b = Corner(x0 + 1, y0), c = Corner(x0, y0 + 1), d = Corner(x0 + 1, y0 + 1);
            float top = a + (b - a) * fx, bottom = c + (d - c) * fx;
            return top + (bottom - top) * fy;
        }
    }
}
