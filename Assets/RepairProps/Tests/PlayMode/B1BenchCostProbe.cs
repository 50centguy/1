#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using BorderRepair.TwoNight;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.Tests
{
    // Measures what the bench lighting, item finish and desk finish cost: the periodic scan, texture baking, the memory
    // the generated textures hold, and the GPU frame time of the bench view with each feature on and off.
    // Writes EXTERIOR_OUT/BenchCost/report.txt.
    public sealed class B1BenchCostProbe
    {
        readonly Berth04PlayableTests scene = new Berth04PlayableTests();
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

        [UnitySetUp] public IEnumerator SetUp() { yield return scene.SetUp(); }
        [UnityTearDown] public IEnumerator TearDown() { yield return scene.TearDown(); }

        [UnityTest, Timeout(300000)]
        public IEnumerator MeasureBenchCost()
        {
            var clinic = Object.FindFirstObjectByType<UnifiedClinicDirector>();
            Assert.IsTrue(clinic.Interact(ClinicTradeAction.Receive), clinic.LastMessage);
            clinic.Counter.DismissDialogue();
            Assert.IsTrue(clinic.PlaceOnBench(), "on bench");
            var receiver = clinic.Station.Inspector.CurrentItem;
            var bridge = receiver.GetComponent<RepairPropStationBridge>();
            float until = Time.realtimeSinceStartup + 15;
            while (!bridge.CanInteract) { Assert.Less(Time.realtimeSinceStartup, until); yield return null; }
            var workshop = Object.FindFirstObjectByType<B1CornerWorkshop>();
            var report = new StringBuilder();
            // 0. The desk pass from load: how long until done, and the slowest frame it caused.
            float started = Time.realtimeSinceStartup;
            workshop.ResetWorstLateUpdate();
            while ((workshop.DeskFinished == 0 || workshop.DeskPending > 0) && Time.realtimeSinceStartup < started + 40f) yield return null;
            report.AppendLine($"desk pass: done {Time.realtimeSinceStartup - started:F1} s after the bench was ready; worst workshop LateUpdate meanwhile {workshop.WorstLateUpdateMs:F2} ms");
            workshop.ResetWorstLateUpdate();
            for (float wait = Time.realtimeSinceStartup + 18f; Time.realtimeSinceStartup < wait; ) yield return null;
            report.AppendLine($"next 18 s (second scene-wide search): worst workshop LateUpdate {workshop.WorstLateUpdateMs:F2} ms");
            workshop.ResetWorstLateUpdate();
            for (float wait = Time.realtimeSinceStartup + 15f; Time.realtimeSinceStartup < wait; ) yield return null;
            report.AppendLine($"steady 15 s after that: worst workshop LateUpdate {workshop.WorstLateUpdateMs:F2} ms");
            var findClock = Stopwatch.StartNew();
            Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
            report.AppendLine($"(one scene-wide renderer search alone: {findClock.Elapsed.TotalMilliseconds:F2} ms)");
            {
                var T = typeof(B1CornerWorkshop);
                T.GetField("deskSweep", Any).SetValue(workshop, null);
                T.GetField("nextDeskSweep", Any).SetValue(workshop, 0f);
                T.GetField("deskGlobalSweeps", Any).SetValue(workshop, 0);
                var tick = T.GetMethod("SweepDesk", Any);
                var steps = new List<string>();
                for (int i = 0; i < 12; i++)
                {
                    var c = Stopwatch.StartNew();
                    tick.Invoke(workshop, null);
                    steps.Add(c.Elapsed.TotalMilliseconds.ToString("F2"));
                    if (T.GetField("deskSweep", Any).GetValue(workshop) == null) break;
                }
                report.AppendLine("sweep steps ms: " + string.Join(" ", steps));
            }
            report.AppendLine($"desk materials finished: {workshop.DeskFinished}, bench lights tuned: {workshop.TunedBenchLights}");

            // 1. The periodic scan (lights + desk renderers), steady state.
            var scan = typeof(B1CornerWorkshop).GetMethod("ScanBenchLights", Any);
            var late = typeof(B1CornerWorkshop).GetMethod("LateUpdate", Any);
            scan.Invoke(workshop, null);
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < 20; i++) scan.Invoke(workshop, null);
            report.AppendLine($"scan (steady): {sw.Elapsed.TotalMilliseconds / 20:F3} ms per call (runs once per second)");
            sw.Restart();
            for (int i = 0; i < 1000; i++) late.Invoke(workshop, null);
            report.AppendLine($"LateUpdate per frame (no scan due): {sw.Elapsed.TotalMilliseconds / 1000 * 1000:F1} us");
            report.AppendLine($"scene lights: {Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Length}, mesh renderers: {Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Length}");

            // 2. Worker-thread cost of one 512 normal map (off the main thread).
            var lum = new float[512 * 512];
            var rng = new System.Random(1);
            for (int i = 0; i < lum.Length; i++) lum[i] = (float)rng.NextDouble();
            var normalBytes = typeof(B1CornerWorkshop).GetMethod("NormalBytes", Any);
            sw.Restart(); normalBytes.Invoke(null, new object[] { lum, 512, 512, 8f });
            report.AppendLine($"worker: one 512 normal map {sw.Elapsed.TotalMilliseconds:F1} ms (background thread)");

            // 3. Memory held by generated textures and material copies.
            var owned = (List<Object>)typeof(B1CornerWorkshop).GetField("owned", Any).GetValue(workshop);
            var generated = owned.OfType<Texture2D>().Where(t => t != null && t.name.IndexOf("desk", StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            long bytes = generated.Sum(t => Profiler.GetRuntimeMemorySizeLong(t));
            report.AppendLine($"generated textures: {generated.Length}, {bytes / 1048576f:F1} MB ({string.Join(", ", generated.Select(t => $"{t.width}x{t.height} {t.format}").Distinct())})");
            var copies = (Dictionary<Material, Material>)typeof(B1CornerWorkshop).GetField("deskCopies", Any).GetValue(workshop);
            report.AppendLine($"desk copies: {copies.Values.Count(v => v != null)}, now Lit (were Simple Lit): {copies.Count(kv => kv.Value != null && kv.Key.shader != kv.Value.shader)}");

            // 4. GPU frame time of the bench view, each feature on and off.
            var cam = clinic.Station.Inspector.ViewCamera;
            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
            var key = workshop.ItemKey;
            workshop.enabled = false;  // hold the configuration still while measuring
            var inverse = copies.Where(kv => kv.Value != null).ToDictionary(kv => kv.Value, kv => kv.Key);
            var forward = copies.Where(kv => kv.Value != null).ToDictionary(kv => kv.Key, kv => kv.Value);
            void Swap(Dictionary<Material, Material> map)
            {
                foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                {
                    var ms = r.sharedMaterials; bool changed = false;
                    for (int i = 0; i < ms.Length; i++) if (ms[i] != null && map.TryGetValue(ms[i], out var to)) { ms[i] = to; changed = true; }
                    if (changed) r.sharedMaterials = ms;
                }
            }
            double Measure()
            {
                var previous = cam.targetTexture;
                cam.targetTexture = rt;
                for (int i = 0; i < 5; i++) cam.Render();
                AsyncGPUReadback.Request(rt, 0, 0, 1, 0, 1, 0, 1).WaitForCompletion();
                var times = new List<double>();
                for (int i = 0; i < 40; i++)
                {
                    var t = Stopwatch.StartNew();
                    cam.Render();
                    AsyncGPUReadback.Request(rt, 0, 0, 1, 0, 1, 0, 1).WaitForCompletion();
                    times.Add(t.Elapsed.TotalMilliseconds);
                }
                cam.targetTexture = previous;
                times.Sort();
                return times[times.Count / 2];
            }
            var shadows = key != null ? key.shadows : LightShadows.None;
            double all = Measure();
            if (key != null) key.shadows = LightShadows.None;
            double noKeyShadow = Measure();
            var urp = key != null ? key.GetComponent("UniversalAdditionalLightData") : null;
            if (key != null) key.shadows = LightShadows.Hard;
            double hard = Measure();
            double softLow = -1, lowTier = -1;
            if (key != null && urp != null)
            {
                key.shadows = LightShadows.Soft;
                var quality = urp.GetType().GetProperty("softShadowQuality");
                var was = quality.GetValue(urp);
                quality.SetValue(urp, Enum.Parse(quality.PropertyType, "Low"));
                softLow = Measure();
                quality.SetValue(urp, was);
            }
            if (key != null) { key.shadows = shadows; key.enabled = false; }
            double noKey = Measure();
            if (key != null) key.enabled = true;
            Swap(inverse);
            double noDesk = Measure();
            if (key != null) key.enabled = false;
            double neither = Measure();
            if (key != null) key.enabled = true;
            Swap(forward);
            double again = Measure();
            workshop.enabled = true;
            report.AppendLine("bench view 1920x1080, median render+GPU ms (40 frames):");
            report.AppendLine($"  everything on      {all:F2}");
            report.AppendLine($"  key, no shadow     {noKeyShadow:F2}");
            report.AppendLine($"  key, hard shadow   {hard:F2}");
            report.AppendLine($"  key, soft low q    {softLow:F2}");
            report.AppendLine($"  no item key        {noKey:F2}");
            report.AppendLine($"  original desk mats {noDesk:F2}");
            report.AppendLine($"  neither            {neither:F2}");
            report.AppendLine($"  everything (again) {again:F2}");

            var folder = Path.Combine(Environment.GetEnvironmentVariable("EXTERIOR_OUT") ?? "Temp", "BenchCost");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "report.txt"), report.ToString());
            Debug.Log(report.ToString());
            Object.Destroy(rt);
            yield return null;
        }
    }
}
#endif
