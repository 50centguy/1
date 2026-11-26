using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using BorderRepair.FirstOrder;
using System.Linq;
using System.Text;
using BorderRepair.TwoNight;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using Debug = UnityEngine.Debug;

namespace BorderRepair.RepairProps.Tests
{
    // Read only (temporary): what the bench close-up costs. The close-up renders through the inspector's own camera; the
    // join culls the district only for the player's eye, so the close-up gets whatever the eye last left.
    public sealed partial class Berth04PlayableTests
    {
        [UnityTest, Explicit("diagnostic; run by name"), Timeout(900000)]
        public IEnumerator Diagnose_CloseupCost()
        {
            for (int i = 0; i < 30; i++) yield return null;
            var join = Berth04Playable.Current.Join;
            var clinic = Object.FindFirstObjectByType<UnifiedClinicDirector>();
            var close = clinic.Station.Inspector.ViewCamera;
            var sb = new StringBuilder("== bench close-up (inspector camera) at 1920x1080\n");
            sb.AppendFormat("  close-up camera {0} at {1} fwd {2}, far {3}\n", close.name, close.transform.position.ToString("F2"), close.transform.forward.ToString("F2"), close.farClipPlane);
            bool async = Berth04Measure.SyncShaders();
            var eye = join.Eye;
            int Lights() => Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Count(l => l.isActiveAndEnabled);
            foreach (var (label, s) in new[] { ("eye last saw the door", Berth04Measure.Standpoints[3]), ("eye last at the bench (district culled)", Berth04Measure.Standpoints[1]) })
            {
                join.Walker.PlaceAt(s.feet, s.yaw, s.pitch);
                yield return null; yield return null;
                join.Evaluate(eye);
                Berth04Measure.WarmUp(close);
                float t = Berth04Measure.Time1080(close);
                sb.AppendFormat("  {0,-44} {1,6:F1} ms   district hidden {2}, lights on {3}\n", label, t, join.DistrictHiddenCount, Lights());
                Berth04Measure.Frame(close, "closeup - " + Berth04Measure.Safe(label) + ".jpg");
            }
            Berth04Measure.WarmUp(close, () => join.Evaluate(close));
            float own = Berth04Measure.Time1080(close, () => join.Evaluate(close));
            sb.AppendFormat("  {0,-44} {1,6:F1} ms   district hidden {2}, lights on {3}\n", "join evaluated for the close-up camera", own, join.DistrictHiddenCount, Lights());
            float eyeT = Berth04Measure.Time1080(eye);
            sb.AppendFormat("  (player eye at the bench for comparison {0:F1} ms)\n", eyeT);
            Berth04Measure.RestoreShaders(async);
            Berth04Measure.Append("closeup_cost.txt", sb.ToString());
            Debug.Log(sb.ToString());
        }

        static readonly string[] FrameMarkers =
        {
            "PlayerLoop", "Update.ScriptRunBehaviourUpdate", "PreLateUpdate.ScriptRunBehaviourLateUpdate", "FixedUpdate.PhysicsFixedUpdate",
            "PostLateUpdate.PlayerUpdateCanvases", "Canvas.SendWillRenderCanvases", "PostLateUpdate.FinishFrameRendering", "Inl_UniversalRenderPipeline.RenderSingleCameraInternal",
            "GC.Collect", "GC Allocated In Frame", "GC Allocation In Frame Count",
        };

        static IEnumerator FrameStats(StringBuilder sb, string label, int frames)
        {
            var recs = new List<(string name, ProfilerRecorder r)>();
            foreach (var m in FrameMarkers)
            {
                var cat = m.StartsWith("GC") ? ProfilerCategory.Memory : ProfilerCategory.Internal;
                recs.Add((m, ProfilerRecorder.StartNew(cat, m, frames + 4)));
            }
            var sums = new double[recs.Count]; var cnt = new long[recs.Count];
            var ms = new List<double>();
            for (int i = 0; i < 10; i++) yield return null;
            var w = Stopwatch.StartNew();
            for (int i = 0; i < frames; i++)
            {
                w.Restart();
                yield return null;
                ms.Add(w.Elapsed.TotalMilliseconds);
                for (int k = 0; k < recs.Count; k++) { sums[k] += recs[k].r.LastValue; cnt[k] += recs[k].r.LastValueAsDouble > 0 ? 1 : 0; }
            }
            ms.Sort();
            sb.AppendFormat("  {0}: frame median {1:F1} ms, p90 {2:F1}, max {3:F1}\n", label, ms[ms.Count / 2], ms[ms.Count * 9 / 10], ms[ms.Count - 1]);
            for (int k = 0; k < recs.Count; k++)
            {
                double avg = sums[k] / frames;
                sb.AppendFormat("      {0,-58} {1,10:F3} {2}\n", recs[k].name, recs[k].name.StartsWith("GC ") ? avg : avg / 1e6, recs[k].name.StartsWith("GC ") ? "(per frame)" : "ms");
                recs[k].r.Dispose();
            }
        }

        [UnityTest, Explicit("diagnostic; run by name"), Timeout(900000)]
        public IEnumerator Diagnose_RepairScreenFrames()
        {
            for (int i = 0; i < 30; i++) yield return null;
            var join = Berth04Playable.Current.Join;
            var clinic = Object.FindFirstObjectByType<UnifiedClinicDirector>();
            var sb = new StringBuilder("== real frames (player loop, Stopwatch per frame; markers average ms per frame)\n");
            var s = Berth04Measure.Standpoints[1];
            join.Walker.PlaceAt(s.feet, s.yaw, s.pitch);
            yield return FrameStats(sb, "room, at the bench", 240);
            string sku = RepairPropSupplyPolicy.SkuFor(RepairPropKind.Receiver);
            ClinicSupplies.Purchase(clinic.State, new Dictionary<string, int> { { sku, 1 } }, System.Guid.NewGuid().ToString("N"), out string reason);
            bool got = clinic.Interact(ClinicTradeAction.Receive);
            yield return null;
            bool placed = clinic.PlaceOnBench();
            sb.AppendFormat("  received {0}, placed {1}, console open {2}, msg {3}\n", got, placed, clinic.ConsoleOpen, clinic.LastMessage);
            var cams = Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).Where(c => c.isActiveAndEnabled).Select(c => c.name + (c.targetTexture ? "(RT)" : ""));
            sb.Append("  cameras on: ").Append(string.Join(", ", cams)).Append('\n');
            yield return FrameStats(sb, "repair console open", 240);
            // Each suspect's own work, called by hand 50 times: ms and bytes allocated per call.
            sb.Append("  per call, by hand (console open):\n");
            foreach (var (type, method) in new[] { ("FirstPersonWalker", "Update"), ("RepairPropArOverlay", "LateUpdate"), ("RobotNightWorkspace", "LateUpdate"),
                                                   ("RepairPropContextPanel", "Update"), ("UnifiedClinicDirector", "LateUpdate"), ("ItemInspector", "LateUpdate"), ("RepairBenchLeads", "LateUpdate"), ("CleanableSurface", "LateUpdate") })
            {
                foreach (var mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None).Where(b => b.GetType().Name == type && b.isActiveAndEnabled))
                {
                    var mi = mb.GetType().GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
                    if (mi == null) continue;
                    mi.Invoke(mb, null);
                    long b0 = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
                    var sw = Stopwatch.StartNew();
                    for (int i = 0; i < 50; i++) mi.Invoke(mb, null);
                    double each = sw.Elapsed.TotalMilliseconds / 50;
                    long bytes = (UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() - b0) / 50;
                    sb.AppendFormat("      {0}.{1} on {2}: {3:F3} ms, {4} bytes\n", type, method, mb.name, each, bytes);
                }
                yield return null;
            }
            // Per script: every [Invoke] marker (Update / LateUpdate of each behaviour type) and UI markers, over 120 frames.
            UnityEngine.Profiling.Profiler.enabled = true;
            for (int i = 0; i < 30; i++) yield return null;
            var handles = new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(handles);
            var picks = handles.Select(h => (h, d: ProfilerRecorderHandle.GetDescription(h)))
                .Where(x => x.d.Name.Contains("[Invoke]") || x.d.Name.StartsWith("Canvas.") || x.d.Name.StartsWith("UGUI.") || x.d.Name.StartsWith("Layout") || x.d.Name.Contains("TextMeshPro") || x.d.Name.StartsWith("TMP"))
                .Select(x => (name: x.d.Name, r: ProfilerRecorder.StartNew(x.d.Category, x.d.Name, 130))).ToList();
            for (int i = 0; i < 125; i++) yield return null;
            var rows = new List<(string, double)>();
            foreach (var (name, r) in picks)
            {
                double sum = 0; int n = Mathf.Min(r.Count, 120);
                for (int i = 0; i < n; i++) sum += r.GetSample(i).Value;
                if (n > 0) rows.Add((name, sum / n / 1e6));
                r.Dispose();
            }
            sb.Append("  top markers with the console open (ms per frame):\n");
            foreach (var (name, v) in rows.OrderByDescending(x => x.Item2).Take(30)) sb.AppendFormat("      {0,-80} {1,8:F3}\n", name, v);
            Berth04Measure.Append("closeup_cost.txt", sb.ToString());
            Debug.Log(sb.ToString());
        }

#if UNITY_EDITOR
        // Where the console's garbage comes from: the profiler's own frame hierarchy, GC bytes per sample (total), for
        // every sample allocating over 512 bytes, ten levels down, over the last few frames.
        [UnityTest, Explicit("diagnostic; run by name"), Timeout(900000)]
        public IEnumerator Diagnose_RepairScreenAllocs()
        {
            for (int i = 0; i < 30; i++) yield return null;
            var join = Berth04Playable.Current.Join;
            var clinic = Object.FindFirstObjectByType<UnifiedClinicDirector>();
            var s = Berth04Measure.Standpoints[1];
            join.Walker.PlaceAt(s.feet, s.yaw, s.pitch);
            string sku = RepairPropSupplyPolicy.SkuFor(RepairPropKind.Receiver);
            ClinicSupplies.Purchase(clinic.State, new Dictionary<string, int> { { sku, 1 } }, System.Guid.NewGuid().ToString("N"), out _);
            clinic.Interact(ClinicTradeAction.Receive);
            yield return null;
            clinic.PlaceOnBench();
            for (int i = 0; i < 60; i++) yield return null;
            UnityEditorInternal.ProfilerDriver.ClearAllFrames();
            UnityEditorInternal.ProfilerDriver.profileEditor = false;
            UnityEngine.Profiling.Profiler.enabled = true;
            UnityEditorInternal.ProfilerDriver.enabled = true;
            for (int i = 0; i < 40; i++) yield return null;
            UnityEditorInternal.ProfilerDriver.enabled = false;
            var sb = new StringBuilder("== GC bytes by profiler sample, repair console open\n");
            var totals = new Dictionary<string, double>();
            int last = UnityEditorInternal.ProfilerDriver.lastFrameIndex, frames = 0;
            for (int f = last - 12; f <= last - 2; f++)
            {
                if (f < UnityEditorInternal.ProfilerDriver.firstFrameIndex) continue;
                using (var view = UnityEditorInternal.ProfilerDriver.GetHierarchyFrameDataView(f, 0, UnityEditor.Profiling.HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName,
                           UnityEditor.Profiling.HierarchyFrameDataView.columnGcMemory, false))
                {
                    if (view == null || !view.valid) continue;
                    frames++;
                    void Walk(int id, string path, int depth)
                    {
                        var kids = new List<int>();
                        view.GetItemChildren(id, kids);
                        foreach (var k in kids)
                        {
                            float gc = view.GetItemColumnDataAsFloat(k, UnityEditor.Profiling.HierarchyFrameDataView.columnGcMemory);
                            if (gc < 512) continue;
                            string p = path + " / " + view.GetItemName(k);
                            totals[p] = (totals.TryGetValue(p, out var t) ? t : 0) + gc;
                            if (depth < 10) Walk(k, p, depth + 1);
                        }
                    }
                    Walk(view.GetRootItemID(), "", 0);
                }
            }
            sb.AppendFormat("  frames read {0} (first {1}, last {2})\n", frames, UnityEditorInternal.ProfilerDriver.firstFrameIndex, last);
            foreach (var kv in totals.OrderBy(x => x.Key)) sb.AppendFormat("  {0,9:F0} B/frame  {1}\n", kv.Value / Mathf.Max(1, frames), kv.Key);
            Berth04Measure.Append("closeup_allocs.txt", sb.ToString());
            Debug.Log(sb.ToString());
        }
#endif
    }
}
