using System.Collections.Generic;
using UnityEngine;

namespace BorderRepair.RepairTraces.Editor
{
    /// <summary>
    /// 痕迹印章烘焙器：把 RepairTraceItem 里摆在 3D 空间的印章，烘焙成物品 uv 图集上的几张遮罩。
    ///
    /// 做法（一步一步）：
    /// 1. 光栅化：把用这个材质的每个三角形"摊"到 uv 图上，记下每个像素在 3D 里的位置、朝向、属于哪个零件。
    /// 2. 印章：每个像素去问每个印章"我在不在你的盒子里、是不是朝着你"，在的话就读印章 2D 图案的值。
    /// 3. 使用痕迹：掉漆用"离 uv 岛边缘多近"（uv 接缝通常就是模型的硬边）；积灰用原物件的 AO 贴图。
    /// 4. 扩边：图案往 uv 岛外面多涂几圈，防止贴图过滤时边上露出黑线。
    /// </summary>
    public static class TraceStampBaker
    {
        public struct Target
        {
            public Renderer renderer;
            public int materialIndex;
        }

        public class Result
        {
            public int size;
            public Color32[] trace, age;
            public Color[] patch, coat;
            /// <summary>每个 Target（按顺序）上出现了哪些"要发现"的故障编号（R 痕迹 / B 可擦层）。</summary>
            public List<HashSet<int>> idsOnTarget = new List<HashSet<int>>();
        }

        class Prepared
        {
            public TraceFaultSpec fault;
            public TraceStampSpec spec;
            public TraceCanvas canvas;
            public Vector3 center, n, up, right;
        }

        /// <param name="edgePixels">掉漆 / 金边算"边"的宽度（像素）。默认 3；金继式零件要更宽的边</param>
        public static Result Bake(Transform root, List<Target> targets, RepairTraceItem item, int size, Texture occlusion, int edgePixels = 3)
        {
            int count = size * size;
            var pos = new Vector3[count];
            var nrm = new Vector3[count];
            var owner = new int[count];
            for (int i = 0; i < count; i++) owner[i] = -1;

            // ---------- 1. 光栅化 ----------
            for (int t = 0; t < targets.Count; t++)
            {
                var r = targets[t].renderer;
                var mesh = r.GetComponent<MeshFilter>().sharedMesh;
                var v = mesh.vertices; var nn = mesh.normals; var uv = mesh.uv;
                var tris = mesh.GetTriangles(targets[t].materialIndex);
                var toRoot = root.worldToLocalMatrix * r.transform.localToWorldMatrix;
                for (int k = 0; k < tris.Length; k += 3)
                {
                    int ia = tris[k], ib = tris[k + 1], ic = tris[k + 2];
                    Vector2 a = uv[ia] * size, b = uv[ib] * size, c = uv[ic] * size;
                    float d = (b.y - c.y) * (a.x - c.x) + (c.x - b.x) * (a.y - c.y);
                    if (Mathf.Abs(d) < 1e-9f) continue;
                    int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)))), x1 = Mathf.Min(size - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))));
                    int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y)))), y1 = Mathf.Min(size - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))));
                    Vector3 pa = toRoot.MultiplyPoint3x4(v[ia]), pb = toRoot.MultiplyPoint3x4(v[ib]), pc = toRoot.MultiplyPoint3x4(v[ic]);
                    Vector3 na = toRoot.MultiplyVector(nn[ia]), nb = toRoot.MultiplyVector(nn[ib]), nc = toRoot.MultiplyVector(nn[ic]);
                    for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float px = x + 0.5f, py = y + 0.5f;
                        float w0 = ((b.y - c.y) * (px - c.x) + (c.x - b.x) * (py - c.y)) / d;
                        float w1 = ((c.y - a.y) * (px - c.x) + (a.x - c.x) * (py - c.y)) / d;
                        float w2 = 1f - w0 - w1;
                        if (w0 < 0f || w1 < 0f || w2 < 0f) continue;
                        int i = y * size + x;
                        pos[i] = pa * w0 + pb * w1 + pc * w2;
                        nrm[i] = (na * w0 + nb * w1 + nc * w2).normalized;
                        owner[i] = t;
                    }
                }
            }

            // ---------- 2. 准备印章 ----------
            var stamps = new List<Prepared>();
            foreach (var f in item.faults)
            foreach (var s in f.stamps)
            {
                var p = new Prepared { fault = f, spec = s, center = s.center };
                p.n = s.surfaceNormal.sqrMagnitude > 0 ? s.surfaceNormal.normalized : Vector3.back;
                var up = s.up - p.n * Vector3.Dot(s.up, p.n);
                p.up = up.sqrMagnitude > 1e-6f ? up.normalized : Vector3.Cross(p.n, Vector3.right).normalized;
                // 站在表面外面、看着它时的"右"
                p.right = Vector3.Cross(p.n, p.up).normalized;
                if (s.shape != StampShape.Volume) p.canvas = Draw(s);
                stamps.Add(p);
            }

            // ---------- 3. 逐像素印上去 ----------
            var res = new Result { size = size, trace = new Color32[count], age = new Color32[count], patch = new Color[count], coat = new Color[count] };
            for (int t = 0; t < targets.Count; t++) res.idsOnTarget.Add(new HashSet<int>());
            var tr = new float[count]; var tb = new float[count]; var ta = new float[count]; var ids = new byte[count];
            var ar = new float[count]; var ag = new float[count]; var ab = new float[count]; var aa = new float[count];
            var names = new string[targets.Count];
            for (int t = 0; t < targets.Count; t++) names[t] = targets[t].renderer.name;

            float[] aoValues = ReadAo(occlusion, size);

            for (int i = 0; i < count; i++)
            {
                int o = owner[i];
                if (o < 0) continue;
                // 使用痕迹的底子：uv 岛边缘 = 凸边（会掉漆），AO 暗的地方 = 凹处（会积灰）
                ar[i] = IslandEdge(owner, size, i, edgePixels) * (edgePixels > 3 ? 1f : 0.55f);
                if (aoValues != null) ag[i] = (1f - aoValues[i]) * 0.85f;

                foreach (var p in stamps)
                {
                    if (!string.IsNullOrEmpty(p.spec.onlyPart) && names[o] != p.spec.onlyPart) continue;
                    float v = Evaluate(p, pos[i], nrm[i]);
                    if (v <= 0.001f) continue;
                    v *= p.spec.strength;
                    bool writeId = false;
                    switch (p.spec.layer)
                    {
                        case StampLayer.Trace: tr[i] = Mathf.Max(tr[i], v); writeId = true; break;
                        case StampLayer.Crust: tb[i] = Mathf.Max(tb[i], v); writeId = true; break;
                        case StampLayer.Engrave: ta[i] = Mathf.Max(ta[i], v); writeId = true; break;
                        case StampLayer.Patch: res.patch[i] = Over(res.patch[i], p.spec.color, v); writeId = true; break;
                        case StampLayer.Coat: res.coat[i] = Over(res.coat[i], p.spec.color, v); writeId = true; break;
                        case StampLayer.Convex: ar[i] = Mathf.Max(ar[i], v); break;
                        case StampLayer.GripLeft: ab[i] = Mathf.Max(ab[i], v); break;
                        case StampLayer.GripRight: aa[i] = Mathf.Max(aa[i], v); break;
                    }
                    // 一个像素只属于一个故障：后面的印章盖掉前面的编号
                    if (writeId && v > 0.2f) ids[i] = (byte)Mathf.Clamp(p.fault.id, 1, 255);
                }
                if (ids[i] != 0 && (tr[i] > 0.05f || tb[i] > 0.05f))
                {
                    var f = item.Find(ids[i]);
                    if (f != null && f.discovery != FaultDiscovery.None) res.idsOnTarget[o].Add(ids[i]);
                }
            }

            for (int i = 0; i < count; i++)
            {
                res.trace[i] = new Color32(B(tr[i]), ids[i], B(tb[i]), B(ta[i]));
                res.age[i] = new Color32(B(ar[i]), B(ag[i]), B(ab[i]), B(aa[i]));
            }

            // ---------- 4. 扩边 ----------
            var covered = new bool[count];
            for (int i = 0; i < count; i++) covered[i] = owner[i] >= 0;
            Dilate(size, covered, res, 6);
            return res;
        }

        static byte B(float v) => (byte)Mathf.RoundToInt(Mathf.Clamp01(v) * 255f);

        static Color Over(Color dst, Color c, float v)
        {
            var rgb = Color.Lerp(dst, c, v);
            return new Color(rgb.r, rgb.g, rgb.b, Mathf.Max(dst.a, v));
        }

        /// <summary>一个像素点在印章里取多少值：投影印章看盒子 + 朝向；立体印章看 3D 距离。</summary>
        static float Evaluate(Prepared p, Vector3 position, Vector3 normal)
        {
            var s = p.spec;
            Vector3 d = position - p.center;
            if (s.shape == StampShape.Volume)
            {
                var q = new Vector3(Vector3.Dot(d, p.right) / (s.size.x * 0.5f), Vector3.Dot(d, p.up) / (s.size.y * 0.5f),
                                    Vector3.Dot(d, p.n) / (s.size.z * 0.5f));
                float r = q.magnitude;
                float noise = 0.65f + 0.6f * TraceCanvas.Fbm(position.x * 400f + s.seed, position.y * 400f + position.z * 300f, 3);
                return Mathf.Clamp01((1f - r) * 1.8f) * noise;
            }
            float z = Vector3.Dot(d, p.n) / Mathf.Max(s.size.z, 1e-5f);
            if (Mathf.Abs(z) > 0.5f) return 0f;
            // 表面要朝着印章（背面、侧面不印）
            if (Vector3.Dot(normal, p.n) < 0.35f) return 0f;
            float u = Vector3.Dot(d, p.right) / s.size.x + 0.5f;
            float v = Vector3.Dot(d, p.up) / s.size.y + 0.5f;
            if (u < 0f || u > 1f || v < 0f || v > 1f) return 0f;
            float depthFade = 1f - Mathf.Clamp01((Mathf.Abs(z) - 0.3f) / 0.2f);
            return p.canvas.Sample(u, v) * depthFade;
        }

        /// <summary>把印章的 2D 图案画出来。</summary>
        public static TraceCanvas Draw(TraceStampSpec s)
        {
            var c = TraceCanvas.ForSize(s.size.x, s.size.y);
            float px = Mathf.Max(c.W, c.H) * Mathf.Max(s.width, 0.005f);   // 线宽（像素）
            switch (s.shape)
            {
                case StampShape.Fill: c.Fill(Mathf.Max(2f, px), 0.25f, s.seed); break;
                case StampShape.Frame: c.Frame(Mathf.Max(2f, px)); break;
                case StampShape.Ring:
                    float r = Mathf.Min(c.W, c.H) * 0.5f - px;
                    c.Ring(c.W * 0.5f, c.H * 0.5f, r * 0.82f, px, 1f, 0.5f, s.seed);
                    break;
                case StampShape.Scratches: c.Scratches(s.count, px, s.seed); break;
                case StampShape.RadialScratches: c.RadialScratches(s.count, px, s.seed); break;
                case StampShape.Dots: c.Dots(s.count, px, s.seed); break;
                case StampShape.Line: c.Line(px, s.seed); break;
                case StampShape.Crack: c.Crack(px, s.seed); break;
                case StampShape.Text: c.Text(s.text, s.seed, s.jitter); break;
                case StampShape.Blob: c.Blob(s.seed); break;
            }
            return c;
        }

        /// <summary>离 uv 岛边缘（没被任何三角形盖到的像素）多近：边上 = 1，r 像素外 = 0。</summary>
        static float IslandEdge(int[] owner, int size, int i, int r)
        {
            int x = i % size, y = i / size;
            float best = r + 1f;
            for (int dy = -r; dy <= r; dy++)
            for (int dx = -r; dx <= r; dx++)
            {
                int xx = x + dx, yy = y + dy;
                bool outside = xx < 0 || yy < 0 || xx >= size || yy >= size || owner[yy * size + xx] < 0;
                if (outside) best = Mathf.Min(best, Mathf.Sqrt(dx * dx + dy * dy));
            }
            return Mathf.Clamp01(1f - (best - 1f) / r);
        }

        /// <summary>读原物件的 AO 贴图（不可读的贴图先画到 RenderTexture 再读回来）。</summary>
        static float[] ReadAo(Texture tex, int size)
        {
            if (tex == null) return null;
            var rt = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Graphics.Blit(tex, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
            t.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            t.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            var px = t.GetPixels();
            Object.DestroyImmediate(t);
            var ao = new float[size * size];
            for (int i = 0; i < ao.Length; i++) ao[i] = px[i].g;
            return ao;
        }

        /// <summary>扩边：没被盖到的像素，用旁边盖到的像素的值填上，一圈一圈往外扩。</summary>
        static void Dilate(int size, bool[] covered, Result res, int passes)
        {
            var next = new List<int>();
            for (int pass = 0; pass < passes; pass++)
            {
                next.Clear();
                for (int i = 0; i < covered.Length; i++)
                {
                    if (covered[i]) continue;
                    int x = i % size, y = i / size;
                    for (int k = 0; k < 4; k++)
                    {
                        int xx = x + (k == 0 ? 1 : k == 1 ? -1 : 0), yy = y + (k == 2 ? 1 : k == 3 ? -1 : 0);
                        if (xx < 0 || yy < 0 || xx >= size || yy >= size) continue;
                        int j = yy * size + xx;
                        if (!covered[j]) continue;
                        res.trace[i] = res.trace[j]; res.age[i] = res.age[j]; res.patch[i] = res.patch[j]; res.coat[i] = res.coat[j];
                        next.Add(i);
                        break;
                    }
                }
                foreach (int i in next) covered[i] = true;
            }
        }
    }
}
