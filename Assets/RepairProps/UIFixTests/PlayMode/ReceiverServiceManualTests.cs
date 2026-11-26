#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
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
    public sealed class ReceiverServiceManualTests
    {
        static readonly string Proof = Path.GetFullPath(Path.Combine(Environment.GetEnvironmentVariable("EXTERIOR_OUT") ?? "Temp", "RxManualProof"));
        UiTestGameView view;
        UnifiedClinicDirector clinic;
        FirstPersonWalker walker;
        ReceiverServiceManual manual;
        Mouse mouse;
        Action removeMouse;
        TwoNightState previousRun;
        string previousSave, isolatedSave;
        bool previousTutorial, previousAutoHide, previousCompact, previousPinned, previousGesture, previousCursorVisible;
        CursorLockMode previousLock;

        internal UiTestGameView GameView => view;
        internal UnifiedClinicDirector Clinic => clinic;
        internal ReceiverServiceManual Manual => manual;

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
            isolatedSave = Path.Combine(Path.GetTempPath(), "RxManualTest-" + Guid.NewGuid().ToString("N"));
            TwoNightSave.OverrideDirectory = isolatedSave;
            TwoNightRun.Clear();
            Berth04Playable.StartTutorial = false;
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(Berth04Playable.EntryScene, new LoadSceneParameters(LoadSceneMode.Single));
            yield return Until(() => Berth04Playable.Current != null && Berth04Playable.Current.Ready &&
                (clinic = Object.FindFirstObjectByType<UnifiedClinicDirector>()) != null && clinic.Initialized &&
                (manual = RepairBenchV2Runtime.Current?.Manual) != null, "playable B1 clinic and blueprint");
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
            var cleanup = SceneManager.CreateScene("RxManualTestCleanup");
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

        [UnityTest, Timeout(130000)]
        public IEnumerator StalledReceiverOffersOneManualNoteUntilProgress()
        {
            Assert.That(clinic.Interact(ClinicTradeAction.Receive), Is.True, clinic.LastMessage);
            clinic.Counter.DismissDialogue();
            Assert.That(clinic.PlaceOnBench(), Is.True);
            var bridge = clinic.Station.Inspector.CurrentItem.GetComponent<RepairPropStationBridge>();
            yield return Until(() => bridge.CanInteract && GameObject.Find("RX_VisorManual") != null, "receiver on bench");
            var entry = GameObject.Find("RX_VisorManual").GetComponentInChildren<Text>();
            yield return Click("RX_VisorManual");
            Assert.That(GameObject.Find("RX_ManualMarginNote"), Is.Null, "no unsolicited guidance at the start");
            var settings=new UnityEditor.SerializedObject(manual);
            var delay=settings.FindProperty("helpDelay");
            Assert.That(delay.floatValue, Is.EqualTo(45f));
            delay.floatValue=5;
            settings.ApplyModifiedPropertiesWithoutUndo();
            yield return new WaitForSecondsRealtime(6);
            yield return Click("RX_Close");
            float start = Time.realtimeSinceStartup;
            while (!entry.text.Contains("提示") && Time.realtimeSinceStartup-start < 10f) yield return null;
            Assert.That(Time.realtimeSinceStartup-start, Is.GreaterThan(3f), "reading time must not run the bench timer");
            Assert.That(entry.text, Does.Contain("提示"), BenchTimerState(bridge));
            Assert.That(manual.ReaderOpen, Is.False, "the reminder must not open the manual");
            yield return Click("RX_VisorManual");
            var note = GameObject.Find("RX_ManualMarginNote").GetComponentInChildren<Text>();
            Assert.That(note.text, Does.Contain("第 02 页"));
            var page = GameObject.Find("RX_PageImage").GetComponent<RawImage>();
            var frame = GameObject.Find("RX_PageViewport").GetComponent<RectTransform>();
            Assert.That(page.rectTransform.rect.height, Is.GreaterThan(150));
            Assert.That(RectTransformUtility.RectangleContainsScreenPoint(frame,Center(page.rectTransform)), Is.True);
            Assert.That(page.canvasRenderer.cull, Is.False);
            yield return view.Capture(Path.Combine(Proof,"05-stalled-manual-note.png"));
            yield return Click("RX_Page2");
            yield return view.Capture(Path.Combine(Proof,"06-stalled-diagnosis.png"));
            Assert.That(note.preferredHeight, Is.LessThanOrEqualTo(note.rectTransform.rect.height+1));
            yield return Click("RX_Close");
            var command=RepairPropWorkflowStatus.NextCommand(bridge.Flow);
            Assert.That(command, Is.Not.Null);
            Apply(bridge,command.id);
            yield return null;
            yield return Click("RX_VisorManual");
            Assert.That(GameObject.Find("RX_ManualMarginNote"), Is.Null, "a successful step clears the previous note");
            yield return Click("RX_Close");
            Assert.That(entry.text, Does.Not.Contain("提示"));
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator BothEntrances_PageZoomAndPins_ThenUseBenchProbe()
        {
            // Prove the paper is a real player-world target before picking up the order.
            var desk = manual.DeskProp.GetComponentInChildren<Collider>();
            var paper = desk.bounds.center;
            var approach = paper - manual.DeskProp.transform.forward * .53f;
            approach.y = clinic.BenchStandPoint.y;
            walker.PlaceAt(approach, 0);
            walker.LookAt(paper);
            for (int i = 0; i < 6; i++) yield return null;
            if (GameObject.Find("RX_DeskHint") == null)
            {
                var ray = clinic.RoomCamera.ViewportPointToRay(new Vector3(.5f, .5f));
                var hit = Physics.Raycast(ray, out var first, 3f, ~0, QueryTriggerInteraction.Ignore) ?
                    first.collider.name + " @ " + first.distance : "none";
                Debug.Log($"[RxManualTest] approach={approach} eye={walker.Eye.position} target={paper} cam={clinic.RoomCamera.transform.position}/{ray.direction} walking={clinic.RoomWalking} aim={clinic.CanAimAtWorkSurface} reach={clinic.WalkingReach} hit={hit}");
                yield return view.Capture(Path.Combine(Proof, "desk-diagnostic.png"));
            }
            yield return Until(() => clinic.CanAimAtWorkSurface && GameObject.Find("RX_DeskHint") != null, "desk blueprint in reach");
            yield return view.Capture(Path.Combine(Proof, "01-desk-blueprint.png"));
            int requests = walker.CursorRequests.Count;
            yield return ClickAt(new Vector2(Screen.width * .5f, Screen.height * .5f));
            Assert.That(manual.ReaderOpen, Is.True, "walking paper click opened the reader");
            Assert.That(GameObject.Find("RX_PageImage").GetComponent<RawImage>().texture.name, Is.EqualTo("Page1"));
            Assert.That(walker.CursorRequests.Count, Is.EqualTo(requests + 1));
            yield return Click("RX_Next");
            AssertPage("Page2");
            yield return Click("RX_Close");
            Assert.That(manual.ReaderOpen, Is.False);
            Assert.That(walker.CursorRequests.Count, Is.EqualTo(requests), "only the manual cursor request was removed");

            Assert.That(clinic.Interact(ClinicTradeAction.Receive), Is.True, clinic.LastMessage);
            clinic.Counter.DismissDialogue();
            Assert.That(clinic.PlaceOnBench(), Is.True);
            var station = clinic.Station;
            var mounted = station.Inspector.CurrentItem;
            var bridge = mounted.GetComponent<RepairPropStationBridge>();
            yield return Until(() => bridge.CanInteract && GameObject.Find("RX_VisorManual") != null, "receiver visor entry");
            RepairPropWorkspaceLayout.AutoHide = false;
            RepairPropWorkspaceLayout.Compact = false;
            RepairPropFeel.Enabled = true;
            bridge.SelectToolFromPanel(RepairActionType.ServiceModule);
            yield return new WaitForSecondsRealtime(.3f);

            // A captured bench drag retains world input even after crossing a UI rectangle.
            var benchPoint = new Vector2(640, 388);
            yield return Move(new MouseState { position = benchPoint });
            yield return Move(new MouseState { position = benchPoint }.WithButton(MouseButton.Right));
            var shift = Vector2.left * 78;
            yield return Move(new MouseState { position = benchPoint + shift, delta = shift }.WithButton(MouseButton.Right));
            var visorButton = GameObject.Find("RX_VisorManual").GetComponent<Button>();
            Assert.That(visorButton.interactable, Is.False, "captured camera drag guards the manual entry");
            Vector2 visorPoint = Center((RectTransform)visorButton.transform);
            yield return Move(new MouseState { position = visorPoint }.WithButton(MouseButton.Right));
            yield return Move(new MouseState { position = visorPoint }.WithButton(MouseButton.Right).WithButton(MouseButton.Left));
            yield return Move(new MouseState { position = visorPoint }.WithButton(MouseButton.Right));
            Assert.That(manual.ReaderOpen, Is.False, "left click cannot open the reader while the right drag is held");
            yield return Move(new MouseState { position = visorPoint });
            Assert.That(visorButton.interactable, Is.True, "normal reading resumes after releasing the bench drag");
            Assert.That(station.ActiveTool, Is.EqualTo(RepairActionType.ServiceModule), "the drag did not stash the selected repair tool");
            station.Inspector.ResetView(true);
            yield return null;

            var rotation = station.Inspector.ItemAnchor.rotation;
            var distance = station.Inspector.TargetDistance;
            var activeTool = station.ActiveTool;
            var history = bridge.Flow.History.Count;
            yield return Click("RX_VisorManual");
            Assert.That(manual.ReaderOpen, Is.True);
            AssertPage("Page2"); // Same reader and page, from the other entrance.
            yield return Click("RX_Previous");
            AssertPage("Page1");
            yield return Click("RX_Next");
            AssertPage("Page2");
            yield return Click("RX_Next");
            AssertPage("Page3");
            yield return Click("RX_Previous");
            AssertPage("Page2");
            var sheet = GameObject.Find("RX_PageImage").GetComponent<RectTransform>();
            var viewport = GameObject.Find("RX_PageViewport").GetComponent<RectTransform>();
            float fitWidth = sheet.rect.width;
            yield return Click("RX_ZoomIn");
            Assert.That(sheet.rect.width, Is.GreaterThan(fitWidth * 1.40f));
            Vector2 pivot = Center(viewport);
            yield return Move(new MouseState { position = pivot, scroll = new Vector2(0, 120) });
            yield return Move(new MouseState { position = pivot });
            Assert.That(sheet.rect.width, Is.GreaterThan(fitWidth * 1.8f), "wheel zoom uses the reader, not the receiver");
            float beforeDrag = sheet.anchoredPosition.y;
            var scroll = viewport.GetComponent<ScrollRect>();
            var drag = scroll.verticalNormalizedPosition > .5f ? Vector2.up : Vector2.down;
            yield return Move(new MouseState { position = pivot }.WithButton(MouseButton.Left));
            yield return Move(new MouseState { position = pivot + drag * 45, delta = drag * 45 }.WithButton(MouseButton.Left));
            yield return Move(new MouseState { position = pivot + drag * 98, delta = drag * 53 }.WithButton(MouseButton.Left));
            yield return Move(new MouseState { position = pivot + drag * 98 });
            yield return view.Capture(Path.Combine(Proof, "02-visor-diagnosis-zoom.png"));
            Assert.That(Mathf.Abs(sheet.anchoredPosition.y - beforeDrag), Is.GreaterThan(15), "drag pans the enlarged page");
            Assert.That(Quaternion.Angle(station.Inspector.ItemAnchor.rotation, rotation), Is.LessThan(.1f));
            Assert.That(station.Inspector.TargetDistance, Is.EqualTo(distance).Within(.001f));
            Assert.That(station.ActiveTool, Is.EqualTo(activeTool));
            Assert.That(bridge.Flow.History.Count, Is.EqualTo(history));

            foreach (int pointNumber in new[] { 1, 3, 2 })
            {
                if (!manual.ReaderOpen) yield return Click("RX_VisorManual");
                yield return Click("RX_PinP" + pointNumber);
                yield return Until(() => GameObject.Find("RX_PinnedPoint") != null, "pinned measurement " + pointNumber);
                Assert.That(manual.ReaderOpen, Is.False);
                Assert.That(GameObject.Find("RX_PinnedPoint").GetComponentInChildren<RawImage>().texture.name,
                    Is.EqualTo("Point" + pointNumber));
            }
            yield return Click("RX_Unpin");
            Assert.That(GameObject.Find("RX_PinnedPoint"), Is.Null);
            yield return Click("RX_VisorManual");
            yield return Click("RX_PinP2");

            // The existing workbench command still works with the card pinned.
            yield return Click(bridge.ContextPanel.CommandButton("test.signal"));
            Assert.That(bridge.Flow.GetState("diagnosed.signal"), Is.EqualTo(1), "real workbench button ran the signal test");
            Assert.That(station.Inspector.CurrentItem, Is.SameAs(mounted));
            Assert.That(station.ActiveTool, Is.EqualTo(activeTool));
            Apply(bridge, "test.identity");
            Apply(bridge, "power.off");
            Apply(bridge, "fixture.disconnect");
            for (int i = 1; i <= 4; i++) Apply(bridge, "remove.RX_CoverScrew_0" + i);
            Apply(bridge, "cover.remove");
            yield return Until(() => bridge.BenchPresentation == null || !bridge.BenchPresentation.IsAnimating, "rear cover settled");
            station.Inspector.Rotate(new Vector2(180, 0));
            yield return new WaitForSecondsRealtime(.4f);
            bridge.SelectToolFromPanel(RepairActionType.ServiceModule);
            Assert.That(bridge.SelectTarget("RX_Mainboard"), Is.True);
            yield return null;
            yield return Click(bridge.ContextPanel.CommandButton("measure.board"));
            yield return Until(() => bridge.Gesture.Busy && bridge.Gesture.WidgetShowing, "live mainboard measurement");
            Assert.That(GameObject.Find("RX_VisorManual").GetComponent<Button>().interactable, Is.False, "manual cannot interrupt a probe");
            Assert.That(GameObject.Find("AssistantCard"), Is.Null, "assistant card yields the corner to the pinned reference");
            yield return null;
            Assert.That(bridge.ArOverlay.NextTarget, Is.EqualTo(bridge.Gesture.Current.target));
            Assert.That(bridge.ArOverlay.StepText, Is.EqualTo(bridge.Gesture.Current.label));
            AssertPinRoom(bridge);
            yield return view.Capture(Path.Combine(Proof, "03-pin-and-live-meter.png"));

            view.Set(1024, 768);
            yield return Until(() => Screen.width == 1024 && Screen.height == 768, "1024x768 Game View");
            AssertPinRoom(bridge);
            yield return view.Capture(Path.Combine(Proof, "04-pin-and-live-meter-narrow.png"));
            bridge.Gesture.Cancel();
            yield return null;
            yield return Click("RX_Unpin");
            Assert.That(GameObject.Find("RX_PinnedPoint"), Is.Null);

            // Reopen the same document from the bench-mode world click as well.
            view.Set(1280, 720);
            yield return Until(() => Screen.width == 1280 && Screen.height == 720, "restored Game View");
            // The desk copy sits by the right corner outside the close-up framing.
            RepairPropWorkspaceLayout.AutoHide = true;
            RepairPropWorkspaceLayout.Pinned = false;
            station.Inspector.Zoom(-40);
            yield return Move(new MouseState { position = new Vector2(590, 320) });
            yield return new WaitForSecondsRealtime(.45f);
            Vector2 deskPoint = station.Inspector.ViewCamera.WorldToScreenPoint(paper);
            if (deskPoint.x > Screen.width * .75f)
            {
                var start = new Vector2(600, 310);
                var deskPan = new Vector2(-260, 0);
                yield return Move(new MouseState { position = start }.WithButton(MouseButton.Middle));
                yield return Move(new MouseState { position = start + deskPan, delta = deskPan }.WithButton(MouseButton.Middle));
                yield return Move(new MouseState { position = start + deskPan });
                yield return new WaitForSecondsRealtime(.4f);
                deskPoint = station.Inspector.ViewCamera.WorldToScreenPoint(paper);
            }
            Assert.That(station.Inspector.ViewCamera.pixelRect.Contains(deskPoint), Is.True, $"physical clipboard on the bench screen at {deskPoint}");
            yield return view.Capture(Path.Combine(Proof, "07-seated-desk-paper.png"));
            var deskRay = station.Inspector.ViewCamera.ScreenPointToRay(deskPoint);
            string deskHit = Physics.Raycast(deskRay, out var firstHit, 10, ~0, QueryTriggerInteraction.Ignore) ? firstHit.collider.name : "none";
            yield return ClickAt(deskPoint);
            Assert.That(manual.ReaderOpen, Is.True, $"seated paper click reaches the shared reader (hit {deskHit} at {deskPoint}; {BenchTimerState(bridge)})");
            AssertPage("Page2");
            yield return Click("RX_PinP3");
            Assert.That(GameObject.Find("RX_PinnedPoint"), Is.Not.Null);
            clinic.ShowRoom();
            yield return Until(() => GameObject.Find("RX_PinnedPoint") == null && !manual.ReaderOpen, "workbench departure clears the card");
            Assert.That(walker.CursorRequests.Count, Is.EqualTo(requests), "no residual cursor claim");
        }

        // What holds the stalled-bench timer and the bench entrance, for failure messages.
        string BenchTimerState(RepairPropStationBridge bridge)
        {
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var type = typeof(ReceiverServiceManual);
            return $"stalled {type.GetField("stalledSeconds", flags).GetValue(manual)}, canUse {ReceiverServiceManual.CanUseAtBench(bridge)}, " +
                $"canInteract {bridge.CanInteract}, workspace {bridge.WorkspaceVisible}, gesture {bridge.Gesture != null && bridge.Gesture.Busy}, " +
                $"appearance {bridge.ContextPanel != null && bridge.ContextPanel.AppearanceOpen}, menu {RepairPropLauncher.Current != null && RepairPropLauncher.Current.MenuOpen}, " +
                $"call {ClinicCallRuntime.Current != null && ClinicCallRuntime.Current.Active}, " +
                $"animating {bridge.BenchPresentation != null && bridge.BenchPresentation.IsAnimating}, timeScale {Time.timeScale}, reader {manual.ReaderOpen}";
        }

        static void AssertPinRoom(RepairPropStationBridge bridge)
        {
            var card = GameObject.Find("RX_PinnedPoint").GetComponent<RectTransform>();
            var rects = new Vector3[4];
            card.GetWorldCorners(rects);
            Assert.That(rects[0].x, Is.GreaterThan(0));
            Assert.That(rects[2].x, Is.LessThan(Screen.width * .30f), "reference remains at the screen edge");
            Assert.That(RectTransformUtility.RectangleContainsScreenPoint(card, bridge.Gesture.AnchorScreen, null), Is.False,
                "reference may not cover the live probe's target");
        }

        static void Apply(RepairPropStationBridge bridge, string id)
        {
            var c = bridge.Flow.Definition.FindCommand(id);
            Assert.That(bridge.SelectTarget(c.target) && bridge.ExecuteFromPanel(id), Is.True, id + ": " + bridge.Flow.LastFeedback);
        }

        static void AssertPage(string name) => Assert.That(GameObject.Find("RX_PageImage").GetComponent<RawImage>().texture.name, Is.EqualTo(name));

        internal IEnumerator Click(string name)
        {
            var obj = GameObject.Find(name);
            Assert.That(obj, Is.Not.Null, name);
            yield return Click(obj.GetComponent<Button>());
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

        internal IEnumerator ClickAt(Vector2 point)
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

        internal static IEnumerator Until(Func<bool> predicate, string description)
        {
            float end = Time.realtimeSinceStartup + 30f;
            while (!predicate() && Time.realtimeSinceStartup < end) yield return null;
            Assert.That(predicate(), Is.True, description);
        }
    }
}
#endif
