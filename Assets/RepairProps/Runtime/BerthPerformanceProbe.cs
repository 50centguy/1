#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using BorderRepair.Art.UnifiedClinic.PS2;
using BorderRepair.TwoNight;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

namespace BorderRepair.RepairProps
{
    public sealed class BerthPerformanceProbe : MonoBehaviour
    {
        const int Warmup = 120, Frames = 240, Width = 1920, Height = 1080;
        string output;

        [Serializable] sealed class View
        {
            public string name;
            public Vector3 feet, eye, eulerDegrees;
            public float fov, outdoorBlend;
            public int districtRenderers, clinicRenderers, districtHidden, clinicHidden;
            public double[] frameMs = new double[Frames];
            public double meanMs, p50Ms, p95Ms, p99Ms, maxMs;
            public double meanDrawCalls = -1, meanTriangles = -1, meanGpuMs = -1, meanCpuMs = -1;
            public int drawSamples, triangleSamples, gpuSamples, cpuSamples;
            public long unityAllocatedBytes;
        }

        [Serializable] sealed class Report
        {
            public string utc, unityVersion, buildGuid, gpu, graphicsApi, cpu, quality, saveDirectory;
            public string entry = Berth04Playable.EntryScene;
            public string method = "Fixed player-eye poses, idle B1, one explicit camera render to ARGB32 per player loop. Wall-clock intervals include game logic and driver waits. Nearest-rank percentiles. No display-present or scanout timing. Unavailable counters = -1.";
            public bool offscreen = true;
            public int width = Width, height = Height, warmupPerView = Warmup, counterPrimingFrames = 8, samplesPerView = Frames;
            public View[] views = new View[3];
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Bootstrap()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-berthBenchmark");
            if (i < 0) return;
            try
            {
                if (i + 1 == args.Length || !string.Equals(Path.GetPathRoot(args[i + 1])?.Replace('/', '\\'), @"D:\", StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("-berthBenchmark requires an absolute D-drive output directory.");
                var root = Path.GetFullPath(args[i + 1]);
                var run = Directory.CreateDirectory(Path.Combine(root, "run-" + Guid.NewGuid().ToString("N"))).FullName;
                TwoNightSave.OverrideDirectory = Directory.CreateDirectory(Path.Combine(run, "IsolatedSave")).FullName;
                Berth04Playable.StartTutorial = false;
                var host = new GameObject(nameof(BerthPerformanceProbe));
                DontDestroyOnLoad(host);
                host.AddComponent<BerthPerformanceProbe>().output = run;
                Debug.Log("[BerthBenchmark] " + run);
            }
            catch (Exception e) { Debug.LogException(e); Application.Quit(2); }
        }

        IEnumerator Start()
        {
            using var run = Run().GetEnumerator();
            while (true)
            {
                bool next;
                try { next = run.MoveNext(); }
                catch (Exception e)
                {
                    Debug.LogException(e);
                    try { File.WriteAllText(Path.Combine(output, "failure.txt"), e.ToString()); }
                    finally { Application.Quit(3); }
                    yield break;
                }
                if (!next) break;
                yield return run.Current;
            }
            Application.Quit(0);
        }

        IEnumerable<object> Run()
        {
            Application.runInBackground = true;
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                throw new InvalidOperationException("B1 benchmark requires a graphics device.");
            foreach (var path in new[] { Berth04Playable.EntryScene, Berth04Playable.PlayableClinicScene,
                         Berth04Playable.DistrictScene, Berth04Playable.InteriorArtScene })
                if (SceneUtility.GetBuildIndexByScenePath(path) < 0)
                    throw new InvalidOperationException("Missing scene in player build: " + path);

            if (!Berth04Playable.Current && SceneManager.GetActiveScene().path != Berth04Playable.EntryScene)
                yield return SceneManager.LoadSceneAsync(Berth04Playable.EntryScene, LoadSceneMode.Single);
            double deadline = Time.realtimeSinceStartupAsDouble + 180;
            while (Berth04Playable.Current?.Ready != true)
            {
                if (Time.realtimeSinceStartupAsDouble > deadline) throw new TimeoutException("B1 did not reach Ready.");
                yield return null;
            }
            var join = Berth04Playable.Current.Join;
            var clinic = FindFirstObjectByType<UnifiedClinicDirector>();
            while (clinic && !clinic.Initialized && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            var table = SurgeryTableV2Runtime.Current;
            if (!clinic || !clinic.Initialized || !clinic.WorkAnchor || !RepairBenchV2Runtime.Current?.Bench ||
                !table || !table.FittedChair || !Berth04Playable.IsInteriorArtLoaded || Berth04Snow.Current?.Ready != true ||
                !join.Outdoor || !join.Eye || !join.Walker || join.ClinicRendererCount == 0 || join.DistrictRendererCount == 0)
                throw new InvalidOperationException("B1 snow, generated room geometry, repair bench, chair or player rig missing.");

            // Apply after the clinic scene's normal frame pacing hook.
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            RetroPS2CameraEffect.IncludeOffscreenCaptures = true;
            var report = new Report {
                utc = DateTime.UtcNow.ToString("O"), unityVersion = Application.unityVersion, buildGuid = Application.buildGUID,
                gpu = SystemInfo.graphicsDeviceName, graphicsApi = SystemInfo.graphicsDeviceType.ToString(),
                cpu = SystemInfo.processorType, quality = QualitySettings.names[QualitySettings.GetQualityLevel()],
                saveDirectory = TwoNightSave.OverrideDirectory
            };
            var chair = table.FittedChair.HipPosition(table.PoseAmount);
            var chairSide = chair - table.Right * 1.40f - table.HeadDir * .36f;
            chairSide.y = table.Floor.y + .05f;
            var views = new[] {
                ("Snow street facing shopfront", new Vector3(.05f, 1.25f, -12.5f), (Vector3?)null),
                ("Repair bench facing work anchor", clinic.BenchStandPoint, (Vector3?)clinic.WorkAnchor.position),
                ("Surgery bay facing fitted chair", chairSide, (Vector3?)chair)
            };
            for (int i = 0; i < views.Length; i++)
            {
                var (name, feet, lookAt) = views[i];
                join.Walker.PlaceAt(feet, 0f, 5f);
                if (lookAt.HasValue) join.Walker.LookAt(lookAt.Value);
                var rig = clinic.Robot.Flow.Rig;
                rig.Walk(true);
                if (!rig.Walking || rig.Cam != join.Eye) throw new InvalidOperationException("Missing player eye for " + name);
                var sample = new View { name = name, feet = feet, eye = join.Eye.transform.position,
                    eulerDegrees = join.Eye.transform.eulerAngles, fov = join.Eye.fieldOfView };
                report.views[i] = sample;
                foreach (var tick in Measure(join, sample, i != 0)) yield return tick;
            }
            File.WriteAllText(Path.Combine(output, "berth_performance.json"), JsonUtility.ToJson(report, true));
        }

        static IEnumerable<object> Measure(Berth04Join join, View sample, bool indoors)
        {
            var cam = join.Eye;
            var rotation = cam.transform.rotation;
            using var surface = new ClinicOffscreenFrame(cam, Width, Height);
            void Render()
            {
                cam.transform.SetPositionAndRotation(sample.eye, rotation);
                cam.fieldOfView = sample.fov;
                surface.Render();
            }
            for (int i = 0; i < Warmup; i++) { Render(); yield return null; }
            if (cam.enabled || !cam.targetTexture || !cam.targetTexture.IsCreated() || join.EyeInRoom != indoors)
                throw new InvalidOperationException("Invalid camera surface or B1 zone: " + sample.name);
            VerifySurface(cam.targetTexture, sample.name);
            sample.outdoorBlend = join.OutdoorBlend;
            sample.clinicRenderers = join.ClinicRendererCount;
            sample.districtRenderers = join.DistrictRendererCount;
            sample.clinicHidden = join.ClinicHiddenCount;
            sample.districtHidden = join.DistrictHiddenCount;
            using var draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            using var tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            var timing = new FrameTiming[1];
            ulong last = 0;
            double cpu = 0, gpu = 0, draw = 0, triangles = 0, sum = 0;
            // Drain the verification readback and seed delayed timing counters with this same view.
            for (int i = 0; i < 8; i++) { FrameTimingManager.CaptureFrameTimings(); Render(); yield return null; }
            long start = Stopwatch.GetTimestamp();
            for (int i = 0; i < Frames; i++)
            {
                FrameTimingManager.CaptureFrameTimings();
                Render();
                yield return null;
                long end = Stopwatch.GetTimestamp();
                sample.frameMs[i] = (end - start) * 1000d / Stopwatch.Frequency;
                start = end;
                sum += sample.frameMs[i];
                if (draws.Valid && draws.Count > 0) { draw += draws.LastValue; sample.drawSamples++; }
                if (tris.Valid && tris.Count > 0) { triangles += tris.LastValue; sample.triangleSamples++; }
                if (FrameTimingManager.GetLatestTimings(1, timing) == 0 || timing[0].frameStartTimestamp == last) continue;
                last = timing[0].frameStartTimestamp;
                if (timing[0].cpuFrameTime > 0) { cpu += timing[0].cpuFrameTime; sample.cpuSamples++; }
                if (timing[0].gpuFrameTime > 0) { gpu += timing[0].gpuFrameTime; sample.gpuSamples++; }
            }
            var sorted = (double[])sample.frameMs.Clone();
            Array.Sort(sorted);
            double Percentile(double p) => sorted[(int)Math.Ceiling(p * Frames) - 1];
            sample.p50Ms = Percentile(.50); sample.p95Ms = Percentile(.95); sample.p99Ms = Percentile(.99);
            sample.maxMs = sorted[Frames - 1]; sample.meanMs = sum / Frames;
            if (sample.drawSamples > 0) sample.meanDrawCalls = draw / sample.drawSamples;
            if (sample.triangleSamples > 0) sample.meanTriangles = triangles / sample.triangleSamples;
            if (sample.cpuSamples > 0) sample.meanCpuMs = cpu / sample.cpuSamples;
            if (sample.gpuSamples > 0) sample.meanGpuMs = gpu / sample.gpuSamples;
            sample.unityAllocatedBytes = Profiler.GetTotalAllocatedMemoryLong();
        }

        // Check the actual offscreen pixels before the timed loop, including on hidden desktop windows.
        static void VerifySurface(RenderTexture source, string view)
        {
            var previous = RenderTexture.active;
            var small = RenderTexture.GetTemporary(16, 9, 0, RenderTextureFormat.ARGB32);
            var pixels = new Texture2D(16, 9, TextureFormat.RGB24, false);
            try
            {
                Graphics.Blit(source, small);
                RenderTexture.active = small;
                pixels.ReadPixels(new Rect(0, 0, 16, 9), 0, 0, false);
                var colors = pixels.GetPixels32();
                foreach (var c in colors)
                    if (Math.Abs(c.r - colors[0].r) + Math.Abs(c.g - colors[0].g) + Math.Abs(c.b - colors[0].b) > 8)
                        return;
                throw new InvalidOperationException("Uniform offscreen frame: " + view);
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(small);
                Destroy(pixels);
            }
        }
    }
}
#endif
