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
    public sealed partial class Berth04MenuReturnTests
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
                    scene.name == TwoNightScenes.ClinicMenu || scene.name == TwoNightScenes.Clinic || scene.path == Berth04Playable.EntryScene)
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
            Assert.That(clinic.State.threeNightStory, Is.True);
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator CheckpointMenuShowsDestinationAndOverwriteProgress()
        {
            yield return SceneManager.LoadSceneAsync(TwoNightScenes.ClinicMenu, LoadSceneMode.Single);
            var view = StartMenu.Current.View;
            var original = GameLocalization.Language;
            bool hadPreference = PlayerPrefs.HasKey(GameLocalization.PreferenceKey);
            try
            {
                var cases = new[] {
                    (TwoNightPhase.Night1Ended, new[] { "第二晚", "第二夜", "Night Two" }, new[] { "第一晚已结束", "第一夜 終了", "Night one over" }),
                    (TwoNightPhase.Night2Ended, new[] { "第三晚", "第三夜", "Night Three" }, new[] { "第二晚已打烊", "第二夜 閉店", "Night two closed" }),
                    (TwoNightPhase.Night3Ended, new[] { "查看账本", "帳簿を見る", "View ledger" }, new[] { "第三晚已结账", "第三夜 精算済み", "Night three settled" })
                };
                foreach (var language in new[] { GameLanguage.Chinese, GameLanguage.Japanese, GameLanguage.English })
                {
                    GameLocalization.Select(language);
                    int i = (int)language;
                    foreach (var (phase, destinations, progress) in cases)
                    {
                        view.SetSave(new StartMenuView.Save { kind = StartMenuView.SaveKind.Ok, phase = phase, cash = 764 });
                        var row = view.RectOf(StartMenuView.Row.Continue).GetComponentsInChildren<Text>(true);
                        Assert.IsTrue(row.Any(text => text.text == destinations[i]), destinations[i]);
                        var labels = view.GetComponentsInChildren<Text>(true);
                        Assert.IsTrue(labels.Any(text => text.text == progress[i]), progress[i]);
                        Assert.IsTrue(labels.Any(text => text.text.Contains(progress[i]) && text.text.Contains("764")),
                            "Overwrite confirmation must identify the checkpoint being deleted.");
                    }
                }
            }
            finally
            {
                GameLocalization.Select(original);
                if (!hadPreference) { PlayerPrefs.DeleteKey(GameLocalization.PreferenceKey); PlayerPrefs.Save(); }
            }
        }

        void WriteOriginlessCheckpoint()
        {
            var live = TwoNightRun.Current;
            try
            {
                var legacy = TwoNightRun.NewGame(null);
                Assert.IsTrue(TwoNightRun.SettleCommunicator(legacy, true, "legacy-communicator", null));
                Assert.IsTrue(TwoNightRun.ConfirmLedger(legacy));
                Assert.IsTrue(TwoNightRun.FinishIncident(legacy));
                Assert.IsTrue(TwoNightRun.RegisterUnit07(legacy, new Unit07SafeState {
                    seated = true, clamped = true, powerOff = true, rotorsStopped = true, trayStowed = true, robotUpright = true
                }, out var reason), reason);
                Assert.IsTrue(TwoNightSave.Write(legacy, out reason), reason);
                Assert.AreEqual(ClinicOrigin.Default, TwoNightSave.Read().state.clinicOrigin);
            }
            finally { TwoNightRun.Set(live); }
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator LegacyContinueUsesSharedClinicFromColdAndLiveMenus()
        {
            WriteOriginlessCheckpoint();
            // Start in the live B1 so its SYS menu has a remembered return path.
            RepairPropLauncher.Current.MenuEntry.onClick.Invoke();
            for (int visit = 0; visit < 2; visit++)
            {
                if (visit == 1)
                {
                    TwoNightRun.Clear();
                    yield return SceneManager.LoadSceneAsync(TwoNightScenes.ClinicMenu, LoadSceneMode.Single);
                }
                yield return Until(() => Object.FindFirstObjectByType<TwoNightMenu>() != null, "checkpoint menu");
                var menu = Object.FindFirstObjectByType<TwoNightMenu>();
                Assert.AreEqual(visit == 0, menu.ReturnButton != null);
                yield return Click(menu.ContinueButton);
                yield return Until(() => SceneManager.GetActiveScene().name == TwoNightScenes.Clinic &&
                    Object.FindFirstObjectByType<UnifiedClinicDirector>()?.Initialized == true, "original shared clinic");
                Assert.IsNull(RepairPropLauncher.ReturnScenePath);
                Assert.AreEqual(ClinicOrigin.Default, TwoNightRun.Current.clinicOrigin);
                Assert.AreEqual(TwoNightPhase.Night2Open, TwoNightRun.Current.phase);
                Assert.IsFalse(TwoNightRun.Current.threeNightStory);
            }
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator LiveMenuConfirmedRestartStartsNewB1Story()
        {
            WriteOriginlessCheckpoint();
            var before = clinic.State;
            RepairPropLauncher.Current.MenuEntry.onClick.Invoke();
            yield return Until(() => StartMenu.Current != null && StartMenu.Current.View != null, "live start menu");
            var menu = Object.FindFirstObjectByType<TwoNightMenu>();
            Assert.IsNotNull(menu.ReturnButton);
            yield return Click(menu.NewButton);
            yield return Until(() => menu.ConfirmYes.gameObject.activeInHierarchy, "confirm replacement");
            yield return Click(menu.ConfirmYes);
            yield return Until(() => TwoNightRun.Current != before && Berth04Playable.Current != null &&
                Berth04Playable.Current.Ready && Object.FindFirstObjectByType<UnifiedClinicDirector>() != clinic, "new B1 visit");
            yield return WaitForClinic();
            Assert.IsTrue(clinic.State.threeNightStory);
            Assert.AreEqual(TwoNightPhase.Night1Counter, clinic.State.phase);
            Assert.IsFalse(TwoNightSave.Exists);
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

        [UnityTest, Timeout(600000)]
        public IEnumerator LanguagesSwitchAtMenuAndDuringDisassembly()
        {
            var original = GameLocalization.Language;
            bool hadPreference = PlayerPrefs.HasKey(GameLocalization.PreferenceKey);
            try
            {
                GameLocalization.Select(GameLanguage.Chinese);
                yield return SceneManager.LoadSceneAsync(TwoNightScenes.ClinicMenu, LoadSceneMode.Single);
                var menu = Object.FindFirstObjectByType<TwoNightMenu>();
                yield return Cycle(menu, "startup");
                yield return Click(menu.NewButton.transform.parent.Find("LanguageJapanese").GetComponent<Button>());
                var entry = menu.NewButton.transform.parent.Find("EnterBerthClinic").GetComponent<Button>();
                yield return Click(entry);
                yield return WaitForClinic();
                Assert.That(clinic.Interact(ClinicTradeAction.Receive), Is.True);
                var line = clinic.Counter.DialogueButton.transform.parent.Find("Line").GetComponent<LocalizedText>();
                Assert.That(line.DisplayText, Does.Contain("電源"));
                yield return new WaitForSecondsRealtime(.9f);
                yield return Capture("language-intake-ja");
                GameLocalization.Select(GameLanguage.English);
                Assert.That(line.DisplayText, Does.Contain("static"));
                yield return new WaitForSecondsRealtime(.9f);
                yield return Capture("language-intake-en");
                clinic.Counter.DismissDialogue();
                Assert.That(clinic.PlaceOnBench(), Is.True);
                var bridge = clinic.Station.Inspector.CurrentItem.GetComponent<RepairPropStationBridge>();
                yield return Until(() => bridge.CanInteract, "receiver on bench");
                Execute(bridge, "test.signal");
                Execute(bridge, "test.identity");
                Execute(bridge, "power.off");
                Execute(bridge, "fixture.disconnect");
                Execute(bridge, "remove.RX_CoverScrew_01");
                yield return Capture("language-workbench-en");
                var history = bridge.Flow.History.ToArray();
                var order = clinic.State.ActiveTrade;
                int cash = clinic.State.Cash;
                int stock = ClinicSupplies.Available(clinic.State, "rx-rf");
                yield return Click(RepairPropLauncher.Current.IconButton);
                yield return Click(RepairPropLauncher.Current.MenuEntry);
                yield return Until(() => SceneManager.GetSceneByName(TwoNightScenes.ClinicMenu).isLoaded, "menu over bench");
                menu = Object.FindFirstObjectByType<TwoNightMenu>();
                yield return Cycle(menu, "mid-repair");
                yield return Click(menu.ReturnButton);
                yield return Until(() => !SceneManager.GetSceneByName(TwoNightScenes.ClinicMenu).isLoaded && bridge.CanInteract, "return");
                Assert.That(clinic.State.ActiveTrade, Is.SameAs(order));
                Assert.That(bridge.Flow.History, Is.EqualTo(history));
                Assert.That(clinic.State.Cash, Is.EqualTo(cash));
                Assert.That(ClinicSupplies.Available(clinic.State, "rx-rf"), Is.EqualTo(stock));
                Execute(bridge, "remove.RX_CoverScrew_02");
            }
            finally
            {
                GameLocalization.Select(original);
                if (!hadPreference) { PlayerPrefs.DeleteKey(GameLocalization.PreferenceKey); PlayerPrefs.Save(); }
            }

            IEnumerator Cycle(TwoNightMenu menu, string location)
            {
                foreach (var choice in new[] { (GameLanguage.Japanese, "ニューゲーム", "ja"),
                    (GameLanguage.English, "New Game", "en"), (GameLanguage.Chinese, "开始新游戏", "zh") })
                {
                    var button = menu.NewButton.transform.parent.Find("Language" + choice.Item1).GetComponent<Button>();
                    yield return Click(button);
                    var label = menu.NewButton.GetComponentInChildren<LocalizedText>();
                    Assert.That(label.text, Is.EqualTo("开始新游戏"));
                    Assert.That(label.DisplayText, Is.EqualTo(choice.Item2));
                    Assert.That(PlayerPrefs.GetString(GameLocalization.PreferenceKey), Is.EqualTo(choice.Item3));
                    yield return new WaitForSecondsRealtime(2.2f);
                    yield return Capture("language-" + location + "-" + choice.Item3);
                }
            }
        }

        static void Execute(RepairPropStationBridge bridge, string id)
        {
            var command = bridge.Flow.Definition.FindCommand(id);
            bridge.Station.SelectTool(command.tool);
            Assert.That(bridge.SelectTarget(command.target), Is.True);
            Assert.That(bridge.ExecuteSelected(id), Is.True, bridge.Flow.LastFeedback);
        }

        [UnityTest, Category("BerthStoryLive"), Timeout(600000)]
        public IEnumerator NewStory_DepotCheckpointOpensCartridgeShift() => OpenDepotCartridgeShift(captureDepot: false);

        IEnumerator OpenDepotCartridgeShift(bool captureDepot)
        {
            // Exercise the real menu, depot button and reload. Seed night one's completed
            // cases through the transaction API so this test stays scoped to cross-night routing.
            yield return SceneManager.LoadSceneAsync(TwoNightScenes.ClinicMenu, LoadSceneMode.Single);
            var menu = Object.FindFirstObjectByType<TwoNightMenu>();
            yield return Click(menu.NewButton);
            yield return WaitForClinic();
            var state = clinic.State;
            Assert.IsTrue(state.threeNightStory);
            var cases = clinic.Station.Session.Shift.cases;
            Assert.AreEqual(3, cases.Count);
            Assert.IsFalse(cases.Any(c => c.caseId.EndsWith("cartridge")));
            for (int i = 0; i < cases.Count; i++)
            {
                var data = cases[i];
                Assert.IsTrue(TwoNightRun.ReceiveCustomer(state, data.caseId, i, data.estimatedRepairCost, 0));
                var sku = ClinicSupplies.RequiredSku(data.caseId);
                Assert.IsTrue(ClinicSupplies.Purchase(state, new Dictionary<string, int> { { sku, 1 } },
                    Guid.NewGuid().ToString("N"), out var why), why);
                Assert.IsTrue(ClinicSupplies.Reserve(state, data.caseId, sku, out why), why);
                Assert.IsTrue(TwoNightRun.CompleteCustomerRepair(state, true, data.caseId));
                Assert.IsTrue(TwoNightRun.DeliverCustomer(state, data.caseId));
            }
            Assert.IsTrue(TwoNightRun.ConfirmLedger(state));
            Assert.IsTrue(TwoNightRun.FinishIncident(state));
            Assert.IsTrue(TwoNightRun.RegisterUnit07(state, new Unit07SafeState {
                seated = true, clamped = true, powerOff = true, rotorsStopped = true, trayStowed = true, robotUpright = true
            }, out var reason), reason);
            state.Phone.flags.Add("told-haruka");
            state.Phone.completed.Add("patrol-receiver");
            Assert.IsTrue(TwoNightSave.Write(state, out reason), reason);
            yield return ContinueFromDisk();
            Assert.AreEqual(TwoNightPhase.Night2Open, clinic.State.phase);
            Assert.IsTrue(ClinicCallRuntime.HasFlag("told-haruka"));
            var depot = Object.FindObjectsByType<Button>(FindObjectsSortMode.None).Single(b => b.name == "DepotRepair");
            var previousLanguage = GameLocalization.Language;
            bool hadPreference = PlayerPrefs.HasKey(GameLocalization.PreferenceKey);
            try
            {
                GameLocalization.Select(GameLanguage.Japanese);
                StringAssert.Contains("メーカー", depot.GetComponentInChildren<LocalizedText>().DisplayText);
                if (captureDepot) yield return Capture("night2-depot-ja");
                yield return Click(depot);
            }
            finally
            {
                GameLocalization.Select(previousLanguage);
                if (!hadPreference) { PlayerPrefs.DeleteKey(GameLocalization.PreferenceKey); PlayerPrefs.Save(); }
            }
            Assert.AreEqual(TwoNightPhase.Night2Ended, TwoNightSave.Read().state.phase);
            yield return ContinueFromDisk();
            Assert.AreEqual(TwoNightPhase.Night3Open, clinic.State.phase);
            Assert.IsFalse(clinic.State.privateRepair);
            Assert.IsFalse(Berth04Opening.Active);
            Assert.AreEqual(1, clinic.Station.Session.Shift.cases.Count);
            StringAssert.EndsWith("cartridge", clinic.Station.Session.CurrentCase.caseId);
            Assert.IsTrue(clinic.HasPendingCase);

            IEnumerator ContinueFromDisk()
            {
                yield return SceneManager.LoadSceneAsync(TwoNightScenes.ClinicMenu, LoadSceneMode.Single);
                TwoNightRun.Clear();
                var checkpointMenu = Object.FindFirstObjectByType<TwoNightMenu>();
                yield return Click(checkpointMenu.ContinueButton);
                yield return WaitForClinic();
            }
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
            Berth04Playable.StartTutorial = true;
            yield return Click(menu.ContinueButton);
            yield return WaitForClinic();
            Assert.IsFalse(Berth04Opening.Active);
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

        [UnityTest, Timeout(240000)]
        public IEnumerator OpticBootFreshMenuReplaysInJapaneseAndEnglish()
        {
            var original = GameLocalization.Language;
            bool hadPreference = PlayerPrefs.HasKey(GameLocalization.PreferenceKey);
            try
            {
                foreach (var language in new[]{GameLanguage.Japanese,GameLanguage.English})
                {
                    Berth04Playable.StartTutorial = true;
                    GameLocalization.Select(language);
                    yield return SceneManager.LoadSceneAsync(TwoNightScenes.ClinicMenu, LoadSceneMode.Single);
                    var menu = Object.FindFirstObjectByType<TwoNightMenu>();
                    yield return Click(menu.NewButton);
                    yield return WaitForClinic();
                    var optic = OpticBoot.Current;
                    Assert.IsNotNull(optic);
                    Assert.AreEqual(1,Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Count(c => c.name=="Optic boot"));
                    using (var timer = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Internal, "Main Thread"))
                    {
                        var times = new List<string>();
                        bool photo = false;
                        while (optic)
                        {
                            if (optic.Playing && optic.Clock < OpticBootView.Reveal)
                                Assert.IsTrue(optic.Covering, "boot canvas visible at " + optic.Clock);
                            if (timer.Valid) times.Add($"{optic.Clock:F3}\t{timer.LastValue}");
                            if (!photo && optic.Clock >= 5.44f)
                            {
                                photo = true;
                                yield return Capture("optic-selftest-" + language);
                            }
                            yield return null;
                        }
                        var dir = Environment.GetEnvironmentVariable("EXTERIOR_OUT");
                        if (!string.IsNullOrEmpty(dir)) File.WriteAllLines(Path.Combine(dir,"main-thread-"+language+".tsv"),times);
                    }
                    if (language == GameLanguage.English)
                    {
                        var lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None)
                            .Where(l => l.name is "Aged sodium street lamp" or "Street fill" or "Reflected window light")
                            .ToDictionary(l => l,l => l.intensity);
                        var animated = Object.FindFirstObjectByType<DistrictMotion>().lamps
                            .Where(l => l.light && lights.ContainsKey(l.light)).ToDictionary(l => l,l => l.intensity);
                        Assert.Greater(lights.Count,0);
                        float savedSpeed = Time.timeScale;
                        try
                        {
                            Time.timeScale = 0;
                            yield return Capture("street-light-current");
                            foreach (var pair in lights) pair.Key.intensity = pair.Value / .72f;
                            foreach (var pair in animated) pair.Key.intensity = pair.Value / .72f;
                            yield return Capture("street-light-before");
                        }
                        finally
                        {
                            foreach (var pair in lights) if (pair.Key) pair.Key.intensity = pair.Value;
                            foreach (var pair in animated) pair.Key.intensity = pair.Value;
                            Time.timeScale = savedSpeed;
                        }
                    }


                    Assert.IsTrue( !Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include,FindObjectsSortMode.None).Any(c => c.name=="Optic boot"));
                }
            }
            finally
            {
                GameLocalization.Select(original);
                if (!hadPreference) { PlayerPrefs.DeleteKey(GameLocalization.PreferenceKey); PlayerPrefs.Save(); }
            }
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator SnowOpeningFromNewGame() => OpenFromMenu(false);

        [UnityTest, Timeout(240000)]
        public IEnumerator SnowOpeningFromClinicEntry() => OpenFromMenu(true);

        IEnumerator OpenFromMenu(bool alternate)
        {
            Berth04Playable.StartTutorial = true;
            yield return SceneManager.LoadSceneAsync(TwoNightScenes.ClinicMenu, LoadSceneMode.Single);
            var menu = Object.FindFirstObjectByType<TwoNightMenu>();
            yield return Click(alternate ? menu.NewButton.transform.parent.Find("EnterBerthClinic").GetComponent<Button>() : menu.NewButton);
            yield return WaitForClinic();
            var opening = Berth04Playable.Current.GetComponent<Berth04Opening>();
            var walker = Berth04Playable.Current.Join.Walker;
            Assert.AreEqual(Berth04Opening.Beat.Black, opening.Stage);
            var optic = OpticBoot.Current;
            Assert.IsNotNull(optic, "OpticBoot mounted during Black");

            yield return Until(() => optic.Playing, "boot clock has started");
            Assert.IsTrue(optic.Covering, "boot canvas covers the opening during Black");
            var bootRequest = walker.CursorRequests.Single(request => ReferenceEquals(request.Target,optic));
            var unrelatedRequests = walker.CursorRequests.Where(r => !ReferenceEquals(r.Target,optic)).ToArray();
            Assert.IsNull(ClinicNpcRuntime.Current.Customer);
            Assert.IsFalse(clinic.Interact(ClinicTradeAction.Receive));
            yield return Capture("opening-01-black");
            yield return Until(() => opening.Stage == Berth04Opening.Beat.Street, "visor restored");
            Assert.GreaterOrEqual(optic.Clock, OpticBootView.Reveal - .6f, "no early reveal");
            Debug.Log($"[OpticQA] Street clock={optic.Clock:F3}");
            yield return Capture("opening-02-snow");
            yield return Until(() => optic && optic.WorldFrames > 0,"optic world pass on the eye");
            yield return Until(() => !optic || optic.Clock >= OpticBootView.Clear, "clear street view");
            yield return Capture("opening-02-clear");
            yield return Until(() => !optic || optic.Clock >= 10.95f, "flyover on restored vision");
            yield return Capture("opening-02b-flyover");
            Assert.That(walker.transform.position.x,Is.EqualTo(15.75f).Within(.35f),"closer east-side spawn");
            Assert.That(Mathf.DeltaAngle(walker.Yaw,284f),Is.EqualTo(0).Within(1),"westward heading");
            var motion = Object.FindFirstObjectByType<DistrictMotion>();
            var patrol = motion.flyers.First(f => f.body && f.body.name == "Craft - NSP patrol skimmer");
            var beforePass = patrol.body.position;
            yield return new WaitForSeconds(.25f);
            Assert.Less(patrol.body.position.x,beforePass.x,"ship travels west towards B1");
            yield return Until(() => OpticBoot.Current == null,"boot component released after End");
            yield return null;
            Assert.IsFalse(Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include,FindObjectsSortMode.None)
                .Any(c => c.name == "Optic boot"),"no leftover boot canvas");
            Assert.IsFalse(walker.CursorRequests.Contains(bootRequest),"boot cursor request released");
            Assert.IsFalse(walker.CursorRequests.Any(r => !unrelatedRequests.Contains(r)), "no extra cursor requests");
            if (alternate)
            {
                var state = clinic.State;
                var feet = walker.transform.position;
                yield return Click(RepairPropLauncher.Current.IconButton);
                yield return Click(RepairPropLauncher.Current.MenuEntry);
                yield return Until(() => SceneManager.GetSceneByName(TwoNightScenes.ClinicMenu).isLoaded,"menu during opening");
                yield return Click(Object.FindFirstObjectByType<TwoNightMenu>().ReturnButton);
                yield return Until(() => !SceneManager.GetSceneByName(TwoNightScenes.ClinicMenu).isLoaded,"back to the snowy street");
                Assert.AreSame(state,clinic.State);
                Assert.AreEqual(Berth04Opening.Beat.Street,opening.Stage);
                Assert.Less(Vector3.Distance(feet,walker.transform.position),.15f);
                Assert.IsNull(ClinicNpcRuntime.Current.Customer);
            }
            yield return Turn(270f,2f,.65f);
            walker.ScriptedMove = Vector2.up;
            yield return Until(() => walker.transform.position.x <= .06f,"walk west along the snowy street to the B1 stairhead");
            walker.ScriptedMove = null;
            yield return Capture("opening-02c-street");
            yield return Turn(0,11f,.82f);
            try
            {
                walker.ScriptedMove = Vector2.up;
                yield return Until(() => walker.transform.position.z > -4.1f, "walk down snowy steps");
                yield return new WaitForSeconds(.65f);
                Assert.Less(walker.transform.position.z,Berth04Join.DoorZ,"closed leaf stops walker");
                walker.ScriptedMove = Vector2.down;
                yield return new WaitForSeconds(.59f);
                walker.ScriptedMove = null;
                walker.LookAt(opening.Door.position + new Vector3(0,1.34f,-.05f));
                yield return Capture("opening-03-door");
                yield return PressWorld();
                Assert.AreEqual(Berth04Opening.Beat.Pulling,opening.Stage,HitInfo());
                yield return Until(() => opening.Stage == Berth04Opening.Beat.DarkRoom,"slide open");
                walker.Look(0,4f);
                walker.ScriptedMove = Vector2.up;
                yield return Until(() => walker.transform.position.z > -2.68f, "walk through doorway");
                walker.ScriptedMove = null;
                walker.LookAt(opening.OpenButton.position);
                yield return PressWorld();
                Assert.AreEqual(Berth04Opening.Beat.DarkRoom, opening.Stage, "shop stays closed with lights off");
                walker.Look(0,3);
                yield return Capture("opening-04-room-dark");
                walker.LookAt(opening.Switch.position);
                yield return Capture("opening-05-switch");
                yield return PressWorld();
                Assert.AreEqual(Berth04Opening.Beat.LitRoom, opening.Stage, HitInfo());
                walker.Look(0,3);
                yield return Capture("opening-06-room-lit");
                Assert.IsNull(ClinicNpcRuntime.Current.Customer);
                Assert.IsFalse(clinic.Interact(ClinicTradeAction.Receive));
                walker.LookAt(opening.Sign.position);
                yield return PressWorld();
                Assert.AreEqual(Berth04Opening.Beat.LitRoom, opening.Stage, "the sign only displays shop status");
                Assert.IsNull(ClinicNpcRuntime.Current.Customer);
                walker.LookAt(opening.OpenButton.position);
                yield return Capture("opening-07-open-button");
                yield return PressWorld();
                Assert.AreEqual(Berth04Opening.Beat.Arrival, opening.Stage, HitInfo());
                yield return Until(() => ClinicNpcRuntime.Current.Customer != null,"first customer entered");
                var customer = ClinicNpcRuntime.Current.Customer;
                Assert.Less(customer.transform.position.z,Berth04Join.DoorZ,"customer starts outside");
                Assert.IsFalse(clinic.Interact(ClinicTradeAction.Receive), "wait for customer to reach counter");
                walker.LookAt(customer.transform.position + Vector3.up * 1.3f);
                yield return Capture("opening-08-arrival");
                yield return Until(() => opening.Stage == Berth04Opening.Beat.Finished, "customer reached counter");
                Assert.IsFalse(customer.Walking);
                Assert.AreSame(customer,ClinicNpcRuntime.Current.Customer);
                Assert.IsTrue(clinic.Interact(ClinicTradeAction.Receive),clinic.LastMessage);
                yield return Capture("opening-09-intake");
                Assert.IsNotNull(clinic.State.ActiveTrade);
            }
            finally { walker.ScriptedMove = null; }

            IEnumerator Turn(float yaw,float pitch,float duration)
            {
                float y=walker.Yaw, p=walker.Pitch;
                for (float t=0;t<duration;t+=Time.deltaTime){float a=Mathf.SmoothStep(0,1,t/duration);walker.Look(Mathf.LerpAngle(y,yaw,a),Mathf.Lerp(p,pitch,a));yield return null;}
                walker.Look(yaw,pitch);
            }
            string HitInfo()
            {
                var eye = Berth04Playable.Current.Join.Eye.transform;
                Physics.Raycast(eye.position,eye.forward,out var hit,3,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                var hits = Physics.RaycastAll(eye.position,eye.forward,3,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                return $"feet={walker.transform.position} aiming={walker.Aiming} released={walker.CursorReleased} hit={hit.collider} at {hit.distance} all={string.Join(" / ", hits.Select(h => h.collider.name + "@" + h.distance))}";
            }
            IEnumerator PressWorld()
            {
                yield return null;
                var point = new Vector2(Screen.width*.5f, Screen.height*.5f);
                InputSystem.QueueStateEvent(mouse,new MouseState {position=point}.WithButton(MouseButton.Left));
                yield return null;
                InputSystem.QueueStateEvent(mouse,new MouseState {position=point});
                yield return null;
            }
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
            if (name.StartsWith("language-") && GameLocalization.Language == GameLanguage.English)
            {
                Directory.CreateDirectory(directory);
                var labels = Object.FindObjectsByType<LocalizedText>(FindObjectsSortMode.None)
                    .Where(label => label.isActiveAndEnabled && !string.IsNullOrWhiteSpace(label.text))
                    .Select(label => label.name + "\t" + label.text.Replace("\n", " ") + "\t" + label.DisplayText.Replace("\n", " "));
                File.WriteAllLines(Path.Combine(directory, name + "-labels.tsv"), labels);
            }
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
