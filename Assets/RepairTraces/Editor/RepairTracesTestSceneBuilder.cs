using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace BorderRepair.RepairTraces.Editor
{
    /// <summary>
    /// 菜单 Tools/Repair Traces/Build Test Scene：
    /// 1. 用代码画出测试贴图（底漆、痕迹遮罩）并存成 PNG
    /// 2. 用 RepairTraces_Surface 着色器建材质
    /// 3. 搭一个测试场景：一块设备面板 + 扫描灯 + 擦除操作 + A/B 实验记录
    /// 所有东西都放在 Assets/RepairTraces 下面，不碰别的场景。
    /// </summary>
    public static class RepairTracesTestSceneBuilder
    {
        const string Root = "Assets/RepairTraces";
        const string GenDir = Root + "/Generated";
        const string SceneDir = Root + "/Scenes";
        const string ScenePath = SceneDir + "/RepairTraces_Test.unity";
        const string GraphPath = Root + "/Shaders/RepairTraces_Surface.shadergraph";
        const string BasePath = GenDir + "/RT_TestPanel_Base.png";
        const string MaskPath = GenDir + "/RT_TestPanel_Mask.png";
        const string AgePath = GenDir + "/RT_TestPanel_Age.png";
        const string MaterialPath = GenDir + "/RT_TestPanel.mat";
        const string BenchMaterialPath = GenDir + "/RT_Bench.mat";
        const string BodyMaterialPath = GenDir + "/RT_DeviceBody.mat";
        const int Size = 512;

        [MenuItem("Tools/Repair Traces/Build Test Scene")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            var shader = AssetDatabase.LoadAssetAtPath<Shader>(GraphPath);
            if (shader == null)
            {
                EditorUtility.DisplayDialog("Repair Traces", "找不到着色器 " + GraphPath + "。\n先在 Project 窗口里打开它，看看 Shader Graph 有没有报错。", "好");
                return;
            }

            Directory.CreateDirectory(GenDir);
            Directory.CreateDirectory(SceneDir);
            var traces = GenerateTextures();
            var baseTex = ImportTexture(BasePath, srgb: true, readable: false);
            var maskTex = ImportTexture(MaskPath, srgb: false, readable: true);
            var ageTex = ImportTexture(AgePath, srgb: false, readable: false);

            var mat = LoadOrCreateMaterial(MaterialPath, shader);
            mat.SetTexture("_BaseMap", baseTex);
            mat.SetTexture("_TraceMask", maskTex);
            mat.SetTexture("_AgeMask", ageTex);
            EditorUtility.SetDirty(mat);
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var benchMat = LoadOrCreateMaterial(BenchMaterialPath, lit);
            benchMat.SetColor("_BaseColor", new Color(0.16f, 0.14f, 0.12f));
            benchMat.SetFloat("_Smoothness", 0.25f);
            var bodyMat = LoadOrCreateMaterial(BodyMaterialPath, lit);
            bodyMat.SetColor("_BaseColor", new Color(0.12f, 0.13f, 0.12f));
            bodyMat.SetFloat("_Smoothness", 0.35f);
            AssetDatabase.SaveAssets();

            BuildScene(mat, benchMat, bodyMat, maskTex, traces);
        }

        // ------------------------------------------------------------------ scene

        static void BuildScene(Material mat, Material benchMat, Material bodyMat, Texture2D mask, List<TraceInfo> traces)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.07f, 0.075f, 0.085f);

            var bench = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bench.name = "Bench 工作台";
            bench.transform.position = new Vector3(0f, -0.025f, 0.1f);
            bench.transform.localScale = new Vector3(1.4f, 0.05f, 0.9f);
            bench.GetComponent<Renderer>().sharedMaterial = benchMat;

            var device = new GameObject("Device 待修设备");
            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "Body 外壳";
            body.transform.SetParent(device.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.03f, 0f);
            body.transform.localScale = new Vector3(0.44f, 0.06f, 0.44f);
            body.GetComponent<Renderer>().sharedMaterial = bodyMat;

            // 面板用 Quad：uv 正好 0..1，自带 MeshCollider（射线能拿到 textureCoord）
            var panel = GameObject.CreatePrimitive(PrimitiveType.Quad);
            panel.name = "Panel 面板 (TraceSurface)";
            panel.transform.SetParent(device.transform, false);
            panel.transform.localPosition = new Vector3(0f, 0.0605f, 0f);
            panel.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            panel.transform.localScale = new Vector3(0.4f, 0.4f, 1f);
            panel.GetComponent<Renderer>().sharedMaterial = mat;
            var surface = panel.AddComponent<TraceSurface>();
            surface.traceMask = mask;
            surface.traces = traces;

            var sun = new GameObject("Cold Light 冷光").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(0.62f, 0.72f, 0.9f);
            sun.intensity = 0.35f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(55f, -35f, 0f);

            var lamp = new GameObject("Work Lamp 暖灯").AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.color = new Color(1f, 0.78f, 0.55f);
            lamp.intensity = 0.9f;
            lamp.range = 2f;
            lamp.transform.position = new Vector3(-0.45f, 0.55f, -0.15f);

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
            scanLight.intensity = 0.3f;   // 近距离照，太亮会把显形的痕迹冲白
            scanLight.range = 1.6f;
            scanLight.spotAngle = 34f;
            scanLight.innerSpotAngle = 16f;
            scanLight.shadows = LightShadows.None;
            var scanner = scanGo.AddComponent<TraceScanner>();

            var expGo = new GameObject("Experiment A/B 实验");
            var experiment = expGo.AddComponent<TraceExperiment>();
            experiment.surfaces = new List<TraceSurface> { surface };

            var inspector = camGo.AddComponent<TraceInspector>();
            inspector.target = device.transform;
            inspector.scanner = scanner;
            inspector.experiment = experiment;
            inspector.pitch = 55f;
            inspector.distance = 0.7f;
            camGo.transform.rotation = Quaternion.Euler(55f, 0f, 0f);
            camGo.transform.position = device.transform.position + camGo.transform.rotation * new Vector3(0f, 0f, -0.7f);

            EditorSceneManager.SaveScene(scene, ScenePath);
            Selection.activeGameObject = panel;
            Debug.Log("[RepairTraces] 测试场景已生成：" + ScenePath + "  按 Play，右键 = 扫描灯，左键 = 擦锈。");
        }

        static Material LoadOrCreateMaterial(string path, Shader shader)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader) mat.shader = shader;
            return mat;
        }

        static Texture2D ImportTexture(string path, bool srgb, bool readable)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Default;
            imp.sRGBTexture = srgb;
            imp.isReadable = readable;
            imp.alphaSource = TextureImporterAlphaSource.FromInput;
            imp.alphaIsTransparency = false;
            imp.textureCompression = readable ? TextureImporterCompression.Uncompressed : TextureImporterCompression.CompressedHQ;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.filterMode = FilterMode.Bilinear;
            imp.mipmapEnabled = true;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ------------------------------------------------------------------ textures
        // 坐标：像素 (x, y)，y = 0 在底部（和 uv 一样）。

        static float[] trace, rust, depth;
        static byte[] ids;

        static List<TraceInfo> GenerateTextures()
        {
            int n = Size * Size;
            trace = new float[n]; rust = new float[n]; depth = new float[n]; ids = new byte[n];

            // ⑤ 刻字（要擦掉锈才看得到）
            var engrave = new float[n];
            DrawText(engrave, "UNIT-07", 72, 400, 9);
            DrawText(engrave, "M.K 2079", 115, 318, 6);
            engrave = Blur(engrave, 2);
            engrave = Blur(engrave, 1);
            for (int i = 0; i < n; i++)
            {
                depth[i] = Mathf.Clamp01(engrave[i]) * 0.9f;
                if (engrave[i] > 0.35f) ids[i] = 5;
            }

            // 四角的沉头螺丝：沉孔（浅）+ 一字槽（深），槽里露金属
            foreach (var sc in Screws)
                for (int y = (int)sc.y - 16; y <= (int)sc.y + 16; y++)
                for (int xx = (int)sc.x - 16; xx <= (int)sc.x + 16; xx++)
                {
                    if (xx < 0 || y < 0 || xx >= Size || y >= Size) continue;
                    float dx = xx + 0.5f - sc.x, dy = y + 0.5f - sc.y;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float bore = Mathf.Clamp01(11f - d) * 0.35f;
                    float slot = Mathf.Abs(dx * 0.8f - dy * 0.6f) < 1.6f && d < 8.5f ? 0.85f : 0f;
                    int i = y * Size + xx;
                    depth[i] = Mathf.Max(depth[i], Mathf.Max(bore, slot));
                }

            // ① 杯底水渍圈
            Ring(120, 118, 58, 7f, 0.85f, 1);
            // ② 铅笔计数（正字：四竖一斜）
            float x = 34;
            for (int g = 0; g < 3; g++)
            {
                for (int k = 0; k < 4; k++) Segment(x + k * 9, 452, x + k * 9 + 1.5f, 488, 3f, 0.8f, 2);
                Segment(x - 5, 458, x + 33, 482, 2.6f, 0.8f, 2);
                x += 54;
            }
            Segment(x, 452, x + 1.5f, 488, 3f, 0.8f, 2);
            Segment(x + 9, 452, x + 10.5f, 488, 3f, 0.8f, 2);
            // ③ 螺丝旁的撬痕
            var rng = new System.Random(7);
            for (int k = 0; k < 14; k++)
            {
                float sx = 446 + (float)rng.NextDouble() * 30 - 15, sy = 74 + (float)rng.NextDouble() * 30 - 15;
                float a = (float)(rng.NextDouble() * 0.9 + 2.0);
                float len = 14 + (float)rng.NextDouble() * 24;
                Segment(sx, sy, sx + Mathf.Cos(a) * len, sy + Mathf.Sin(a) * len, 1.8f, 0.9f, 3);
            }
            // ④ 胶带残胶框
            RectFrame(360, 155, 480, 225, 6f, 0.7f, 4);

            // 锈：盖住刻字的一大片 + 零散锈斑 + 边缘
            for (int y = 0; y < Size; y++)
            for (int xx = 0; xx < Size; xx++)
            {
                int i = y * Size + xx;
                float u = xx / (float)Size, v = y / (float)Size;
                float f = Fbm(u * 7f, v * 7f, 3);
                float ex = (xx - 256f) / 215f, ey = (y - 345f) / 98f;
                float ell = Mathf.Clamp01((1f - Mathf.Sqrt(ex * ex + ey * ey)) * 3f + (f - 0.5f) * 1.6f);
                float overText = ell * (0.55f + 0.45f * Fbm(u * 13f + 3f, v * 13f, 3));
                float g2 = Fbm(u * 5f + 11f, v * 5f + 2f, 4);
                float patches = Mathf.Clamp01((g2 - 0.6f) / 0.3f) * 0.7f;
                float border = Mathf.Min(Mathf.Min(xx, Size - 1 - xx), Mathf.Min(y, Size - 1 - y));
                float edge = Mathf.Clamp01(1f - border / 26f) * Mathf.Clamp01((f - 0.35f) * 2.5f) * 0.8f;
                rust[i] = Mathf.Clamp01(Mathf.Max(overText, Mathf.Max(patches, edge)));
            }

            // 扫描类痕迹（编号 1～4）要靠灯照出来，周围留出没锈的区域；被锈盖住的只有刻字（编号 5，要擦）
            var scanZone = new float[n];
            for (int i = 0; i < n; i++) if (ids[i] >= 1 && ids[i] <= 4) scanZone[i] = 1f;
            scanZone = Blur(Blur(scanZone, 6), 6);
            for (int i = 0; i < n; i++) rust[i] *= 1f - Mathf.Clamp01(scanZone[i] * 6f);
            // 常被手握的地方不容易生锈（锈被手磨掉了），手垢才露得出来
            for (int y = 0; y < Size; y++)
            for (int xx = 0; xx < Size; xx++)
            {
                float grip = Mathf.Max(Mathf.Max(Grip(xx, y, 24, 262, 62, 120), Grip(xx, y, 86, 108, 26, 26)),
                                       Mathf.Max(Grip(xx, y, 488, 262, 62, 120), Grip(xx, y, 426, 108, 26, 26)));
                rust[y * Size + xx] *= 1f - Mathf.Clamp01(grip * 1.5f);
            }

            // ③④ 使用痕迹遮罩：R 边角凸度, G 凹处, B 左手, A 右手
            var ageMask = new Texture2D(Size, Size, TextureFormat.RGBA32, false, true);
            ageMask.SetPixels32(GenerateAgeMask(engrave));
            ageMask.Apply();
            File.WriteAllBytes(AgePath, ageMask.EncodeToPNG());
            Object.DestroyImmediate(ageMask);

            var mask = new Texture2D(Size, Size, TextureFormat.RGBA32, false, true);
            var baseTex = new Texture2D(Size, Size, TextureFormat.RGBA32, false, false);
            var mp = new Color32[n];
            var bp = new Color32[n];
            for (int y = 0; y < Size; y++)
            for (int xx = 0; xx < Size; xx++)
            {
                int i = y * Size + xx;
                mp[i] = new Color32(ToByte(trace[i]), ids[i], ToByte(rust[i]), ToByte(depth[i]));
                float u = xx / (float)Size, v = y / (float)Size;
                float shade = 0.9f + 0.16f * Fbm(u * 18f + 5f, v * 18f, 3) - 0.05f * Fbm(u * 60f, v * 60f, 2);
                var c = new Color(0.24f, 0.28f, 0.22f) * shade;
                bp[i] = new Color(c.r, c.g, c.b, 1f);
            }
            mask.SetPixels32(mp); mask.Apply();
            baseTex.SetPixels32(bp); baseTex.Apply();
            File.WriteAllBytes(MaskPath, mask.EncodeToPNG());
            File.WriteAllBytes(BasePath, baseTex.EncodeToPNG());
            Object.DestroyImmediate(mask);
            Object.DestroyImmediate(baseTex);

            return new List<TraceInfo>
            {
                new TraceInfo { id = 1, label = "杯底水渍圈", story = "有人常把杯子放在机器上——它在同一张桌上待了很多年。", foundBy = TraceFoundBy.Scan, threshold = 0.8f },
                new TraceInfo { id = 2, label = "铅笔计数", story = "四组正字……是在数日子，还是数它坏了几次？", foundBy = TraceFoundBy.Scan, threshold = 0.8f },
                new TraceInfo { id = 3, label = "螺丝旁的撬痕", story = "有人没用对工具硬撬过外壳——之前被外行拆过。", foundBy = TraceFoundBy.Scan, threshold = 0.8f },
                new TraceInfo { id = 4, label = "胶带残胶框", story = "这里贴过一张标签，后来被撕掉了。", foundBy = TraceFoundBy.Scan, threshold = 0.8f },
                new TraceInfo { id = 5, label = "刻字 UNIT-07 / M.K 2079", story = "锈下面刻着编号和缩写——它原来属于谁？", foundBy = TraceFoundBy.Wipe, threshold = 0.7f },
            };
        }

        static readonly Vector2[] Screws = { new Vector2(38, 38), new Vector2(474, 38), new Vector2(38, 474), new Vector2(474, 474) };

        /// <summary>
        /// 东西被用了很多年会留下什么：
        /// 凸出来的边最先掉漆（R），缝里角落积灰（G），常握的地方有手垢（B 左手 / A 右手）。
        /// </summary>
        static Color32[] GenerateAgeMask(float[] engrave)
        {
            var px = new Color32[Size * Size];
            var lip = Blur(engrave, 2);
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                int i = y * Size + x;
                float u = x / (float)Size, v = y / (float)Size;
                float border = Mathf.Min(Mathf.Min(x, Size - 1 - x), Mathf.Min(y, Size - 1 - y));

                // R 凸度：面板外边 + 螺丝沉孔的边 + 刻字槽口
                float edge = Mathf.Pow(Mathf.Clamp01(1f - border / 10f), 1.5f);
                float screwRim = 0f, screwGap = 0f;
                foreach (var sc in Screws)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), sc);
                    screwRim = Mathf.Max(screwRim, Mathf.Clamp01(1f - Mathf.Abs(d - 12.5f) / 2.5f) * 0.85f);
                    screwGap = Mathf.Max(screwGap, Mathf.Clamp01(1f - Mathf.Abs(d - 10f) / 2f));
                }
                float gx = lip[y * Size + Mathf.Min(x + 1, Size - 1)] - lip[y * Size + Mathf.Max(x - 1, 0)];
                float gy = lip[Mathf.Min(y + 1, Size - 1) * Size + x] - lip[Mathf.Max(y - 1, 0) * Size + x];
                float textLip = Mathf.Clamp01(Mathf.Sqrt(gx * gx + gy * gy) * 2.5f) * 0.6f;
                float convex = Mathf.Max(edge, Mathf.Max(screwRim, textLip));

                // G 凹处：螺丝缝、刻字槽底、靠边的一圈、四个角
                float corner = 0f;
                foreach (var cx in new[] { 0f, Size })
                foreach (var cy in new[] { 0f, Size })
                    corner = Mathf.Max(corner, Mathf.Clamp01(1f - Vector2.Distance(new Vector2(x, y), new Vector2(cx, cy)) / 70f));
                float rim = Mathf.Clamp01(1f - Mathf.Abs(border - 16f) / 7f) * 0.35f;
                float cavity = Mathf.Max(Mathf.Max(screwGap, engrave[i] * 0.8f), Mathf.Max(rim, corner * 0.6f)) * (0.7f + 0.5f * Fbm(u * 21f, v * 21f, 3));

                // B / A 手垢：左右两边常握的地方 + 拇指常按的那一点
                float breakup = 0.45f + 0.8f * Fbm(u * 16f + 7f, v * 16f, 4);
                float left = Mathf.Max(Grip(x, y, 24, 262, 62, 120), Grip(x, y, 86, 108, 26, 26)) * breakup;
                float right = Mathf.Max(Grip(x, y, 488, 262, 62, 120), Grip(x, y, 426, 108, 26, 26)) * breakup;

                px[i] = new Color32(ToByte(convex), ToByte(cavity), ToByte(left), ToByte(right));
            }
            return px;
        }

        static float Grip(int x, int y, float cx, float cy, float rx, float ry)
        {
            float ex = (x + 0.5f - cx) / rx, ey = (y + 0.5f - cy) / ry;
            return Mathf.Clamp01((1f - Mathf.Sqrt(ex * ex + ey * ey)) * 1.8f);
        }

        static byte ToByte(float v) => (byte)Mathf.RoundToInt(Mathf.Clamp01(v) * 255f);

        static void Put(int x, int y, float v, byte id)
        {
            if (x < 0 || y < 0 || x >= Size || y >= Size || v <= 0f) return;
            int i = y * Size + x;
            if (v > trace[i]) trace[i] = v;
            if (v > 0.25f && ids[i] == 0) ids[i] = id;
        }

        /// <summary>抗锯齿线段：离中心线越远越淡。</summary>
        static void Segment(float ax, float ay, float bx, float by, float width, float strength, byte id)
        {
            int x0 = (int)(Mathf.Min(ax, bx) - width - 2), x1 = (int)(Mathf.Max(ax, bx) + width + 2);
            int y0 = (int)(Mathf.Min(ay, by) - width - 2), y1 = (int)(Mathf.Max(ay, by) + width + 2);
            var a = new Vector2(ax, ay); var ab = new Vector2(bx - ax, by - ay);
            float len2 = Mathf.Max(ab.sqrMagnitude, 1e-4f);
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
                float d = Vector2.Distance(p, a + ab * t);
                float grain = 0.75f + 0.25f * Noise(x * 0.35f, y * 0.35f);
                Put(x, y, Mathf.Clamp01(width * 0.5f - d + 0.5f) * strength * grain, id);
            }
        }

        static void Ring(float cx, float cy, float r, float width, float strength, byte id)
        {
            int ext = (int)(r + width + 3);
            for (int y = (int)cy - ext; y <= (int)cy + ext; y++)
            for (int x = (int)cx - ext; x <= (int)cx + ext; x++)
            {
                float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
                float d = Mathf.Abs(Mathf.Sqrt(dx * dx + dy * dy) - r);
                float ang = Mathf.Atan2(dy, dx);
                float broken = Mathf.Clamp01(0.35f + Noise(ang * 3f + 10f, 0.5f) * 0.9f);
                // 水渍外缘更深（咖啡环效应）
                float outer = Mathf.Sqrt(dx * dx + dy * dy) > r ? 1f : 0.65f;
                Put(x, y, Mathf.Clamp01(width * 0.5f - d + 0.5f) * strength * broken * outer, id);
            }
        }

        static void RectFrame(float x0, float y0, float x1, float y1, float width, float strength, byte id)
        {
            for (int y = (int)(y0 - width); y <= (int)(y1 + width); y++)
            for (int x = (int)(x0 - width); x <= (int)(x1 + width); x++)
            {
                float px = x + 0.5f, py = y + 0.5f;
                float dOut = Mathf.Max(Mathf.Max(x0 - px, px - x1), Mathf.Max(y0 - py, py - y1));
                float d = Mathf.Abs(dOut);
                float tacky = Mathf.Clamp01(0.3f + Noise(x * 0.12f, y * 0.12f) * 1.0f);
                Put(x, y, Mathf.Clamp01(width * 0.5f - d + 0.5f) * strength * tacky, id);
            }
        }

        // 5x7 点阵字（只有用到的字）
        static readonly Dictionary<char, string[]> Glyphs = new Dictionary<char, string[]>
        {
            { 'U', new[] { "10001", "10001", "10001", "10001", "10001", "10001", "01110" } },
            { 'N', new[] { "10001", "11001", "10101", "10011", "10001", "10001", "10001" } },
            { 'I', new[] { "01110", "00100", "00100", "00100", "00100", "00100", "01110" } },
            { 'T', new[] { "11111", "00100", "00100", "00100", "00100", "00100", "00100" } },
            { '-', new[] { "00000", "00000", "00000", "11111", "00000", "00000", "00000" } },
            { '0', new[] { "01110", "10001", "10011", "10101", "11001", "10001", "01110" } },
            { '7', new[] { "11111", "00001", "00010", "00100", "01000", "01000", "01000" } },
            { 'M', new[] { "10001", "11011", "10101", "10101", "10001", "10001", "10001" } },
            { '.', new[] { "00000", "00000", "00000", "00000", "00000", "01100", "01100" } },
            { 'K', new[] { "10001", "10010", "10100", "11000", "10100", "10010", "10001" } },
            { '2', new[] { "01110", "10001", "00001", "00010", "00100", "01000", "11111" } },
            { '9', new[] { "01110", "10001", "10001", "01111", "00001", "00010", "01100" } },
            { ' ', new[] { "00000", "00000", "00000", "00000", "00000", "00000", "00000" } },
        };

        static void DrawText(float[] dst, string text, int left, int top, int cell)
        {
            int x = left;
            int inset = Mathf.Max(1, cell / 8);
            foreach (char ch in text)
            {
                if (!Glyphs.TryGetValue(ch, out var rows)) rows = Glyphs[' '];
                for (int r = 0; r < 7; r++)
                for (int c = 0; c < 5; c++)
                {
                    if (rows[r][c] != '1') continue;
                    int cx0 = x + c * cell, cy1 = top - r * cell;
                    for (int y = cy1 - cell + inset; y < cy1 - inset + 1; y++)
                    for (int xx = cx0 + inset - 1; xx < cx0 + cell - inset + 1; xx++)
                        if (xx >= 0 && y >= 0 && xx < Size && y < Size) dst[y * Size + xx] = 1f;
                }
                x += cell * 6;
            }
        }

        static float[] Blur(float[] src, int radius)
        {
            var tmp = new float[src.Length];
            var dst = new float[src.Length];
            float k = 1f / (radius * 2 + 1);
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float s = 0;
                for (int d = -radius; d <= radius; d++) s += src[y * Size + Mathf.Clamp(x + d, 0, Size - 1)];
                tmp[y * Size + x] = s * k;
            }
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float s = 0;
                for (int d = -radius; d <= radius; d++) s += tmp[Mathf.Clamp(y + d, 0, Size - 1) * Size + x];
                dst[y * Size + x] = s * k;
            }
            return dst;
        }

        // 值噪声 + 分形
        static float Hash(int x, int y)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                return (h ^ (h >> 16)) / (float)uint.MaxValue;
            }
        }

        static float Noise(float x, float y)
        {
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            float a = Hash(ix, iy), b = Hash(ix + 1, iy), c = Hash(ix, iy + 1), d = Hash(ix + 1, iy + 1);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        static float Fbm(float x, float y, int octaves)
        {
            float s = 0, amp = 0.5f, norm = 0;
            for (int o = 0; o < octaves; o++) { s += Noise(x, y) * amp; norm += amp; x *= 2.03f; y *= 2.03f; amp *= 0.5f; }
            return s / norm;
        }
    }
}
