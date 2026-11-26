using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.TestTools;
using NUnit.Framework;
using BorderRepair.TwoNight;

namespace BorderRepair.RepairProps.Tests
{
    public sealed partial class Berth04PlayableTests
    {
        // Same camera marks as the original fitting. Everything photographed is installed by the clinic.
        [UnityTest, Explicit("B1 production optical layout and parts terminal")]
        public IEnumerator InspectOpticalToolsLayout()
        {
            var join = Berth04Playable.Current.Join;
            var clinic = Object.FindFirstObjectByType<UnifiedClinicDirector>();
            var bench = RepairBenchV2Runtime.Current;
#if UNITY_EDITOR
            using var viewSize = new BorderRepair.RepairProps.UI.Tests.UiTestGameView();
            viewSize.Set(1280, 720);
            yield return Berth04Measure.Until(() => Screen.width == 1280 && Screen.height == 720, 15, "1280x720 Game view");
#endif
            bool old = Berth04Measure.SyncShaders();
            try
            {
                join.Walker.PlaceAt(new Vector3(1.32f, .05f, -.38f), 307f, 10f);
                for (int i = 0; i < 8; i++) yield return null;
                void Shot(Camera camera, string file)
                {
                    Berth04Measure.WarmUp(camera, () => join.Evaluate(camera));
                    Berth04Measure.Frame(camera, file + ".jpg", () => join.Evaluate(camera));
                }
                Shot(join.Eye, "optics-room");
                Assert.IsTrue(clinic.Interact(ClinicTradeAction.Receive),clinic.LastMessage);
                clinic.Counter.DismissDialogue();
                Assert.IsTrue(clinic.PlaceOnBench(),clinic.LastMessage);
                for(int i=0;i<18;i++) yield return null;
                var cam=clinic.Station.Inspector.ViewCamera;
                var rx=clinic.Station.Inspector.CurrentItem;
                Assert.IsNotNull(rx);
                var glassRenderer=rx.GetComponentsInChildren<Renderer>().First(r=>r.name=="RX_ScreenGlass");
                var dimensions=glassRenderer.bounds.size;
                var normal=dimensions.x < dimensions.z ? Vector3.right : Vector3.forward;
                var center=rx.GetComponentsInChildren<Renderer>().Where(r=>r.enabled && r is MeshRenderer)
                    .OrderByDescending(r=>r.bounds.size.sqrMagnitude).First().bounds.center;
                if(Vector3.Dot(normal,glassRenderer.bounds.center-center)<0) normal=-normal;
                float angle=Vector3.SignedAngle(Vector3.ProjectOnPlane(normal,Vector3.up),Vector3.ProjectOnPlane(-cam.transform.forward,Vector3.up),Vector3.up);
                clinic.Station.Inspector.Rotate(new Vector2(-angle,0));
                clinic.Station.Inspector.SnapToTarget();
                var meter = bench.FindProp("BV2_Tool_Meter");
                var loupe = bench.FindProp("BV2_Tool_Loupe");
                Assert.That(bench.Props.Count(p => p.name == meter.name || p.name == loupe.name), Is.EqualTo(2));
                Assert.That(bench.Leads.Count, Is.EqualTo(2));
                var receiverX = cam.WorldToViewportPoint(glassRenderer.bounds.center).x;
                var meterPoint = cam.WorldToViewportPoint(meter.transform.Find("Inclined control panel").position);
                var lensPoint = cam.WorldToViewportPoint(loupe.transform.position);
                Assert.That(meterPoint.x, Is.InRange(0f, receiverX));
                Assert.That(lensPoint.x, Is.InRange(receiverX, 1f));
                foreach (var toolPoint in new[] { meterPoint, lensPoint })
                {
                    Assert.That(toolPoint.y, Is.InRange(0f, 1f));
                    Assert.That(toolPoint.z, Is.Positive);
                }
                Shot(cam, "optics-bench");
                var terminal=bench.CrtScreen;
                var bridge=rx.GetComponent<RepairPropStationBridge>();
                var economy=Object.FindObjectsByType<RepairPropEconomyController>(FindObjectsSortMode.None)
                    .Single(s=>s.gameObject.scene==bench.gameObject.scene);
                Assert.That(economy.IsOpen,Is.False);
                yield return Berth04Measure.Until(()=>bridge.CanInteract && economy.CanOpen,15,"bench accepts input and procurement is available");
                Canvas.ForceUpdateCanvases();
                var visiblePoints=new[]{0f,-.2f,-.38f,.2f,.38f}.Select(fraction =>
                    cam.WorldToScreenPoint(terminal.TransformPoint(new Vector3(terminal.rect.width*fraction,0,0))))
                    .Where(pixel=>cam.pixelRect.Contains(pixel) && !bridge.ContextPanel.ContainsScreenPoint(pixel)).ToArray();
                Assert.IsNotEmpty(visiblePoints,$"Terminal center {cam.WorldToScreenPoint(terminal.position)}, viewport {cam.pixelRect}, drawer {bridge.ContextPanel.Shown}");
                var point=visiblePoints[0];
                Physics.SyncTransforms();
                Assert.IsTrue(Physics.Raycast(cam.ScreenPointToRay(point),out var hit,10,~0,QueryTriggerInteraction.Ignore));
                Assert.That(hit.transform.GetComponentInParent<RepairBenchProp>()?.Kind,Is.EqualTo(RepairBenchPropKind.Terminal),"hit: "+hit.transform.name);
                bridge.SendMessage("OnInspectorClicked",(Vector2)point,SendMessageOptions.RequireReceiver);
                Assert.IsTrue(economy.IsOpen,"Visible terminal glass opens procurement");
                var shop=economy.GetComponent<RepairPropShopPanel>();
                yield return Berth04Measure.Until(()=>shop.OnScreen && shop.DeviceReady,12,"procurement appears on terminal");
                yield return new WaitForSecondsRealtime(1.2f);
#if UNITY_EDITOR
                yield return viewSize.Capture(System.IO.Path.Combine(Berth04Measure.OutDir,"optics-parts-shop.png"));
#endif
                economy.Close();
                Assert.IsFalse(economy.IsOpen);
                yield return null;
            }
            finally
            {
                Berth04Measure.RestoreShaders(old);
            }
        }
    }
}
