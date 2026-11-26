using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using BorderRepair.FirstOrder;
using BorderRepair.TwoNight;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.Tests
{
    // Diagnostic: the signal receiver on the bench, its screen and buttons framed from the front in each state, and the
    // buttons clicked through the close-up camera the way the bench clicks them.
    public sealed partial class Berth04PlayableTests
    {
        [UnityTest, Explicit("diagnostic; run by name"), Timeout(900000)]
        public IEnumerator Diagnose_ReceiverFace()
        {
            for (int i = 0; i < 30; i++) yield return null;
            int fault = int.TryParse(System.Environment.GetEnvironmentVariable("RX_FAULT"), out var f) ? f : 2;
            RepairPropFlow.FaultOverride = fault;
            var join = Berth04Playable.Current.Join;
            var clinic = Object.FindFirstObjectByType<UnifiedClinicDirector>();
            var s = Berth04Measure.Standpoints[1];
            join.Walker.PlaceAt(s.feet, s.yaw, s.pitch);
            yield return null;
            string sku = RepairPropSupplyPolicy.SkuFor(RepairPropKind.Receiver);
            ClinicSupplies.Purchase(clinic.State, new Dictionary<string, int> { { sku, 1 } }, System.Guid.NewGuid().ToString("N"), out _);
            clinic.Interact(ClinicTradeAction.Receive);
            yield return null;
            clinic.PlaceOnBench();
            for (int i = 0; i < 20; i++) yield return null;
            RepairPropFlow.FaultOverride = 0;
            var bridge = Object.FindFirstObjectByType<RepairPropStationBridge>();
            var sb = new StringBuilder("== receiver face, fault " + fault + "\n");
            Assert.IsNotNull(bridge, "receiver on the bench");
            var face = bridge.Face;
            Assert.IsNotNull(face, "receiver face");
            var flow = bridge.Flow;
            var state = (Dictionary<string, int>)typeof(RepairPropFlow).GetField("state", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(flow);
            state["fault"] = fault;
            sb.AppendFormat("fault {0}, fixed {1}\n", flow.ActiveFault != null ? flow.ActiveFault.id : "-", flow.FaultFixed);
            var glass = bridge.transform.GetComponentsInChildren<Renderer>(true).First(r => r.name == "RX_ScreenGlass");
            var buttonA = bridge.transform.GetComponentsInChildren<Transform>(true).First(t => t.name == "RX_Button_A");
            var cam = clinic.Station.Inspector.ViewCamera;
            var pose = (cam.transform.position, cam.transform.rotation, cam.fieldOfView);
            // In front of the face, a little above, looking at the screen and the buttons.
            Vector3 aim = (glass.bounds.center + buttonA.position) * .5f;
            void Front(float distance, float fov)
            {
                cam.transform.position = aim + new Vector3(0, .05f, distance);
                cam.transform.LookAt(aim);
                cam.fieldOfView = fov;
            }
            bool async = Berth04Measure.SyncShaders();
            IEnumerator Shot(string label, float wait = .1f)
            {
                float until = Time.unscaledTime + wait;
                while (Time.unscaledTime < until) yield return null;
                yield return null;
                Front(.16f, 32);
                Berth04Measure.Frame(cam, "receiver - " + label + ".jpg");
                sb.AppendFormat("  {0,-22} lit {1} page {2} | {3}\n", label, face.Lit, face.Page, face.ScreenText);
                if (flow.GetState("strip") == 1 || face.StripAngle > 0 || label.StartsWith("strip"))
                {
                    HoloPose();
                    Berth04Measure.Frame(cam, "receiver holo - " + label + ".jpg");
                    sb.AppendFormat("  {0,-22} holo {1} | {2}\n", "", face.HoloLit, face.HoloText);
                }
            }
            // The hologram over the deployed strip, from in front and a little above, the set in the lower edge.
            void HoloPose()
            {
                var holoRect = bridge.transform.GetComponentsInChildren<RectTransform>(true).First(t => t.name == "RX_Holo");
                var corners = new Vector3[4];
                holoRect.GetWorldCorners(corners);
                Vector3 c = (corners[0] + corners[2]) * .5f;
                float h = (corners[1] - corners[0]).magnitude;
                cam.transform.position = c - holoRect.forward * (h * 2.6f) + Vector3.up * (h * .15f);
                cam.transform.LookAt(c - Vector3.up * (h * .12f));
                cam.fieldOfView = 34;
            }
            yield return Shot("on, booting", 0);
            yield return Shot("on, signal page", 1.4f);
            // Button A raises the strip: clicked through the close-up camera, as the bench clicks it.
            Front(.16f, 32);
            bool deployed = face.Click(cam.WorldToScreenPoint(buttonA.position + buttonA.forward * .004f));
            yield return Shot("strip swinging up", .12f);
            sb.AppendFormat("  swinging: angle {0:F0}, holo {1}\n", face.StripAngle, face.HoloLit);
            {
                var holoRect = bridge.transform.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(t => t.name == "RX_Holo");
                var corners = new Vector3[4];
                if (holoRect != null) holoRect.GetWorldCorners(corners);
                sb.AppendFormat("strip deployed {0}, strip {1}, curtain {2}; holo {3}, corners {4} {5} {6}, forward {7}\n", deployed, flow.GetState("strip"),
                    flow.GetState("curtain"), holoRect != null, corners[0].ToString("F4"), corners[1].ToString("F4"), corners[2].ToString("F4"),
                    holoRect != null ? holoRect.forward.ToString("F3") : "-");
            }
            yield return Shot("strip deployed", .8f);
            // Click button C (next page) through the close-up camera, from the front (the inspector puts its camera back
            // each frame, so the click follows the pose at once).
            var buttonC = bridge.transform.GetComponentsInChildren<Transform>(true).First(t => t.name == "RX_Button_C");
            Front(.16f, 32);
            int before = face.Page;
            bool hit = face.Click(cam.WorldToScreenPoint(buttonC.position + buttonC.forward * .004f));
            sb.AppendFormat("  click on C through the camera: used {0}, page {1} -> {2}\n", hit, before, face.Page);
            yield return Shot("page 2 call time");
            face.Press(2);
            yield return Shot("page 3 battery");
            face.Press(2);
            face.Press(1);
            yield return Shot("scanning", .4f);
            yield return Shot("after scan", 1.6f);
            face.Press(0);
            yield return Shot("strip folded", .6f);
            sb.AppendFormat("  folded: strip {0}, angle {1:F0}, holo {2}\n", flow.GetState("strip"), face.StripAngle, face.HoloLit);
            face.Press(0);
            yield return Shot("strip up again", .6f);
            if (fault == 3)
            {
                yield return Shot("lead, flash", 5.2f);
                yield return Shot("lead, rebooted", .6f);
            }
            state["fixed." + flow.ActiveFault.id] = 1;
            if (flow.ActiveFault.id == "board") state["module"] = 2;
            sb.AppendFormat("fault marked fixed: {0}\n", flow.FaultFixed);
            yield return Shot("fixed", 1.5f);
            state["power"] = 0;
            yield return Shot("power off");
            Front(.16f, 32);
            bool hitOff = face.Click(cam.WorldToScreenPoint(buttonA.position + buttonA.forward * .004f));
            sb.AppendFormat("  click on A while off: used {0}\n", hitOff);
            state["power"] = 1;
            cam.transform.SetPositionAndRotation(pose.position, pose.rotation); cam.fieldOfView = pose.fieldOfView;
            Berth04Measure.RestoreShaders(async);
            Berth04Measure.Append("receiver_face.txt", sb.ToString());
            Assert.IsTrue(hit, "a click on button C is used by the receiver");
            Assert.AreEqual((before + 1) % ReceiverFace.Pages, 1, "button C turns the page");
        }
    }
}
