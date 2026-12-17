using System;
using System.Collections.Generic;
using UnityEngine;

namespace BorderRepair.RepairTraces
{
    public enum TraceFoundBy
    {
        /// <summary>用扫描灯（白光）照一会儿就算发现（效果 ①）。</summary>
        Scan,
        /// <summary>把盖在上面的锈 / 盐壳 / 涂层擦干净才算发现（效果 ②，比如刻字、假芯片的真编号）。</summary>
        Wipe,
        /// <summary>只有紫外灯照才算发现（进水痕迹、水位线）。</summary>
        UvScan,
    }

    [Serializable]
    public class TraceInfo
    {
        [Tooltip("和痕迹遮罩 G 通道里的编号一样（G = 编号 / 255）")]
        public int id = 1;
        public string label = "痕迹";
        [TextArea] public string story = "";
        public TraceFoundBy foundBy = TraceFoundBy.Scan;
        [Tooltip("Scan：要看多少秒（满亮度）；Wipe：这块痕迹要擦出多少比例")]
        public float threshold = 0.8f;

        [NonSerialized] public float progress;
        [NonSerialized] public bool found;
        [NonSerialized] public float foundAt = -1f;
    }

    /// <summary>
    /// 一件带"修理痕迹"的物品表面（一个渲染器，或者渲染器上的某一个材质）。
    /// 画面用的遮罩和玩法判定用的是同一张 traceMask：Shader 读它来显示，这里读它来判断玩家发现了什么。
    /// 擦除记录有两份：GPU 上的 RenderTexture 给 Shader 显示，CPU 上的小网格给判定用，两边用同一个笔刷公式。
    /// 一个零件有两个材质时（比如后盖外面 / 里面），可以挂两个 TraceSurface，用 materialIndex 区分。
    /// </summary>
    [RequireComponent(typeof(Renderer))]
    public class TraceSurface : MonoBehaviour
    {
        public static readonly int WipeMaskId = Shader.PropertyToID("_WipeMask");

        [Tooltip("痕迹遮罩：R 浓度, G 编号, B 锈厚, A 刻字深度。导入设置要勾 Read/Write，不压缩")]
        public Texture2D traceMask;
        public List<TraceInfo> traces = new List<TraceInfo>();
        [Tooltip("-1 = 整个渲染器；0、1… = 只管第几个材质（子网格）")]
        public int materialIndex = -1;

        [Header("擦除")]
        public int wipeResolution = 512;
        [Tooltip("判定用的 CPU 网格大小")]
        public int gridResolution = 256;
        [Tooltip("笔刷半径（uv，0..1）")]
        public float brushRadius = 0.045f;
        [Tooltip("按住擦 1 秒，笔刷中心加多少")]
        public float brushRate = 1.6f;

        [Header("扫描判定")]
        [Tooltip("痕迹有多大比例被照亮（按浓度加权），就算'看清楚了'，按满速累计时间")]
        [Range(0.05f, 1f)] public float litFractionForFullView = 0.35f;
        [Tooltip("每个痕迹最多取几个采样点")]
        public int samplesPerTrace = 96;
        [Tooltip("被别的东西挡住的点不算（比如后盖还没拆时，里面的痕迹照不到）。需要场景里的零件有碰撞体")]
        public bool occlusionTest = true;

        /// <summary>场景里所有启用的物品，扫描灯每帧逐个检查。</summary>
        public static readonly List<TraceSurface> Active = new List<TraceSurface>();

        public event Action<TraceSurface, TraceInfo> Discovered;

        Renderer rend;
        RenderTexture wipeRT;
        Material brush;
        Color32[] maskPixels;
        int maskW, maskH;

        // CPU 网格：每格的编号、锈厚、已擦量
        byte[] gridId;
        float[] gridRust;
        float[] gridClean;
        readonly Dictionary<int, TraceInfo> byId = new Dictionary<int, TraceInfo>();
        readonly Dictionary<int, List<int>> cellsOfId = new Dictionary<int, List<int>>();
        readonly Dictionary<int, List<TraceSample>> samples = new Dictionary<int, List<TraceSample>>();
        readonly Dictionary<string, float> floats = new Dictionary<string, float>();
        // 每个故障在零件上的大概位置（所有图层都算，包括只有盐壳 / 涂层的）：界面上的标记跟着它
        readonly Dictionary<int, (Vector3 pos, Vector3 normal)> anchors = new Dictionary<int, (Vector3, Vector3)>();
        int triStart, triCount;    // 这个材质用到的三角形范围（判断鼠标点到的是不是我）

        struct TraceSample
        {
            public Vector2 uv;
            public Vector3 localPos;
            public Vector3 localNormal;
            public float weight;    // 痕迹浓度 R
        }

        // 同一张遮罩被很多零件共用（贴图图集），像素只读一次
        static readonly Dictionary<Texture2D, Color32[]> pixelCache = new Dictionary<Texture2D, Color32[]>();

        public RenderTexture WipeTexture => wipeRT;
        public Renderer Renderer => rend;
        /// <summary>有效锈量 = 锈量 × lerp(1 − AgeRust, 1, UseAge)，和 HLSL 的 RT_RustScale 一样（③ 使用时间让锈变多）。</summary>
        public float RustAmount => Prop("_RustAmount", 1f) * Mathf.Lerp(1f - Prop("_AgeRust", 0f), 1f, Prop("_UseAge", 1f));

        /// <summary>这个物品上某个材质参数现在的值（先看实验改过的，再看材质）。</summary>
        public float Prop(string property, float fallback) =>
            floats.TryGetValue(property, out var v) ? v : MaterialFloat(Shader.PropertyToID(property), fallback);

        void Awake()
        {
            rend = GetComponent<Renderer>();
            foreach (var t in traces) byId[t.id] = t;
            ReadMask();
            BuildSamples();
            CreateWipe();
            ApplyBlock();
        }

        void OnDestroy()
        {
            if (wipeRT != null) { wipeRT.Release(); Destroy(wipeRT); }
            if (brush != null) Destroy(brush);
        }

        void OnEnable() { if (!Active.Contains(this)) Active.Add(this); }
        void OnDisable() => Active.Remove(this);

        // ---------------- 遮罩 ----------------

        void ReadMask()
        {
            if (traceMask == null) { Debug.LogWarning($"{name}: 没有指定痕迹遮罩", this); return; }
            if (!traceMask.isReadable) { Debug.LogError($"{name}: 痕迹遮罩 {traceMask.name} 没有勾 Read/Write，玩法判定读不到", this); return; }
            if (!pixelCache.TryGetValue(traceMask, out maskPixels))
                pixelCache[traceMask] = maskPixels = traceMask.GetPixels32();
            maskW = traceMask.width;
            maskH = traceMask.height;

            int n = gridResolution;
            gridId = new byte[n * n];
            gridRust = new float[n * n];
            gridClean = new float[n * n];
            cellsOfId.Clear();
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                var c = MaskAt(new Vector2((x + 0.5f) / n, (y + 0.5f) / n));
                int i = y * n + x;
                gridId[i] = c.g;
                gridRust[i] = c.b / 255f;
                // 只记"要擦"的故障的格子
                if (c.g != 0 && byId.TryGetValue(c.g, out var info) && info.foundBy == TraceFoundBy.Wipe)
                {
                    if (!cellsOfId.TryGetValue(c.g, out var list)) cellsOfId[c.g] = list = new List<int>();
                    list.Add(i);
                }
            }
        }

        /// <summary>取遮罩上最近的一个像素（编号不能插值，所以不用双线性）。</summary>
        public Color32 MaskAt(Vector2 uv)
        {
            if (maskPixels == null) return default;
            int x = Mathf.Clamp((int)(uv.x * maskW), 0, maskW - 1);
            int y = Mathf.Clamp((int)(uv.y * maskH), 0, maskH - 1);
            return maskPixels[y * maskW + x];
        }

        // ---------------- ① 扫描 ----------------

        /// <summary>
        /// 开始时在每个扫描类痕迹上均匀取一些采样点，并算出它们在模型上的位置。
        /// 这样细细的划线也能被公平判定（以前用射线，细线常常从射线之间漏掉）。
        /// 遮罩是很多零件共用的图集：落不到这个零件（这个材质）上的像素会被自动跳过。
        /// </summary>
        void BuildSamples()
        {
            samples.Clear();
            if (maskPixels == null) return;
            var mf = GetComponent<MeshFilter>();
            var mesh = mf != null ? mf.sharedMesh : null;
            if (mesh == null) { Debug.LogError($"{name}: 扫描判定需要 MeshFilter", this); return; }
            Vector3[] verts; Vector3[] normals; Vector2[] uvs; int[] tris;
            try
            {
                verts = mesh.vertices; normals = mesh.normals; uvs = mesh.uv;
                tris = materialIndex >= 0 && materialIndex < mesh.subMeshCount ? mesh.GetTriangles(materialIndex) : mesh.triangles;
            }
            catch (Exception e) { Debug.LogError($"{name}: 读不到网格（模型导入设置要勾 Read/Write）：{e.Message}", this); return; }
            if (uvs == null || uvs.Length != verts.Length) { Debug.LogError($"{name}: 网格没有 uv", this); return; }
            if (materialIndex >= 0 && materialIndex < mesh.subMeshCount)
            {
                var sm = mesh.GetSubMesh(materialIndex);
                triStart = sm.indexStart / 3; triCount = sm.indexCount / 3;
            }
            else { triStart = 0; triCount = tris.Length / 3; }

            var pixelsOf = new Dictionary<int, List<int>>();
            var anyOf = new Dictionary<int, List<int>>();
            for (int i = 0; i < maskPixels.Length; i++)
            {
                var c = maskPixels[i];
                if (c.g != 0 && byId.ContainsKey(c.g))
                {
                    if (!anyOf.TryGetValue(c.g, out var all)) anyOf[c.g] = all = new List<int>();
                    all.Add(i);
                }
                if (c.g == 0 || c.r == 0 || !byId.TryGetValue(c.g, out var info) || info.foundBy == TraceFoundBy.Wipe) continue;
                if (!pixelsOf.TryGetValue(c.g, out var list)) pixelsOf[c.g] = list = new List<int>();
                list.Add(i);
            }
            foreach (var kv in pixelsOf)
            {
                var list = new List<TraceSample>();
                // 先找出真的落在这个零件上的像素，再均匀抽样
                var onMesh = new List<TraceSample>();
                int stride0 = Mathf.Max(1, kv.Value.Count / 4000);
                for (int k = 0; k < kv.Value.Count; k += stride0)
                {
                    int i = kv.Value[k];
                    var uv = new Vector2((i % maskW + 0.5f) / maskW, (i / maskW + 0.5f) / maskH);
                    if (!UvToLocal(uv, verts, normals, uvs, tris, out var pos, out var nrm)) continue;
                    onMesh.Add(new TraceSample { uv = uv, localPos = pos, localNormal = nrm, weight = maskPixels[i].r / 255f });
                }
                int stride = Mathf.Max(1, onMesh.Count / Mathf.Max(1, samplesPerTrace));
                for (int k = 0; k < onMesh.Count; k += stride) list.Add(onMesh[k]);
                if (list.Count > 0) samples[kv.Key] = list;
            }
            anchors.Clear();
            foreach (var kv in anyOf)
            {
                Vector3 sum = Vector3.zero, nsum = Vector3.zero; int n = 0;
                int stride = Mathf.Max(1, kv.Value.Count / 240);
                for (int k = 0; k < kv.Value.Count; k += stride)
                {
                    int i = kv.Value[k];
                    var uv = new Vector2((i % maskW + 0.5f) / maskW, (i / maskW + 0.5f) / maskH);
                    if (!UvToLocal(uv, verts, normals, uvs, tris, out var pos, out var nrm)) continue;
                    sum += pos; nsum += nrm; n++;
                }
                if (n > 0) anchors[kv.Key] = (sum / n, nsum.normalized);
            }
        }

        /// <summary>uv → 模型上的位置：找到 uv 落在哪个三角形里，用重心坐标插值。</summary>
        static bool UvToLocal(Vector2 uv, Vector3[] v, Vector3[] n, Vector2[] t, int[] tri, out Vector3 pos, out Vector3 normal)
        {
            for (int i = 0; i < tri.Length; i += 3)
            {
                Vector2 a = t[tri[i]], b = t[tri[i + 1]], c = t[tri[i + 2]];
                if (uv.x < Mathf.Min(a.x, Mathf.Min(b.x, c.x)) || uv.x > Mathf.Max(a.x, Mathf.Max(b.x, c.x)) ||
                    uv.y < Mathf.Min(a.y, Mathf.Min(b.y, c.y)) || uv.y > Mathf.Max(a.y, Mathf.Max(b.y, c.y))) continue;
                float d = (b.y - c.y) * (a.x - c.x) + (c.x - b.x) * (a.y - c.y);
                if (Mathf.Abs(d) < 1e-12f) continue;
                float w0 = ((b.y - c.y) * (uv.x - c.x) + (c.x - b.x) * (uv.y - c.y)) / d;
                float w1 = ((c.y - a.y) * (uv.x - c.x) + (a.x - c.x) * (uv.y - c.y)) / d;
                float w2 = 1f - w0 - w1;
                if (w0 < -1e-4f || w1 < -1e-4f || w2 < -1e-4f) continue;
                pos = v[tri[i]] * w0 + v[tri[i + 1]] * w1 + v[tri[i + 2]] * w2;
                normal = n != null && n.Length == v.Length
                    ? (n[tri[i]] * w0 + n[tri[i + 1]] * w1 + n[tri[i + 2]] * w2).normalized
                    : Vector3.Cross(v[tri[i + 1]] - v[tri[i]], v[tri[i + 2]] - v[tri[i]]).normalized;
                return true;
            }
            pos = normal = Vector3.zero;
            return false;
        }

        /// <summary>
        /// 扫描灯每帧调用一次：算每个痕迹现在有多大比例被照亮。
        /// 每个采样点 = 照亮量（和 Shader 同一个公式）× 痕迹浓度 × 强度 × 故障开关 × 灯的模式 × (1 − 锈)，背对灯的不算。
        /// </summary>
        public void Scan(TraceScan scan, float deltaTime)
        {
            if (!scan.on || !isActiveAndEnabled) return;
            float strength = MaterialStrength();
            if (strength <= 0f) return;
            var tr = transform;
            foreach (var kv in samples)
            {
                if (!byId.TryGetValue(kv.Key, out var info) || info.found) continue;
                float gain = TraceFaults.Gain(kv.Key);
                float mode = scan.ModeFactor(TraceFaults.UvOnly(kv.Key));
                // 白光下的"扫描类"和紫外灯下的"紫外类"分开：紫外类痕迹只在紫外灯下累计
                if (info.foundBy == TraceFoundBy.UvScan && !scan.uv) continue;
                if (gain <= 0f || mode <= 0f) continue;
                float lit = 0f, total = 0f;
                foreach (var sp in kv.Value)
                {
                    total += sp.weight;
                    Vector3 p = tr.TransformPoint(sp.localPos);
                    if (Vector3.Dot(tr.TransformDirection(sp.localNormal), scan.position - p) <= 0f) continue;
                    float r = scan.Reveal(p);
                    if (r <= 0f) continue;
                    if (occlusionTest)
                    {
                        // 从灯射一条线到这个点：半路先打到别的东西，就是被挡住了
                        Vector3 to = p - scan.position;
                        float dist = to.magnitude;
                        if (dist > 0.003f && Physics.Raycast(scan.position, to / dist, dist - 0.0025f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    }
                    lit += r * sp.weight * (1f - RustLeftAt(sp.uv));
                }
                if (total <= 0f) continue;
                float rate = Mathf.Clamp01(lit / total * strength * gain * mode / litFractionForFullView);
                info.progress += rate * deltaTime;
                if (info.progress >= info.threshold) MarkFound(info);
            }
        }

        /// <summary>这个 uv 上锈还剩多少 (0..1)，= HLSL 的 RT_RustLeft（含故障开关）。</summary>
        public float RustLeftAt(Vector2 uv)
        {
            if (gridClean == null) return 0f;
            int n = gridResolution;
            int i = Mathf.Clamp((int)(uv.y * n), 0, n - 1) * n + Mathf.Clamp((int)(uv.x * n), 0, n - 1);
            float soft = Prop("_DissolveSoftness", 0.06f);
            return TraceScan.SmoothStep(0f, Mathf.Max(soft, 1e-4f), gridRust[i] * TraceFaults.Gain(gridId[i]) * RustAmount - gridClean[i]);
        }

        /// <summary>测试和工具用：某个痕迹采样点的平均位置和朝向（世界坐标）。没有就返回 false。</summary>
        public bool TraceCenter(int id, out Vector3 position, out Vector3 normal)
        {
            position = normal = Vector3.zero;
            if (!samples.TryGetValue(id, out var list) || list.Count == 0)
            {
                // 要擦的故障没有扫描采样点：用锚点
                if (!anchors.TryGetValue(id, out var a)) return false;
                position = transform.TransformPoint(a.pos);
                normal = transform.TransformDirection(a.normal).normalized;
                return true;
            }
            foreach (var sp in list) { position += sp.localPos; normal += sp.localNormal; }
            position = transform.TransformPoint(position / list.Count);
            normal = transform.TransformDirection(normal.normalized).normalized;
            return true;
        }

        /// <summary>某个"要擦"的故障在 CPU 网格上的格子中心 uv（测试和自动演示用）。</summary>
        public List<Vector2> WipeCellsOf(int id)
        {
            var result = new List<Vector2>();
            if (!cellsOfId.TryGetValue(id, out var list)) return result;
            int n = gridResolution;
            foreach (int i in list) result.Add(new Vector2((i % n + 0.5f) / n, (i / n + 0.5f) / n));
            return result;
        }

        public bool HasTrace(int id) => byId.ContainsKey(id);

        float MaterialStrength() => Prop("_TraceStrength", 1f);

        float MaterialFloat(int id, float fallback)
        {
            if (rend == null) return fallback;
            var mats = rend.sharedMaterials;
            var m = mats.Length == 0 ? null : mats[Mathf.Clamp(materialIndex, 0, mats.Length - 1)];
            return m != null && m.HasFloat(id) ? m.GetFloat(id) : fallback;
        }

        // ---------------- ② 擦除 ----------------

        void CreateWipe()
        {
            wipeRT = new RenderTexture(wipeResolution, wipeResolution, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
            {
                name = name + " WipeMask",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                useMipMap = false,
            };
            wipeRT.Create();
            ClearWipe();
            var shader = Shader.Find("Hidden/RepairTraces/WipeBrush");
            if (shader == null) Debug.LogError("找不到 Hidden/RepairTraces/WipeBrush 着色器", this);
            else brush = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }

        void ClearWipe()
        {
            var prev = RenderTexture.active;
            RenderTexture.active = wipeRT;
            GL.Clear(false, true, Color.clear);
            RenderTexture.active = prev;
            if (gridClean != null) Array.Clear(gridClean, 0, gridClean.Length);
        }

        /// <summary>笔刷衰减，和 RepairTracesWipeBrush.shader 一样：中心 1，边缘 0，二次方。</summary>
        public static float BrushFalloff(float distance, float radius)
        {
            float f = Mathf.Clamp01(1f - distance / radius);
            return f * f;
        }

        /// <summary>鼠标射线打到的三角形是不是这个 TraceSurface 管的（一个零件挂了两个 TraceSurface 时用）。</summary>
        public bool Owns(int triangleIndex) => triCount == 0 || (triangleIndex >= triStart && triangleIndex < triStart + triCount);

        /// <summary>在 uv 处擦一下。amount = 笔刷中心这一下加多少（一般是 brushRate * deltaTime）。</summary>
        public void Wipe(Vector2 uv, float amount)
        {
            if (wipeRT == null || brush == null) return;
            brush.SetVector("_Brush", new Vector4(uv.x, uv.y, brushRadius, amount));
            Graphics.Blit(null, wipeRT, brush);
            WipeGrid(uv, amount);
            CheckWipeTraces();
        }

        void WipeGrid(Vector2 uv, float amount)
        {
            if (gridClean == null) return;
            int n = gridResolution;
            int x0 = Mathf.Max(0, (int)((uv.x - brushRadius) * n)), x1 = Mathf.Min(n - 1, (int)((uv.x + brushRadius) * n) + 1);
            int y0 = Mathf.Max(0, (int)((uv.y - brushRadius) * n)), y1 = Mathf.Min(n - 1, (int)((uv.y + brushRadius) * n) + 1);
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                var p = new Vector2((x + 0.5f) / n, (y + 0.5f) / n);
                float add = BrushFalloff(Vector2.Distance(p, uv), brushRadius) * amount;
                if (add <= 0f) continue;
                int i = y * n + x;
                gridClean[i] = Mathf.Min(1f, gridClean[i] + add);
            }
        }

        void CheckWipeTraces()
        {
            float rustAmount = RustAmount;
            foreach (var info in traces)
            {
                if (info.found || info.foundBy != TraceFoundBy.Wipe) continue;
                if (TraceFaults.Gain(info.id) <= 0f) continue;   // 关掉的故障不会被发现
                if (!cellsOfId.TryGetValue(info.id, out var cells) || cells.Count == 0) continue;
                int clear = 0;
                foreach (int i in cells)
                    if (gridClean[i] >= gridRust[i] * TraceFaults.Gain(info.id) * rustAmount) clear++;
                info.progress = clear / (float)cells.Count;
                if (info.progress >= info.threshold) MarkFound(info);
            }
        }

        // ---------------- 公共 ----------------

        void MarkFound(TraceInfo info)
        {
            info.found = true;
            info.foundAt = Time.time;
            info.progress = Mathf.Max(info.progress, info.threshold);
            Discovered?.Invoke(this, info);
        }

        /// <summary>同一个故障跨好几个零件时：别的零件已经发现了，这里也标成已发现（不再发事件）。</summary>
        public void MarkFoundSilently(int id)
        {
            if (!byId.TryGetValue(id, out var info) || info.found) return;
            info.found = true;
            info.foundAt = Time.time;
            info.progress = Mathf.Max(info.progress, info.threshold);
        }

        /// <summary>A/B 实验用：改这个物品的材质参数（只影响这一个物品）。</summary>
        public void SetFloat(string property, float value)
        {
            floats[property] = value;
            ApplyBlock();
        }

        void ApplyBlock()
        {
            if (rend == null) return;
            foreach (var kv in floats) TraceProps.SetFloat(rend, materialIndex, kv.Key, kv.Value);
            if (wipeRT == null) return;
            int n = rend.sharedMaterials.Length;
            var block = new MaterialPropertyBlock();
            for (int i = 0; i < n; i++)
            {
                if (materialIndex >= 0 && i != materialIndex) continue;
                rend.GetPropertyBlock(block, i);
                block.SetTexture(WipeMaskId, wipeRT);
                rend.SetPropertyBlock(block, i);
            }
        }

        /// <summary>重新开始：锈回来，发现记录清空。</summary>
        public void ResetSurface()
        {
            ClearWipe();
            foreach (var t in traces) { t.found = false; t.progress = 0f; t.foundAt = -1f; }
        }
    }
}
