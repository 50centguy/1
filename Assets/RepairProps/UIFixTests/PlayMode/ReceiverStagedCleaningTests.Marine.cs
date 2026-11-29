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
            foreach (var page in new[] { ("天线线", "01a-intake-fall"), ("十一点十七分", "01b-intake-schedule"), ("十一点前", "01c-intake-deadline") })
            {
                Assert.That(counter.DialogueVisible && !clinic.CanAimAtWorkSurface, Is.True, "dialogue remains modal");
                StringAssert.Contains(page.Item1, line.text);
                StringAssert.DoesNotContain("两短一长", line.text, "the code is first seen on the small screen");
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
            var tide = detail.Tide;
            Assert.That(tide, Is.Not.Null);
            Assert.That(tide.IsChildOf(mountedCover), Is.True);
            var chassisKelp = detail.ChassisKelp;
            Assert.That(chassisKelp, Is.Not.Null);
            Assert.That(chassisKelp.gameObject.activeInHierarchy, Is.False);
            var coverWaterline = tide.GetComponent<MeshRenderer>();
            Vector3 seamSample = mountedCover.position;
            Vector3 SampleClosed(Renderer renderer)
            {
                var properties = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(properties);
                var pose = properties.GetMatrix("_ClosedToReceiver");
                return pose.MultiplyPoint3x4(renderer.transform.InverseTransformPoint(seamSample));
            }
            var sharedSample = SampleClosed(coverWaterline);
            Assert.That(Vector3.Distance(sharedSample, bridge.transform.InverseTransformPoint(seamSample)), Is.LessThan(.00001f));
            Assert.That(coverWaterline.sharedMaterial.GetTexture("_BaseMap"), Is.Not.Null);
            foreach (string name in new[] { "RX_FrontShell", "RX_RearShell", "RX_SideRail_L", "RX_SideRail_R",
                "RX_HousingInner", "RX_BatteryCassette" })
            {
                var native = flow.GetObject(name);
                var layer = native.Find("RX_Waterline_" + name);
                Assert.That(layer, Is.Not.Null, name);
                Assert.That(layer.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(native.GetComponent<MeshFilter>().sharedMesh));
                var renderer = layer.GetComponent<MeshRenderer>();
                Assert.That(renderer.sharedMaterial, Is.SameAs(coverWaterline.sharedMaterial));
                Assert.That(Vector3.Distance(SampleClosed(renderer), sharedSample), Is.LessThan(.00001f), name);
            }
            yield return Shot("01d-exterior-on-bench");
            inspector.Rotate(new Vector2(29, 0));
            inspector.SnapToTarget();
            yield return null;
            yield return Shot("01e-closed-rear-side");
            inspector.ResetView(true);
            var face = bridge.Face.GetComponentsInChildren<Canvas>(true).Single(c => c.name == "RX_Face_LCD").transform;
            Vector3 ToFaceCamera() => (camera.transform.position - face.position).normalized;
            float frontYaw = Vector3.SignedAngle(Vector3.ProjectOnPlane(-face.forward, Vector3.up),
                Vector3.ProjectOnPlane(ToFaceCamera(), Vector3.up), Vector3.up);
            inspector.Rotate(new Vector2(-frontYaw + 23, 0));
            inspector.SnapToTarget();
            float frontPitch = Vector3.SignedAngle(-face.forward, ToFaceCamera(), camera.transform.right);
            inspector.Rotate(new Vector2(0, frontPitch));
            inspector.SnapToTarget();
            yield return null;
            yield return Shot("01f-closed-front-side");
            inspector.ResetView(true);
            yield return null;
            Assert.That(bench.FindProp("BV2_Tool_Tweezers"), Is.Null);
            Assert.That(bench.FindProp("BV2_Tool_WaterCloth"), Is.Null, "offer the cloth after opening the case");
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
            yield return Until(() => bridge.Face.Lit && bridge.Face.ScreenText.Contains("未锁定"), "fault shown on the LCD");
            bridge.Face.Press(2);
            yield return Until(() => bridge.Face.OriginalRecordVisible, "read-only record available before repairs");
            foreach (var value in new[] { "旧船 07-B · 哥", "23:17", "末次 · · ━" })
                StringAssert.Contains(value, bridge.Face.ScreenText);
            Assert.That(bridge.Face.GetComponent<AudioSource>().clip, Is.Null, "viewing does not replay the private record or live cue");
            bridge.Face.Press(2);
            bridge.Face.Press(2);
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
            Assert.That(tide.IsChildOf(presentation.ParkedVisual("RX_RearCover")), Is.True, "traces follow the parked cover");
            Assert.That(chassisKelp.gameObject.activeInHierarchy, Is.True, "opening exposes kelp under the battery rim");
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
            var tidePose = tide.localToWorldMatrix;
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
            var fragment = chassisKelp.GetComponent<Renderer>().bounds.center;
            var fragmentPixel = camera.WorldToScreenPoint(fragment);
            var fragmentRay = camera.ScreenPointToRay(fragmentPixel);
            Debug.Log($"[RX2317] Chassis kelp at {fragmentPixel} on {chassisKelp.parent.name}, obstruction: " +
                string.Join(", ", Physics.RaycastAll(fragmentRay, 2, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    .OrderBy(hit => hit.distance).Select(hit => $"{hit.collider.name} ({hit.distance:F3})")));
            Assert.That(detail.TryWork(camera, grip, CleanMethod.Cloth, 0, out var overTip, out _), Is.True, "the visible kelp tip is reachable");
            Assert.That(overTip, Is.EqualTo(ClinicCleaningController.WipeResult.Resisted));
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
            Assert.That(chassisKelp.gameObject.activeInHierarchy, Is.True, "the fragment under the sealed battery rim remains");
            Assert.That(tide.IsChildOf(presentation.ParkedVisual("RX_RearCover")), Is.True);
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

            var cloth = bench.FindProp("BV2_Tool_WaterCloth");
            Assert.That(cloth, Is.Not.Null);
            (Vector2 pixel, Vector3 world) WaterTarget(Transform native, Renderer layer, float across)
            {
                var rect = Project(layer.bounds, camera);
                var properties = new MaterialPropertyBlock();
                layer.GetPropertyBlock(properties);
                var pose = properties.GetMatrix("_ClosedToReceiver");
                Vector3 unitMin = layer.sharedMaterial.GetVector("_UnitMin");
                Vector3 unitSize = layer.sharedMaterial.GetVector("_UnitSize");
                float best = float.PositiveInfinity;
                (Vector2, Vector3) target = default;
                for (float y = rect.yMin + 2; y < rect.yMax - 2; y += 2)
                for (float x = rect.xMin + 2; x < rect.xMax - 2; x += 2)
                {
                    var pixel = new Vector2(x, y);
                    if (bridge.ContextPanel.ContainsScreenPoint(pixel) ||
                        !Physics.Raycast(camera.ScreenPointToRay(pixel), out var hit, 10, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                        hit.transform != native) continue;
                    var position = pose.MultiplyPoint3x4(native.InverseTransformPoint(hit.point)) - unitMin;
                    var unit = new Vector2(position.x / unitSize.x, position.y / unitSize.y);
                    if (unit.y < .27f || unit.y > .395f) continue;
                    float score = Mathf.Abs(unit.x - across) + 2f * Mathf.Abs(unit.y - .34f);
                    if (score >= best) continue;
                    best = score;
                    target = (pixel, hit.point);
                }
                Assert.That(float.IsFinite(best), Is.True, "reachable water mark on " + native.name);
                return target;
            }
            var insideMark = WaterTarget(tide.parent, coverWaterline, .28f);
            var otherMark = WaterTarget(tide.parent, coverWaterline, .78f);
            Assert.That(Vector3.Distance(insideMark.world, otherMark.world), Is.GreaterThan(.035f));
            Vector3 insideImprint = tide.parent.InverseTransformPoint(insideMark.world);
            var battery = flow.GetObject("RX_BatteryCassette");
            var batteryLayer = battery.Find("RX_Waterline_RX_BatteryCassette").GetComponent<Renderer>();
            var bodyMark = WaterTarget(battery, batteryLayer, .61f);
            yield return Pick(cloth, camera, bridge);
            Assert.That(cleaning.Cleaning && cleaning.Method == CleanMethod.WaterCloth, Is.True);
            yield return Move(LeftAt(insideMark.pixel));
            yield return new WaitForSecondsRealtime(.50f);
            Assert.That(detail.WaterlineRemovedAt(tide.parent, insideMark.world), Is.GreaterThan(.93f));
            Assert.That(detail.WaterlineRemovedAt(tide.parent, otherMark.world), Is.Zero, "untouched part of the mark remains");
            Assert.That(detail.WaterlineRemovedAt(battery, bodyMark.world), Is.Zero, "the cloth has not touched the chassis");
            yield return Shot("08a-water-wiping");
            yield return Move(new MouseState { position = bodyMark.pixel });
            yield return Move(LeftAt(bodyMark.pixel));
            yield return new WaitForSecondsRealtime(.50f);
            Assert.That(detail.WaterlineRemovedAt(battery, bodyMark.world), Is.GreaterThan(.93f), "interior walls clean locally");
            yield return Move(new MouseState { position = park }.WithButton(MouseButton.Right));
            yield return Move(new MouseState { position = park });
            yield return Until(() => !cleaning.Cleaning && bridge.CanInteract, "put down the cloth");
            yield return new WaitForSecondsRealtime(.35f);
            yield return Shot("08b-water-after");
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
            Assert.That(tide.IsChildOf(mountedCover), Is.True, "the waterline follows the reinstalled cover");
            Assert.That(chassisKelp.gameObject.activeInHierarchy, Is.False);
            Assert.That(detail.WaterlineRemovedAt(mountedCover, mountedCover.TransformPoint(insideImprint)), Is.GreaterThan(.93f),
                "the cleaned cover texels follow the cover when it is installed again");
            RepairPropWorkspaceLayout.AutoHide = true;
            Assert.That(bridge.SelectTarget(flow.Definition.rootObjectName), Is.True);
            yield return Move(new MouseState { position = park });
            yield return new WaitForSecondsRealtime(.45f);
            var outside = WaterTarget(mountedCover, coverWaterline, .63f);
            Assert.That(detail.WaterlineRemovedAt(mountedCover, outside.world), Is.Zero);
            yield return Shot("09a-outside-water-before");
            yield return Pick(cloth, camera, bridge);
            yield return Move(LeftAt(outside.pixel));
            yield return new WaitForSecondsRealtime(.50f);
            Assert.That(detail.WaterlineRemovedAt(mountedCover, outside.world), Is.GreaterThan(.93f), "the installed cover is also cleanable");
            yield return Move(new MouseState { position = park }.WithButton(MouseButton.Right));
            yield return Move(new MouseState { position = park });
            yield return Until(() => !cleaning.Cleaning && bridge.CanInteract, "return the cloth before retesting");
            yield return new WaitForSecondsRealtime(.35f);
            yield return Shot("09b-outside-water-after");
            RepairPropWorkspaceLayout.AutoHide = false;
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
            RepairPropWorkspaceLayout.AutoHide = true;
            RepairPropWorkspaceLayout.Pinned = false;
            yield return Move(new MouseState { position = park });
            yield return new WaitForSecondsRealtime(.60f);
            // Click the actual button on the front of the receiver.
            var pageButton = flow.GetObject("RX_Button_C");
            var limits = Project(pageButton.GetComponent<Renderer>().bounds, camera);
            Physics.SyncTransforms();
            RaycastHit[] FrontHits(Vector2 pixel) =>
                Physics.RaycastAll(camera.ScreenPointToRay(pixel), 10, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    .Where(hit => !(hit.collider is CharacterController)).OrderBy(hit => hit.distance).ToArray();
            bool HitsButton(Vector2 pixel) => !panel.ContainsScreenPoint(pixel) && FrontHits(pixel).FirstOrDefault().transform == pageButton;
            Vector2 buttonPixel = limits.center;
            if (!HitsButton(buttonPixel))
            {
                for (float y = limits.yMin; y < limits.yMax && !HitsButton(buttonPixel); y += 1f)
                for (float x = limits.xMin; x < limits.xMax; x += 1f)
                {
                    var pixel = new Vector2(x, y);
                    if (HitsButton(pixel)) { buttonPixel = pixel; break; }
                }
            }
            Assert.That(HitsButton(buttonPixel), Is.True, "page button at " + limits + "; centre hits: " +
                string.Join(", ", FrontHits(limits.center).Select(hit => $"{hit.transform.name} {hit.distance:F3}")));
            yield return ClickAt(buttonPixel);
            yield return Until(() => bridge.Face.OriginalRecordVisible, "original 23:17 schedule on receiver page");
            var crt = GameObject.Find("BV2_CrtReadout").transform.Find("Text").GetComponent<Text>();
            yield return Until(() => crt.text.Contains("末次 · · ━") && crt.text.Contains("[ OK ]"), "same record and passed identity on the CRT");
            foreach (string value in new[] { "旧船 07-B · 哥", "守候  23:17", "末次 · · ━", "只读", "配件采购" })
                StringAssert.Contains(value, crt.text);
            Canvas.ForceUpdateCanvases();
            Assert.That(lcd.GetComponentsInChildren<Text>().Where(t => t.enabled).All(t =>
                !string.IsNullOrEmpty(t.text) && t.canvasRenderer.GetMesh().vertexCount >= 8), Is.True, "all visible receiver text produced glyphs");
            yield return Move(new MouseState { position = park });
            yield return new WaitForSecondsRealtime(.40f);
            yield return Shot("12a-small-and-large-readonly");
            inspector.Zoom(3.25f);
            inspector.SnapToTarget();
            Vector2 panStart = new Vector2(Screen.width * .50f, Screen.height * .54f);
            Vector2 panDelta = new Vector2(0, -118);
            yield return Move(new MouseState { position = panStart }.WithButton(MouseButton.Middle));
            yield return Move(new MouseState { position = panStart + panDelta, delta = panDelta }.WithButton(MouseButton.Middle));
            yield return Move(new MouseState { position = park });
            yield return new WaitForSecondsRealtime(.45f);
            yield return Shot("12b-receiver-lcd-closeup");
            inspector.ResetView(true);
            var finish = flow.Definition.commands.Single(command => command.kind == PropCommandKind.Complete);
            Run(finish.id);
            yield return Until(() => clinic.TradeState == ClinicTradeState.ReadyForDelivery, "the repaired receiver reaches the delivery pad");
            var deliveryPad = clinic.DeliveryAnchor.position;
            Vector3 towardPad = Vector3.ProjectOnPlane(deliveryPad - position, Vector3.up).normalized;
            Vector3 routeFromBench = Vector3.ProjectOnPlane(clinic.WorkAnchor.position - deliveryPad, Vector3.up);
            Vector3 counterSide = Vector3.Cross(towardPad, Vector3.up);
            if (Vector3.Dot(counterSide, routeFromBench) < 0) counterSide = -counterSide;
            var deliveryFeet = deliveryPad + counterSide * 1.16f - towardPad * .15f;
            deliveryFeet.y = clinic.BenchStandPoint.y;
            walker.PlaceAt(deliveryFeet, 0);
            walker.LookAt(deliveryPad + Vector3.up * .30f);
            yield return null;
            int beforeTrade = clinic.State.transactions.Count;
            var deliveredItem = clinic.Station.Inspector.CurrentItem;
            Assert.That(clinic.Interact(ClinicTradeAction.Deliver), Is.True, clinic.LastMessage);
            yield return Until(() => counter.DeliveryDialogueActive && line.text.Contains("十一点十七分还在吗？"), "Rin asks her exact question");
            Assert.That(deliveredItem.activeInHierarchy, Is.True);
            Assert.That(deliveredItem.transform.parent, Is.Not.SameAs(clinic.DeliveryAnchor), "the existing collector claimed the original item");
            Assert.That(clinic.Interact(ClinicTradeAction.Receive), Is.False, "a new intake cannot replace the scene");
            Assert.That(clinic.Interact(ClinicTradeAction.Deliver), Is.False, "the completed trade cannot be repeated");
            Assert.That(call.Begin("patrol-receiver", true), Is.False, "the receive cue has the audio foreground");
            int settled = clinic.State.transactions.Count;
            Assert.That(settled, Is.GreaterThan(beforeTrade));
            yield return new WaitForSecondsRealtime(.90f);
            Canvas.ForceUpdateCanvases();
            Assert.That(line.canvasRenderer.GetMesh().vertexCount, Is.GreaterThan(30), "the question is visible");
            yield return Shot("13-delivery-rin-question");
            yield return Click(counter.DialogueButton);
            StringAssert.Contains("频道没动", line.text);
            yield return new WaitForSecondsRealtime(.75f);
            yield return Shot("14-delivery-answer");
            var listener = UnityEngine.Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Single(audio => audio.isActiveAndEnabled);
            var recording = listener.gameObject.AddComponent<ReceiverDeliveryAudioProbe>();
            recording.Begin();
            yield return Click(counter.DialogueButton);
            StringAssert.Contains("23:16", line.text);
            Assert.That(counter.DialogueButton.gameObject.activeSelf, Is.False);
            yield return Shot("15-delivery-clock-2316");
            yield return Until(() => line.text.Contains("23:17"), "counter clock reaches scheduled minute");
            StringAssert.Contains("接收", bridge.Face.ScreenText);
            Assert.That(bridge.Face.GetComponent<AudioSource>().isPlaying, Is.True);
            yield return Shot("16-delivery-clock-2317");
            yield return Until(() => line.text.Contains("就这么敲"), "Rin speaks after the whole cue");
            float[] lengths = recording.SaveAndMeasure(Path.Combine(destination, "23-17-game-mix.wav"));
            UnityEngine.Object.Destroy(recording);
            TestContext.WriteLine("Listener carrier pulse lengths (seconds): " + string.Join(", ", lengths));
            Assert.That(lengths.Length, Is.EqualTo(3));
            Assert.That(lengths[0], Is.InRange(.06f, .15f));
            Assert.That(lengths[1], Is.InRange(.06f, .15f));
            Assert.That(lengths[2], Is.InRange(.30f, .49f));
            Assert.That(bridge.Face.GetComponent<AudioSource>().isPlaying, Is.False);
            yield return new WaitForSecondsRealtime(.90f);
            yield return Shot("17-delivery-recognizes-signal");
            yield return Click(counter.DialogueButton);
            Assert.That(counter.DeliveryDialogueActive, Is.False);
            yield return Until(() => clinic.ReceiveLampState == BorderRepair.TwoNight.UnifiedClinicDirector.PadLamp.On, "next intake resumes");
            Assert.That(clinic.State.transactions.Count, Is.EqualTo(settled), "settlement posts once");
            yield return new WaitForSecondsRealtime(1.38f);
            yield return Shot("18-delivery-taking-receiver");
            yield return Until(() => deliveredItem == null || !deliveredItem.activeInHierarchy, "the original receiver leaves the counter");
            Assert.That(clinic.Interact(ClinicTradeAction.Receive), Is.True, "next order can actually be accepted");
            Assert.That(clinic.Carrying && counter.DialogueVisible, Is.True, "next item and its intake dialogue are available");
            yield return null;
        }
    }
}
#endif
