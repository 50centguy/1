using System.Collections;
using System.Collections.Generic;
using System.IO;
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
    /// 在 RepairTraces_Test 场景里真的跑一遍：扫描灯照痕迹 → 发现；擦锈 → 刻字被发现；条件 A（无痕迹）照了也发现不了。
    /// 顺便存几张截图到 D:/uetounity/Validation/RepairTraces/shots 方便人看。
    /// </summary>
    public class RepairTracesTestScenePlayTests
    {
        const string ScenePath = "Assets/RepairTraces/Scenes/RepairTraces_Test.unity";
        const string ShotDir = "D:/uetounity/Validation/RepairTraces/shots";

        TraceSurface surface;
        TraceScanner scanner;
        TraceExperiment experiment;
        Camera cam;
        Color32[] mask;
        int maskW;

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
            surface = Object.FindFirstObjectByType<TraceSurface>();
            scanner = Object.FindFirstObjectByType<TraceScanner>();
            experiment = Object.FindFirstObjectByType<TraceExperiment>();
            var inspector = Object.FindFirstObjectByType<TraceInspector>();
            Assert.IsNotNull(surface, "TraceSurface");
            Assert.IsNotNull(scanner, "TraceScanner");
            Assert.IsNotNull(experiment, "TraceExperiment");
            Assert.IsNotNull(inspector, "TraceInspector");
            inspector.enabled = false;          // 测试自己摆灯，不让鼠标抢
            cam = inspector.GetComponent<Camera>();
            cam.aspect = 1280f / 800f;          // 和截图 Render() 一样，屏幕坐标换算才对得上
            Assert.IsTrue(surface.traceMask != null && surface.traceMask.isReadable, "mask readable");
            mask = surface.traceMask.GetPixels32();
            maskW = surface.traceMask.width;
            Assert.IsNotNull(surface.WipeTexture, "wipe RT created (brush shader found)");
        }

        List<Vector2> UvsOf(int id, int step)
        {
            var list = new List<Vector2>();
            int h = mask.Length / maskW;
            for (int y = 0; y < h; y += step)
            for (int x = 0; x < maskW; x += step)
                if (mask[y * maskW + x].g == id) list.Add(new Vector2((x + 0.5f) / maskW, (y + 0.5f) / h));
            return list;
        }

        Vector3 WorldOf(Vector2 uv) => surface.transform.TransformPoint(new Vector3(uv.x - 0.5f, uv.y - 0.5f, 0f));

        Vector2 Center(List<Vector2> uvs)
        {
            Vector2 s = Vector2.zero;
            foreach (var u in uvs) s += u;
            return s / uvs.Count;
        }

        IEnumerator AimAndWait(Vector2 uv, float seconds)
        {
            Vector3 p = WorldOf(uv);
            Vector3 normal = -surface.transform.forward;    // Quad 的正面朝 -Z
            scanner.transform.position = p + normal * 0.32f + Vector3.back * 0.05f;
            scanner.transform.rotation = Quaternion.LookRotation(p - scanner.transform.position);
            scanner.scanning = true;
            float end = Time.time + seconds;
            while (Time.time < end) yield return null;
        }

        void Shot(string name)
        {
            var tex = Render();
            Directory.CreateDirectory(ShotDir);
            File.WriteAllBytes(Path.Combine(ShotDir, name + ".png"), tex.EncodeToPNG());
            Object.Destroy(tex);
        }

        Texture2D Render()
        {
            var rt = RenderTexture.GetTemporary(1280, 800, 24);
            var prev = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = prev;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            RenderTexture.ReleaseTemporary(rt);
            return tex;
        }

        /// <summary>面板上某个 uv 附近在截图里的平均亮度。</summary>
        float Luma(Texture2D shot, Vector2 uv)
        {
            Vector3 sp = cam.WorldToViewportPoint(WorldOf(uv));
            int cx = (int)(sp.x * shot.width), cy = (int)(sp.y * shot.height);
            float sum = 0; int k = 0;
            for (int y = -3; y <= 3; y++)
            for (int x = -3; x <= 3; x++) { var c = shot.GetPixel(cx + x, cy + y); sum += c.r * 0.3f + c.g * 0.59f + c.b * 0.11f; k++; }
            return sum / k;
        }

        [UnityTest]
        public IEnumerator UseAgeAndHandednessChangeTheLook()
        {
            experiment.Apply(2);
            scanner.scanning = false;

            // ③ 锈量：C# 和 HLSL 同一个公式
            surface.SetFloat("_UseAge", 0f);
            Assert.AreEqual(1f - experiment.Current.ageRust, surface.RustAmount, 1e-4f, "UseAge=0 时有效锈量");
            surface.SetFloat("_UseAge", 1f);
            Assert.AreEqual(1f, surface.RustAmount, 1e-4f, "UseAge=1 时有效锈量");

            // ③ 新 vs 旧：面板边上（掉漆）亮度要有变化
            surface.SetFloat("_UseAge", 0f);
            yield return null;
            var fresh = Render();
            Shot("06_age_new");
            surface.SetFloat("_UseAge", 1f);
            yield return null;
            var old = Render();
            Shot("07_age_old");
            float diff = 0f;
            foreach (var uv in new[] { new Vector2(0.5f, 0.012f), new Vector2(0.012f, 0.5f), new Vector2(0.926f, 0.926f), new Vector2(0.074f, 0.074f) })
                diff += Mathf.Abs(Luma(old, uv) - Luma(fresh, uv));
            Object.Destroy(fresh); Object.Destroy(old);
            Assert.Greater(diff, 0.05f, "使用时间应该改变边角的样子");

            // ④ 右手 vs 左手：右侧握持区在"右手"时更暗（手垢），左侧相反
            Vector2 leftGrip = new Vector2(30f / 512f, 262f / 512f), rightGrip = new Vector2(482f / 512f, 262f / 512f);
            surface.SetFloat("_Handedness", 1f);
            yield return null;
            var rightHanded = Render();
            Shot("08_right_handed");
            surface.SetFloat("_Handedness", 0f);
            yield return null;
            var leftHanded = Render();
            Shot("09_left_handed");
            float rightSideDelta = Luma(leftHanded, rightGrip) - Luma(rightHanded, rightGrip);
            float leftSideDelta = Luma(rightHanded, leftGrip) - Luma(leftHanded, leftGrip);
            Object.Destroy(rightHanded); Object.Destroy(leftHanded);
            Assert.Greater(rightSideDelta, 0.004f, "右手时右侧应该更暗");
            Assert.Greater(leftSideDelta, 0.004f, "左手时左侧应该更暗");
        }

        [UnityTest]
        public IEnumerator ScanRevealsAndDiscoversTraces()
        {
            experiment.Apply(2);                // C 扫描显形
            scanner.scanning = false;
            yield return null;
            Shot("01_no_scan");

            foreach (var info in surface.traces)
            {
                if (info.foundBy != TraceFoundBy.Scan) continue;
                var uvs = UvsOf(info.id, 2);
                Assert.Greater(uvs.Count, 0, "mask has pixels for " + info.label);
                // 对准痕迹中心照（锈不盖扫描类痕迹）
                Vector2 best = Center(uvs);
                float least = surface.RustLeftAt(best);
                yield return AimAndWait(best, 2.5f);
                if (info.id == 1) Shot("02_scan_ring");
                Assert.IsTrue(info.found, $"{info.label} 应该在 2.5 秒内被发现（进度 {info.progress:0.00}，锈 {least:0.00}）");
            }
            scanner.scanning = false;
        }

        [UnityTest]
        public IEnumerator ConditionANoTracesIsNeverDiscovered()
        {
            experiment.Apply(0);                // A 无痕迹
            var ring = surface.traces.Find(t => t.id == 1);
            yield return AimAndWait(Center(UvsOf(1, 2)) + new Vector2(0f, 58f / 512f), 2f);
            Assert.IsFalse(ring.found, "强度 0 时不应发现痕迹");
            scanner.scanning = false;
        }

        [UnityTest]
        public IEnumerator WipeDissolvesRustAndDiscoversEngraving()
        {
            experiment.Apply(2);
            scanner.scanning = false;
            var engraving = surface.traces.Find(t => t.foundBy == TraceFoundBy.Wipe);
            Assert.IsNotNull(engraving);
            yield return null;
            Shot("03_before_wipe");

            // 横着一行行擦过刻字的范围，像玩家一样每帧擦一点
            var uvs = UvsOf(engraving.id, 4);
            float minX = 1, maxX = 0, minY = 1, maxY = 0;
            foreach (var u in uvs) { minX = Mathf.Min(minX, u.x); maxX = Mathf.Max(maxX, u.x); minY = Mathf.Min(minY, u.y); maxY = Mathf.Max(maxY, u.y); }
            int frames = 0;
            for (float y = minY; y <= maxY + 0.001f && !engraving.found; y += surface.brushRadius * 0.8f)
            {
                for (float x = minX; x <= maxX; x += surface.brushRadius * 0.5f)
                {
                    for (int k = 0; k < 3; k++) surface.Wipe(new Vector2(x, y), surface.brushRate * 0.05f);
                    if (++frames % 4 == 0) yield return null;
                }
            }
            // 再整体擦两遍保证锈厚的地方也擦掉
            for (int pass = 0; pass < 4 && !engraving.found; pass++)
                foreach (var u in uvs) { surface.Wipe(u, surface.brushRate * 0.05f); if (++frames % 20 == 0) yield return null; }
            yield return null;
            Shot("04_after_wipe");
            Assert.IsTrue(engraving.found, $"擦完刻字应该被发现（进度 {engraving.progress:0.00}）");

            // GPU 上的擦除记录真的写进去了
            var c = ReadWipe(Center(uvs));
            Assert.Greater(c, 0.5f, "WipeMask RT 中心值");
            var corner = ReadWipe(new Vector2(0.03f, 0.97f));
            Assert.Less(corner, 0.05f, "没擦过的角落应该还是 0");

            // 扫描灯照着擦干净的刻字，看溶解边缘和刻字深度
            yield return AimAndWait(Center(uvs), 0.3f);
            Shot("05_wiped_under_scan");
            scanner.scanning = false;
        }

        float ReadWipe(Vector2 uv)
        {
            var rt = surface.WipeTexture;
            RenderTexture.active = rt;
            var t = new Texture2D(1, 1, TextureFormat.RGBA32, false, true);
            t.ReadPixels(new Rect(Mathf.Clamp((int)(uv.x * rt.width), 0, rt.width - 1), Mathf.Clamp((int)(uv.y * rt.height), 0, rt.height - 1), 1, 1), 0, 0);
            t.Apply();
            RenderTexture.active = null;
            float v = t.GetPixel(0, 0).r;
            Object.Destroy(t);
            return v;
        }
    }
}
