#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using BorderRepair.Cleaning;
using BorderRepair.Data;
using BorderRepair.TwoNight;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace BorderRepair.RepairProps.UI.Tests
{
    public sealed partial class ReceiverStagedCleaningTests
    {
        [UnityTest, Timeout(240000)]
        public IEnumerator ReceiverMarineIntake_CleansCoverAndRetests()
        {
            var destination = Environment.GetEnvironmentVariable("RX2317_CAPTURE_ROOT") ?? "Temp/RX2317";
            IEnumerator Shot(string name) => view.Capture(Path.Combine(destination, "GameView", name + ".png"));
            var counter = clinic.Counter;
            var eye = walker.Eye.position;
            var position = clinic.ReceiveAnchor.position;
            Vector3 towardCounter = Vector3.ProjectOnPlane(position - eye, Vector3.up).normalized;
            if (towardCounter.sqrMagnitude > .1f)
            {
                var approach = position - towardCounter * .80f;
                approach.y = clinic.BenchStandPoint.y;
                walker.PlaceAt(approach, 0);
                walker.LookAt(position);
            }
            yield return null;
            Assert.That(clinic.Interact(ClinicTradeAction.Receive), Is.True, clinic.LastMessage);
            var line = counter.DialogueButton.transform.parent.Find("Line").GetComponent<Text>();
            foreach (var page in new[] { ("出海", "01a-intake-accident"), ("十一点十七分", "01b-intake-code"), ("天线线", "01c-intake-fall") })
            {
                Assert.That(counter.DialogueVisible && !clinic.CanAimAtWorkSurface, Is.True, "dialogue remains modal");
                StringAssert.Contains(page.Item1, line.text);
                if (page.Item1 == "十一点十七分") StringAssert.Contains("两短一长", line.text);
                yield return new WaitForSecondsRealtime(.80f);
                Canvas.ForceUpdateCanvases();
                Assert.That(line.canvasRenderer.GetMesh().vertexCount, Is.GreaterThan(100), "dialogue body generated visible glyph geometry");
                yield return Shot(page.Item2);
                yield return Click(counter.DialogueButton);
            }
            Assert.That(counter.DialogueVisible, Is.False);
            Assert.That(ClinicSupplies.Purchase(clinic.State, new System.Collections.Generic.Dictionary<string, int> { { "rx-rf", 1 } },
                Guid.NewGuid().ToString("N"), out string reason), Is.True, reason);
            Assert.That(clinic.PlaceOnBench(), Is.True);
            var bridge = clinic.Station.Inspector.CurrentItem.GetComponent<RepairPropStationBridge>();
            var flow = bridge.Flow;
            var panel = bridge.ContextPanel;
            var inspector = clinic.Station.Inspector;
            var camera = inspector.ViewCamera;
            var bench = RepairBenchV2Runtime.Current;
            var cleaning = UnityEngine.Object.FindFirstObjectByType<ClinicCleaningController>();
            var detail = bridge.GetComponent<ReceiverMarineDebris>();
            Assert.That(detail, Is.Not.Null);
            int oldFault = RepairPropFlow.FaultOverride;
            try { RepairPropFlow.FaultOverride = 1; flow.RollFault(); }
            finally { RepairPropFlow.FaultOverride = oldFault; }
            Assert.That(flow.ActiveFault.id, Is.EqualTo("board"));
            yield return Until(() => bridge.CanInteract && cleaning.StagedCleaning, "first receiver bench ready");
            var mountedCover = flow.GetObject("RX_RearCover");
            var shells = detail.Barnacles;
            Assert.That(shells, Is.Not.Null);
            Assert.That(shells.IsChildOf(mountedCover), Is.True, "outside traces visible before removing the cover");
            var shellMesh = shells.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(shellMesh.vertexCount, Is.GreaterThan(190));
            var waterline = shells.parent.Find("RX_ExteriorWaterline");
            Assert.That(waterline.GetComponent<Renderer>().sharedMaterial.GetTexture("_BaseMap"), Is.Not.Null);
            Assert.That(shellMesh.bounds.max.z, Is.LessThan(mountedCover.GetComponent<MeshFilter>().sharedMesh.bounds.center.z),
                "every attached shell is on the exterior face");
            yield return Shot("01d-exterior-on-bench");
            Assert.That(bench.FindProp("BV2_Tool_Tweezers"), Is.Null);
            RepairPropWorkspaceLayout.AutoHide = false;
            RepairPropWorkspaceLayout.Compact = false;
            panel.ShowTab(RepairPropWorkspaceTab.Operate);
            var presentation = bridge.BenchPresentation;
            IEnumerator Settle() => Until(() => !presentation.IsAnimating && !presentation.IsFlippingReceiverCover, "cover and parts settled");
            void Run(string id)
            {
                var command = flow.Definition.FindCommand(id);
                Assert.That(command, Is.Not.Null, id);
                Assert.That(bridge.SelectTarget(command.target) && bridge.ExecuteFromPanel(id), Is.True, id + " / " + flow.LastFeedback);
            }
            IEnumerator PressCommand(string id)
            {
                var command = flow.Definition.FindCommand(id);
                Assert.That(bridge.SelectTarget(command.target), Is.True, id);
                panel.Refresh();
                yield return Until(() => panel.CommandButton(id)?.interactable == true && panel.Shown > .99f, id + " ready");
                int before = flow.History.Count;
                yield return Click(panel.CommandButton(id));
                yield return Until(() => flow.History.Count > before && flow.History.Last() == id, id + " committed by the button");
            }
            yield return PressCommand("test.signal");
            Assert.That(flow.LastTestPassed, Is.False);
            StringAssert.Contains("噪声", flow.LastFeedback);
            yield return Shot("02-initial-signal-noise");
            yield return PressCommand("test.identity");
            yield return PressCommand("power.off");
            yield return PressCommand("fixture.disconnect");
            var screws = Enumerable.Range(1, 4).Select(i => "RX_CoverScrew_0" + i).ToArray();
            foreach (string screw in screws) Run("remove." + screw);
            yield return Settle();
            Assert.That(presentation.TryFlipReceiverCover(), Is.False, "installed cover cannot flip");
            Run("cover.remove");
            yield return Shot("03-opening");
            yield return Settle();
            Assert.That(cleaning.CanUseMethod(CleanMethod.Tweezers), Is.False, "outer face has no tweezers");
            Assert.That(shells.IsChildOf(presentation.ParkedVisual("RX_RearCover")), Is.True, "traces follow the parked cover");
            yield return Shot("03b-parked-exterior");
            Assert.That(bridge.SelectTarget("RX_RearCover"), Is.True);
            panel.Refresh();
            Button FlipButton() => panel.Scroll.content.GetComponentsInChildren<Button>().SingleOrDefault(b => b.name == "翻面_背盖");
            yield return Until(() => FlipButton()?.interactable == true, "rear cover flip button available after landing");
            yield return Click(FlipButton());
            yield return Settle();
            yield return Until(() => detail.CanUseTweezers && bench.FindProp("BV2_Tool_Tweezers") != null, "inside and tweezers ready");
            Assert.That(flow.Definition.FindCommand("measure.board").target, Is.EqualTo("RX_Mainboard"));
            Assert.That(flow.CanExecute("measure.board", "RX_Mainboard", RepairActionType.ServiceModule, out _), Is.True,
                "the marine cleanup is optional");
            var tweezers = bench.FindProp("BV2_Tool_Tweezers");
            var brush = bench.FindProp("BV2_Tool_Cleaner");
            int full = detail.SaltRemaining;
            Assert.That(full, Is.GreaterThan(20));
            Vector2 ScreenPoint(Vector3 point) => camera.WorldToScreenPoint(point);
            var grip = ScreenPoint(detail.GripPoint);
            var pull = ScreenPoint(detail.PullPoint);
            var tide = detail.Tide;
            var tidePose = tide.localToWorldMatrix;
            Assert.That(shells.IsChildOf(tide.parent), Is.False, "no barnacles inside the lid");
            var lighting = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.InstanceID)
                .Where(light => light.isActiveAndEnabled && light.intensity > .001f &&
                    (light.type == LightType.Directional || Vector3.Distance(light.transform.position, tide.position) < light.range))
                .Select(light => (light.name, light.intensity, light.color, light.transform.localToWorldMatrix)).ToArray();
            var viewPose = camera.transform.localToWorldMatrix;
            var projection = camera.projectionMatrix;
            var park = new Vector2(532, 159);
            RepairPropWorkspaceLayout.AutoHide = true;
            RepairPropWorkspaceLayout.Pinned = false;
            Assert.That(bridge.SelectTarget(flow.Definition.rootObjectName), Is.True);
            yield return Move(new MouseState { position = park });
            yield return new WaitForSecondsRealtime(.5f);
            yield return Shot("04-inside-before");
            yield return Pick(brush, camera, bridge);
            Assert.That(cleaning.Cleaning && cleaning.Method == CleanMethod.Cloth, Is.True, "blower brush picked");
            Debug.Log("[RX2317] Grip " + grip + " from " + detail.GripPoint + " / hits: " + string.Join(", ",
                Physics.RaycastAll(camera.ScreenPointToRay(grip), 10, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    .OrderBy(hit => hit.distance).Select(hit => $"{hit.collider.name} ({hit.distance:0.000}; {hit.normal})")));
            yield return Move(LeftAt(grip));
            yield return new WaitForSecondsRealtime(.42f);
            Assert.That(cleaning.LastWipe, Is.EqualTo(ClinicCleaningController.WipeResult.Resisted));
            Assert.That(detail.KelpRemoved, Is.False, "brush cannot pull the kelp");
            yield return Move(new MouseState { position = grip });
            yield return Pick(tweezers, camera, bridge);
            Assert.That(cleaning.Method, Is.EqualTo(CleanMethod.Tweezers));
            Assert.That(bench.HeldTool, Is.SameAs(tweezers));
            yield return Move(LeftAt(grip));
            yield return new WaitForSecondsRealtime(.28f);
            Assert.That(detail.KelpDisplacement.magnitude, Is.LessThan(.001f), "a stationary pinch does not remove the strip");
            var halfway = Vector2.Lerp(grip, pull, .48f);
            yield return Move(LeftAt(halfway, halfway - grip));
            Assert.That(detail.KelpDisplacement.magnitude, Is.GreaterThan(.003f));
            Assert.That(detail.KelpRemoved, Is.False);
            yield return Shot("05-kelp-pull");
            yield return Move(new MouseState { position = halfway });
            Assert.That(detail.KelpDisplacement.magnitude, Is.LessThan(.001f), "releasing restores the strip's starting position");
            yield return Move(LeftAt(grip));
            var last = grip;
            for (int i = 1; i <= 6; i++)
            {
                var point = Vector2.Lerp(grip, pull, i / 6f);
                yield return Move(LeftAt(point, point - last));
                last = point;
            }
            Assert.That(detail.KelpRemoved, Is.True);
            Assert.That(detail.SaltRemaining, Is.EqualTo(full));
            yield return Move(new MouseState { position = park });
            yield return Until(() => !cleaning.Cleaning, "tweezers return after extracting the strip");
            yield return Shot("06-kelp-out");

            yield return Pick(brush, camera, bridge);
            var saltStart = ScreenPoint(detail.SaltPoint(0));
            yield return Move(LeftAt(saltStart));
            yield return new WaitForSecondsRealtime(.45f);
            Debug.Log($"[RX2317] Salt start {saltStart}, result={cleaning.LastWipe}, grains={detail.SaltRemaining}/{full}");
            Assert.That(detail.SaltRemaining, Is.GreaterThan(10).And.LessThan(full), "nearby salt clears and the far end stays");
            yield return Shot("07-salt-mid-sweep");
            for (int i = 1; i <= 12; i++)
            {
                yield return Move(LeftAt(ScreenPoint(detail.SaltPoint(i))));
                yield return new WaitForSecondsRealtime(.19f);
            }
            yield return Move(new MouseState { position = park });
            Assert.That(detail.SaltRemaining, Is.Zero);
            yield return Move(new MouseState { position = park }.WithButton(MouseButton.Right));
            yield return Move(new MouseState { position = park });
            yield return Until(() => !cleaning.Cleaning && bridge.CanInteract, "put down the brush");
            yield return new WaitForSecondsRealtime(.35f);
            Assert.That(tide.gameObject.activeInHierarchy, Is.True);
            Assert.That(shells.gameObject.activeInHierarchy && shells.GetComponent<MeshFilter>().sharedMesh == shellMesh, Is.True,
                "cleaning the interior preserves the shells on the opposite face");
            for (int i = 0; i < 16; i++)
            {
                Assert.That(tide.localToWorldMatrix[i], Is.EqualTo(tidePose[i]).Within(.0002f));
                Assert.That(camera.transform.localToWorldMatrix[i], Is.EqualTo(viewPose[i]).Within(.0002f));
                Assert.That(camera.projectionMatrix[i], Is.EqualTo(projection[i]).Within(.0002f));
            }
            CollectionAssert.AreEqual(lighting, UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.InstanceID)
                .Where(light => light.isActiveAndEnabled && light.intensity > .001f &&
                    (light.type == LightType.Directional || Vector3.Distance(light.transform.position, tide.position) < light.range))
                .Select(light => (light.name, light.intensity, light.color, light.transform.localToWorldMatrix)).ToArray());
            yield return Shot("08-inside-after");
            Assert.That(presentation.TryFlipReceiverCover(), Is.True);
            yield return Settle();
            Assert.That(presentation.TryFlipReceiverCover(), Is.True);
            yield return Settle();
            Assert.That(detail.KelpRemoved && detail.SaltRemaining == 0 && detail.Tide == tide, Is.True, "turning over does not respawn debris");

            RepairPropWorkspaceLayout.AutoHide = false;
            Run("measure.board");
            Assert.That(flow.GetState("meter.board"), Is.EqualTo(2));
            Assert.That(flow.Definition.FindProbe("board").abnormalDisplay, Is.EqualTo("OL"));
            StringAssert.Contains("开路", flow.LastFeedback);
            yield return Shot("09-p2-open");
            foreach (string command in new[] { "isolate", "harness.release", "remove.RX_RFScrew_01", "remove.RX_RFScrew_02",
                "module.remove.old", "module.install.new", "install.RX_RFScrew_01", "install.RX_RFScrew_02",
                "harness.connect", "supply.connect", "cover.install" })
            {
                Run(command);
                yield return Settle();
            }
            foreach (string screw in screws) Run("install." + screw);
            yield return Settle();
            Assert.That(flow.IsAssembled && flow.FaultFixed, Is.True);
            Assert.That(shells.IsChildOf(mountedCover), Is.True, "the original exterior follows the reinstalled cover");
            yield return PressCommand("fixture.connect");
            yield return PressCommand("power.on");
            yield return Until(() => bridge.Face.ScreenText.Contains("接收稳定"), "reassembled receiver locked");
            var call = ClinicCallRuntime.Current;
            for (int i = 0; i < 30 && call != null && call.Active; i++)
            {
                call.Pickup();
                call.Advance();
                yield return null;
            }
            var lcd = bridge.Face.GetComponentsInChildren<Canvas>(true).Single(c => c.name == "RX_Face_LCD");
            var screen = (RectTransform)lcd.transform;
            inspector.ResetView(true);
            Vector3 ToCamera() => (camera.transform.position - screen.TransformPoint(screen.rect.center)).normalized;
            float turn = Vector3.SignedAngle(Vector3.ProjectOnPlane(-screen.forward, Vector3.up),
                Vector3.ProjectOnPlane(ToCamera(), Vector3.up), Vector3.up);
            inspector.Rotate(new Vector2(-turn, 0));
            inspector.SnapToTarget();
            float pitch = Vector3.SignedAngle(-screen.forward, ToCamera(), camera.transform.right);
            inspector.Rotate(new Vector2(0, pitch));
            inspector.SnapToTarget();
            Assert.That(Vector3.Dot(-screen.forward, ToCamera()), Is.GreaterThan(.85f));
            yield return PressCommand("test.signal");
            Assert.That(flow.GetState("pass.signal"), Is.EqualTo(1));
            StringAssert.Contains("已锁定", flow.LastFeedback);
            yield return Shot("10-standard-signal-locked");
            yield return PressCommand("test.identity");
            Assert.That(flow.GetState("pass.identity"), Is.EqualTo(1));
            StringAssert.Contains("未打开记录内容", flow.LastFeedback);
            yield return Shot("11-original-identity-passed");
            bridge.Face.Press(2);
            yield return Until(() => bridge.Face.Page == 1 && bridge.Face.ScreenText.Contains("23:17"), "original 23:17 schedule on receiver page");
            yield return Shot("12-original-2317");
        }
    }
}
#endif
