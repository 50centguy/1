#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using BorderRepair.Data;
using BorderRepair.TwoNight;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using static BorderRepair.RepairProps.UI.Tests.ReceiverServiceManualTests;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.UI.Tests
{
    public sealed class B1BenchOpticsTests
    {
        readonly ReceiverServiceManualTests scene = new ReceiverServiceManualTests();

        [UnitySetUp]
        public IEnumerator SetUp() => scene.SetUp();

        [UnityTearDown]
        public IEnumerator TearDown() => scene.TearDown();

        static IEnumerator Move(MouseState input)
        {
            InputSystem.QueueStateEvent(Mouse.current, input);
            yield return null;
            yield return null;
        }

        static void Apply(RepairPropStationBridge bridge, string id)
        {
            var command = bridge.Flow.Definition.FindCommand(id);
            Assert.That(bridge.SelectTarget(command.target) && bridge.ExecuteFromPanel(id), Is.True, id);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator OpticalToolsShareReceiverBench()
        {
            var clinic = scene.Clinic;
            var manual = scene.Manual;
            var output = Path.Combine(Environment.GetEnvironmentVariable("EXTERIOR_OUT") ?? Path.GetTempPath(), "berth04_playable");
            IEnumerator Shot(string name) => scene.GameView.Capture(Path.Combine(output, "optics-" + name + ".png"));
            Assert.That(clinic.Interact(ClinicTradeAction.Receive), Is.True, clinic.LastMessage);
            clinic.Counter.DismissDialogue();
            Assert.That(clinic.PlaceOnBench(), Is.True);
            var bench = RepairBenchV2Runtime.Current;
            var station = clinic.Station;
            var inspector = station.Inspector;
            var camera = inspector.ViewCamera;
            var bridge = inspector.CurrentItem.GetComponent<RepairPropStationBridge>();
            var meter = bench.FindProp("BV2_Tool_Meter");
            var loupe = bench.FindProp("BV2_Tool_Loupe");
            var cleaning = Object.FindFirstObjectByType<ClinicCleaningController>();
            var shop = Object.FindObjectsByType<RepairPropEconomyController>(FindObjectsSortMode.None)
                .Single(s => s.gameObject.scene == bench.gameObject.scene);
            yield return Until(() => bridge.CanInteract && cleaning.StagedCleaning && shop.CanOpen, "B1 receiver workstation ready");
            RepairPropWorkspaceLayout.AutoHide = true;
            RepairPropWorkspaceLayout.Pinned = false;
            RepairPropFeel.Enabled = true;
            yield return Move(new MouseState { position = new Vector2(500, 370) });
            yield return new WaitForSecondsRealtime(.5f);
            void CheckVisual(Transform owner, string key)
            {
                var r=owner.GetComponentsInChildren<MeshRenderer>().Single(m => m.sharedMaterial!=null &&
                    m.GetComponent<MeshFilter>()?.sharedMesh?.name==key);
                Assert.That(r.enabled && !r.forceRenderingOff, Is.True,key);
                Assert.That(r.sharedMaterial.mainTexture, Is.Not.Null,key);
                Debug.Log($"[Workbench V4] {key} visible on {owner.name}, {r.GetComponent<MeshFilter>().sharedMesh.triangles.Length/3} tris");
            }
            CheckVisual(meter.transform,"meter");
            CheckVisual(loupe.transform,"loupe");
            CheckVisual(bench.FindProp("BV2_Tool_Screwdriver").transform,"driver");
            CheckVisual(bench.FindProp("BV2_Tool_Spudger").transform,"pick");
            var ring = loupe.GetComponentsInChildren<MeshFilter>().Single(m=>m.sharedMesh?.name=="loupe").sharedMesh;
            var vertices = ring.vertices;
            var indices = ring.triangles;
            float Area(Vector3 a, Vector3 b) => a.x*b.y-a.y*b.x;
            for(int i=0;i<indices.Length;i+=3)
            {
                var a=vertices[indices[i]]; var b=vertices[indices[i+1]]; var c=vertices[indices[i+2]];
                float ab=Area(a,b), bc=Area(b,c), ca=Area(c,a);
                Assert.False(ab*bc>0 && bc*ca>0, "An opaque triangle crosses the optical axis.");
            }
            var meterHome = meter.transform.position;
            var lensHome = loupe.transform.position;
            var blackHome = bench.Leads.Probe(1).position;
            var red = bench.Leads.Probe(0);
            var redTip = red.Find(red.name + "_Tip");
            Assert.That(redTip, Is.Not.Null);

            Vector2 Pick(RepairBenchProp prop)
            {
                Physics.SyncTransforms();
                foreach (var c in prop.GetComponentsInChildren<Collider>().Where(c => c.enabled))
                {
                    var bounds = c.bounds;
                    foreach (float x in new[] { 0f, -.35f, .35f, -.7f, .7f })
                    foreach (float y in new[] { 0f, -.4f, .4f })
                    {
                        var axis = camera.transform.right;
                        float width = Vector3.Dot(new Vector3(Mathf.Abs(axis.x), Mathf.Abs(axis.y), Mathf.Abs(axis.z)), bounds.extents);
                        var world = bounds.center + axis * (x * width) + Vector3.up * (y * bounds.extents.y);
                        var pixel = camera.WorldToScreenPoint(world);
                        if (pixel.z > 0 && camera.pixelRect.Contains(pixel) && !bridge.ContextPanel.ContainsScreenPoint(pixel) &&
                            Physics.Raycast(camera.ScreenPointToRay(pixel), out var hit, 10, ~0, QueryTriggerInteraction.Ignore) &&
                            hit.transform.GetComponentInParent<RepairBenchProp>() == prop) return pixel;
                    }
                }
                Assert.Fail("No visible click target on " + prop.name);
                return default;
            }

            yield return scene.ClickAt(Pick(bench.Props.Single(p => p.Kind == RepairBenchPropKind.Terminal)));
            yield return Until(() => shop.IsOpen && shop.GetComponent<RepairPropShopPanel>().DeviceReady, "terminal procurement");
            Assert.That(bridge.CanInteract, Is.False);
            yield return Shot("procurement");
            shop.Close();
            yield return Until(() => bridge.CanInteract, "return from parts terminal");

            // Use the same rear-cover orientation as the accepted cleaning run.
            var cover = bridge.Flow.GetObject("RX_RearCover").GetComponent<Renderer>();
            var rear = cover.transform.TransformDirection(Vector3.back);
            float yaw = Vector3.SignedAngle(Vector3.ProjectOnPlane(rear, Vector3.up),
                Vector3.ProjectOnPlane(camera.transform.position - cover.bounds.center, Vector3.up), Vector3.up);
            inspector.Rotate(new Vector2(-yaw, 24f));
            inspector.SnapToTarget();
            yield return scene.ClickAt(Pick(loupe));
            var work = (Vector2)camera.WorldToScreenPoint(cover.bounds.center);
            yield return Move(new MouseState { position = work });
            yield return Until(() => loupe.InHand && Vector3.Distance(loupe.transform.position, lensHome) > .08f, "lens leaves the cradle");
            Assert.That(loupe.GetComponentsInChildren<Collider>().Any(c => c.enabled), Is.False);
            Assert.That(station.ActiveTool.HasValue, Is.False);
            yield return scene.ClickAt(work);
            Assert.That(bridge.LastInspected, Is.Not.Null, "part inspection through the open lens");
            yield return Shot("inspection");

            yield return scene.ClickAt(Pick(bench.FindProp("BV2_Tool_Cleaner")));
            yield return Until(() => cleaning.Cleaning && !loupe.InHand, "brush replaces the loupe");
            Assert.That(ReceiverServiceManual.CanUseAtBench(bridge), Is.False);
            yield return Shot("cleaning");
            yield return Move(new MouseState { position = work }.WithButton(MouseButton.Right));
            yield return Move(new MouseState { position = work });
            yield return Until(() => !cleaning.Cleaning && bridge.CanInteract, "return brush");
            yield return Until(() => Vector3.Distance(loupe.transform.position, lensHome) < .004f, "head redocked");

            yield return scene.ClickAt(Pick(meter));
            yield return Move(new MouseState { position = work });
            yield return Until(() => meter.InHand && station.ActiveTool == RepairActionType.ServiceModule, "red probe selected");
            Assert.That(Vector3.Distance(meter.transform.position, meterHome), Is.LessThan(.001f));
            yield return scene.Click("RX_VisorManual");
            Assert.That(manual.ReaderOpen, Is.True);
            yield return scene.Click("RX_Page2");
            yield return scene.Click("RX_PinP2");
            Assert.That(manual.PointPinned && !manual.ReaderOpen, Is.True);
            Assert.That(station.ActiveTool, Is.EqualTo(RepairActionType.ServiceModule));

            Apply(bridge, "test.signal");
            Apply(bridge, "test.identity");
            Apply(bridge, "power.off");
            Apply(bridge, "fixture.disconnect");
            for (int i = 1; i <= 4; i++) Apply(bridge, "remove.RX_CoverScrew_0" + i);
            Apply(bridge, "cover.remove");
            yield return Until(() => !bridge.BenchPresentation.IsAnimating, "cover removed");
            yield return scene.ClickAt(Pick(meter));
            Assert.That(bridge.SelectTarget("RX_Mainboard") && bridge.Perform("measure.board", false), Is.True);
            var gesture = bridge.Gesture;
            yield return Until(() => gesture.Busy && gesture.WidgetShowing, "board measurement");
            Assert.That(GameObject.Find("RX_VisorManual").GetComponent<Button>().interactable, Is.False);
            var target = gesture.AnchorScreen;
            var from = target + gesture.Logic.Holster * gesture.CanvasScale;
            yield return Move(new MouseState { position = from });
            yield return Move(new MouseState { position = from }.WithButton(MouseButton.Left));
            yield return Move(new MouseState { position = target, delta = target - from }.WithButton(MouseButton.Left));
            yield return Until(() => Vector2.Distance(camera.WorldToScreenPoint(redTip.position), target) < 12,
                "physical red tip reaches the marked board point during drag");
            yield return Shot("board-probe");
            yield return Move(new MouseState { position = target });
            yield return Until(() => !gesture.Busy && bridge.Flow.Reading(bridge.Flow.Definition.FindProbe("board")) != 0,
                "release on P2 commits the diagnostic reading");
            Assert.That(Vector3.Distance(meter.transform.position, meterHome), Is.LessThan(.001f));
            Assert.That(Vector3.Distance(bench.Leads.Probe(1).position, blackHome), Is.LessThan(.002f));
            Assert.That(Vector3.Distance(bench.Leads.Cable(0).Last(), red.position), Is.LessThan(.005f));
            yield return Until(() => bridge.CanInteract && manual.PointPinned, "the pinned page returns after the measurement settles");
        }
    }
}
#endif
