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
    public sealed partial class ReceiverStagedCleaningTests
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
            MoritaArrival.Enabled = false;   // the next order follows at once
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
                RepairBenchV2Runtime.Current != null, "playable B1 clinic and bench", 180f);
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
            MoritaArrival.Enabled = true;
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

        [UnityTest]
        public IEnumerator AuthoredScrewdriverCanBePickedAndReturned()
        {
            Assert.That(clinic.Interact(ClinicTradeAction.Receive), Is.True, clinic.LastMessage);
            clinic.Counter.DismissDialogue();
            Assert.That(clinic.PlaceOnBench(), Is.True);
            var inspector = clinic.Station.Inspector;
            var bridge = inspector.CurrentItem.GetComponent<RepairPropStationBridge>();
            yield return Until(() => bridge.CanInteract, "receiver accepts tools");
            RepairPropWorkspaceLayout.AutoHide = true;
            RepairPropWorkspaceLayout.Pinned = false;
            var bench = RepairBenchV2Runtime.Current;
            var driver = bench.FindProp("BV2_Tool_Screwdriver");
            var homes = Object.FindFirstObjectByType<B1BenchToolRestPoints>();
            Assert.That(homes.TryGetPose(driver.name, out var home), Is.True);
            yield return Pick(driver, inspector.ViewCamera, bridge);
            var surfacePoint = (Vector2)inspector.ViewCamera.WorldToScreenPoint(inspector.CurrentItem.transform.position);
            yield return Move(new MouseState {position = surfacePoint});
            yield return Until(() => driver.InHand && Vector3.Distance(driver.transform.position, home.position) > .02f,
                "physical driver picked at its authored location");
            yield return Move(new MouseState {position = surfacePoint}.WithButton(MouseButton.Right));
            yield return Move(new MouseState {position = surfacePoint});
            yield return Until(() => !driver.InHand && Vector3.Distance(driver.transform.position, home.position) < .001f &&
                Quaternion.Angle(driver.transform.rotation, home.rotation) < .1f, "driver returned to the saved pose");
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
            void CheckArt(RepairBenchProp tool, string key)
            {
                var r=tool.GetComponentsInChildren<MeshRenderer>().Single(m=>m.GetComponent<MeshFilter>()?.sharedMesh?.name==key);
                Assert.That(r.enabled && !r.forceRenderingOff && r.sharedMaterial.mainTexture!=null,Is.True,key);
                Debug.Log($"[Workbench V4] {key} visible on {tool.name}, {r.GetComponent<MeshFilter>().sharedMesh.triangles.Length/3} tris");
            }
            yield return Pick(brush, camera, bridge);
            CheckArt(brush,"brush"); CheckArt(brush,"blower");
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
            CheckArt(solvent,"pump");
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
            CheckArt(scraper,"scraper");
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

        [UnityTest, Timeout(240000)]
        public IEnumerator FirstReceiver_RestoresParkedCoverAndTray_ThenLocksOnRetest()
        {
            Assert.That(clinic.Interact(ClinicTradeAction.Receive), Is.True, clinic.LastMessage);
            clinic.Counter.DismissDialogue();
            Assert.That(ClinicSupplies.Purchase(clinic.State, new Dictionary<string, int> { { "rx-rf", 1 } },
                Guid.NewGuid().ToString("N"), out string reason), Is.True, reason);
            Assert.That(clinic.PlaceOnBench(), Is.True);
            var bridge = clinic.Station.Inspector.CurrentItem.GetComponent<RepairPropStationBridge>();
            var cleaning = Object.FindFirstObjectByType<ClinicCleaningController>();
            yield return Until(() => bridge.CanInteract && bridge.BenchPresentation != null &&
                cleaning != null && cleaning.StagedCleaning, "first receiver on the B1 bench");
            var flow = bridge.Flow;
            var presentation = bridge.BenchPresentation;
            var panel = bridge.ContextPanel;
            var inspector = clinic.Station.Inspector;
            var camera = inspector.ViewCamera;
            var cover = cleaning.Surfaces.Single(s => s.Dirt.HasAuthoredPatches);
            var bench = RepairBenchV2Runtime.Current;
            var directory = Path.Combine(Environment.GetEnvironmentVariable("EXTERIOR_OUT") ?? "Temp", "RxRestoration");
            IEnumerator Shot(string name) => view.Capture(Path.Combine(directory, name + ".png"));
            IEnumerator TrayShot(string name, bool verifySightline = false)
            {
                yield return Shot(name);
                ReportTrayGeometry(name, bridge, bench, camera, verifySightline);
            }

            // The world-space LCD draws on its local -Z side. Turn the mounted item about
            // the same yaw and pitch axes as the player's inspection drag.
            IEnumerator FrontShot(string name, string expectedReading)
            {
                var lcd = bridge.Face.GetComponentsInChildren<Canvas>(true).Single(c => c.name == "RX_Face_LCD");
                var face = (RectTransform)lcd.transform;
                var cameraPosition = camera.transform.position;
                var cameraRotation = camera.transform.rotation;
                inspector.ResetView(true);
                Vector3 ToCamera() => (cameraPosition - face.TransformPoint(face.rect.center)).normalized;
                float yaw = Vector3.SignedAngle(Vector3.ProjectOnPlane(-face.forward, Vector3.up),
                    Vector3.ProjectOnPlane(ToCamera(), Vector3.up), Vector3.up);
                inspector.Rotate(new Vector2(-yaw, 0));
                inspector.SnapToTarget();
                float pitch = Vector3.SignedAngle(-face.forward, ToCamera(), camera.transform.right);
                inspector.Rotate(new Vector2(0, pitch));
                inspector.SnapToTarget();
                yield return Move(new MouseState { position = new Vector2(64, 360) });
                Assert.That(Vector3.Distance(camera.transform.position, cameraPosition), Is.LessThan(.0001f), "same bench camera position");
                Assert.That(Quaternion.Angle(camera.transform.rotation, cameraRotation), Is.LessThan(.01f), "same bench camera angle");
                Assert.That(bridge.Face.Lit && lcd.isActiveAndEnabled, Is.True, "receiver LCD is lit");
                Assert.That(bridge.Face.ScreenText, Does.Contain(expectedReading));
                Assert.That(Vector3.Dot(-face.forward, ToCamera()), Is.GreaterThan(.88f), "front LCD faces the camera");
                var corners = new Vector3[4];
                face.GetWorldCorners(corners);
                foreach (var corner in corners)
                {
                    Vector3 pixel = camera.WorldToScreenPoint(corner);
                    Assert.That(pixel.z > 0 && camera.pixelRect.Contains(pixel) && !panel.ContainsScreenPoint(pixel),
                        Is.True, "full receiver LCD visible beside the feedback panel");
                }
                yield return Shot(name);
                inspector.ResetView(true);
            }

            void Run(string id)
            {
                var command = flow.Definition.FindCommand(id);
                Assert.That(command, Is.Not.Null, id);
                Assert.That(bridge.SelectTarget(command.target), Is.True, id);
                Assert.That(bridge.ExecuteFromPanel(id), Is.True, id + " / " + flow.LastFeedback);
            }
            Button ActionButton(string name) => panel.Scroll.content.GetComponentsInChildren<Button>()
                .SingleOrDefault(button => button.name == name);
            IEnumerator PressCommand(string id)
            {
                var command = flow.Definition.FindCommand(id);
                Assert.That(bridge.SelectTarget(command.target), Is.True, id);
                panel.Refresh();
                yield return Until(() => panel.CommandButton(id)?.interactable == true && panel.Shown > .99f,
                    id + " ready in the operations panel");
                int before = flow.History.Count;
                yield return Click(panel.CommandButton(id));
                yield return Until(() => flow.History.Count > before && flow.History.Last() == id, id + " committed by the button");
            }
            IEnumerator Settle() => Until(() => !presentation.IsAnimating && !presentation.IsFlippingReceiverCover,
                "parked parts have reached their resting poses");

            RepairPropWorkspaceLayout.AutoHide = false;
            RepairPropWorkspaceLayout.Compact = false;
            panel.ShowTab(RepairPropWorkspaceTab.Operate);
            int previousFault = RepairPropFlow.FaultOverride;
            try
            {
                RepairPropFlow.FaultOverride = 1;
                flow.RollFault();
            }
            finally { RepairPropFlow.FaultOverride = previousFault; }
            Assert.That(flow.ActiveFault.id, Is.EqualTo("board"));
            yield return Until(() => panel.Shown > .99f && bridge.Face.ScreenText.Contains("未锁定"), "powered receiver shows no lock");
            yield return PressCommand("test.signal");
            Assert.That(flow.LastTestPassed, Is.False);
            Assert.That(flow.GetState("display.signal"), Is.EqualTo(1));
            Assert.That(flow.LastFeedback, Does.Contain("噪声"));
            yield return Until(() => panel.FeedbackText.Contains("噪声"), "initial noise finding on screen");
            yield return FrontShot("01-initial-noise", "未锁定");
            yield return PressCommand("test.identity");
            yield return PressCommand("power.off");
            yield return PressCommand("fixture.disconnect");
            var screws = Enumerable.Range(1, 4).Select(i => "RX_CoverScrew_" + i.ToString("00")).ToArray();
            foreach (string screw in screws) Run("remove." + screw);
            yield return Settle();
            AssertScrewsInTray(presentation, screws, camera);
            Run("cover.remove");
            Assert.That(presentation.IsAnimating, Is.True);
            Assert.That(presentation.TryFlipReceiverCover(), Is.False, "cover is still in flight");
            Assert.That(cleaning.SetCleaning(true), Is.True);
            var proxy = presentation.ParkedVisual("RX_RearCover");
            yield return Until(() => cover.Shown.transform.IsChildOf(proxy), "cleaning atlas follows the flying cover");
            var probe = proxy.GetComponentsInChildren<MeshCollider>(true).Single(c => c.sharedMesh == cover.CleaningMesh && c.gameObject.layer == 2);
            Assert.That(presentation.IsAnimating && !probe.enabled, Is.True, "cleaning requested, but the moving probe cannot be hit");
            yield return Settle();
            yield return Until(() => probe.enabled, "settled cover accepts cleaning input");
            Assert.That(ExteriorUp(cover), Is.GreaterThan(.95f));
            cleaning.SetCleaning(false);
            AssertFramed(camera, cover.Shown.bounds, 50, "parked cover");
            yield return TrayShot("02-exterior-and-loaded-tray", true);

            yield return Until(() => ActionButton("翻面_背盖")?.interactable == true, "parked cover flip control");
            yield return Click(ActionButton("翻面_背盖"));
            yield return Until(() => !presentation.IsFlippingReceiverCover && ExteriorUp(cover) < -.95f, "button turns the inside face up");
            Assert.That(Vector3.Dot(bridge.transform.TransformDirection(Vector3.back), Vector3.up),
                Is.GreaterThan(.98f), "receiver rests board-side up after opening the cover");
            yield return TrayShot("03-interior-and-tray");
            Assert.That(presentation.TryFlipReceiverCover(), Is.True);
            yield return Settle();
            Assert.That(ExteriorUp(cover), Is.GreaterThan(.95f));

            RepairPropWorkspaceLayout.AutoHide = true;
            RepairPropWorkspaceLayout.Pinned = false;
            var park = new Vector2(345, 370);
            yield return Move(new MouseState { position = park });
            yield return new WaitForSecondsRealtime(.8f);
            yield return Pick(bench.FindProp("BV2_Tool_Cleaner"), camera, bridge);
            Assert.That(cleaning.Cleaning && cleaning.Method == CleanMethod.Cloth, Is.True);
            yield return Move(new MouseState { position = park });
            yield return Shot("06-parked-dirty");
            var points = ScanCover(cover, camera, cleaning);
            var dust = points.Where(p => cover.KindAt(p.uv) == DirtKind.Dust && cover.RemainingAt(p.uv) > .48f)
                .OrderBy(p => p.screen.x).ToArray();
            Assert.That(dust.Length, Is.GreaterThan(3), "authored dust is reachable on the parked exterior");
            var start = dust[0].screen;
            var end = dust[dust.Length / 3].screen;
            // Locate the stain before starting the 2.4-second cycle. No scan or PNG I/O on its critical path.
            var beforeStroke = cover.Dirt.Pixels.Select(pixel => pixel.r).ToArray();
            cleaning.SetCleaning(false);
            RepairPropWorkspaceLayout.Pinned = true;
            yield return Until(() => panel.Shown > .99f && ActionButton("电解_螺丝")?.interactable == true, "loaded screw bath control");
            yield return Click(ActionButton("电解_螺丝"));
            Assert.That(presentation.ScrewBathRunning, Is.True, "button starts the optional cycle");
            Assert.That(presentation.TryStartScrewBath(), Is.False, "a second start cannot restart the active cycle");
            Assert.That(cleaning.SetCleaning(true), Is.True, "brush can be taken while screws are in the bath");
            RepairPropWorkspaceLayout.Pinned = false;
            yield return Move(new MouseState { position = start });
            bool CanWipeStart() => cleaning.TryGetCleaningHit(start, out var surface, out var hit) &&
                surface == cover && cover.KindAt(hit.textureCoord2) == DirtKind.Dust;
            yield return Until(() => !presentation.ScrewBathRunning || CanWipeStart(), "brush reaches the parked dust");
            Assert.That(presentation.ScrewBathRunning, Is.True, "bath still running at first contact");
            yield return Move(LeftAt(start));
            int reducedTexels = 0;
            for (int i = 0; i < beforeStroke.Length; i++)
                if (cover.Dirt.Pixels[i].r < beforeStroke[i]) reducedTexels++;
            Assert.That(presentation.ScrewBathRunning && cleaning.Cleaning, Is.True, "simultaneous bath and brush stroke");
            Assert.That(reducedTexels, Is.Positive, "actual mouse stroke reduces parked-cover texels during the bath");
            Debug.Log($"[RxRestoration] Bath running, brush reduced {reducedTexels} cover texels at {start}.");
            yield return TrayShot("04-bath-running");
            var previous = start;
            for (int i = 1; i <= 5; i++)
            {
                var next = Vector2.Lerp(start, end, i / 5f);
                yield return Move(LeftAt(next, next - previous));
                previous = next;
            }
            yield return Move(new MouseState { position = park });
            float dustLeft = cover.Dirt.AuthoredPatchLeft(DirtKind.Dust);
            Assert.That(dustLeft, Is.GreaterThan(CleanableSurface.StainSlack).And.LessThan(.999f), "partial stroke on parked UVs");
            yield return Shot("07-parked-partial-wipe");
            cleaning.SetCleaning(false);
            Assert.That(cleaning.Cleaning, Is.False, "release brush after concurrent work");
            RepairPropWorkspaceLayout.Pinned = true;
            yield return Until(() => panel.Shown > .99f && presentation.ScrewBathFinished &&
                ActionButton("电解_螺丝")?.GetComponentInChildren<Text>().text.Contains("完成") == true, "screw bath completion label");
            yield return TrayShot("05-bath-finished");
            RepairPropWorkspaceLayout.Pinned = false;
            yield return Move(new MouseState { position = park });
            yield return new WaitForSecondsRealtime(.8f);
            yield return Pick(bench.FindProp("BV2_Tool_Cleaner"), camera, bridge);
            Assert.That(cleaning.Cleaning && cleaning.Method == CleanMethod.Cloth, Is.True);
            Assert.That(presentation.TryFlipReceiverCover(), Is.True);
            Assert.That(presentation.IsFlippingReceiverCover, Is.True);
            Assert.That(probe.enabled, Is.False, "the held brush cannot wipe during the flip");
            yield return Move(LeftAt(start));
            yield return Move(new MouseState { position = park });
            yield return Settle();
            Assert.That(ExteriorUp(cover), Is.LessThan(-.95f));
            Assert.That(presentation.TryFlipReceiverCover(), Is.True);
            yield return Settle();
            Assert.That(ExteriorUp(cover), Is.GreaterThan(.95f));
            Assert.That(cover.Dirt.AuthoredPatchLeft(DirtKind.Dust), Is.EqualTo(dustLeft).Within(.00001f),
                "partial wipe survives flipping, including the attempted stroke in motion");

            points = ScanCover(cover, camera, cleaning);
            if (points.Length == 0)
            {
                string diagnostic = EmptyCoverScan(cover, camera, cleaning, probe, start);
                Debug.Log(diagnostic);
                Assert.Fail(diagnostic);
            }
            yield return FinishPatch(cover, points, DirtKind.Dust);
            yield return Pick(bench.FindProp("BV2_Tool_Solvent"), camera, bridge);
            Assert.That(cleaning.Method, Is.EqualTo(CleanMethod.Solvent));
            yield return FinishPatch(cover, points, DirtKind.Oil);
            yield return Pick(bench.FindProp("BV2_Tool_Scraper"), camera, bridge);
            Assert.That(cleaning.Method, Is.EqualTo(CleanMethod.Scraper));
            yield return FinishPatch(cover, points, DirtKind.Glue);
            yield return Until(() => cover.IsClean && cleaning.AllClean, "all authored patches removed on the parked mesh");
            yield return Move(new MouseState { position = park });
            yield return Shot("08-parked-clean");
            yield return Move(new MouseState { position = park }.WithButton(MouseButton.Right));
            yield return Move(new MouseState { position = park });
            yield return Until(() => !cleaning.Cleaning && bridge.CanInteract, "brush tools put back");

            Run("measure.board");
            Assert.That(flow.GetState("meter.board"), Is.EqualTo(2));
            foreach (var command in new[] { "isolate", "harness.release", "remove.RX_RFScrew_01", "remove.RX_RFScrew_02",
                "module.remove.old", "module.install.new", "install.RX_RFScrew_01", "install.RX_RFScrew_02",
                "harness.connect", "supply.connect", "cover.install" })
            {
                Run(command);
                yield return Settle();
                if (command == "remove.RX_RFScrew_02")
                    AssertScrewsInTray(presentation, screws.Concat(new[] { "RX_RFScrew_01", "RX_RFScrew_02" }), camera);
            }
            Assert.That(flow.FaultFixed && cover.IsClean, Is.True, "replacement and cleaned original cover installed");
            foreach (var screw in screws.Take(3)) Run("install." + screw);
            yield return Settle();
            Assert.That(flow.IsAssembled, Is.False);
            Assert.That(bridge.ExecuteWholeItemFromPanel("fixture.connect"), Is.False, "last cover screw is still in the tray");
            Assert.That(flow.GetState("fixture"), Is.Zero);
            AssertScrewsInTray(presentation, screws.Skip(3), camera);
            Assert.That(screws.Take(3).All(id => !presentation.ParkedVisual(id).gameObject.activeSelf), Is.True);
            Assert.That(bridge.SelectTarget(flow.Definition.rootObjectName), Is.True);
            RepairPropWorkspaceLayout.AutoHide = false;
            yield return Until(() => panel.Shown > .99f && panel.CommandButton("fixture.connect")?.interactable == false,
                "fixture row is disabled with one screw still in the tray");
            yield return TrayShot("09-reassembly-one-screw-in-tray", true);
            yield return PressCommand("install." + screws[3]);
            yield return Settle();
            Assert.That(flow.IsAssembled, Is.True);
            Assert.That(screws.All(id => !presentation.ParkedVisual(id).gameObject.activeSelf), Is.True);
            yield return PressCommand("fixture.connect");
            yield return PressCommand("power.on");
            yield return Until(() => panel.Shown > .99f && bridge.Face.ScreenText.Contains("接收稳定"), "powered and locked receiver");
            yield return PressCommand("test.signal");
            Assert.That(flow.LastTestPassed && flow.GetState("last.retest") == 1, Is.True);
            Assert.That(flow.GetState("pass.signal"), Is.EqualTo(1));
            Assert.That(flow.GetState("display.signal"), Is.EqualTo(2));
            Assert.That(flow.FailedRetests, Is.Zero);
            yield return Until(() => panel.FeedbackText.Contains("标准信号已锁定"), "lock retest finding on screen");
            yield return FrontShot("10-reassembled-lock-retest", "接收稳定");
            yield return PressCommand("test.identity");
            Assert.That(flow.LastTestPassed && flow.GetState("last.retest") == 1, Is.True);
            Assert.That(flow.GetState("pass.identity"), Is.EqualTo(1));
            Assert.That(flow.GetState("pass.signal"), Is.EqualTo(1));
            yield return Until(() => panel.FeedbackText.Contains("原调谐记录身份一致"), "original identity retest finding on screen");
            yield return FrontShot("11-reassembled-identity-retest", "接收稳定");
            yield return ShowcaseAfterRealRepair(bridge, directory);
        }

        static float ExteriorUp(CleanableSurface cover) =>
            Vector3.Dot(cover.Shown.transform.TransformDirection(Vector3.back), Vector3.up);

        static string EmptyCoverScan(CleanableSurface cover, Camera camera, ClinicCleaningController cleaning,
            MeshCollider probe, Vector2 lastDustPoint)
        {
            var shown = cover.Shown;
            var rect = Project(shown.bounds, camera);
            var lines = new List<string>
            {
                $"[RxRestoration] Zero typed UV hits immediately after flip-back, frame={Time.frameCount}.",
                $"Cleaning={cleaning.Cleaning} Available={cleaning.Available} reason={cleaning.UnavailableReason} method={cleaning.Method}",
                $"probe={probe.name} active={probe.gameObject.activeInHierarchy} enabled={probe.enabled} layer={probe.gameObject.layer} parent={probe.transform.parent.name}",
                $"Shown={shown.name} enabled={shown.enabled} active={shown.gameObject.activeInHierarchy} boundsMin={shown.bounds.min:F6} boundsMax={shown.bounds.max:F6} exteriorNormal={shown.transform.TransformDirection(Vector3.back):F6}",
                $"camera={camera.name} position={camera.transform.position:F6} forward={camera.transform.forward:F6} pixelRect={camera.pixelRect} coverRect={rect}"
            };
            Physics.SyncTransforms();
            foreach (var point in new[] { lastDustPoint, rect.center, rect.center + rect.size * .2f, rect.center - rect.size * .2f })
            {
                var ray = camera.ScreenPointToRay(point);
                bool onProbe = probe.Raycast(ray, out var raw, 10);
                bool accepted = cleaning.TryGetCleaningHit(point, out var surface, out var cleanHit);
                bool solid = Physics.Raycast(ray, out var first, 10, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                lines.Add($"px={point:F2} ray={ray.origin:F6}->{ray.direction:F6} firstSolid={(solid ? first.collider.name : "miss")}" +
                    $" probeHit={onProbe} uv2={(onProbe ? raw.textureCoord2.ToString("F4") : "miss")} acceptedSlot={(onProbe && cover.AcceptsHit(raw))}" +
                    $" cleaningHit={accepted} surface={surface?.name} kind={(accepted ? surface.KindAt(cleanHit.textureCoord2) : null)}");
            }
            return string.Join("\n", lines);
        }

        static void ReportTrayGeometry(string shot, RepairPropStationBridge bridge, RepairBenchV2Runtime bench,
            Camera camera, bool verifySightline)
        {
            var root = bridge.BenchPresentation.ParkingRoot.transform;
            var floor = root.Find("RX_ScrewTray/Floor").GetComponent<MeshRenderer>();
            var tray = floor.transform.parent;
            var insert = tray.Find("V4 bath-dry");
            var wet = tray.Find("Tank/CaseMount/V4 bath");
            foreach(var art in new[] {insert,wet})
            {
                Assert.That(art,Is.Not.Null,"Textured bath shell");
                var renderer=art.GetComponent<MeshRenderer>();
                Assert.True(renderer.enabled && renderer.sharedMaterial.mainTexture!=null);
            }
            Assert.AreEqual(6,tray.Find("DrySeats").childCount);
            // The imported insert uses source grid coordinates measured in screw pitches.
            foreach(Transform seat in tray.Find("DrySeats"))
            {
                var p=insert.InverseTransformPoint(seat.position);
                Assert.That(Mathf.Abs(p.x-Mathf.Round(p.x)),Is.LessThan(.025f),"dry row alignment");
                Assert.That(Mathf.Abs(Mathf.Abs(p.z)-.5f),Is.LessThan(.025f),"dry column alignment");
                Assert.That(p.y,Is.EqualTo(.0025f).Within(.0005f),"dry support height");
            }
            Debug.Log("[Workbench V4] bath + bath-dry visible; six dry seats registered");
            var shell = tray.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled && r.transform.parent == tray).ToArray();
            var screws = root.GetComponentsInChildren<RepairPropParkedPart>()
                .Where(p => p.Owner == bridge.Flow && p.Target.Contains("Screw_"))
                .SelectMany(p => p.GetComponentsInChildren<MeshRenderer>()).Where(r => r.enabled);
            var bounds = floor.bounds;
            foreach (var r in shell) bounds.Encapsulate(r.bounds);
            float matY = bench.ServiceMatBounds.max.y;
            var mat = bench.Bench.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == "BV2_Mat");
            var lines = new List<string>
            {
                $"[RxRestoration] {shot} Unity bottom-left pixels at {Screen.width}x{Screen.height}: " +
                $"trayRect={Project(bounds, camera):F2} floorRect={Project(floor.bounds, camera):F2}",
                $"ServiceMatBounds.max.y={matY:F6}, {mat.name} renderer minY={mat.bounds.min.y:F6} maxY={mat.bounds.max.y:F6}."
            };
            foreach (var renderer in shell.Concat(screws))
            {
                var b = renderer.bounds;
                lines.Add($"{renderer.transform.parent.name}/{renderer.name} minY={b.min.y:F6} maxY={b.max.y:F6} bottomMinusMat={b.min.y - matY:F6} m");
            }
            Physics.SyncTransforms();
            int clear = 0;
            var samples = new[] { Vector2.zero, new Vector2(-.27f, -.27f), new Vector2(.27f, -.27f),
                new Vector2(-.27f, .27f), new Vector2(.27f, .27f) };
            foreach (var sample in samples)
            {
                // The floor is a unit cube. Sample its top face in local space, including when the tray is turned.
                var target = floor.transform.TransformPoint(new Vector3(sample.x, .5f, sample.y));
                Vector2 pixel = camera.WorldToScreenPoint(target);
                var ray = camera.ScreenPointToRay(pixel);
                bool hit = Physics.Raycast(ray, out var first, Vector3.Distance(ray.origin, target) + .002f,
                    ~0, QueryTriggerInteraction.Ignore);
                var part = hit ? first.transform.GetComponentInParent<RepairPropParkedPart>() : null;
                bool visible = hit && (first.transform.IsChildOf(tray) ||
                    part != null && part.Owner == bridge.Flow && part.Target.Contains("Screw_") &&
                    part.transform == bridge.BenchPresentation.ParkedVisual(part.Target));
                bool overPanel = bridge.ContextPanel.ContainsScreenPoint(pixel);
                if (visible && !overPanel && camera.pixelRect.Contains(pixel)) clear++;
                lines.Add($"px={pixel:F2} floorTarget={target:F6} first={(hit ? first.collider.name : "miss")} " +
                    $"part={part?.Target} hitY={(hit ? first.point.y : float.NaN):F6} trayOrLoadedScrew={visible} overPanel={overPanel}");
            }
            string report = string.Join("\n", lines);
            Debug.Log(report);
            if (verifySightline)
            {
                Assert.That(bridge.WorkspaceVisible, Is.True, shot);
                Assert.That(floor.bounds.min.y, Is.EqualTo(matY).Within(.001f), report);
                Assert.That(clear, Is.EqualTo(samples.Length), report);
            }
        }

        static void AssertScrewsInTray(RepairPropBenchPresentation presentation, IEnumerable<string> ids, Camera camera)
        {
            var floor = presentation.ParkingRoot.transform.Find("RX_ScrewTray/Floor");
            Assert.That(floor, Is.Not.Null, "physical receiver screw tray");
            var plate = floor.GetComponent<Renderer>();
            Assert.That(plate.enabled && plate.gameObject.activeInHierarchy, Is.True);
            var bounds = plate.bounds;
            AssertFramed(camera, bounds, 24, "screw tray");
            var seats = new List<Bounds>();
            foreach (var id in ids)
            {
                var proxy = presentation.ParkedVisual(id);
                Assert.That(proxy, Is.Not.Null, id);
                var meshes = proxy.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled).ToArray();
                Assert.That(meshes, Is.Not.Empty, id + " is visible");
                var part = meshes[0].bounds;
                foreach (var mesh in meshes.Skip(1)) part.Encapsulate(mesh.bounds);
                Assert.That(part.min.x, Is.GreaterThanOrEqualTo(bounds.min.x), id);
                Assert.That(part.max.x, Is.LessThanOrEqualTo(bounds.max.x), id);
                Assert.That(part.min.z, Is.GreaterThanOrEqualTo(bounds.min.z), id);
                Assert.That(part.max.z, Is.LessThanOrEqualTo(bounds.max.z), id);
                Assert.That(part.min.y, Is.EqualTo(bounds.max.y).Within(.001f), id + " rests on the tray floor");
                Assert.That(seats.Any(other => other.Intersects(part)), Is.False, id + " has its own seat");
                seats.Add(part);
            }
        }

        static void AssertFramed(Camera camera, Bounds bounds, float minWidth, string subject)
        {
            var rect = Project(bounds, camera);
            Assert.That(camera.WorldToViewportPoint(bounds.center).z, Is.GreaterThan(0), subject);
            Assert.That(camera.pixelRect.Contains(rect.min) && camera.pixelRect.Contains(rect.max), Is.True,
                subject + " fits in the Game View: " + rect);
            Assert.That(rect.width, Is.GreaterThanOrEqualTo(minWidth), subject + " should be readable in the PNG");
        }

        static (string name, float intensity, Color color, Matrix4x4 pose)[] BenchLighting(CleanableSurface cover) =>
            Object.FindObjectsByType<Light>(FindObjectsSortMode.InstanceID)
                .Where(light => light.isActiveAndEnabled && light.intensity > .001f &&
                    (light.type == LightType.Directional ||
                    cover.Target.bounds.SqrDistance(light.transform.position) < light.range * light.range))
                .Select(light => (light.name, light.intensity, light.color, light.transform.localToWorldMatrix)).ToArray();

        static (Vector2 screen, Vector2 uv)[] ScanCover(CleanableSurface cover, Camera camera, ClinicCleaningController cleaning)
        {
            var rect = Project(cover.Shown.bounds, camera);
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

        static IEnumerator Until(Func<bool> predicate, string description, float timeout = 30f)
        {
            float end = Time.realtimeSinceStartup + timeout;
            while (!predicate() && Time.realtimeSinceStartup < end) yield return null;
            Assert.That(predicate(), Is.True, description);
        }
    }
}
#endif
