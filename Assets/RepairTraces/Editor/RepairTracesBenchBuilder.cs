using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace BorderRepair.RepairTraces.Editor
{
    /// <summary>
    /// 菜单 Tools/Repair Traces/Build Bench Test (Receiver)：
    /// 修理台 + 第一单的信号接收器，把所有故障放上去实验。
    ///
    /// 不改原来的东西：接收器 prefab、模型、材质、修理台 prefab 都只"复制到场景里再改"，
    /// 新的网格副本、材质、遮罩全部放在 Assets/RepairTraces/Generated/Receiver 下面。
    ///
    /// 步骤：
    /// 1. 物品痕迹档案（RepairTraceItem）：没有就按下面的"配方"建一个；有了就用你改过的
    /// 2. 烘焙：外壳图集、内部图集各烘一套遮罩（痕迹 / 使用痕迹 / 贴片 / 涂层）
    /// 3. 搭场景：修理台、接收器（背面朝上平放在垫子上）、灯、扫描灯、实验记录、操作
    /// </summary>
    public static class RepairTracesBenchBuilder
    {
        const string Root = "Assets/RepairTraces";
        const string GenDir = Root + "/Generated/Receiver";
        const string MeshDir = GenDir + "/Meshes";
        const string ItemDir = Root + "/Items";
        public const string ItemPath = ItemDir + "/Receiver_Traces.asset";
        public const string ScenePath = Root + "/Scenes/RepairTraces_Bench_Receiver.unity";
        const string GraphPath = Root + "/Shaders/RepairTraces_Surface.shadergraph";
        const string ReceiverPrefab = "Assets/RepairProps/Prefabs/Receiver.prefab";
        const string BenchPrefab = "Assets/RepairProps/Bench/Resources/RepairBenchV2.prefab";
        const string ExteriorSource = "Assets/RepairProps/Materials/Receiver/RK_RX_Exterior_V2.mat";
        const string InteriorSource = "Assets/RepairProps/Materials/Receiver/RK_RX_Interior.mat";
        const int AtlasSize = 2048;

        // 修理台垫子中心（BV2_Mat）。接收器背面朝上平放在这里，玩家在 +Z 那一边
        static readonly Vector3 MatCenter = new Vector3(-0.16f, 0.9005f, -0.47f);

        [MenuItem("Tools/Repair Traces/Build Bench Test (Receiver)")]
        public static void BuildMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build(resetRecipe: false);
        }

        [MenuItem("Tools/Repair Traces/Reset Receiver Fault Recipe 重置接收器故障配方")]
        public static void ResetRecipeMenu()
        {
            if (!EditorUtility.DisplayDialog("Repair Traces", "把 Receiver_Traces 档案恢复成默认配方？你在 Inspector 里改过的会丢掉。", "恢复", "取消")) return;
            Build(resetRecipe: true);
        }

        public static string Build(bool resetRecipe)
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(GraphPath);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ReceiverPrefab);
            var extSrc = AssetDatabase.LoadAssetAtPath<Material>(ExteriorSource);
            var intSrc = AssetDatabase.LoadAssetAtPath<Material>(InteriorSource);
            if (shader == null || prefab == null || extSrc == null || intSrc == null)
                return "缺少文件：shader/prefab/材质 有一个找不到";

            Directory.CreateDirectory(MeshDir);
            Directory.CreateDirectory(ItemDir);
            Directory.CreateDirectory(Root + "/Scenes");

            // ---------- 1. 痕迹档案 ----------
            var item = AssetDatabase.LoadAssetAtPath<RepairTraceItem>(ItemPath);
            if (item == null)
            {
                item = ScriptableObject.CreateInstance<RepairTraceItem>();
                FillRecipe(item, prefab);
                AssetDatabase.CreateAsset(item, ItemPath);
            }
            else if (resetRecipe)
            {
                FillRecipe(item, prefab);
                EditorUtility.SetDirty(item);
            }
            AssetDatabase.SaveAssets();

            // ---------- 2. 场景和物品 ----------
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.16f, 0.17f, 0.19f);

            var bench = AddBench();
            var receiver = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            PrefabUtility.UnpackPrefabInstance(receiver, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            receiver.name = "Receiver 信号接收器 (痕迹实验副本)";
            StripScripts(receiver);
            // 背面朝上平放：本地 -Z（后盖）朝天，本地 +Y（顶部）朝离玩家远的一边
            receiver.transform.rotation = Quaternion.Euler(90f, 180f, 0f);
            receiver.transform.position = Vector3.zero;
            var b = WorldBounds(receiver);
            receiver.transform.position = new Vector3(MatCenter.x - b.center.x, MatCenter.y - b.min.y + 0.0005f, MatCenter.z - b.center.z);

            // 网格换成可读的副本（判定和擦除要读网格），加碰撞体（鼠标点哪里、灯被什么挡住）
            var meshCopies = new Dictionary<Mesh, Mesh>();
            foreach (var mf in receiver.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                mf.sharedMesh = ReadableCopy(mf.sharedMesh, meshCopies);
                if (mf.gameObject.activeInHierarchy && mf.GetComponent<Collider>() == null)
                    mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
            }

            // ---------- 3. 材质 + 烘焙 ----------
            var extMat = MakeMaterial(GenDir + "/RT_RX_Exterior.mat", shader, extSrc, interior: false);
            var intMat = MakeMaterial(GenDir + "/RT_RX_Interior.mat", shader, intSrc, interior: true);
            var swapMat = MakeMaterial(GenDir + "/RT_RX_Interior_Swap.mat", shader, intSrc, interior: true);

            var replacement = Find(receiver, "RX_RF_Daughterboard_New");
            var extTargets = new List<TraceStampBaker.Target>();
            var intTargets = new List<TraceStampBaker.Target>();
            var lookOnly = new List<Renderer>();
            foreach (var r in receiver.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                bool any = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == extSrc) { mats[i] = extMat; any = true; if (r.gameObject.activeInHierarchy) extTargets.Add(new TraceStampBaker.Target { renderer = r, materialIndex = i }); }
                    else if (mats[i] == intSrc)
                    {
                        any = true;
                        // 换上来的别家零件：单独一个材质（和原件共用 uv，不能带上原件的盐渍）
                        if (replacement != null && r.gameObject == replacement) mats[i] = swapMat;
                        else { mats[i] = intMat; if (r.gameObject.activeInHierarchy) intTargets.Add(new TraceStampBaker.Target { renderer = r, materialIndex = i }); }
                    }
                }
                if (any) { r.sharedMaterials = mats; lookOnly.Add(r); }
            }

            var extRes = TraceStampBaker.Bake(receiver.transform, extTargets, item, AtlasSize, extSrc.GetTexture("_OcclusionMap"));
            var intRes = TraceStampBaker.Bake(receiver.transform, intTargets, item, AtlasSize, intSrc.GetTexture("_OcclusionMap"));
            var extMask = SaveMaps(extRes, "RX_Exterior", extMat);
            var intMask = SaveMaps(intRes, "RX_Interior", intMat);
            // 替换件：没有痕迹；单独烘一张"宽边"的使用痕迹遮罩，金继的金边沿着零件轮廓画
            swapMat.SetTexture("_TraceMask", null);
            swapMat.SetTexture("_PatchMap", null);
            swapMat.SetTexture("_CoatMap", null);
            if (replacement != null)
            {
                var empty = ScriptableObject.CreateInstance<RepairTraceItem>();
                var swapTarget = new List<TraceStampBaker.Target> { new TraceStampBaker.Target { renderer = replacement.GetComponent<Renderer>(), materialIndex = 0 } };
                var swapRes = TraceStampBaker.Bake(receiver.transform, swapTarget, empty, AtlasSize, null, edgePixels: 18);
                Object.DestroyImmediate(empty);
                string swapAge = GenDir + "/RX_Swap_AgeMask.png";
                WritePng(swapAge, AtlasSize, swapRes.age);
                swapMat.SetTexture("_AgeMask", Import(swapAge, srgb: false, readable: false, compressed: false));
            }
            swapMat.SetFloat("_UseAge", 0.15f);
            EditorUtility.SetDirty(swapMat);
            AssetDatabase.SaveAssets();

            // ---------- 4. 每个有故障的 (零件, 材质) 挂一个 TraceSurface ----------
            var surfaces = new List<TraceSurface>();
            AddSurfaces(extTargets, extRes, extMask, item, receiver.transform, surfaces);
            AddSurfaces(intTargets, intRes, intMask, item, receiver.transform, surfaces);
            foreach (var s in surfaces) lookOnly.Remove(s.GetComponent<Renderer>());

            // ---------- 5. 灯、相机、操作 ----------
            var focus = new GameObject("Focus 视线中心").transform;
            focus.position = new Vector3(MatCenter.x + 0.07f, MatCenter.y + 0.03f, MatCenter.z);

            var sun = new GameObject("Cold Light 冷光").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(0.62f, 0.72f, 0.9f);
            sun.intensity = 0.35f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(60f, 150f, 0f);

            var lamp = new GameObject("Bench Lamp 台灯").AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.color = new Color(1f, 0.8f, 0.58f);
            lamp.intensity = 0.8f;
            lamp.range = 1.4f;
            lamp.shadows = LightShadows.Soft;
            lamp.transform.position = new Vector3(-0.45f, 1.25f, -0.4f);

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.01f;
            cam.fieldOfView = 40f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.03f, 0.035f, 0.04f);
            camGo.AddComponent<AudioListener>();

            var scanGo = new GameObject("Scan Light 扫描灯");
            var scanLight = scanGo.AddComponent<Light>();
            scanLight.type = LightType.Spot;
            scanLight.color = new Color(1f, 0.86f, 0.62f);
            scanLight.intensity = 0.25f;
            scanLight.range = 1.2f;
            scanLight.spotAngle = 30f;
            scanLight.innerSpotAngle = 14f;
            scanLight.shadows = LightShadows.None;
            var scanner = scanGo.AddComponent<TraceScanner>();

            var expGo = new GameObject("Experiment A/B 实验");
            var experiment = expGo.AddComponent<TraceExperiment>();
            experiment.surfaces = surfaces;
            experiment.lookOnly = lookOnly;
            experiment.item = item;
            experiment.conditions = BenchConditions();
            experiment.current = 2;

            var inspector = camGo.AddComponent<TraceInspector>();
            inspector.target = focus;
            inspector.scanner = scanner;
            inspector.experiment = experiment;
            inspector.yaw = 180f;
            inspector.pitch = 58f;
            inspector.distance = 0.46f;
            inspector.fovRange = new Vector2(8f, 45f);
            var rot = Quaternion.Euler(inspector.pitch, inspector.yaw, 0f);
            camGo.transform.SetPositionAndRotation(focus.position + rot * new Vector3(0f, 0f, -inspector.distance), rot);

            var session = expGo.AddComponent<TraceBenchSession>();
            session.item = item;
            session.experiment = experiment;
            session.itemRoot = receiver.transform;
            session.cover = Find(receiver, "RX_RearCover")?.transform;
            for (int i = 1; i <= 4; i++) { var s = Find(receiver, "RX_CoverScrew_0" + i); if (s != null) session.coverFasteners.Add(s); }
            session.parkPoint = new Vector3(MatCenter.x + 0.17f, MatCenter.y + 0.006f, MatCenter.z + 0.02f);
            session.originalPart = Find(receiver, "RX_RF_Daughterboard_Fault");
            session.replacementPart = replacement;
            session.strippedScrew = Find(receiver, "RX_CoverScrew_02")?.transform;
            session.strippedFaultId = 3;

            // 义眼风格的界面（代替旧的文字界面）
            var hud = camGo.AddComponent<TraceHud>();
            hud.experiment = experiment;
            hud.session = session;
            hud.scanner = scanner;
            hud.inspector = inspector;
            hud.cam = camGo.GetComponent<Camera>();

            EditorSceneManager.SaveScene(scene, ScenePath);
            string report = $"bench scene ok: surfaces {surfaces.Count}, lookOnly {lookOnly.Count}, ext targets {extTargets.Count}, int targets {intTargets.Count}";
            foreach (var s in surfaces)
            {
                var ids = new List<string>();
                foreach (var t in s.traces) ids.Add(t.id.ToString());
                report += $"\n  {s.name}[{s.materialIndex}] brush {s.brushRadius:0.0000} ids {string.Join(",", ids)}";
            }
            Debug.Log("[RepairTraces] " + report);
            return report;
        }

        // ------------------------------------------------------------------ 场景零件

        static GameObject AddBench()
        {
            var benchPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BenchPrefab);
            if (benchPrefab == null)
            {
                var top = GameObject.CreatePrimitive(PrimitiveType.Cube);
                top.name = "Bench (替身)";
                top.transform.position = new Vector3(0f, 0.88f, -0.55f);
                top.transform.localScale = new Vector3(1.9f, 0.04f, 0.8f);
                return top;
            }
            var bench = (GameObject)PrefabUtility.InstantiatePrefab(benchPrefab);
            // 场景里的副本解包后去掉脚本（修理台的正式玩法脚本依赖 B1 场景），原 prefab 不动
            PrefabUtility.UnpackPrefabInstance(bench, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            bench.name = "RepairBenchV2 (场景副本，无脚本)";
            StripScripts(bench);
            return bench;
        }

        static void StripScripts(GameObject go)
        {
            foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true))
                if (mb != null) Object.DestroyImmediate(mb);
        }

        static GameObject Find(GameObject root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t.gameObject;
            return null;
        }

        static Bounds WorldBounds(GameObject go)
        {
            bool first = true; var b = new Bounds();
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
            }
            return b;
        }

        /// <summary>模型导入时没勾 Read/Write：在编辑器里把数据抄一份成新的网格资源（新网格默认可读）。</summary>
        static Mesh ReadableCopy(Mesh src, Dictionary<Mesh, Mesh> cache)
        {
            if (cache.TryGetValue(src, out var done)) return done;
            string path = $"{MeshDir}/{src.name}_rt.asset";
            var m = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool create = m == null;
            if (create) m = new Mesh();
            m.Clear();
            m.name = src.name + "_rt";
            m.indexFormat = src.indexFormat;
            m.vertices = src.vertices;
            m.normals = src.normals;
            m.tangents = src.tangents;
            m.uv = src.uv;
            if (src.uv2 != null && src.uv2.Length == src.vertexCount) m.uv2 = src.uv2;
            if (src.colors != null && src.colors.Length == src.vertexCount) m.colors = src.colors;
            m.subMeshCount = src.subMeshCount;
            for (int i = 0; i < src.subMeshCount; i++) m.SetTriangles(src.GetTriangles(i), i);
            m.RecalculateBounds();
            if (create) AssetDatabase.CreateAsset(m, path); else EditorUtility.SetDirty(m);
            cache[src] = m;
            return m;
        }

        static Material MakeMaterial(string path, Shader shader, Material src, bool interior)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
            mat.shader = shader;
            mat.SetTexture("_BaseMap", src.GetTexture("_BaseMap"));
            mat.SetTexture("_BumpMap", src.GetTexture("_BumpMap"));
            mat.SetTexture("_MetallicGlossMap", src.GetTexture("_MetallicGlossMap"));
            mat.SetTexture("_OcclusionMap", src.GetTexture("_OcclusionMap"));
            mat.SetColor("_BaseTint", src.HasColor("_BaseColor") ? src.GetColor("_BaseColor") : Color.white);
            mat.SetFloat("_SourceMaps", 1f);
            // 图集上 1 个 uv 单位 ≈ 十几厘米，刻字深度要很小
            mat.SetFloat("_ParallaxDepth", 0.002f);
            mat.SetFloat("_EdgeWidth", 0.02f);
            mat.SetFloat("_DissolveSoftness", 0.05f);
            // 紫外荧光：近距离照，太亮会过曝成白色，看不出是黄绿色
            mat.SetColor("_UvColor", new Color(0.32f, 0.8f, 0.08f));
            if (interior)
            {
                // 里面：可擦的是海水盐渍（白），不是铁锈；也没有手垢
                mat.SetColor("_RustColor", new Color(0.86f, 0.85f, 0.8f));
                mat.SetFloat("_GrimeAmount", 0f);
                mat.SetFloat("_EdgeWearAmount", 0.3f);
                mat.SetFloat("_AgeRust", 0f);
            }
            else
            {
                mat.SetColor("_RustColor", new Color(0.42f, 0.22f, 0.1f));
                mat.SetFloat("_AgeRust", 0.3f);
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>把烘焙结果存成 PNG，设好导入方式，接到材质上。返回痕迹遮罩（判定要用）。</summary>
        static Texture2D SaveMaps(TraceStampBaker.Result res, string prefix, Material mat)
        {
            int n = res.size;
            string trace = $"{GenDir}/{prefix}_TraceMask.png", age = $"{GenDir}/{prefix}_AgeMask.png";
            string patch = $"{GenDir}/{prefix}_PatchMap.png", coat = $"{GenDir}/{prefix}_CoatMap.png";
            WritePng(trace, n, res.trace);
            WritePng(age, n, res.age);
            WritePng(patch, n, res.patch);
            WritePng(coat, n, res.coat);
            var traceTex = Import(trace, srgb: false, readable: true, compressed: false);
            mat.SetTexture("_TraceMask", traceTex);
            mat.SetTexture("_AgeMask", Import(age, srgb: false, readable: false, compressed: false));
            mat.SetTexture("_PatchMap", Import(patch, srgb: true, readable: false, compressed: false));
            mat.SetTexture("_CoatMap", Import(coat, srgb: true, readable: false, compressed: false));
            EditorUtility.SetDirty(mat);
            return traceTex;
        }

        static void WritePng(string path, int n, Color32[] px)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false, true);
            t.SetPixels32(px); t.Apply();
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
        }

        static void WritePng(string path, int n, Color[] px)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false, true);
            t.SetPixels(px); t.Apply();
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
        }

        static Texture2D Import(string path, bool srgb, bool readable, bool compressed)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Default;
            imp.sRGBTexture = srgb;
            imp.isReadable = readable;
            imp.alphaSource = TextureImporterAlphaSource.FromInput;
            imp.alphaIsTransparency = false;
            imp.mipmapEnabled = !readable;   // 编号图不能有 mip（编号会被平均掉）
            imp.maxTextureSize = AtlasSize;
            imp.textureCompression = compressed ? TextureImporterCompression.Compressed : TextureImporterCompression.Uncompressed;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static void AddSurfaces(List<TraceStampBaker.Target> targets, TraceStampBaker.Result res, Texture2D mask,
                                RepairTraceItem item, Transform root, List<TraceSurface> surfaces)
        {
            for (int t = 0; t < targets.Count; t++)
            {
                var ids = res.idsOnTarget[t];
                if (ids.Count == 0) continue;
                var r = targets[t].renderer;
                var s = r.gameObject.AddComponent<TraceSurface>();
                s.traceMask = mask;
                s.materialIndex = r.sharedMaterials.Length > 1 ? targets[t].materialIndex : -1;
                s.gridResolution = 512;
                s.wipeResolution = 1024;
                s.samplesPerTrace = 64;
                s.brushRadius = Mathf.Clamp(0.0035f * UvPerMeter(r, targets[t].materialIndex, root), 0.002f, 0.05f);
                s.traces = new List<TraceInfo>();
                foreach (var f in item.faults)
                    if (ids.Contains(f.id)) s.traces.Add(f.ToTraceInfo());
                surfaces.Add(s);
            }
        }

        /// <summary>这个零件上 1 米对应多少 uv（用来把笔刷大小换算成 uv）。</summary>
        static float UvPerMeter(Renderer r, int sub, Transform root)
        {
            var mesh = r.GetComponent<MeshFilter>().sharedMesh;
            var v = mesh.vertices; var uv = mesh.uv; var tris = mesh.GetTriangles(sub);
            var m = r.transform.localToWorldMatrix;
            double a3 = 0, a2 = 0;
            for (int i = 0; i < tris.Length; i += 3)
            {
                Vector3 p0 = m.MultiplyPoint3x4(v[tris[i]]), p1 = m.MultiplyPoint3x4(v[tris[i + 1]]), p2 = m.MultiplyPoint3x4(v[tris[i + 2]]);
                a3 += Vector3.Cross(p1 - p0, p2 - p0).magnitude;
                Vector2 t0 = uv[tris[i]], t1 = uv[tris[i + 1]], t2 = uv[tris[i + 2]];
                a2 += Mathf.Abs((t1.x - t0.x) * (t2.y - t0.y) - (t2.x - t0.x) * (t1.y - t0.y));
            }
            return a3 > 1e-12 ? (float)System.Math.Sqrt(a2 / a3) : 1f;
        }

        static List<TraceCondition> BenchConditions()
        {
            TraceCondition C(string n, float strength, float scanOnly, float ambient) => new TraceCondition
            { name = n, traceStrength = strength, scanOnly = scanOnly, traceAmbient = ambient, parallaxDepth = 0.002f, edgeWidth = 0.02f };
            var list = new List<TraceCondition>
            {
                C("A 无痕迹", 0f, 1f, 0f),
                C("B 常显", 1f, 0f, 1f),
                C("C 扫描显形", 1f, 1f, 0.06f),
                C("D 扫描显形·淡", 0.45f, 1f, 0.03f),
            };
            var e = C("E 几乎全新", 1f, 1f, 0.06f); e.useAge = 0.1f; list.Add(e);
            var f = C("F 左撇子", 1f, 1f, 0.06f); f.handedness = 0f; list.Add(f);
            var g = C("G 没有使用痕迹", 1f, 1f, 0.06f); g.useAge = 0f; g.edgeWear = 0f; g.dirt = 0f; g.grime = 0f; list.Add(g);
            var h = C("H 无前人乱修痕迹", 1f, 1f, 0.06f); h.disabledFaults = new List<int> { 3, 4, 5 }; list.Add(h);
            var i = C("I 无赛博故障", 1f, 1f, 0.06f); i.disabledFaults = new List<int> { 9, 10 }; list.Add(i);
            return list;
        }

        // ------------------------------------------------------------------ 接收器的故障配方

        /// <summary>
        /// 坐标都是接收器根节点的本地坐标（米）：前面 +Z，后盖在 -Z（外表面 z ≈ -0.0215，内表面 z ≈ -0.0125），
        /// 底部 y = 0，顶部 y ≈ 0.19，"_L" 零件在 +X。机器里面的板子背面在 z ≈ -0.011。
        /// </summary>
        public static void FillRecipe(RepairTraceItem item, GameObject prefab)
        {
            item.itemName = "信号接收器（小遥 · 三号管廊夜班巡检）";
            item.prefab = prefab;
            item.ownerStatement = "机子能亮，开机全是沙沙声。昨晚天线线一勾就摔了。它以前还泡过海水。频道别清。十一点十七分那个时段，也帮我留着。";
            item.faults = new List<TraceFaultSpec>();
            var back = Vector3.back; var fwd = Vector3.forward; var up = Vector3.up;

            // 1 物主记号：后盖内侧记号笔「07-B」
            Add(item, 1, "S1", FaultCategory.Story, "后盖内侧记号「07-B」", "记号笔写的 07-B：管廊三号段 B 口的柜位号。她把机器当成自己岗位的一部分。",
                FaultDiscovery.Scan, 1.0f,
                S(StampLayer.Trace, StampShape.Text, new Vector3(0.026f, 0.142f, -0.0174f), fwd, up, new Vector3(0.036f, 0.014f, 0.004f), "RX_RearCover", text: "07-B"));

            // 2 物主痕迹：后盖顶边安全帽灯反复磕的印子
            Add(item, 2, "S2", FaultCategory.Story, "后盖顶边的磕痕", "顶边一排短磕痕，高度正好是安全帽灯的位置：她总是把机器挂在胸前、低头钻管廊。",
                FaultDiscovery.Scan, 1.0f,
                S(StampLayer.Trace, StampShape.Scratches, new Vector3(0.0f, 0.176f, -0.0215f), back, up, new Vector3(0.06f, 0.012f, 0.006f), count: 9, width: 0.03f, seed: 3));

            // 3 A1 拧花的螺丝：起子打滑，螺丝孔一圈放射状划痕，边上被磨亮
            Add(item, 3, "A1", FaultCategory.PreviousRepair, "拧花的螺丝（右上）", "十字槽被磨圆，周围一圈打滑的划痕：有人用不合适的起子硬拧过。要换取丝器才能拆。",
                FaultDiscovery.Scan, 0.8f,
                S(StampLayer.Trace, StampShape.RadialScratches, new Vector3(-0.044f, 0.174f, -0.0215f), back, up, new Vector3(0.018f, 0.018f, 0.008f), count: 16, width: 0.025f, seed: 7),
                S(StampLayer.Convex, StampShape.Ring, new Vector3(-0.044f, 0.174f, -0.0215f), back, up, new Vector3(0.011f, 0.011f, 0.008f), width: 0.12f, strength: 0.9f));

            // 4 A2 撬痕和断卡扣：右边壳缝一串刀痕，顶部卡扣裂了
            Add(item, 4, "A2", FaultCategory.PreviousRepair, "壳缝刀痕 + 卡扣裂纹", "后盖右缝一排刀尖撬的口子，顶部卡扣有裂纹：有人没找到螺丝，直接用刀撬过。",
                FaultDiscovery.Scan, 0.8f,
                S(StampLayer.Trace, StampShape.Scratches, new Vector3(-0.055f, 0.11f, -0.0215f), back, up, new Vector3(0.012f, 0.06f, 0.008f), count: 10, width: 0.06f, seed: 11),
                S(StampLayer.Trace, StampShape.Crack, new Vector3(0.061f, 0.1945f, -0.003f), up, fwd, new Vector3(0.010f, 0.019f, 0.004f), "RX_StripLatch", width: 0.08f, seed: 5));

            // 5 A5 坏焊点：板上空白处几处冷焊（灰、粗），一个元件被烫得焦黑，两个元件之间被锡桥连
            Add(item, 5, "A5", FaultCategory.PreviousRepair, "主板上的坏焊点", "灰而粗的冷焊、烫黑的元件、两个元件被锡连在一起：之前有人用不合适的烙铁补过。要先吸掉重焊。",
                FaultDiscovery.Scan, 0.8f,
                S(StampLayer.Patch, StampShape.Dots, new Vector3(-0.024f, 0.121f, -0.0064f), back, up, new Vector3(0.018f, 0.010f, 0.004f), "RX_Mainboard", color: new Color(0.6f, 0.6f, 0.57f), count: 7, width: 0.035f, seed: 21),
                S(StampLayer.Trace, StampShape.Dots, new Vector3(-0.024f, 0.121f, -0.0064f), back, up, new Vector3(0.018f, 0.010f, 0.004f), "RX_Mainboard", count: 7, width: 0.035f, seed: 21),
                S(StampLayer.Patch, StampShape.Blob, new Vector3(-0.0093f, 0.1085f, -0.0085f), back, up, new Vector3(0.009f, 0.008f, 0.008f), "RX_Mainboard", color: new Color(0.05f, 0.035f, 0.025f), seed: 4),
                S(StampLayer.Trace, StampShape.Ring, new Vector3(-0.0093f, 0.1085f, -0.0064f), back, up, new Vector3(0.010f, 0.010f, 0.004f), "RX_Mainboard", width: 0.1f),
                S(StampLayer.Patch, StampShape.Fill, new Vector3(-0.0058f, 0.1085f, -0.0064f), back, up, new Vector3(0.004f, 0.0016f, 0.004f), "RX_Mainboard", color: new Color(0.72f, 0.72f, 0.7f), width: 0.2f),
                S(StampLayer.Trace, StampShape.Fill, new Vector3(-0.0058f, 0.1085f, -0.0064f), back, up, new Vector3(0.004f, 0.0016f, 0.004f), "RX_Mainboard", width: 0.2f));

            // 6 A6 进水贴纸：平时白色，进过水变红
            Add(item, 6, "A6", FaultCategory.PreviousRepair, "进水贴纸变红", "进水指示贴已经变红：和她说的'泡过海水'对得上。",
                FaultDiscovery.Scan, 0.6f,
                S(StampLayer.Patch, StampShape.Fill, new Vector3(-0.022f, 0.104f, -0.0064f), back, up, new Vector3(0.006f, 0.006f, 0.004f), "RX_Mainboard", color: new Color(0.82f, 0.1f, 0.08f), width: 0.1f),
                S(StampLayer.Trace, StampShape.Frame, new Vector3(-0.022f, 0.104f, -0.0064f), back, up, new Vector3(0.008f, 0.008f, 0.004f), "RX_Mainboard", width: 0.12f));

            // 7 A6 紫外：水位线（肉眼看不见，紫外灯下发荧光）
            var tide = Add(item, 7, "A6-UV", FaultCategory.PreviousRepair, "紫外线下的水位线", "紫外灯下有一条盐分留下的水位线，比电池高、淹过半块主板：她说'泡过'，但水位比她说的深，而且有两条线——泡过不止一次。",
                FaultDiscovery.UvScan, 0.8f,
                S(StampLayer.Trace, StampShape.Line, new Vector3(0.0f, 0.132f, -0.009f), back, up, new Vector3(0.11f, 0.006f, 0.013f), width: 0.014f, seed: 8),
                S(StampLayer.Trace, StampShape.Line, new Vector3(0.0f, 0.094f, -0.009f), back, up, new Vector3(0.11f, 0.005f, 0.013f), width: 0.010f, seed: 9, strength: 0.6f));
            tide.uvOnly = true;

            // 8 盐渍：射频小板插座边一圈白色盐壳，擦掉后下面是绿色腐蚀
            Add(item, 8, "S3", FaultCategory.Story, "射频插座边的盐渍", "白色盐壳下面是一圈绿色腐蚀：海水就是从这里进去的，沙沙声的原因。",
                FaultDiscovery.Wipe, 0.7f,
                S(StampLayer.Crust, StampShape.Blob, new Vector3(-0.022f, 0.158f, -0.0125f), back, up, new Vector3(0.022f, 0.014f, 0.006f), "RX_RF_Daughterboard_Fault", seed: 13),
                S(StampLayer.Coat, StampShape.Blob, new Vector3(-0.022f, 0.158f, -0.0125f), back, up, new Vector3(0.022f, 0.014f, 0.006f), "RX_RF_Daughterboard_Fault", color: new Color(0.9f, 0.89f, 0.84f), seed: 13),
                S(StampLayer.Patch, StampShape.Dots, new Vector3(-0.022f, 0.158f, -0.0125f), back, up, new Vector3(0.016f, 0.010f, 0.006f), "RX_RF_Daughterboard_Fault", color: new Color(0.22f, 0.42f, 0.32f), count: 12, width: 0.06f, seed: 17));

            // 9 C3 假芯片（主板上的 DSP 芯片）：表面磨毛、重印的白字字体对不上；擦掉涂层露出刻着的真编号
            var chipC = new Vector3(0.0118f, 0.1443f, -0.0079f); var chipS = new Vector3(0.0118f, 0.0118f, 0.003f);
            Add(item, 9, "C3", FaultCategory.Cyber, "磨掉编号的芯片", "DSP 芯片表面被磨过，重印的字歪歪扭扭（RF2209A）。擦掉涂层，下面刻着真编号 TX7741K：这是从别的机器上拆下来的翻新件。",
                FaultDiscovery.Wipe, 0.65f,
                S(StampLayer.Engrave, StampShape.Text, chipC, back, up, new Vector3(0.010f, 0.004f, 0.003f), "RX_Mainboard", text: "TX7741K"),
                S(StampLayer.Crust, StampShape.Fill, chipC, back, up, chipS, "RX_Mainboard", width: 0.04f, strength: 0.8f),
                S(StampLayer.Coat, StampShape.Fill, chipC, back, up, chipS, "RX_Mainboard", color: new Color(0.09f, 0.09f, 0.1f), width: 0.04f),
                S(StampLayer.Coat, StampShape.Text, chipC + new Vector3(0f, -0.0025f, 0f), back, up, new Vector3(0.010f, 0.004f, 0.003f), "RX_Mainboard", text: "RF2209A", color: new Color(0.85f, 0.85f, 0.8f), jitter: true, seed: 31),
                S(StampLayer.Trace, StampShape.Scratches, chipC, back, up, chipS, "RX_Mainboard", count: 14, width: 0.02f, seed: 33, strength: 0.6f));

            // 10 C4 残留记忆：一颗缓存芯片，扫描发现后玩家选读取 / 删除
            var mem = Add(item, 10, "C4", FaultCategory.Cyber, "前主人的残留记忆", "缓存芯片里还有一段不属于小遥的记忆片段。读还是删？读了可能是假的，删了就再也没法核对。",
                FaultDiscovery.Scan, 1.0f,
                S(StampLayer.Trace, StampShape.Frame, new Vector3(0.0078f, 0.1083f, -0.0064f), back, up, new Vector3(0.0085f, 0.0085f, 0.004f), "RX_Mainboard", width: 0.1f),
                S(StampLayer.Trace, StampShape.Fill, new Vector3(0.0078f, 0.1083f, -0.0094f), back, up, new Vector3(0.0055f, 0.0055f, 0.003f), "RX_Mainboard", width: 0.1f, strength: 0.5f));
            mem.choice = FaultChoiceKind.Memory;
            mem.memoryText = "23:17  管廊三号段 B 口。\n\"哥，你那边还有信号吗？我就在这儿等。\"\n之后是十二分钟的沙沙声。";
            mem.memoryIsFake = true;

            // 11 B 金继式零件：原装射频小板已停产，换上别的机器的板子（颜色不同），再选留痕 / 隐形
            var swap = Add(item, 11, "B1", FaultCategory.RepairChoice, "别家零件（金继式）", "原装射频小板早就停产了。换上来的是另一台机器的板子，颜色、材质都不一样。留痕修：描金边，下一个修的人一眼就知道；隐形修：看起来像原件。",
                FaultDiscovery.None, 1f);
            swap.choice = FaultChoiceKind.PartSwap;
            swap.originalPart = "RX_RF_Daughterboard_Fault";
            swap.replacementPart = "RX_RF_Daughterboard_New";

            // 12 物主痕迹：电池背面胶带「02:10」
            Add(item, 12, "S4", FaultCategory.Story, "电池背面的胶带「02:10」", "胶带上写着\"哥 02:10 别关\"：夜班交接的时间，她哥哥的班。",
                FaultDiscovery.Scan, 1.0f,
                S(StampLayer.Patch, StampShape.Fill, new Vector3(0.012f, 0.074f, -0.012f), back, up, new Vector3(0.034f, 0.013f, 0.006f), "RX_BatteryCassette", color: new Color(0.78f, 0.72f, 0.52f), width: 0.04f),
                S(StampLayer.Patch, StampShape.Text, new Vector3(0.012f, 0.074f, -0.012f), back, up, new Vector3(0.028f, 0.009f, 0.006f), "RX_BatteryCassette", text: "02:10", color: new Color(0.12f, 0.1f, 0.08f), strength: 0.4f),
                S(StampLayer.Trace, StampShape.Text, new Vector3(0.012f, 0.074f, -0.012f), back, up, new Vector3(0.028f, 0.009f, 0.006f), "RX_BatteryCassette", text: "02:10"));

            // 13 物主痕迹：顶条上褪色的港务安全贴
            Add(item, 13, "S5", FaultCategory.Story, "顶条上的安全贴", "褪色的港务安全贴\"下井前报呼号\"：这台机器跟着她下过很多次井。",
                FaultDiscovery.Scan, 1.0f,
                S(StampLayer.Patch, StampShape.Fill, new Vector3(-0.02f, 0.1945f, -0.003f), up, fwd, new Vector3(0.034f, 0.014f, 0.004f), "RX_TopStrip", color: new Color(0.72f, 0.58f, 0.24f), width: 0.05f),
                S(StampLayer.Trace, StampShape.Text, new Vector3(-0.02f, 0.1945f, -0.003f), up, fwd, new Vector3(0.03f, 0.009f, 0.004f), "RX_TopStrip", text: "CALL"));

            // 手握（④ 惯用手）：两侧边条 + 常按的按钮
            var grips = Add(item, 20, "G", FaultCategory.Story, "握持的手垢", "右侧边条和 C 键被磨亮、发黑：她是右手拿着、拇指按 C 键。", FaultDiscovery.None, 1f,
                S(StampLayer.GripRight, StampShape.Volume, new Vector3(-0.070f, 0.11f, -0.004f), Vector3.left, up, new Vector3(0.05f, 0.09f, 0.05f), seed: 1),
                S(StampLayer.GripLeft, StampShape.Volume, new Vector3(0.070f, 0.11f, -0.004f), Vector3.right, up, new Vector3(0.05f, 0.09f, 0.05f), seed: 2),
                S(StampLayer.GripRight, StampShape.Volume, new Vector3(-0.020f, 0.130f, 0.016f), fwd, up, new Vector3(0.022f, 0.02f, 0.016f), seed: 3),
                S(StampLayer.GripLeft, StampShape.Volume, new Vector3(0.031f, 0.130f, 0.016f), fwd, up, new Vector3(0.022f, 0.02f, 0.016f), seed: 4));
            grips.enabled = true;

            // 每条线索和物主陈述是什么关系（结案报告和线索卡用）：印证 / 矛盾 / 补充（陈述里没说）
            Relate(item, "A6", StatementRelation.Supports, "它以前还泡过海水");
            Relate(item, "A6-UV", StatementRelation.Contradicts, "它以前还泡过海水");
            Relate(item, "S3", StatementRelation.Supports, "开机全是沙沙声");
            Relate(item, "A2", StatementRelation.Contradicts, "昨晚天线线一勾就摔了");
            Relate(item, "C4", StatementRelation.Supports, "十一点十七分那个时段，也帮我留着");
        }

        static void Relate(RepairTraceItem item, string code, StatementRelation relation, string quote)
        {
            var f = item.faults.Find(x => x.code == code);
            if (f == null) { Debug.LogWarning("[RepairTraces] 配方里没有 " + code); return; }
            f.relation = relation;
            f.statementQuote = quote;
        }

        static TraceFaultSpec Add(RepairTraceItem item, int id, string code, FaultCategory cat, string label, string clue,
                                  FaultDiscovery how, float threshold, params TraceStampSpec[] stamps)
        {
            var f = new TraceFaultSpec { id = id, code = code, category = cat, label = label, clue = clue, discovery = how, threshold = threshold };
            f.stamps.AddRange(stamps);
            item.faults.Add(f);
            return f;
        }

        static TraceStampSpec S(StampLayer layer, StampShape shape, Vector3 center, Vector3 normal, Vector3 up, Vector3 size,
                                string onlyPart = "", string text = "", Color? color = null, int count = 8, float width = 0.04f,
                                bool jitter = false, int seed = 1, float strength = 1f) => new TraceStampSpec
        {
            layer = layer, shape = shape, center = center, surfaceNormal = normal, up = up, size = size, onlyPart = onlyPart,
            text = text, color = color ?? Color.white, count = count, width = width, jitter = jitter, seed = seed, strength = strength,
        };
    }
}
