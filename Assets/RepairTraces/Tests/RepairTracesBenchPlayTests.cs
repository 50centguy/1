using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace BorderRepair.RepairTraces.Tests
{
    /// <summary>
    /// 修理台 + 信号接收器：把所有故障走一遍。
    /// 1. 后盖装着时，里面的故障照不到；拆了后盖，每个扫描类故障都能被发现；紫外水位线白光下不算、紫外灯下算
    /// 2. 盐渍、假芯片要擦才发现；关掉的故障照不出来；残留记忆选择、换零件 / 留痕修会写进记录
    /// 截图存到 D:/uetounity/Validation/RepairTraces/shots/bench_*.png
    /// </summary>
    public class RepairTracesBenchPlayTests
    {
        const string ScenePath = "Assets/RepairTraces/Scenes/RepairTraces_Bench_Receiver.unity";
        const string ShotDir = "D:/uetounity/Validation/RepairTraces/shots";
        const string ReportPath = "D:/uetounity/Validation/RepairTraces/bench_report.txt";

        TraceScanner scanner;
        TraceExperiment experiment;
        TraceBenchSession session;
        TraceInspector inspector;
        Camera cam;

        [UnitySetUp]
        public IEnumerator Load()
        {
#if UNITY_EDITOR
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            yield break;
#endif
            yield return null;
            yield return null;
            scanner = Object.FindFirstObjectByType<TraceScanner>();
            experiment = Object.FindFirstObjectByType<TraceExperiment>();
            session = Object.FindFirstObjectByType<TraceBenchSession>();
            inspector = Object.FindFirstObjectByType<TraceInspector>();
            Assert.IsNotNull(scanner); Assert.IsNotNull(experiment); Assert.IsNotNull(session); Assert.IsNotNull(inspector);
            inspector.enabled = false;
            cam = inspector.GetComponent<Camera>();
            cam.aspect = 1280f / 800f;
            Assert.Greater(experiment.surfaces.Count, 3, "surfaces");
        }

        List<TraceSurface> With(int id) => experiment.surfaces.FindAll(s => s != null && s.HasTrace(id));

        TraceInfo Info(int id)
        {
            foreach (var s in With(id)) foreach (var t in s.traces) if (t.id == id) return t;
            return null;
        }

        bool Found(int id)
        {
            foreach (var s in With(id)) foreach (var t in s.traces) if (t.id == id && t.found) return true;
            return false;
        }

        /// <summary>把扫描灯摆到某个故障正上方 8 cm 照它，最多照 seconds 秒。</summary>
        IEnumerator ScanAt(int id, float seconds, bool uv = false)
        {
            scanner.uvMode = uv;
            bool aimed = false;
            foreach (var s in With(id))
            {
                if (!s.TraceCenter(id, out var p, out var n)) continue;
                scanner.transform.position = p + n * 0.08f;
                scanner.transform.rotation = Quaternion.LookRotation(p - scanner.transform.position);
                aimed = true;
                break;
            }
            if (!aimed) yield break;
            scanner.scanning = true;
            float t = 0f;
            while (t < seconds && !Found(id)) { t += Time.deltaTime; yield return null; }
            scanner.scanning = false;
            yield return null;
        }

        [UnityTest]
        public IEnumerator ScanFindsEveryFaultOnlyWhenReachable()
        {
            var sb = new StringBuilder();
            experiment.Apply(2);
            yield return null;
            Shot("bench_01_overview");

            // 后盖装着：里面的电池胶带照不到
            yield return ScanAt(12, 1.5f);
            sb.AppendLine($"cover on: tape(12) found={Found(12)}");
            Assert.IsFalse(Found(12), "后盖没拆，里面的胶带不该被发现");

            // 外面的痕迹：磕痕、拧花的螺丝、刀痕
            foreach (int id in new[] { 2, 3, 4 })
            {
                yield return ScanAt(id, 5f);
                sb.AppendLine($"scan {id} {Info(id)?.label}: found={Found(id)} progress={Info(id)?.progress:0.00}");
            }
            // 扫描灯照着拧花的螺丝（A1）拍一张
            foreach (var s3 in With(3))
                if (s3.TraceCenter(3, out var p3, out var n3))
                {
                    scanner.transform.position = p3 + n3 * 0.1f + Vector3.forward * 0.03f;
                    scanner.transform.rotation = Quaternion.LookRotation(p3 - scanner.transform.position);
                    scanner.scanning = true;
                    yield return null; yield return null;
                    Shot("bench_02_outside_scan");
                    scanner.scanning = false;
                    break;
                }

            session.SetDisassembled(true, instant: true);
            yield return null;
            yield return null;
            foreach (int id in new[] { 1, 5, 6, 10, 12, 13 })
            {
                yield return ScanAt(id, 5f);
                sb.AppendLine($"scan {id} {Info(id)?.label}: found={Found(id)} progress={Info(id)?.progress:0.00}");
            }
            // 拍一张扫描灯照在主板上的
            if (With(5).Count > 0 && With(5)[0].TraceCenter(5, out var mp, out var mn))
            {
                scanner.transform.position = mp + mn * 0.09f;
                scanner.transform.rotation = Quaternion.LookRotation(mp - scanner.transform.position);
                scanner.scanning = true;
                yield return null; yield return null;
                Shot("bench_03_inside_scan");
                scanner.scanning = false;
            }

            // 紫外水位线：白光照 2 秒不算，紫外灯下才算
            yield return ScanAt(7, 2f, uv: false);
            bool whiteFound = Found(7);
            yield return ScanAt(7, 5f, uv: true);
            sb.AppendLine($"uv tide(7): white={whiteFound} uv={Found(7)}");
            var mainboard = With(7).Find(s => s.name == "RX_Mainboard");
            if (mainboard != null && mainboard.TraceCenter(7, out var up, out var un))
            {
                // 近景：同一个位置，白光 / 紫外灯各拍一张
                var keepPos = cam.transform.position; var keepRot = cam.transform.rotation; float keepFov = cam.fieldOfView;
                cam.transform.position = up + un * 0.09f + Vector3.forward * 0.05f;
                cam.transform.LookAt(up);
                cam.fieldOfView = 40f;
                scanner.transform.position = up + un * 0.07f;
                scanner.transform.rotation = Quaternion.LookRotation(up - scanner.transform.position);
                scanner.scanning = true;
                scanner.uvMode = false;
                yield return null; yield return null;
                Shot("bench_04a_white_lamp");
                scanner.uvMode = true;
                yield return null; yield return null;
                Shot("bench_04b_uv_lamp");
                scanner.scanning = false;
                scanner.uvMode = false;
                cam.transform.SetPositionAndRotation(keepPos, keepRot);
                cam.fieldOfView = keepFov;
            }

            // 残留记忆：发现后出现选择
            sb.AppendLine($"memory prompt={session.MemoryPrompt}");
            if (session.MemoryPrompt) session.ChooseMemory(true);
            sb.AppendLine($"memory read={session.MemoryRead}");

            File.AppendAllText(ReportPath, "== scan ==\n" + sb, new UTF8Encoding(false));
            Debug.Log("[RepairTraces bench]\n" + sb);

            Assert.IsFalse(whiteFound, "紫外水位线不该在白光下被发现");
            Assert.IsTrue(Found(7), "紫外灯下应该发现水位线");
            foreach (int id in new[] { 1, 2, 3, 4, 5, 6, 10, 12, 13 })
                Assert.IsTrue(Found(id), $"扫描应该发现故障 {id} {Info(id)?.label}");
            Assert.AreEqual(true, session.MemoryRead, "记忆选择");
        }

        [UnityTest]
        public IEnumerator WipeToggleAndRepairChoices()
        {
            var sb = new StringBuilder();
            experiment.Apply(2);
            session.SetDisassembled(true, instant: true);
            yield return null;

            // 关掉 A1：照了也发现不了
            experiment.SetFault(3, false);
            yield return ScanAt(3, 2.5f);
            bool offFound = Found(3);
            experiment.SetFault(3, true);
            sb.AppendLine($"A1 off -> found={offFound}");

            // 擦：盐渍(8)、假芯片(9)
            foreach (int id in new[] { 8, 9 })
            {
                var surfaces = With(id);
                Assert.Greater(surfaces.Count, 0, "没有零件带故障 " + id);
                var s = surfaces[0];
                var cells = s.WipeCellsOf(id);
                sb.AppendLine($"wipe {id}: cells={cells.Count} brush={s.brushRadius:0.0000}");
                for (int pass = 0; pass < 6 && !Found(id); pass++)
                {
                    for (int k = 0; k < cells.Count; k += Mathf.Max(1, cells.Count / 60)) s.Wipe(cells[k], 0.5f);
                    yield return null;
                }
                sb.AppendLine($"wipe {id} {Info(id)?.label}: found={Found(id)} progress={Info(id)?.progress:0.00}");
            }
            if (With(9).Count > 0)
            {
                // 擦完拍一张主板（扫描灯从上面照）
                var main = With(9)[0].transform;
                var c = main.GetComponent<Renderer>().bounds.center;
                var keepPos = cam.transform.position; var keepRot = cam.transform.rotation; float keepFov = cam.fieldOfView;
                cam.transform.position = c + Vector3.up * 0.09f + Vector3.forward * 0.05f;
                cam.transform.LookAt(c);
                cam.fieldOfView = 30f;
                yield return null;
                Shot("bench_05_wiped_inside");

                // 金继式：换零件 → 留痕修 / 隐形修
                session.SwapPart(true);
                while (session.Busy) yield return null;
                yield return Real(0.9f);   // 等接缝淡入
                Shot("bench_06_swap_visible");
                session.SetSeamVisible(false);
                yield return Real(0.8f);
                Shot("bench_07_swap_invisible");
                cam.transform.SetPositionAndRotation(keepPos, keepRot);
                cam.fieldOfView = keepFov;
            }
            sb.AppendLine($"swapped={session.Swapped} seamVisible={session.SeamVisible}");

            yield return null;
            string csv = File.Exists(experiment.LogPath) ? File.ReadAllText(experiment.LogPath) : "";
            foreach (var evt in new[] { "fault_off", "cover_removed", "part_swapped", "repair_invisible" })
                sb.AppendLine($"csv has {evt}: {csv.Contains(evt)}");

            File.AppendAllText(ReportPath, "== wipe/choices ==\n" + sb, new UTF8Encoding(false));
            Debug.Log("[RepairTraces bench]\n" + sb);

            Assert.IsFalse(offFound, "关掉的故障不该被发现");
            Assert.IsTrue(Found(8), "盐渍擦掉后应该被发现");
            Assert.IsTrue(Found(9), "假芯片擦掉后应该被发现");
            Assert.IsTrue(csv.Contains("fault_off") && csv.Contains("part_swapped") && csv.Contains("repair_invisible"), "选择要写进 CSV");
        }

        static IEnumerator Real(float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end) yield return null;
        }

        /// <summary>
        /// 义眼 HUD：开场 → 发现线索卡 → 螺丝滑丝 → 取丝器拆盖 → 残留记忆（读取 → 已篡改）→ 换件卡 → 故障开关面板 → 结案报告。
        /// 只拍图、检查界面状态，不重复测玩法。
        /// </summary>
        [UnityTest]
        public IEnumerator HudSequence()
        {
            var hud = Object.FindFirstObjectByType<TraceHud>();
            Assert.IsNotNull(hud, "相机上应该有 TraceHud");
            Assert.IsFalse(inspector.drawGui, "有 HUD 时旧文字界面应该关掉");
            var sb = new StringBuilder();
            experiment.Apply(2);
            yield return Real(2.2f);                 // 开场动画
            yield return HudShot("hud_01_boot");

            // 外面的磕痕：发现 → 线索卡
            yield return ScanAt(2, 5f);
            scanner.scanning = false;
            yield return Real(1.6f);
            yield return HudShot("hud_02_clue_card");
            float t0 = Time.realtimeSinceStartup;
            while (hud.DiscoveryBusy && Time.realtimeSinceStartup - t0 < 30f) yield return null;
            yield return Real(0.6f);
            yield return HudShot("hud_03_archive");

            // 拆后盖：第一次打滑，第二次用取丝器
            session.ToggleCover();
            yield return Real(0.5f);
            yield return HudShot("hud_04_screw_stripped");
            while (session.Busy) yield return null;
            sb.AppendLine($"after stripped: disassembled={session.Disassembled} extractor={session.ExtractorReady}");
            session.ToggleCover();
            yield return Real(1.0f);
            yield return HudShot("hud_05_extractor");
            t0 = Time.realtimeSinceStartup;
            while ((session.Busy || !session.Disassembled) && Time.realtimeSinceStartup - t0 < 10f) yield return null;
            sb.AppendLine($"after extractor: disassembled={session.Disassembled} screwsOut={session.ScrewsOut}/{session.ScrewCount}");

            // 残留记忆
            yield return ScanAt(10, 5f);
            scanner.scanning = false;
            t0 = Time.realtimeSinceStartup;
            while (!hud.MemoryDialogOpen && Time.realtimeSinceStartup - t0 < 60f) yield return null;   // 线索卡按字数停留，前面可能排着几张
            yield return Real(0.8f);
            yield return HudShot("hud_06_memory_dialog");
            sb.AppendLine($"memory dialog={hud.MemoryDialogOpen} prompt={session.MemoryPrompt}");
            session.ChooseMemory(true);
            yield return Real(3.6f);
            yield return HudShot("hud_07_memory_tampered");

            // 换件 + 故障开关面板
            session.SwapPart(true);
            while (session.Busy) yield return null;
            yield return Real(1.0f);
            hud.ToggleFaultPanel();
            yield return Real(0.9f);
            yield return HudShot("hud_08_swap_and_toggles");
            experiment.SetFault(4, false);
            yield return Real(0.8f);
            yield return HudShot("hud_09_fault_off_banner");
            experiment.SetFault(4, true);
            hud.ToggleFaultPanel();

            // 结案报告
            hud.OpenReport();
            yield return Real(3.0f);
            yield return HudShot("hud_10_report");
            sb.AppendLine($"report open={hud.ReportOpen}");
            hud.CloseReport();
            yield return Real(0.6f);

            File.AppendAllText(ReportPath, "== hud ==\n" + sb, new UTF8Encoding(false));
            Debug.Log("[RepairTraces hud]\n" + sb);
            Assert.IsTrue(session.Disassembled, "取丝器之后后盖应该拆下来");
            Assert.AreEqual(true, session.MemoryRead);
        }

        /// <summary>
        /// 拍 HUD：先让相机画到 1920×1080 的贴图上、等两帧，画布按这个尺寸重新排版，再拍。
        /// （直接拍的话画布是按批处理模式的小窗口排的，12 号字会被放大成一团。）
        /// </summary>
        IEnumerator HudShot(string name)
        {
            var rt = RenderTexture.GetTemporary(1920, 1080, 24);
            var prev = cam.targetTexture;
            cam.targetTexture = rt;
            yield return null;
            yield return null;
            Canvas.ForceUpdateCanvases();
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = prev;
            RenderTexture.ReleaseTemporary(rt);
            Directory.CreateDirectory(ShotDir);
            File.WriteAllBytes(Path.Combine(ShotDir, name + ".png"), tex.EncodeToPNG());
            Object.Destroy(tex);
        }

        void Shot(string name)
        {
            var rt = RenderTexture.GetTemporary(1280, 800, 24);
            var prev = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = prev;
            RenderTexture.active = rt;
            var tex = new Texture2D(1280, 800, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 800), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            RenderTexture.ReleaseTemporary(rt);
            Directory.CreateDirectory(ShotDir);
            File.WriteAllBytes(Path.Combine(ShotDir, name + ".png"), tex.EncodeToPNG());
            Object.Destroy(tex);
        }
    }
}
