#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using BorderRepair.Cleaning;
using BorderRepair.Data;
using BorderRepair.FirstOrder;
using BorderRepair.TwoNight;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.UI.Tests
{
    public sealed class ReceiverStagedCleaningTests
    {
        static readonly string Proof = Path.GetFullPath(Path.Combine(Environment.GetEnvironmentVariable("EXTERIOR_OUT") ?? "Temp", "RxCleaningProof"));
        UiTestGameView view;
        UnifiedClinicDirector clinic;
        FirstPersonWalker walker;
        Mouse mouse;
        Action removeMouse;
        TwoNightState previousRun;
        string previousSave, isolatedSave;
        bool previousTutorial, previousAutoHide, previousCompact, previousPinned, previousGesture, previousCursorVisible;
        CursorLockMode previousLock;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            previousRun = TwoNightRun.Current;
            previousSave = TwoNightSave.OverrideDirectory;
            previousTutorial = Berth04Playable.StartTutorial;
            previousAutoHide = RepairPropWorkspaceLayout.AutoHide;
            previousCompact = RepairPropWorkspaceLayout.Compact;
            previousPinned = RepairPropWorkspaceLayout.Pinned;
            previousGesture = RepairPropFeel.Enabled;
            previousLock = Cursor.lockState;
            previousCursorVisible = Cursor.visible;
            isolatedSave = Path.Combine(Path.GetTempPath(), "RxCleaningTest-" + Guid.NewGuid().ToString("N"));
            TwoNightSave.OverrideDirectory = isolatedSave;
            TwoNightRun.Clear();
            Berth04Playable.StartTutorial = false;
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(Berth04Playable.EntryScene, new LoadSceneParameters(LoadSceneMode.Single));
            yield return Until(() => Berth04Playable.Current != null && Berth04Playable.Current.Ready &&
                (clinic = Object.FindFirstObjectByType<UnifiedClinicDirector>()) != null && clinic.Initialized &&
                RepairBenchV2Runtime.Current != null, "playable B1 clinic and bench");
            view = new UiTestGameView();
            view.Set(1280, 720);
            yield return Until(() => Screen.width == 1280 && Screen.height == 720, "1280x720 Game View");
            walker = Berth04Playable.Current.Join.Walker;
            walker.LeaveSystemCursor = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            mouse = FirstOrderAcceptanceDriver.CreateVirtualMouse(out removeMouse);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            view?.Dispose();
            removeMouse?.Invoke();
            var cleanup = SceneManager.CreateScene("RxCleaningTestCleanup");
            SceneManager.SetActiveScene(cleanup);
            for (int i = SceneManager.sceneCount - 1; i >= 0; --i)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.path == Berth04Playable.EntryScene || scene.path == Berth04Playable.PlayableClinicScene ||
                    scene.path == Berth04Playable.DistrictScene)
                    yield return SceneManager.UnloadSceneAsync(scene);
            }
            TwoNightSave.OverrideDirectory = previousSave;
            TwoNightRun.Set(previousRun);
            Berth04Playable.StartTutorial = previousTutorial;
            RepairPropWorkspaceLayout.AutoHide = previousAutoHide;
            RepairPropWorkspaceLayout.Compact = previousCompact;
            RepairPropWorkspaceLayout.Pinned = previousPinned;
            RepairPropFeel.Enabled = previousGesture;
            Cursor.lockState = previousLock;
            Cursor.visible = previousCursorVisible;
            if (Directory.Exists(isolatedSave)) Directory.Delete(isolatedSave, true);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator FirstReceiver_UsesStagedToolsAndLocalStrokes_ThenReturnsToRepair()
        {
            Assert.That(clinic.Interact(ClinicTradeAction.Receive), Is.True, clinic.LastMessage);
            clinic.Counter.DismissDialogue();
            Assert.That(clinic.PlaceOnBench(), Is.True);
            var station = clinic.Station;
            var mounted = station.Inspector.CurrentItem;
            var bridge = mounted.GetComponent<RepairPropStationBridge>();
            var bench = RepairBenchV2Runtime.Current;
            var cleaning = Object.FindFirstObjectByType<ClinicCleaningController>();
            Assert.That(cleaning, Is.Not.Null, "cleaning controller in B1");
            yield return new WaitForSecondsRealtime(.5f);
            Debug.Log($"[RxCleaning] scope: clinic={clinic.gameObject.scene.path} item={mounted.scene.path} onBench={clinic.InspectionOnBench} idx={station.Session.CaseIndex} interact={bridge.CanInteract} available={cleaning.Available} staged={cleaning.StagedCleaning} " +
                string.Join(", ", mounted.GetComponentsInChildren<CleanableSurface>(true).Select(s => $"{s.name}:ready={s.Ready},patches={s.Dirt?.HasAuthoredPatches}")));
            yield return Until(() => bridge.CanInteract && cleaning.Available && cleaning.StagedCleaning, "first playable receiver has the authored cleaning surface");
            RepairPropWorkspaceLayout.AutoHide = true;
            RepairPropWorkspaceLayout.Pinned = false;
            var cover = cleaning.Surfaces.Single(s => s.Dirt.HasAuthoredPatches);
            var mesh = cover.Target.GetComponent<MeshFilter>().sharedMesh;
            var materials = cover.Target.sharedMaterials;
            Assert.That(cover.Target.name, Is.EqualTo("RX_RearCover"));
            Assert.That(cleaning.Surfaces.Where(s => s != cover).All(s => s.IsClean), Is.True);
            var dust = DirtKind.Dust;
            var oil = DirtKind.Oil;
            var glue = DirtKind.Glue;
            float Left(DirtKind kind) => cover.Dirt.AuthoredPatchLeft(kind);
            foreach (var kind in new[] { dust, oil, glue }) Assert.That(Left(kind), Is.EqualTo(1f));

            var brush = bench.FindProp("BV2_Tool_Cleaner");
            var solvent = bench.FindProp("BV2_Tool_Solvent");
            var scraper = bench.FindProp("BV2_Tool_Scraper");
            Assert.That(brush != null && solvent != null && scraper != null, Is.True, "all physical tools were installed");
            Assert.That(brush.gameObject.activeInHierarchy, Is.True);
            Assert.That(solvent.gameObject.activeInHierarchy || scraper.gameObject.activeInHierarchy, Is.False);
            var inspector = station.Inspector;
            var camera = inspector.ViewCamera;
            var towardCam = camera.transform.position - cover.Target.bounds.center;
            Vector3 rear = cover.Target.transform.TransformDirection(Vector3.back);
            float yaw = Vector3.SignedAngle(Vector3.ProjectOnPlane(rear, Vector3.up), Vector3.ProjectOnPlane(towardCam, Vector3.up), Vector3.up);
            inspector.Rotate(new Vector2(-yaw, 24f));
            inspector.SnapToTarget();
            yield return Move(new MouseState { position = new Vector2(345, 370) });
            yield return new WaitForSecondsRealtime(.4f);
            var beforePose = cover.Target.transform.localToWorldMatrix;
            var beforeCamera = camera.transform.localToWorldMatrix;
            var beforeProjection = camera.projectionMatrix;
            var lighting = BenchLighting(cover);
            void MatchView()
            {
                for (int i = 0; i < 16; i++)
                {
                    Assert.That(cover.Target.transform.localToWorldMatrix[i], Is.EqualTo(beforePose[i]).Within(.0002f));
                    Assert.That(camera.transform.localToWorldMatrix[i], Is.EqualTo(beforeCamera[i]).Within(.0002f));
                    Assert.That(camera.projectionMatrix[i], Is.EqualTo(beforeProjection[i]).Within(.0002f));
                }
                CollectionAssert.AreEqual(lighting, BenchLighting(cover));
            }
            yield return Pick(brush, camera, bridge);
            Assert.That(cleaning.Cleaning && cleaning.Method == CleanMethod.Cloth, Is.True, "left click picks up the real brush");
            // Let the hover/tool motion settle, then take the first shot before a stroke or a scan tint.
            var proofPark = new Vector2(444, 325);
            yield return Move(new MouseState { position = proofPark });
            yield return new WaitForSecondsRealtime(.22f);
            MatchView();
            yield return view.Capture(Path.Combine(Proof, "01-before.png"));
            var points = ScanCover(cover, camera, cleaning);
            foreach (var kind in new[] { dust, oil, glue })
                Assert.That(points.Count(p => cover.KindAt(p.uv) == kind), Is.GreaterThan(10), "visible, reachable " + kind);
            var oilPoint = BestPoint(points, cover, oil).screen;
            yield return Move(LeftAt(oilPoint));
            yield return new WaitForSecondsRealtime(.48f);
            Assert.That(cleaning.LastWipe, Is.EqualTo(ClinicCleaningController.WipeResult.Resisted));
            Assert.That(cleaning.Advice, Is.Null, "no recipe is shown on a mismatch");
            Assert.That(Left(oil), Is.EqualTo(1f), "the brush leaves the oil in place");
            yield return view.Capture(Path.Combine(Proof, "02-wrong-tool.png"));
            yield return Move(new MouseState { position = oilPoint });

            var dusty = points.Where(p => cover.KindAt(p.uv) == dust && cover.RemainingAt(p.uv) > .48f)
                .OrderBy(p => p.screen.x).ToArray();
            var far = dusty[dusty.Length - 1];
            float farBefore = cover.RemainingAt(far.uv);
            var from = dusty[0].screen;
            var to = dusty[dusty.Length / 3].screen;
            var last = from;
            for (int i = 0; i <= 5; i++)
            {
                var next = Vector2.Lerp(from, to, i / 5f);
                yield return Move(LeftAt(next, next - last));
                yield return new WaitForSecondsRealtime(.055f);
                last = next;
            }
            yield return Move(new MouseState { position = to });
            Assert.That(Left(dust), Is.LessThan(.99f).And.GreaterThan(.12f), "a drag clears only a local swath");
            Assert.That(cover.RemainingAt(far.uv), Is.EqualTo(farBefore).Within(.01f), "untouched dust remains");
            Assert.That(Left(oil), Is.EqualTo(1f));
            Assert.That(Left(glue), Is.EqualTo(1f));
            MatchView();
            yield return view.Capture(Path.Combine(Proof, "03-mid-stroke.png"));
            yield return Move(new MouseState { position = proofPark });
            MatchView();
            yield return view.Capture(Path.Combine(Proof, "03b-mid-comparison.png"));
            yield return FinishPatch(cover, points, dust);
            yield return null;
            Assert.That(solvent.gameObject.activeInHierarchy, Is.True, "solvent joins the tray after dust");
            Assert.That(scraper.gameObject.activeInHierarchy, Is.False, "the scraper waits");
            yield return Pick(solvent, camera, bridge);
            Assert.That(cleaning.Cleaning && cleaning.Method == CleanMethod.Solvent, Is.True, "the tray click switches from the brush");
            yield return FinishPatch(cover, points, oil);
            yield return null;
            Assert.That(scraper.gameObject.activeInHierarchy, Is.True, "scraper joins the tray after oil");
            Assert.That(brush.gameObject.activeInHierarchy && solvent.gameObject.activeInHierarchy, Is.True, "prior tools stay available");
            Assert.That(Left(glue), Is.EqualTo(1f));
            Assert.That(cleaning.AllClean, Is.False, "a whole glue patch still blocks cleaning completion");
            yield return Move(new MouseState { position = proofPark });
            yield return new WaitForSecondsRealtime(.2f);
            MatchView();
            yield return view.Capture(Path.Combine(Proof, "04-glue-remains.png"));
            yield return Pick(scraper, camera, bridge);
            Assert.That(cleaning.Cleaning && cleaning.Method == CleanMethod.Scraper, Is.True, "the scraper can now be picked up");
            yield return FinishPatch(cover, points, glue);
            yield return Until(() => cleaning.AllClean, "all three patches were cleared");
            yield return view.Capture(Path.Combine(Proof, "05-clean-complete.png"));

            var park = new Vector2(345, 370);
            yield return Move(new MouseState { position = park }.WithButton(MouseButton.Right));
            yield return Move(new MouseState { position = park });
            Assert.That(cleaning.Cleaning, Is.False, "right click releases the scraper");
            Assert.That(cover.Target.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(mesh));
            CollectionAssert.AreEqual(materials, cover.Target.sharedMaterials, "shell's wear materials survive the wipe");
            MatchView();
            yield return view.Capture(Path.Combine(Proof, "06-after.png"));

            inspector.ResetView(true);
            RepairPropWorkspaceLayout.AutoHide = false;
            RepairPropWorkspaceLayout.Compact = false;
            bridge.SelectToolFromPanel(RepairActionType.ServiceModule);
            yield return new WaitForSecondsRealtime(.35f);
            yield return Click(bridge.ContextPanel.CommandButton("test.signal"));
            Assert.That(bridge.Flow.GetState("diagnosed.signal"), Is.EqualTo(1), "the original signal test still works");
            Assert.That(station.Inspector.CurrentItem, Is.SameAs(mounted));
            Assert.That(cover.IsClean, Is.True);
            yield return view.Capture(Path.Combine(Proof, "07-repair-resumed.png"));
        }

        static (string name, float intensity, Color color, Matrix4x4 pose)[] BenchLighting(CleanableSurface cover) =>
            Object.FindObjectsByType<Light>(FindObjectsSortMode.InstanceID)
                .Where(light => light.isActiveAndEnabled && light.intensity > .001f &&
                    (light.type == LightType.Directional ||
                    cover.Target.bounds.SqrDistance(light.transform.position) < light.range * light.range))
                .Select(light => (light.name, light.intensity, light.color, light.transform.localToWorldMatrix)).ToArray();

        static (Vector2 screen, Vector2 uv)[] ScanCover(CleanableSurface cover, Camera camera, ClinicCleaningController cleaning)
        {
            var rect = Project(cover.Target.bounds, camera);
            var points = new List<(Vector2, Vector2)>();
            for (float y = rect.yMin; y <= rect.yMax; y += 3f)
            for (float x = rect.xMin; x <= rect.xMax; x += 3f)
            {
                var screen = new Vector2(x, y);
                if (cleaning.TryGetCleaningHit(screen, out var surface, out var hit) && surface == cover && cover.KindAt(hit.textureCoord2).HasValue)
                    points.Add((screen, hit.textureCoord2));
            }
            Debug.Log("[RxCleaning] Cover rect " + rect + " typed points " + points.Count);
            return points.ToArray();
        }

        static (Vector2 screen, Vector2 uv) BestPoint((Vector2 screen, Vector2 uv)[] points, CleanableSurface cover, DirtKind kind)
        {
            var best = points.Where(p => cover.KindAt(p.uv) == kind)
                .OrderByDescending(p => cover.RemainingAt(p.uv)).FirstOrDefault();
            Assert.That(best.screen, Is.Not.EqualTo(Vector2.zero), "reachable remainder of " + kind);
            return best;
        }

        IEnumerator FinishPatch(CleanableSurface cover, (Vector2 screen, Vector2 uv)[] points, DirtKind kind)
        {
            Vector2 last = Vector2.zero;
            for (int i = 0; i < 45 && !cover.Dirt.AuthoredPatchCleared(kind); i++)
            {
                var p = BestPoint(points, cover, kind).screen;
                yield return Move(LeftAt(p, last == Vector2.zero ? Vector2.zero : p - last));
                yield return new WaitForSecondsRealtime(.23f);
                last = p;
            }
            if (last != Vector2.zero) yield return Move(new MouseState { position = last });
            Assert.That(cover.Dirt.AuthoredPatchCleared(kind), Is.True, $"{kind} remainder {cover.Dirt.AuthoredPatchLeft(kind):P1}");
        }

        static MouseState LeftAt(Vector2 point, Vector2 delta = default) =>
            new MouseState { position = point, delta = delta }.WithButton(MouseButton.Left);

        static Rect Project(Bounds bounds, Camera camera)
        {
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = -min;
            for (int i = 0; i < 8; i++)
            {
                var direction = new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1);
                Vector2 p = camera.WorldToScreenPoint(bounds.center + Vector3.Scale(bounds.extents, direction));
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        IEnumerator Pick(RepairBenchProp tool, Camera camera, RepairPropStationBridge bridge)
        {
            Physics.SyncTransforms();
            var collider = tool.GetComponentInChildren<Collider>();
            Assert.That(collider != null && collider.enabled, Is.True, tool.name);
            var bounds = Project(collider.bounds, camera);
            bool IsTarget(Vector2 p) => camera.pixelRect.Contains(p) && !bridge.ContextPanel.ContainsScreenPoint(p) &&
                Physics.Raycast(camera.ScreenPointToRay(p), out var hit, 10, ~0, QueryTriggerInteraction.Ignore) &&
                hit.transform.GetComponentInParent<RepairBenchProp>() == tool;
            Vector2 pick = bounds.center;
            if (!IsTarget(pick))
            {
                for (float y = bounds.yMin; y <= bounds.yMax && !IsTarget(pick); y += 3f)
                for (float x = bounds.xMin; x <= bounds.xMax; x += 3f)
                {
                    var query = new Vector2(x, y);
                    if (IsTarget(query)) { pick = query; break; }
                }
            }
            Assert.That(IsTarget(pick), Is.True, $"clickable tray tool {tool.name} at {bounds}");
            yield return ClickAt(pick);
        }

        IEnumerator Click(Button button)
        {
            Assert.That(button, Is.Not.Null, "Expected actionable UI control");
            Canvas.ForceUpdateCanvases();
            var transform = (RectTransform)button.transform;
            var scroll = button.GetComponentInParent<ScrollRect>();
            Vector2 point = Center(transform);
            if (scroll != null && !RectTransformUtility.RectangleContainsScreenPoint(scroll.viewport, point, null))
            {
                var pixels = scroll.content.InverseTransformPoint(transform.TransformPoint(transform.rect.center));
                var travel = scroll.content.rect.height - scroll.viewport.rect.height;
                if (travel > 0)
                    scroll.verticalNormalizedPosition = Mathf.Clamp01(1 - (scroll.content.rect.yMax - pixels.y - scroll.viewport.rect.height * .5f) / travel);
                yield return null;
                point = Center(transform);
            }
            Assert.That(button.isActiveAndEnabled && button.interactable, Is.True, button.name);
            yield return ClickAt(point);
        }

        IEnumerator ClickAt(Vector2 point)
        {
            yield return Move(new MouseState { position = point });
            yield return Move(new MouseState { position = point }.WithButton(MouseButton.Left));
            yield return Move(new MouseState { position = point });
            yield return null;
        }

        IEnumerator Move(MouseState state)
        {
            InputSystem.QueueStateEvent(mouse, state);
            yield return null;
            yield return null;
        }

        static Vector2 Center(RectTransform t) => RectTransformUtility.WorldToScreenPoint(null, t.TransformPoint(t.rect.center));

        static IEnumerator Until(Func<bool> predicate, string description)
        {
            float end = Time.realtimeSinceStartup + 30f;
            while (!predicate() && Time.realtimeSinceStartup < end) yield return null;
            Assert.That(predicate(), Is.True, description);
        }
    }
}
#endif
