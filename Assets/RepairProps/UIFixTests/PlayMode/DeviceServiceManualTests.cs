#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BorderRepair.Core;
using BorderRepair.TwoNight;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using BorderRepair.FirstOrder;

namespace BorderRepair.RepairProps.UI.Tests
{
    public sealed class DeviceServiceManualTests
    {
        readonly ReceiverServiceManualTests scene = new ReceiverServiceManualTests();
        UnifiedClinicDirector Clinic => scene.Clinic;
        RepairPropStationBridge bridge;
        RepairPropFlow Flow => bridge.Flow;
        string code, folder;
        ManualTestPhonePlayer phone;
        int readerCall;
        bool expectReader;
        float placedAt;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            MoritaArrival.Enabled = false;   // the orders follow each other at once
            yield return scene.SetUp();
            phone = Clinic.gameObject.AddComponent<ManualTestPhonePlayer>();
            expectReader = false;
            RepairPropWorkspaceLayout.AutoHide = false;
            RepairPropWorkspaceLayout.Compact = false;
            var delay = new SerializedObject(scene.Manual);
            Assert.That(delay.FindProperty("helpDelay").floatValue, Is.EqualTo(45f));
        }

        void ShortenSubsequentReminders()
        {
            var settings = new SerializedObject(scene.Manual);
            settings.FindProperty("helpDelay").floatValue = 5f;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            MoritaArrival.Enabled = true;
            yield return scene.TearDown();
        }

        [UnityTest, Timeout(360000)]
        public IEnumerator Cartridge_ReadOnlyVerificationAndHandoff() => Exercise(RepairPropKind.Cartridge, "MC", "Mc");

        [UnityTest, Timeout(360000)]
        public IEnumerator Power_NoLoadAndStandardLoadHandoff() => Exercise(RepairPropKind.Power, "PS", "Ps");

        [UnityTest, Timeout(420000)]
        public IEnumerator Omamori_IdentityAndThreeConsecutiveWakeChecks() => Exercise(RepairPropKind.Omamori, "OM", "Om");

        IEnumerator Exercise(RepairPropKind target, string deviceCode, string resourcePrefix)
        {
            code = deviceCode;
            folder = resourcePrefix + "ServiceManual/";
            if (target != RepairPropKind.Cartridge) ShortenSubsequentReminders();
            // Use the authored customer queue, including the real transactions for preceding customers.
            foreach (var order in Clinic.Station.Session.Shift.cases)
            {
                var kind = order.itemPrefab.GetComponent<RepairPropFlow>().Definition.kind;
                if (kind == target)
                {
                    yield return OpenWalkingPaper(1);
                    yield return Capture("01-desk-reader");
                    yield return Click("RX_Next");
                    AssertPage(2);
                    yield return Click("RX_Close");
                }
                yield return Receive(kind);
                if (kind == target)
                {
                    if (target == RepairPropKind.Cartridge)
                    {
                        bool sampledBefore = false;
                        yield return Until(() =>
                        {
                            bool visible = NoteVisible();
                            float elapsed = Time.realtimeSinceStartup - placedAt;
                            if (elapsed < 44.8f)
                            {
                                Assert.That(visible, Is.False, $"MC reminder fired at {elapsed:F2}s");
                                sampledBefore |= elapsed > 40;
                            }
                            return visible;
                        }, "MC production 45-second reminder", 100f);
                        Assert.That(sampledBefore, Is.True, "observed the eligible bench before the production threshold");
                        ShortenSubsequentReminders();
                    }
                    yield return ExerciseReader();
                }
                yield return RepairAndDeliver(kind == target);
                if (kind == target) yield break;
            }
            Assert.Fail(target + " missing from B1 customer queue");
        }

        IEnumerator Receive(RepairPropKind expected)
        {
            Assert.That(Clinic.Interact(ClinicTradeAction.Receive), Is.True, Clinic.LastMessage);
            var mounted = Clinic.Station.Inspector.CurrentItem;
            bridge = mounted.GetComponent<RepairPropStationBridge>();
            yield return Until(() => bridge.Flow.Session == Clinic.Station.Session && bridge.ContextPanel != null, "mounted item bound");
            Assert.That(Flow.Definition.kind, Is.EqualTo(expected));
            Assert.That(Flow.Definition.repairCase, Is.SameAs(Clinic.Station.Session.CurrentCase));
            Assert.That(Clinic.Carrying, Is.True);
            Assert.That(Flow.Session.Stage, Is.EqualTo(RepairStage.Intake));
            yield return Until(() => !Clinic.Counter.DialogueVisible, "intake dialogue acknowledged");
            placedAt = Time.realtimeSinceStartup;
            Assert.That(Clinic.PlaceOnBench(), Is.True);
            yield return Until(() => bridge.CanInteract, expected + " on bench");
            Assert.That(Clinic.Station.Inspector.CurrentItem, Is.SameAs(mounted));
            string sku = RepairPropSupplyPolicy.SkuFor(expected);
            if (ClinicSupplies.Available(Clinic.State, sku) == 0)
                Assert.That(ClinicSupplies.Purchase(Clinic.State, new Dictionary<string, int> { { sku, 1 } },
                    Guid.NewGuid().ToString("N"), out string reason), Is.True, reason);
        }

        IEnumerator OpenWalkingPaper(int expectedPage)
        {
            yield return AimAndOpenPaper();
            AssertPage(expectedPage);
        }

        IEnumerator AimAndOpenPaper()
        {
            yield return Quiet();
            var prop = scene.Manual.DeskProp;
            var walker = Berth04Playable.Current.Join.Walker;
            var paper = prop.GetComponentsInChildren<Collider>().Single(c => c.enabled).bounds.center;
            var approach = paper - prop.transform.forward * .53f;
            approach.y = Clinic.BenchStandPoint.y;
            walker.PlaceAt(approach, 0);
            yield return null;
            if (walker.CursorReleased)
            {
                var relock = new Vector2(Screen.width * .5f, Screen.height * .5f);
                Assert.That(FirstOrderInput.IsOverUI(relock), Is.False, "walking cursor relock over world");
                yield return scene.ClickAt(relock);
            }
            yield return Until(() =>
            {
                // The controller can settle vertically after PlaceAt. Aim from the actual eye.
                walker.LookAt(paper);
                return Clinic.CanAimAtWorkSurface && PaperHit(out _) && GameObject.Find("RX_DeskHint") != null &&
                    Label("RX_DeskHint").text.Contains(code);
            }, code + " walking desk target");
            var deskPrint = Asset("DeskPrint");
            Assert.That(prop.GetComponentsInChildren<Renderer>().Any(r => r.sharedMaterial.HasProperty("_BaseMap") &&
                r.sharedMaterial.GetTexture("_BaseMap") == deskPrint), Is.True, code + " printed on the physical clipboard");
            int before = phone.Calls;
            yield return scene.ClickAt(new Vector2(Screen.width, Screen.height) * .5f);
            yield return Quiet();
            if (!scene.Manual.ReaderOpen && before != phone.Calls)
            {
                yield return AimAndOpenPaper();
                yield break;
            }
            Assert.That(scene.Manual.ReaderOpen, Is.True, "crosshair click on clipboard / " + State());
            expectReader = true;
            readerCall = phone.Calls;
        }

        IEnumerator ExerciseReader()
        {
            yield return Until(() => GameObject.Find("RX_VisorManual") != null, code + " visor button");
            var activeTool = Clinic.Station.ActiveTool;
            int history = Flow.History.Count;
            Assert.That(Label("RX_VisorManual").text, Does.Contain(code));
            yield return Click("RX_VisorManual");
            AssertPage(2);
            yield return Click("RX_Previous");
            AssertPage(1);
            yield return Click("RX_Page3");
            AssertPage(3);
            yield return Click("RX_Page2");
            var sheet = Node<RawImage>("RX_PageImage");
            float fit = sheet.rectTransform.rect.width;
            yield return Click("RX_ZoomIn");
            Assert.That(sheet.rectTransform.rect.width, Is.GreaterThan(fit * 1.25f));
            yield return Click("RX_ZoomOut");
            Assert.That(sheet.rectTransform.rect.width, Is.EqualTo(fit).Within(1f));
            yield return Click("RX_Close");
            yield return WaitForNote();
            yield return Click("RX_VisorManual");
            AssertNote("02");
            string inspection = code == "MC" ? "只读" : code == "PS" ? "空载" : "身份";
            Assert.That(Label("RX_ManualMarginNote").text, Does.Contain(inspection));
            yield return Capture("02-visor-hint");
            for (int point = 1; point <= 3; point++)
            {
                if (!scene.Manual.ReaderOpen) yield return Click("RX_VisorManual");
                yield return Click("RX_PinP" + point);
                yield return Until(() => scene.Manual.PointPinned && !scene.Manual.ReaderOpen, code + " live reference card " + point);
                Assert.That(Node<RectTransform>("RX_PinnedPoint").GetComponentInChildren<RawImage>().texture,
                    Is.SameAs(Asset("Point" + point)));
            }
            AssertPinVisible();
            yield return Capture("03-bench-pin");
            scene.GameView.Set(1024, 768);
            yield return Until(() => Screen.width == 1024 && Screen.height == 768 && scene.Manual.PointPinned &&
                VisibleButton("RX_Unpin"), "narrow Game View with the original pin");
            AssertPinVisible();
            yield return Capture("04-bench-pin-narrow");
            yield return Click("RX_Unpin");
            Assert.That(scene.Manual.PointPinned, Is.False);
            yield return Click("RX_VisorManual");
            AssertPage(2);
            AssertNote("02");
            yield return Capture("05-visor-hint-narrow");
            yield return Click("RX_Close");
            Assert.That(Clinic.Station.ActiveTool, Is.EqualTo(activeTool));
            Assert.That(Flow.History.Count, Is.EqualTo(history));
            scene.GameView.Set(1280, 720);
            yield return Until(() => Screen.width == 1280 && Screen.height == 720, "normal Game View");
        }

        IEnumerator RepairAndDeliver(bool checkManual)
        {
            var flow = Flow;
            var mounted = Clinic.Station.Inspector.CurrentItem;
            var trade = Clinic.State.ActiveTrade;
            var record = flow.Session.CurrentRecord;
            bool initial = true, reassemblySeen = false, retestSeen = false;
            for (int steps = 0; !flow.Completed; steps++)
            {
                Assert.That(steps, Is.LessThan(120), flow.LastFeedback);
                var command = RepairPropWorkflowStatus.NextCommand(flow);
                Assert.That(command, Is.Not.Null, RepairPropWorkflowStatus.NextStep(flow));
                if (checkManual && !reassemblySeen && RepairPropWorkflowStatus.Phase(flow) == RepairPropPhase.Reassembly)
                {
                    yield return WaitForNote();
                    yield return Click("RX_VisorManual");
                    AssertNote("01");
                    string assembly = code == "MC" ? "跳线" : code == "PS" ? "托盘" : "排线";
                    Assert.That(Label("RX_ManualMarginNote").text, Does.Contain(assembly));
                    yield return Click("RX_Page1");
                    AssertPage(1);
                    yield return Capture("reassembly");
                    yield return Click("RX_Close");
                    reassemblySeen = true;
                }
                bool retest = flow.RepairAttempted && command.kind == PropCommandKind.Test;
                bool checkRetest = checkManual && retest && (!retestSeen || command.id == "test.wake");
                int wakeCount = flow.GetState("count.wake");
                if (checkRetest)
                {
                    yield return WaitForNote();
                    yield return Click("RX_VisorManual");
                    AssertNote("03");
                    if (!retestSeen)
                    {
                        yield return Click("RX_Page3");
                        AssertPage(3);
                        yield return Capture("06-retest");
                    }
                    yield return Click("RX_Close");
                }
                if (command.id == "complete" && checkManual)
                {
                    yield return WaitForNote();
                    yield return Click("RX_VisorManual");
                    AssertNote("03");
                    string handoff = Label("RX_ManualMarginNote").text;
                    Assert.That(handoff.IndexOf("确认交付", StringComparison.Ordinal), Is.GreaterThanOrEqualTo(0));
                    Assert.That(handoff.IndexOf("柜台", StringComparison.Ordinal), Is.GreaterThan(handoff.IndexOf("确认交付", StringComparison.Ordinal)));
                    yield return Click("RX_Close");
                    Assert.That(reassemblySeen && retestSeen && flow.IsAssembled, Is.True, "assembled unit reached retest");
                    CollectionAssert.IsSubsetOf(new[] { "cover.remove", "module.remove.old", "module.install.new", "cover.install" }, flow.History);
                    string[] tests = code == "MC" ? new[] { "read" } : code == "PS" ? new[] { "no_load", "load" } : new[] { "identity", "wake" };
                    foreach (string test in tests)
                        Assert.That(flow.GetState("pass." + test), Is.EqualTo(1), code + " passed " + test);
                    if (code == "OM") Assert.That(wakeCount, Is.EqualTo(3));
                }
                Assert.That(bridge.SelectTarget(command.target), Is.True, command.target);
                Assert.That(bridge.ExecuteFromPanel(command.id), Is.True, command.id + " / " + flow.LastFeedback);
                if (retest && command.id == "test.wake")
                    Assert.That(flow.GetState("count.wake"), Is.EqualTo(wakeCount + 1));
                retestSeen |= retest;
                yield return null;
                if (checkManual && (initial || checkRetest))
                    Assert.That(Label("RX_VisorManual").text, Does.Not.Contain("提示"), command.id + " must reset the reminder");
                initial = false;
            }
            yield return Until(() => Clinic.TradeState == ClinicTradeState.ReadyForDelivery && !Clinic.ConsoleOpen, "ready for handoff");
            Assert.That(record.DecisionCorrect && record.IsFinished, Is.True, "repair decision recorded for this order");
            Assert.That(record.Case, Is.SameAs(flow.Definition.repairCase));
            Assert.That(trade.caseId, Is.EqualTo(flow.Definition.repairCase.caseId));
            Assert.That(Clinic.Interact(ClinicTradeAction.Deliver), Is.True, Clinic.LastMessage);
            Assert.That(trade.state, Is.EqualTo(ClinicTradeState.Delivered));
            Assert.That(Clinic.State.transactions.Count(t => t.id == trade.IncomeId && t.amount == trade.income), Is.EqualTo(1), "posted repair income");
            Assert.That(Clinic.State.transactions.Count(t => t.id == trade.PartsId && t.amount == -trade.partsCost), Is.EqualTo(1), "posted parts receipt");
            yield return Until(() => mounted == null && !scene.Manual.PointPinned && !scene.Manual.ReaderOpen, "delivered item and its UI released");
            if (checkManual) yield return Capture("07-handoff");
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator SwitchingOrdersRestoresBookmarkAndClearsExpiredReminderAndPin()
        {
            // There is one order per device. Restart only the isolated trade/session to revisit A in the same reader.
            string freshTrade = JsonUtility.ToJson(Clinic.State);
            ShortenSubsequentReminders();
            code = "RX"; folder = "RxServiceManual/";
            var walker = Berth04Playable.Current.Join.Walker;
            int initialRequests = walker.CursorRequests.Count;
            yield return OpenWalkingPaper(1);
            yield return Click("RX_Page3");
            Assert.That(walker.CursorRequests.Count, Is.EqualTo(initialRequests + 1));
            scene.Manual.enabled = false;
            expectReader = false;
            Assert.That(scene.Manual.ReaderOpen || scene.Manual.PointPinned, Is.False);
            Assert.That(walker.CursorRequests.Count, Is.EqualTo(initialRequests), "disabling walking reader releases only its own cursor claim");
            scene.Manual.enabled = true;
            yield return OpenWalkingPaper(3);
            yield return Click("RX_Close");
            yield return Receive(RepairPropKind.Receiver);
            yield return RepairAndDeliver(false);
            code = "MC"; folder = "McServiceManual/";
            yield return OpenWalkingPaper(1);
            yield return Click("RX_Next");
            yield return Click("RX_Close");
            yield return Receive(RepairPropKind.Cartridge);
            yield return WaitForNote();
            yield return Click("RX_VisorManual");
            AssertPage(2);
            AssertNote("02");
            yield return Click("RX_PinP1");
            Assert.That(scene.Manual.PointPinned, Is.True);
            var reader = scene.Manual;
            Clinic.ShowRoom();
            JsonUtility.FromJsonOverwrite(freshTrade, Clinic.State);
            Clinic.Station.Session.Restart();
            code = "RX"; folder = "RxServiceManual/";
            yield return OpenWalkingPaper(3);
            Assert.That(RepairBenchV2Runtime.Current.Manual, Is.SameAs(reader));
            yield return Click("RX_Close");
            yield return Receive(RepairPropKind.Receiver);
            Assert.That(scene.Manual.PointPinned, Is.False);
            yield return Click("RX_VisorManual");
            AssertPage(3);
            Assert.That(GameObject.Find("RX_ManualMarginNote"), Is.Null, "new workbench must start a fresh stall interval");
            yield return Click("RX_Close");
            yield return RepairAndDeliver(false);
            code = "MC"; folder = "McServiceManual/";
            yield return OpenWalkingPaper(2);
        }

        IEnumerator WaitForNote()
        {
            yield return Until(NoteVisible,
                code + " stalled reminder / " + RepairPropWorkflowStatus.Phase(Flow));
            Assert.That(scene.Manual.ReaderOpen, Is.False, "reminder must leave workbench input available");
        }

        static bool NoteVisible() => VisibleButton("RX_VisorManual") && Label("RX_VisorManual").text.Contains("提示");

        static bool VisibleButton(string name)
        {
            var button = GameObject.Find(name)?.GetComponent<Button>();
            return button != null && button.isActiveAndEnabled && button.IsInteractable() &&
                button.targetGraphic.canvas != null && button.targetGraphic.canvas.isActiveAndEnabled;
        }

        bool PaperHit(out RaycastHit hit)
        {
            var ray = Clinic.RoomCamera.ViewportPointToRay(new Vector3(.5f, .5f));
            return Physics.Raycast(ray, out hit, Clinic.WalkingReach, ~0, QueryTriggerInteraction.Ignore) &&
                hit.transform.GetComponentInParent<RepairBenchProp>() == scene.Manual.DeskProp;
        }

        string State()
        {
            var walker = Berth04Playable.Current.Join.Walker;
            var cam = Clinic.RoomCamera;
            var paper = scene.Manual.DeskProp;
            bool onPaper = PaperHit(out var hit);
            string name = hit.collider != null ? hit.collider.name + "@" + hit.distance.ToString("F3") : "miss";
            string claims = string.Join(",", walker.CursorRequests.Where(r => r != null && r()).Select(r => r.Method.Name));
            var call = ClinicCallRuntime.Current;
            return $"expected={code} case={Clinic.Station.Session.CurrentCase?.caseId} trade={Clinic.TradeState} " +
                $"pending={Clinic.HasPendingCase} paper={paper.Label}@{paper.transform.position:F3} " +
                $"eye={walker.Eye.position:F3} ray={cam.transform.position:F3}/{cam.transform.forward:F3} hit={name} paperHit={onPaper} reach={Clinic.WalkingReach} " +
                $"walking={Clinic.RoomWalking} aim={walker.Aiming}/{Clinic.CanAimAtWorkSurface} released={walker.CursorReleased} consumed={walker.ClickConsumedThisFrame} " +
                $"claims=[{claims}] dialogue={Clinic.Counter.DialogueVisible} ledger={Clinic.Counter.LedgerVisible} retry={Clinic.Counter.RetryVisible} " +
                $"menu={RepairPropLauncher.Current?.MenuOpen} phone={call?.CallId}/{call?.Active}/{call?.Choosing} calls={phone.Calls} lastCall={phone.LastCall} " +
                $"reader={scene.Manual.ReaderOpen} pin={scene.Manual.PointPinned} deskHint={GameObject.Find("RX_DeskHint")?.GetComponentInChildren<Text>()?.text} " +
                $"bench={bridge != null && bridge.CanInteract} size={Screen.width}x{Screen.height}";
        }

        IEnumerator Until(Func<bool> ready, string reason, float seconds = 30)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end)
            {
                if (Clinic.Counter.DialogueVisible) Clinic.Counter.DialogueButton.onClick.Invoke();
                if (RepairPropLauncher.Current != null && RepairPropLauncher.Current.MenuOpen)
                    RepairPropLauncher.Current.IconButton.onClick.Invoke();
                if (ClinicCallRuntime.Current?.Active != true && ready()) yield break;
                yield return null;
            }
            string diagnostic = reason + " / " + State();
            Debug.Log("[DeviceManual] " + diagnostic);
            yield return scene.GameView.Capture(ProofPath("timeout-" + TestContext.CurrentContext.Test.MethodName));
            Assert.Fail(diagnostic);
        }

        IEnumerator Quiet() => Until(() => true, "waiting for input after conversation");

        IEnumerator RestoreInterruptedReader()
        {
            yield return Quiet();
            if (!expectReader || scene.Manual.ReaderOpen || readerCall == phone.Calls) yield break;
            if (Clinic.RoomWalking) yield return AimAndOpenPaper();
            else
            {
                yield return Until(() => VisibleButton("RX_VisorManual"), "return to visor after call");
                yield return scene.Click("RX_VisorManual");
                yield return Quiet();
            }
            Assert.That(scene.Manual.ReaderOpen, Is.True, "return to reading after call / " + State());
            readerCall = phone.Calls;
        }

        IEnumerator Click(string name)
        {
            yield return RestoreInterruptedReader();
            yield return Until(() => VisibleButton(name) || expectReader && !scene.Manual.ReaderOpen && readerCall != phone.Calls,
                "visible button " + name);
            if (!VisibleButton(name))
            {
                yield return RestoreInterruptedReader();
                yield return Until(() => VisibleButton(name), "control restored after call " + name);
            }
            var button = Node<Button>(name);
            bool invoked = false;
            void Clicked() => invoked = true;
            int before = phone.Calls;
            button.onClick.AddListener(Clicked);
            try { yield return scene.Click(name); }
            finally { if (button != null) button.onClick.RemoveListener(Clicked); }
            yield return Quiet();
            if (!invoked && before != phone.Calls)
            {
                yield return Click(name);
                yield break;
            }
            Assert.That(invoked, Is.True, name + " received mouse click / " + State());
            expectReader = name != "RX_Close" && name != "RX_Unpin" && !name.StartsWith("RX_PinP", StringComparison.Ordinal);
            readerCall = before;
            yield return RestoreInterruptedReader();
        }

        void AssertNote(string page)
        {
            var note = Label("RX_ManualMarginNote");
            Assert.That(note.text, Does.Contain("第 " + page + " 页"));
            foreach (var diagnosis in new[] { "接口触点存在损伤", "检修输出模块", "唤醒模块的腐蚀", "模块损坏", "module.install.new" })
                Assert.That(note.text, Does.Not.Contain(diagnosis));
            Assert.That(note.preferredHeight, Is.LessThanOrEqualTo(note.rectTransform.rect.height + 1));
            var viewport = Node<RectTransform>("RX_PageViewport");
            Assert.That(viewport.rect.height, Is.GreaterThan(150));
            Assert.That(ScreenBounds(note.rectTransform).Overlaps(ScreenBounds(viewport)), Is.False, "hint covers the paper");
        }

        void AssertPinVisible()
        {
            var card = ScreenBounds(Node<RectTransform>("RX_PinnedPoint"));
            Assert.That(card.xMin, Is.GreaterThanOrEqualTo(0));
            Assert.That(card.xMax, Is.LessThan(Screen.width * .3f));
            Assert.That(card.yMin, Is.GreaterThanOrEqualTo(0));
            Assert.That(card.yMax, Is.LessThanOrEqualTo(Screen.height));
            Assert.That(card.Overlaps(ScreenBounds(Node<RectTransform>("RX_VisorManual"))), Is.False, "pin covers visor entry");
        }

        static Rect ScreenBounds(RectTransform rect)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            return Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
        }

        void AssertPage(int number)
        {
            Assert.That(scene.Manual.ReaderOpen, Is.True);
            var title = Node<RectTransform>("RX_ManualReader").Find("Title").GetComponentInChildren<Text>();
            Assert.That(title.text, Does.Contain(code));
            Assert.That(Node<RawImage>("RX_PageImage").texture, Is.SameAs(Asset("Page" + number)));
        }

        Texture2D Asset(string name)
        {
            var texture = Resources.Load<Texture2D>(folder + name);
            Assert.That(texture, Is.Not.Null, folder + name);
            return texture;
        }

        IEnumerator Capture(string name)
        {
            bool pin = name.StartsWith("03-") || name.StartsWith("04-");
            int calls;
            do
            {
                yield return RestoreInterruptedReader();
                calls = phone.Calls;
                yield return Until(() => calls != phone.Calls || (pin ? scene.Manual.PointPinned && VisibleButton("RX_Unpin") :
                    !expectReader || scene.Manual.ReaderOpen && VisibleButton("RX_Close")), "controls for " + name);
                if (calls != phone.Calls) continue;
                yield return scene.GameView.Capture(ProofPath(name));
                yield return Quiet();
            } while (calls != phone.Calls);
            if (pin) AssertPinVisible();
            if (expectReader) Assert.That(scene.Manual.ReaderOpen, Is.True, "reader remained visible in " + name);
        }

        string ProofPath(string name)
        {
            var root = Environment.GetEnvironmentVariable("EXTERIOR_OUT");
            if (string.IsNullOrWhiteSpace(root)) root = "Temp";
            return Path.Combine(root, "device-service-manual", code ?? "setup", name + ".png");
        }

        static Text Label(string name) => Node<RectTransform>(name).GetComponentInChildren<Text>();

        static T Node<T>(string name) where T : Component
        {
            var obj = GameObject.Find(name);
            Assert.That(obj, Is.Not.Null, name);
            return obj.GetComponent<T>();
        }
    }

    // Lives only on the isolated test clinic. The game's Ending mode owns the hangup and card dismissal.
    internal sealed class ManualTestPhonePlayer : MonoBehaviour
    {
        public int Calls { get; private set; }
        public string LastCall { get; private set; }
        bool inCall;

        void Update()
        {
            var call = ClinicCallRuntime.Current;
            if (call == null || !call.Active || call.gameObject.scene != gameObject.scene)
            {
                if (inCall) Debug.Log("[DeviceManual] hangup " + LastCall);
                inCall = false;
                return;
            }
            if (!inCall)
            {
                inCall = true;
                LastCall = call.CallId;
                Calls++;
                Debug.Log("[DeviceManual] answering " + LastCall);
            }
            if (call.Ringing) call.Pickup();
            else if (call.Choosing) call.Choose(0);
            else call.Advance();
        }
    }
}
#endif
