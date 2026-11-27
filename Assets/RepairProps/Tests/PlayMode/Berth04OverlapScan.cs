using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BorderRepair.TwoNight;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.Tests
{
    // Diagnostic: visible models pushed into one another in the joined B1 and district. Every opaque mesh is boxed by its
    // own oriented bounds; pairs whose boxes overlap are then measured mesh against mesh (each one's convex hull
    // against the other's triangles, the smaller of the two), so a prop resting on a top reads zero and a crate sunk
    // into a wall reads its depth. Writes overlaps.tsv and contact sheets of the deepest pairs between small props.
    // Its own fixture: static batching is off while the scenes load, so each renderer keeps its own mesh and transform
    // (batched, a renderer reports the whole combined mesh).
    public sealed class Berth04OverlapScan
    {
        bool batching;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            var target = EditorUserBuildSettings.activeBuildTarget;
            batching = PlayerSettings.GetStaticBatchingForPlatform(target);
            PlayerSettings.SetStaticBatchingForPlatform(target, false);
            TwoNightSave.OverrideDirectory = Path.Combine(Path.GetTempPath(), "Berth04Overlap_" + Guid.NewGuid().ToString("N"));
            TwoNightRun.Clear();
            Time.timeScale = 1;
            Berth04Playable.StartTutorial = false;
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/RepairProps/Scenes/Berth04_Playable.unity", new LoadSceneParameters(LoadSceneMode.Single));
            yield return Berth04Measure.Until(() => Berth04Playable.Current != null && Berth04Playable.Current.Ready, 120, "the clinic and the district load and join");
            yield return Berth04Measure.Until(() =>
            {
                var d = Object.FindFirstObjectByType<UnifiedClinicDirector>();
                return d != null && d.Initialized;
            }, 60, "the clinic director starts");
#else
            Assert.Ignore("Editor only.");
            yield break;
#endif
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            var cleanup = SceneManager.CreateScene("Berth04OverlapCleanup_" + Guid.NewGuid().ToString("N"));
            SceneManager.SetActiveScene(cleanup);
            foreach (var path in new[] { Berth04Playable.DistrictScene, Berth04Playable.PlayableClinicScene })
            {
                var s = SceneManager.GetSceneByPath(path);
                if (s.IsValid() && s.isLoaded) yield return SceneManager.UnloadSceneAsync(s);
            }
            if (Berth04Playable.Current != null) Object.Destroy(Berth04Playable.Current.gameObject);
            yield return null;
            Berth04Playable.StartTutorial = true;
            TwoNightRun.Clear();
#if UNITY_EDITOR
            PlayerSettings.SetStaticBatchingForPlatform(EditorUserBuildSettings.activeBuildTarget, batching);
#endif
        }

        sealed class OverlapPiece
        {
            public Renderer renderer;
            public Mesh mesh;
            public Bounds aabb;
            public Vector3 centre;
            public Vector3[] axis = new Vector3[3];
            public float[] half = new float[3];
            public string path;
            public Collider hull, surface;
            public bool cooked;
        }

        static OverlapPiece MakePiece(MeshRenderer r, Mesh mesh)
        {
            var t = r.transform;
            var p = new OverlapPiece { renderer = r, mesh = mesh, aabb = r.bounds, centre = t.TransformPoint(mesh.bounds.center) };
            var e = mesh.bounds.extents;
            var v = new[] { t.TransformVector(new Vector3(e.x, 0, 0)), t.TransformVector(new Vector3(0, e.y, 0)), t.TransformVector(new Vector3(0, 0, e.z)) };
            var basis = new[] { t.right, t.up, t.forward };
            for (int i = 0; i < 3; i++)
            {
                p.half[i] = v[i].magnitude;
                p.axis[i] = p.half[i] > 1e-6f ? v[i] / p.half[i] : basis[i];
            }
            var names = new List<string>();
            for (var x = t; x != null; x = x.parent) names.Add(x.name);
            names.Reverse();
            p.path = r.gameObject.scene.name + ":" + string.Join("/", names);
            return p;
        }

        // Separating-axis overlap of two oriented boxes: the smallest push that parts them (<= 0: apart).
        static float BoxOverlap(OverlapPiece a, OverlapPiece b)
        {
            var d = b.centre - a.centre;
            float best = float.MaxValue;
            bool Test(Vector3 l)
            {
                float m = l.magnitude;
                if (m < 1e-5f) return true;
                l /= m;
                float ra = 0, rb = 0;
                for (int i = 0; i < 3; i++) { ra += a.half[i] * Mathf.Abs(Vector3.Dot(a.axis[i], l)); rb += b.half[i] * Mathf.Abs(Vector3.Dot(b.axis[i], l)); }
                float o = ra + rb - Mathf.Abs(Vector3.Dot(d, l));
                if (o < best) best = o;
                return o > 0;
            }
            for (int i = 0; i < 3; i++) { if (!Test(a.axis[i])) return best; if (!Test(b.axis[i])) return best; }
            for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) if (!Test(Vector3.Cross(a.axis[i], b.axis[j]))) return best;
            return best;
        }

        static void Cook(OverlapPiece p)
        {
            if (p.cooked) return;
            p.cooked = true;
            var go = new GameObject("~overlap probe");
            go.hideFlags = HideFlags.DontSave;
            go.transform.SetParent(p.renderer.transform, false);
            bool flat = p.mesh.bounds.size.x < 1e-4f || p.mesh.bounds.size.y < 1e-4f || p.mesh.bounds.size.z < 1e-4f;
            if (p.mesh.vertexCount <= 24 || flat)
            {
                var box = go.AddComponent<BoxCollider>();
                box.center = p.mesh.bounds.center;
                box.size = Vector3.Max(p.mesh.bounds.size, Vector3.one * .002f);
                p.hull = box;
            }
            else
            {
                var hull = go.AddComponent<MeshCollider>();
                hull.convex = true;
                hull.sharedMesh = p.mesh;
                p.hull = hull.sharedMesh != null ? hull : null;
            }
            long indices = 0;
            for (int k = 0; k < p.mesh.subMeshCount; k++) indices += p.mesh.GetIndexCount(k);
            if (indices > 180000) { p.surface = p.hull; return; }
            var surfaceObject = new GameObject("~overlap surface");
            surfaceObject.hideFlags = HideFlags.DontSave;
            surfaceObject.transform.SetParent(p.renderer.transform, false);
            var surface = surfaceObject.AddComponent<MeshCollider>();
            surface.convex = false;
            surface.sharedMesh = p.mesh;
            p.surface = surface.sharedMesh != null ? surface : null;
        }

        static float Push(Collider a, Collider b)
        {
            if (a == null || b == null) return 0;
            return Physics.ComputePenetration(a, a.transform.position, a.transform.rotation, b, b.transform.position, b.transform.rotation,
                out _, out float distance) ? distance : 0;
        }

        static float MeshOverlap(OverlapPiece a, OverlapPiece b)
        {
            Cook(a); Cook(b);
            bool abOk = a.hull != null && b.surface != null, baOk = b.hull != null && a.surface != null;
            float ab = abOk ? Push(a.hull, b.surface) : float.MaxValue, ba = baOk ? Push(b.hull, a.surface) : float.MaxValue;
            float m = Mathf.Min(ab, ba);
            return m == float.MaxValue ? 0 : m;
        }

        static string Size(Bounds b) => b.size.x.ToString("F2") + "x" + b.size.y.ToString("F2") + "x" + b.size.z.ToString("F2");

        [UnityTest, Explicit("diagnostic; run by name"), Timeout(2700000)]
        public IEnumerator Diagnose_Interpenetration()
        {
            LogAssert.ignoreFailingMessages = true;
            for (int i = 0; i < 120; i++) yield return null;
            var pieces = new List<OverlapPiece>();
            int clear = 0, far = 0;
            // Where the player goes: the B1 and the street up to ~30 m from the stair head.
            var walk = new Vector3(0, 0, -8f);
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || r.forceRenderingOff || !r.gameObject.activeInHierarchy) continue;
                if (r.gameObject.layer == 5) continue;
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || mf.sharedMesh.vertexCount < 3) continue;
                if (r.sharedMaterials.Any(m => m == null || m.renderQueue > 2500)) { clear++; continue; }
                var c = r.bounds.center;
                if (new Vector2(c.x - walk.x, c.z - walk.z).magnitude > 32f || c.y > 14f || r.bounds.size.magnitude > 80f) { far++; continue; }
                pieces.Add(MakePiece(r, mf.sharedMesh));
            }
            var sb = new StringBuilder();
            sb.AppendFormat("== interpenetration: {0} opaque mesh renderers near the walk ({1} transparent, {2} far skipped)\n", pieces.Count, clear, far);
            Debug.Log("[overlap] " + pieces.Count + " pieces");
            int batched = pieces.Count(x => x.renderer.isPartOfStaticBatch);
            sb.AppendFormat("statically batched (meshes unreliable): {0}\n", batched);
            pieces.Sort((x, y) => x.aabb.min.x.CompareTo(y.aabb.min.x));
            var pairs = new List<(OverlapPiece a, OverlapPiece b, float box)>();
            int samePrefab = 0;
            for (int i = 0; i < pieces.Count; i++)
            {
                var a = pieces[i];
                for (int j = i + 1; j < pieces.Count && pieces[j].aabb.min.x < a.aabb.max.x; j++)
                {
                    var b = pieces[j];
                    if (!a.aabb.Intersects(b.aabb)) continue;
                    // One of the two is a prop-sized thing: building shells meeting each other are not what shows.
                    if (Mathf.Min(a.aabb.size.magnitude, b.aabb.size.magnitude) > 3.5f) continue;
                    float box = BoxOverlap(a, b);
                    if (box <= .015f) continue;
#if UNITY_EDITOR
                    // Parts of one kit prefab are modelled to meet.
                    var ra = UnityEditor.PrefabUtility.GetOutermostPrefabInstanceRoot(a.renderer.gameObject);
                    if (ra != null && ra == UnityEditor.PrefabUtility.GetOutermostPrefabInstanceRoot(b.renderer.gameObject)) { samePrefab++; continue; }
#endif
                    pairs.Add((a, b, box));
                }
            }
            // The boxes hold the meshes, so a pair's mesh overlap never exceeds its box overlap: the deepest boxes first.
            pairs.Sort((x, y) => y.box.CompareTo(x.box));
            sb.AppendFormat("box overlaps over 1.5 cm with a prop-sized side: {0} ({1} within one kit prefab skipped)\n", pairs.Count, samePrefab);
            Debug.Log("[overlap] " + pairs.Count + " box pairs");
            yield return null;
            var found = new List<(OverlapPiece a, OverlapPiece b, float box, float depth)>();
            int n = 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (var (a, b, box) in pairs)
            {
                if (clock.Elapsed.TotalMinutes > 18) { sb.AppendFormat("time budget spent after {0} pairs (box overlap down to {1:F3})\n", n, box); break; }
                float depth = MeshOverlap(a, b);
                if (depth > .015f) found.Add((a, b, box, depth));
                if (++n % 300 == 0) { Debug.Log("[overlap] measured " + n + " / " + pairs.Count + ", found " + found.Count); yield return null; }
            }
            found.Sort((x, y) => y.depth.CompareTo(x.depth));
            sb.AppendFormat("mesh overlaps over 5 mm: {0}\n", found.Count);
            var tsv = new StringBuilder("depth\tbox\tsmallMax\ta\taSize\tb\tbSize\tcentre\n");
            foreach (var f in found)
            {
                var c = f.a.aabb; c.Encapsulate(f.b.aabb);
                var lo = Vector3.Max(f.a.aabb.min, f.b.aabb.min); var hi = Vector3.Min(f.a.aabb.max, f.b.aabb.max);
                float small = Mathf.Min(f.a.aabb.size.magnitude, f.b.aabb.size.magnitude);
                tsv.AppendFormat("{0:F3}\t{1:F3}\t{2:F2}\t{3}\t{4}\t{5}\t{6}\t{7}\n", f.depth, f.box, small, f.a.path, Size(f.a.aabb), f.b.path, Size(f.b.aabb),
                    ((lo + hi) * .5f).ToString("F2"));
            }
            Berth04Measure.Append("overlaps.tsv", tsv.ToString());
            // Probes off before framing, so sight lines only meet the scene's own colliders.
            foreach (var p in pieces)
            {
                if (p.hull != null) Object.Destroy(p.hull.gameObject);
                if (p.surface != null && p.surface != p.hull) Object.Destroy(p.surface.gameObject);
            }
            yield return null;
            Physics.SyncTransforms();

            // What the player sees: standpoints over the B1 floor and along the street, four ways each at eye height.
            // Overlap spots in view are boxed (yellow 2-5 cm deep, red deeper); only views with a box are kept.
            var spots = new List<(Vector3 at, float depth, string what)>();
            foreach (var f in found)
            {
                if (f.depth < .02f) continue;
                var at = (Vector3.Max(f.a.aabb.min, f.b.aabb.min) + Vector3.Min(f.a.aabb.max, f.b.aabb.max)) * .5f;
                spots.Add((at, f.depth, f.a.path.Split('/').Last() + " [" + Size(f.a.aabb) + "]  x  " + f.b.path.Split('/').Last() + " [" + Size(f.b.aabb) + "]"));
            }
            var stands = new List<Vector3>();
            for (float x = -1.6f; x <= 4.9f; x += 1.25f)
                for (float z = -3.2f; z <= 2.4f; z += 1.25f)
                {
                    if (!Physics.Raycast(new Vector3(x, 1.9f, z), Vector3.down, out var floor, 2.4f, ~0, QueryTriggerInteraction.Ignore) || floor.point.y > .3f) continue;
                    var feet = floor.point;
                    if (Physics.CheckCapsule(feet + Vector3.up * .35f, feet + Vector3.up * 1.6f, .22f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    stands.Add(feet);
                }
            foreach (var p in new[] { new Vector3(0, 0, -3.0f), new Vector3(.05f, 0, -5.0f), new Vector3(.05f, 0, -8.6f) })
                if (Physics.Raycast(p + Vector3.up * 4f, Vector3.down, out var g, 6f, ~0, QueryTriggerInteraction.Ignore)) stands.Add(g.point);
            for (float x = -15f; x <= 15f; x += 3.75f)
                foreach (float z in new[] { -11.4f, -13.6f })
                {
                    if (!Physics.Raycast(new Vector3(x, 5f, z), Vector3.down, out var g, 6f, ~0, QueryTriggerInteraction.Ignore) || g.point.y < .8f || g.point.y > 1.9f) continue;
                    if (Physics.CheckCapsule(g.point + Vector3.up * .35f, g.point + Vector3.up * 1.6f, .22f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    stands.Add(g.point);
                }
            sb.AppendFormat("standpoints: {0}\n", stands.Count);
            bool async = Berth04Measure.SyncShaders();
            var cam = Berth04Measure.MeasuringCamera();
            cam.fieldOfView = 75;
            const int W = 640, H = 360, Cols = 3, Rows = 3;
            var rt = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            cam.aspect = (float)W / H;
            var list = new StringBuilder("== views with overlap boxes (sheet, row-major cell; box at pixel x,y from the cell's top left)\n");
            Texture2D sheet = null;
            int cell = 0, sheetIndex = 0;
            void Flush()
            {
                if (sheet == null) return;
                sheet.Apply();
                System.IO.Directory.CreateDirectory(Berth04Measure.OutDir);
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(Berth04Measure.OutDir, $"overlap view sheet {sheetIndex:D2}.jpg"), sheet.EncodeToJPG(88));
                Object.Destroy(sheet);
                sheet = null; cell = 0; sheetIndex++;
            }
            var view = new Texture2D(W, H, TextureFormat.RGB24, false);
            foreach (var feet in stands)
            {
                foreach (float yaw in new[] { 0f, 90f, 180f, 270f })
                {
                    cam.transform.position = feet + Vector3.up * 1.55f;
                    cam.transform.rotation = Quaternion.Euler(14f, yaw, 0);
                    var marks = new List<(Vector2 px, float depth, string what)>();
                    foreach (var spot in spots)
                    {
                        var v = cam.WorldToViewportPoint(spot.at);
                        if (v.z <= .2f || v.z > 7f || v.x < .02f || v.x > .98f || v.y < .02f || v.y > .98f) continue;
                        var from = cam.transform.position;
                        if (Physics.Linecast(from, spot.at, out var hit, ~0, QueryTriggerInteraction.Ignore) && hit.distance < (spot.at - from).magnitude - .3f) continue;
                        marks.Add((new Vector2(v.x * W, v.y * H), spot.depth, spot.what));
                    }
                    if (marks.Count == 0) continue;
                    cam.Render();
                    RenderTexture.active = rt;
                    view.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                    RenderTexture.active = null;
                    foreach (var m in marks)
                    {
                        var c = m.depth >= .05f ? new Color(1, .1f, .1f) : new Color(1, .9f, .1f);
                        int cx = (int)m.px.x, cy = (int)m.px.y;
                        for (int k = -9; k <= 9; k++)
                            for (int t = 0; t < 2; t++)
                            {
                                void Put(int px, int py) { if (px >= 0 && px < W && py >= 0 && py < H) view.SetPixel(px, py, c); }
                                Put(cx + k, cy - 9 - t); Put(cx + k, cy + 9 + t); Put(cx - 9 - t, cy + k); Put(cx + 9 + t, cy + k);
                            }
                    }
                    view.Apply();
                    if (sheet == null)
                    {
                        sheet = new Texture2D(W * Cols, H * Rows, TextureFormat.RGB24, false);
                        var fill = new Color32[W * Cols * H * Rows];
                        for (int k = 0; k < fill.Length; k++) fill[k] = new Color32(20, 20, 20, 255);
                        sheet.SetPixels32(fill);
                    }
                    sheet.SetPixels((cell % Cols) * W, (Rows - 1 - cell / Cols) * H, W, H, view.GetPixels());
                    list.AppendFormat("sheet {0:D2} cell {1}: eye {2} yaw {3}\n", sheetIndex, cell, cam.transform.position.ToString("F2"), yaw);
                    foreach (var m in marks.OrderByDescending(m => m.depth))
                        list.AppendFormat("    ({0},{1}) {2:F3}  {3}\n", (int)m.px.x, H - (int)m.px.y, m.depth, m.what);
                    if (++cell == Cols * Rows) { Flush(); yield return null; }
                }
            }
            Flush();
            Object.Destroy(view);
            cam.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt);
            Object.Destroy(cam.gameObject);
            Berth04Measure.RestoreShaders(async);
            Berth04Measure.Append("overlaps.txt", sb.ToString() + list);
        }
        // Close-ups of the spots listed in OVERLAP_SPOTS (x, y, z, depth, size, label per line, tab separated): each from
        // the open side nearest the room or street centre, the spot boxed, nine to a sheet; spots.txt says which is which.
        [UnityTest, Explicit("diagnostic; run by name"), Timeout(1800000)]
        public IEnumerator Capture_OverlapSpots()
        {
            var file = Environment.GetEnvironmentVariable("OVERLAP_SPOTS");
            Assert.That(file != null && File.Exists(file), "OVERLAP_SPOTS names the spot list");
            var spots = File.ReadAllLines(file).Where(l => l.Trim().Length > 0).Select(l =>
            {
                var f = l.Split('\t');
                var ci = System.Globalization.CultureInfo.InvariantCulture;
                // Three more columns place the camera instead of the search.
                var from = f.Length >= 9 ? new Vector3(float.Parse(f[6], ci), float.Parse(f[7], ci), float.Parse(f[8], ci)) : (Vector3?)null;
                return (at: new Vector3(float.Parse(f[0], ci), float.Parse(f[1], ci), float.Parse(f[2], ci)), depth: float.Parse(f[3], ci), size: float.Parse(f[4], ci), what: f[5], from);
            }).ToList();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                if (r.GetComponentInParent<ClinicNpc>() != null) r.enabled = false;
            bool async = Berth04Measure.SyncShaders();
            var cam = Berth04Measure.MeasuringCamera();
            cam.fieldOfView = 55;
            cam.nearClipPlane = .03f;
            const int W = 640, H = 360, Cols = 3, Rows = 3;
            var rt = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            cam.aspect = (float)W / H;
            var view = new Texture2D(W, H, TextureFormat.RGB24, false);
            var list = new StringBuilder();
            Texture2D sheet = null;
            int cell = 0, sheetIndex = 0;
            void Flush()
            {
                if (sheet == null) return;
                sheet.Apply();
                Directory.CreateDirectory(Berth04Measure.OutDir);
                File.WriteAllBytes(Path.Combine(Berth04Measure.OutDir, $"spot sheet {sheetIndex:D2}.jpg"), sheet.EncodeToJPG(90));
                Object.Destroy(sheet);
                sheet = null; cell = 0; sheetIndex++;
            }
            for (int i = 0; i < spots.Count; i++)
            {
                var s = spots[i];
                bool inside = s.at.x > -2.5f && s.at.x < 5.8f && s.at.z > -3.6f && s.at.z < 3.2f && s.at.y < 2.8f;
                var centre = inside ? new Vector3(1.5f, 1.4f, -.5f) : new Vector3(s.at.x, 2.6f, -10.5f);
                float dist = Mathf.Clamp(s.size * .7f + .55f, .8f, 3.2f);
                Vector3 best = Vector3.zero; float bestScore = float.NegativeInfinity;
                for (int k = 0; k < 16; k++)
                    foreach (float elev in new[] { 12f, 32f, -8f })
                    {
                        var dir = Quaternion.Euler(-elev, k * 22.5f, 0) * Vector3.forward;
                        var pos = s.at + dir * dist;
                        if (Physics.CheckSphere(pos, .12f, ~0, QueryTriggerInteraction.Ignore)) continue;
                        float score = Vector3.Dot(dir, (centre - s.at).normalized);
                        if (Physics.Linecast(pos, s.at, out var hit, ~0, QueryTriggerInteraction.Ignore) && (hit.point - s.at).magnitude > .2f + s.size * .1f) score -= 3;
                        if (score > bestScore) { bestScore = score; best = pos; }
                    }
                if (bestScore == float.NegativeInfinity) best = s.at + (centre - s.at).normalized * dist;
                if (s.from.HasValue) best = s.from.Value;
                cam.transform.position = best;
                cam.transform.LookAt(s.at);
                cam.Render();
                RenderTexture.active = rt;
                view.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                RenderTexture.active = null;
                var c = s.depth >= .05f ? new Color(1, .1f, .1f) : new Color(1, .9f, .1f);
                int cx = W / 2, cy = H / 2, half = 22;
                for (int k = -half; k <= half; k++)
                    for (int t = 0; t < 2; t++)
                    {
                        if (Mathf.Abs(k) < 12) continue;
                        view.SetPixel(cx + k, cy - half - t, c); view.SetPixel(cx + k, cy + half + t, c);
                        view.SetPixel(cx - half - t, cy + k, c); view.SetPixel(cx + half + t, cy + k, c);
                    }
                view.Apply();
                if (sheet == null)
                {
                    sheet = new Texture2D(W * Cols, H * Rows, TextureFormat.RGB24, false);
                    var fill = new Color32[W * Cols * H * Rows];
                    for (int k = 0; k < fill.Length; k++) fill[k] = new Color32(20, 20, 20, 255);
                    sheet.SetPixels32(fill);
                }
                sheet.SetPixels((cell % Cols) * W, (Rows - 1 - cell / Cols) * H, W, H, view.GetPixels());
                list.AppendFormat("spot {0} = sheet {1:D2} cell {2}: {3} depth {4:F3}  {5}  (camera {6}, score {7:F2})\n", i, sheetIndex, cell, s.at.ToString("F2"), s.depth, s.what, best.ToString("F2"), bestScore);
                if (++cell == Cols * Rows) { Flush(); yield return null; }
            }
            Flush();
            Object.Destroy(view);
            cam.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt);
            Object.Destroy(cam.gameObject);
            Berth04Measure.RestoreShaders(async);
            Berth04Measure.Append("spots.txt", list.ToString());
        }

        // Everything drawn or solid inside a box of the joined scene (OVERLAP_REGION: "minx miny minz maxx maxy maxz"),
        // with its bounds: what a piece moved into that box would meet.
        [UnityTest, Explicit("diagnostic; run by name"), Timeout(600000)]
        public IEnumerator Dump_Region()
        {
            LogAssert.ignoreFailingMessages = true;
            for (int i = 0; i < 60; i++) yield return null;
            var v = (Environment.GetEnvironmentVariable("OVERLAP_REGION") ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            Assert.That(v.Length, Is.EqualTo(6), "OVERLAP_REGION");
            var region = new Bounds();
            region.SetMinMax(new Vector3(v[0], v[1], v[2]), new Vector3(v[3], v[4], v[5]));
            string Path(Transform t) => t.gameObject.scene.name + ":" + (t.parent == null ? t.name : Path2(t));
            string Path2(Transform t) => t.parent == null ? t.name : Path2(t.parent) + "/" + t.name;
            var sb = new StringBuilder("region " + region.min.ToString("F2") + ".." + region.max.ToString("F2") + "\n");
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Where(r => r.enabled && r.gameObject.activeInHierarchy && r.bounds.Intersects(region)).OrderBy(r => r.bounds.center.z))
                sb.Append("R ").Append(r.bounds.min.ToString("F3")).Append("..").Append(r.bounds.max.ToString("F3")).Append("  ").Append(Path(r.transform)).Append("\n");
            foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsSortMode.None).Where(c => c.enabled && c.gameObject.activeInHierarchy && c.bounds.Intersects(region)).OrderBy(c => c.bounds.center.z))
                sb.Append("C ").Append(c.bounds.min.ToString("F3")).Append("..").Append(c.bounds.max.ToString("F3")).Append(" layer ").Append(c.gameObject.layer).Append(c.isTrigger ? " trigger" : "").Append("  ").Append(Path(c.transform)).Append("\n");
            Berth04Measure.Append("region.txt", sb.ToString());
        }
    }
}
