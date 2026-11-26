#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BorderRepair.Dock;
using BorderRepair.FirstOrder;
using BorderRepair.FirstOrder.Slice;
using BorderRepair.TwoNight;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.UI.Tests
{
    public sealed class Berth04MenuReturnTests
    {
        static readonly Vector2Int CaptureSize = new Vector2Int(1280, 720);
        UiTestGameView gameView;
        TwoNightState previousRun;
        string previousDirectory, saveDirectory;
        float previousSpeed;
        bool previousTutorial, previousVisible;
        CursorLockMode previousLock;
        UnifiedClinicDirector clinic;
        Mouse mouse;
        Action removeMouse;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            previousRun = TwoNightRun.Current;
            previousDirectory = TwoNightSave.OverrideDirectory;
            previousSpeed = Time.timeScale;
            previousTutorial = Berth04Playable.StartTutorial;
            previousLock = Cursor.lockState;
            previousVisible = Cursor.visible;
            saveDirectory = Path.Combine(Path.GetTempPath(), "BerthMenu-" + Guid.NewGuid().ToString("N"));
            TwoNightSave.OverrideDirectory = saveDirectory;
            Berth04Playable.StartTutorial = false;
            TwoNightRun.Clear();
            Time.timeScale = 1;
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(Berth04Playable.EntryScene, new LoadSceneParameters(LoadSceneMode.Single));
            yield return WaitForClinic();
            gameView = new UiTestGameView();
            gameView.Set(CaptureSize.x, CaptureSize.y);
            yield return Until(() => Screen.width == CaptureSize.x && Screen.height == CaptureSize.y, "1280x720 Game View");
            mouse = FirstOrderAcceptanceDriver.CreateVirtualMouse(out removeMouse);
        }

        IEnumerator WaitForClinic()
        {
            yield return Until(() => Berth04Playable.Current != null && Berth04Playable.Current.Ready &&
                (clinic = Object.FindFirstObjectByType<UnifiedClinicDirector>()) != null && clinic.Initialized,
                "joined clinic and director");
            var join = Berth04Playable.Current.Join;
            Assert.That(join, Is.Not.Null);
            Assert.That(join.Outdoor, Is.Not.Null);
            Assert.That(SceneManager.GetSceneByPath(Berth04Playable.DistrictScene).isLoaded, Is.True);
            Assert.That(clinic.State.clinicOrigin, Is.EqualTo(ClinicOrigin.Berth04));
            join.Walker.LeaveSystemCursor = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            gameView?.Dispose();
            gameView = null;
            var cleanup = SceneManager.CreateScene("BerthMenuCleanup-" + Guid.NewGuid().ToString("N"));
            SceneManager.SetActiveScene(cleanup);
            for (int i = SceneManager.sceneCount - 1; i >= 0; --i)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.path == Berth04Playable.PlayableClinicScene || scene.path == Berth04Playable.DistrictScene ||
                    scene.name == TwoNightScenes.ClinicMenu || scene.path == Berth04Playable.EntryScene)
                    yield return SceneManager.UnloadSceneAsync(scene);
            }
            removeMouse?.Invoke();
            TwoNightSave.OverrideDirectory = previousDirectory;
            TwoNightRun.Set(previousRun);
            Berth04Playable.StartTutorial = previousTutorial;
            Time.timeScale = previousSpeed;
            Cursor.lockState = previousLock;
            Cursor.visible = previousVisible;
            if (Directory.Exists(saveDirectory)) Directory.Delete(saveDirectory, true);
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator StartupMenuOpensJoinedB1Clinic()
        {
            foreach (string path in new[] { Berth04Playable.EntryScene, Berth04Playable.PlayableClinicScene, Berth04Playable.DistrictScene })
                Assert.That(Application.CanStreamedLevelBeLoaded(path), Is.True, path);
            yield return SceneManager.LoadSceneAsync(TwoNightScenes.Menu, LoadSceneMode.Single);
            var menu = Object.FindFirstObjectByType<TwoNightMenu>();
            Assert.That(menu, Is.Not.Null);
            var entry = menu.NewButton.transform.parent.Find("EnterBerthClinic");
            Assert.That(entry, Is.Not.Null);
            yield return Capture("00-startup-menu");
            yield return Click(entry.GetComponent<Button>());
            yield return WaitForClinic();
            Assert.That(clinic.State.phase, Is.EqualTo(TwoNightPhase.Night1Counter));
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator ReturnToLiveBench_KeepsDiagnosisAndStock_ThenWalksOutside()
        {
            var state = clinic.State;
            Assert.That(ClinicSupplies.Purchase(state, new Dictionary<string, int> { { "rx-rf", 1 } },
                Guid.NewGuid().ToString("N"), out var reason), Is.True, reason);
            Assert.That(clinic.Interact(ClinicTradeAction.Receive), Is.True, clinic.LastMessage);
            clinic.Counter.DismissDialogue();
            Assert.That(clinic.PlaceOnBench(), Is.True);
            var item = clinic.Station.Inspector.CurrentItem;
            var bridge = item.GetComponent<RepairPropStationBridge>();
            yield return Until(() => bridge.CanInteract, "workbench input");
            var flow = bridge.Flow;
            var session = flow.Session;
            var order = state.ActiveTrade;
            var test = flow.Definition.tests.First();
            Execute(bridge, "test." + test.id);
            var benchCamera = clinic.Station.Inspector.ViewCamera;
            var retro = benchCamera.GetComponent<BorderRepair.Art.UnifiedClinic.RetroClinicCamera>();
            Assert.That(benchCamera.isActiveAndEnabled && retro != null && retro.isActiveAndEnabled, Is.True, "live bench renderer");
            var history = flow.History.ToArray();
            int cash = state.Cash;
            yield return Click(RepairPropLauncher.Current.IconButton);
            yield return Click(RepairPropLauncher.Current.MenuEntry);
            yield return Until(() => SceneManager.GetSceneByName(TwoNightScenes.ClinicMenu).isLoaded, "additive main menu");
            Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(clinic.gameObject.scene));
            Assert.That(benchCamera.isActiveAndEnabled && retro.isActiveAndEnabled, Is.True, "opening the menu preserves the bench renderer");
            var menu = Object.FindFirstObjectByType<TwoNightMenu>();
            Assert.That(menu.ContinueButton.interactable, Is.False, "isolated slot has no night-end save");
            yield return Click(menu.ReturnButton);
            yield return Until(() => !SceneManager.GetSceneByName(TwoNightScenes.ClinicMenu).isLoaded && bridge.CanInteract, "back at the bench");
            Assert.That(clinic.State, Is.SameAs(state));
            Assert.That(clinic.State.ActiveTrade, Is.SameAs(order));
            Assert.That(order.caseId, Is.EqualTo(flow.Definition.repairCase.caseId));
            Assert.That(clinic.Station.Session, Is.SameAs(session));
            Assert.That(clinic.Station.Inspector.CurrentItem, Is.SameAs(item));
            Assert.That(flow.History, Is.EqualTo(history));
            Assert.That(flow.GetState("diagnosed." + test.id), Is.EqualTo(1));
            Assert.That(state.Cash, Is.EqualTo(cash));
            Assert.That(ClinicSupplies.Available(state, "rx-rf"), Is.EqualTo(1));
            Execute(bridge, "test." + flow.Definition.tests[1].id);
            yield return Capture("night1-return-workbench");
            clinic.ShowRoom();
            yield return WalkOutside("night1-return-street");
        }

        static void Execute(RepairPropStationBridge bridge, string id)
        {
            var command = bridge.Flow.Definition.FindCommand(id);
            bridge.Station.SelectTool(command.tool);
            Assert.That(bridge.SelectTarget(command.target), Is.True);
            Assert.That(bridge.ExecuteSelected(id), Is.True, bridge.Flow.LastFeedback);
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator ContinueCheckpoint_RestoresUnit07AndLedger_ThenWalksOutside()
        {
            // Prepare each authored customer using the same cash, allocation and settlement rules as delivery.
            var state = clinic.State;
            var cases = clinic.Station.Session.Shift.cases;
            Assert.That(cases.Count, Is.EqualTo(4));
            for (int i = 0; i < cases.Count; i++)
            {
                var data = cases[i];
                string sku = ClinicSupplies.RequiredSku(data.caseId);
                Assert.That(TwoNightRun.ReceiveCustomer(state, data.caseId, i, data.estimatedRepairCost, 0), Is.True);
                Assert.That(ClinicSupplies.Purchase(state, new Dictionary<string, int> { { sku, 1 } },
                    Guid.NewGuid().ToString("N"), out var reason), Is.True, reason);
                Assert.That(ClinicSupplies.Reserve(state, data.caseId, sku, out reason), Is.True, reason);
                Assert.That(TwoNightRun.CompleteCustomerRepair(state, true, data.caseId), Is.True);
                Assert.That(TwoNightRun.DeliverCustomer(state, data.caseId), Is.True);
            }
            var ledger = state.transactions.Select(t => (t.id, t.amount)).ToArray();
            int cash = state.Cash;
            Assert.That(TwoNightRun.ConfirmLedger(state), Is.True);
            clinic.BeginRobotNight();
            Time.timeScale = 4;
            yield return Until(() => state.phase == TwoNightPhase.Night1Docking, "tray incident and docking");
            var dock = clinic.Robot.Flow.Dock;
            Assert.That(dock.ToggleClamps(), Is.True);
            yield return Until(() => dock.State == DockState.SeatedOpen, "robot seated");
            Assert.That(dock.ToggleClamps(), Is.True);
            yield return Until(() => dock.State == DockState.Clamped, "clamps closed");
            Assert.That(dock.SetPower(false), Is.True);
            yield return Until(() => clinic.Robot.CollectSafeState().IsSafe, "physical dock, power, tray and rotors");
            Time.timeScale = 1;
            clinic.Robot.Register();
            Assert.That(TwoNightSave.Read().status, Is.EqualTo(SaveStatus.Ok), clinic.Robot.LastSaveMessage);
            Assert.That(clinic.Robot.EndPanelVisible, Is.True);
            yield return Click(clinic.Robot.MenuButton);
            yield return Until(() => SceneManager.GetActiveScene().name == TwoNightScenes.ClinicMenu, "night-end menu");
            TwoNightRun.Clear();
            var menu = Object.FindFirstObjectByType<TwoNightMenu>();
            yield return Click(menu.ContinueButton);
            yield return WaitForClinic();
            var restored = clinic.State;
            Assert.That(restored, Is.Not.SameAs(state));
            Assert.That(restored.phase, Is.EqualTo(TwoNightPhase.Night2Open));
            Assert.That(restored.unit07WorkOrderId, Is.EqualTo(TwoNightRun.Unit07WorkOrderId));
            Assert.That(restored.night, Is.EqualTo(2));
            Assert.That(restored.Cash, Is.EqualTo(cash));
            Assert.That(restored.transactions.Select(t => (t.id, t.amount)), Is.EqualTo(ledger));
            Assert.That(restored.customerTrades.Count, Is.EqualTo(4));
            Assert.That(restored.supplies.reservations.Count(r => r.consumed), Is.EqualTo(4));
            Assert.That(clinic.Robot.RestoreFailed, Is.False);
            Assert.That(clinic.Robot.Flow.Dock.State, Is.EqualTo(DockState.RotorsStopped));
            Assert.That(clinic.Robot.Flow.Step, Is.EqualTo(FoStep.InspectLeftEngine));
            Assert.That(clinic.Robot.Flow.WholeEngineMode, Is.True);
            var manual = Object.FindFirstObjectByType<SliceView>();
            Assert.That(manual.ManualOpen, Is.True);
            yield return Capture("night2-continued-work-order");
            manual.ToggleManual();
            yield return WalkOutside("night2-continued-street");
        }

        IEnumerator WalkOutside(string shot)
        {
            var join = Berth04Playable.Current.Join;
            var walker = join.Walker;
            // Align inside the door. From here only the normal walker input moves the character controller.
            walker.PlaceAt(new Vector3(0, .05f, -2.25f), 180, -8);
            yield return null;
            join.Evaluate(join.Eye);
            Assert.That(join.EyeInRoom, Is.True);
            try
            {
                walker.ScriptedMove = Vector2.up;
                yield return Until(() => walker.transform.position.z < Berth04Join.DoorZ - .6f, "walk through the door");
                yield return Until(() => walker.transform.position.z < -10.2f, "walk up the stairs to the street");
            }
            finally { walker.ScriptedMove = null; }
            Assert.That(walker.transform.position.y, Is.GreaterThan(1));
            walker.Look(0, 12);
            yield return null;
            join.Evaluate(join.Eye);
            Assert.That(join.EyeInRoom, Is.False);
            Assert.That(join.OutdoorBlend, Is.EqualTo(1).Within(.02f));
            yield return Capture(shot);
        }

        IEnumerator Click(Button button)
        {
            Assert.That(button != null, Is.True, "menu button exists");
            Canvas.ForceUpdateCanvases();
            var rect = (RectTransform)button.transform;
            var canvas = button.GetComponentInParent<Canvas>(true).rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var point = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center));
            var at = new MouseState { position = point };
            InputSystem.QueueStateEvent(mouse, at); yield return null;
            LogClickRaycast(button, camera, point);
            Assert.That(button.isActiveAndEnabled && button.IsInteractable(), Is.True, $"clickable menu action: {button.name}");
            // WithButton mutates its MouseState. Keep the release packet independent of the press.
            var pressed = new MouseState { position = point }.WithButton(MouseButton.Left);
            InputSystem.QueueStateEvent(mouse, pressed);
            yield return null;
            Assert.That(mouse.leftButton.isPressed, Is.True, "virtual mouse received pointer down");
            InputSystem.QueueStateEvent(mouse, new MouseState { position = point });
            yield return null;
            Assert.That(mouse.leftButton.isPressed, Is.False, "virtual mouse received pointer up");
            yield return null;
        }

        void LogClickRaycast(Button button, Camera camera, Vector2 point)
        {
            var rect = (RectTransform)button.transform;
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            var bounds = RectTransformUtility.WorldToScreenPoint(camera, corners[0]);
            var max = bounds;
            foreach (var corner in corners)
            {
                var pixel = RectTransformUtility.WorldToScreenPoint(camera, corner);
                bounds = Vector2.Min(bounds, pixel);
                max = Vector2.Max(max, pixel);
            }

            var events = EventSystem.current;
            var hits = new List<RaycastResult>();
            if (events != null)
                events.RaycastAll(new PointerEventData(events) { position = point, pointerId = mouse.deviceId }, hits);
            var first = hits.Count == 0 ? default : hits[0];
            var handler = first.gameObject == null ? null : ExecuteEvents.GetEventHandler<IPointerClickHandler>(first.gameObject);
            Debug.Log($"[Berth04MenuClick] frame={Time.frameCount} target={ObjectPath(button.gameObject)} " +
                $"clickPx={point:F1} mousePx={mouse.position.ReadValue():F1} boundsPx={bounds:F1}..{max:F1} sizePx={(max - bounds):F1} " +
                $"screen={Screen.width}x{Screen.height} cursor={Cursor.lockState} active={button.isActiveAndEnabled} interactable={button.IsInteractable()} " +
                $"eventSystem={ObjectPath(events == null ? null : events.gameObject)} inputModule={events?.currentInputModule?.GetType().Name} " +
                $"hits={hits.Count} first={ObjectPath(first.gameObject)} clickHandler={ObjectPath(handler)} reachesTarget={handler == button.gameObject}");
        }

        static string ObjectPath(GameObject obj)
        {
            if (obj == null) return "<none>";
            var names = new Stack<string>();
            for (var t = obj.transform; t != null; t = t.parent) names.Push(t.name);
            return obj.scene.name + "/" + string.Join("/", names);
        }

        IEnumerator Capture(string name)
        {
            yield return null; // Let the newly opened interface and the movement rig finish their frame.
            Assert.That(new Vector2Int(Screen.width, Screen.height), Is.EqualTo(CaptureSize), name + " Game View");
            string directory = Environment.GetEnvironmentVariable("EXTERIOR_OUT");
            if (string.IsNullOrWhiteSpace(directory)) directory = Path.Combine(Path.GetTempPath(), "border-repair-street-return");
            yield return gameView.Capture(Path.Combine(directory, name + ".png"));
        }

        static IEnumerator Until(Func<bool> done, string step)
        {
            float deadline = Time.realtimeSinceStartup + 120;
            while (!done() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(done(), Is.True, step);
        }
    }
}
#endif
