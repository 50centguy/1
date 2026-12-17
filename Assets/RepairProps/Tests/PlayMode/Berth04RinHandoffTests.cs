using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BorderRepair.FirstOrder;
using BorderRepair.TwoNight;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.Tests
{
    public sealed partial class Berth04PlayableTests
    {
        static void RepairWaitingReceiver(GameObject receiver)
        {
            var flow = receiver.GetComponent<RepairPropFlow>();
            for (int i = 0; i < 80 && !flow.Completed; ++i)
            {
                var command = RepairPropWorkflowStatus.NextCommand(flow);
                Assert.That(command, Is.Not.Null, RepairPropWorkflowStatus.NextStep(flow));
                Assert.That(flow.TryExecute(command.id, command.target, command.tool), Is.True, flow.LastFeedback);
            }
            Assert.That(flow.Completed, Is.True);
        }

        [UnityTest]
        public IEnumerator Receiver_HandedOverAtCounter_RemainsInPlayerPossession()
        {
            MoritaArrival.Enabled = false;   // the next order follows at once
            var clinic = Object.FindFirstObjectByType<UnifiedClinicDirector>();
            var sku = RepairPropSupplyPolicy.SkuFor(RepairPropKind.Receiver);
            Assert.That(ClinicSupplies.Purchase(clinic.State, new Dictionary<string, int> { { sku, 1 } },
                Guid.NewGuid().ToString("N"), out string reason), Is.True, reason);

            var join = Berth04Playable.Current.Join;
            var stand = Berth04Measure.Standpoints[0];
            join.Walker.PlaceAt(stand.feet + Vector3.back * .68f, stand.yaw, stand.pitch);
            var runtime = ClinicNpcRuntime.Current;
            yield return Berth04Measure.Until(() => runtime.Customer != null && !runtime.Customer.Walking, 65, "customer reaches counter");
            Assert.That(runtime.Customer.NpcName, Is.EqualTo("Rin"));
            var rin = runtime.Customer;
            var item = clinic.Station.Inspector.CurrentItem;
            var renderers = item.GetComponentsInChildren<Renderer>();
            var supportY = clinic.TradeSupportWorldY(clinic.ReceiveAnchor);
            float Bottom() => renderers.Where(r => r.enabled && r.gameObject.activeInHierarchy).Min(r => r.bounds.min.y);
            yield return Berth04Measure.Until(() => Bottom() > supportY + .045f, 5, "receiver in hand");
            var bones = runtime.Customer.GetComponentsInChildren<Transform>();
            var rightWrist = bones.Single(t => t.name == "mixamorig:RightHand");
            var leftElbow = bones.Single(t => t.name == "mixamorig:LeftForeArm");
            var gait = rin.GetComponent<RinWalkCycle>();
            yield return Berth04Measure.Until(() => !gait.Active, 3, "finished blending out of the approach walk");
            var leftRest = leftElbow.localRotation;
            yield return Berth04Measure.Until(() => Mathf.Abs(Bottom() - supportY) < .001f &&
                Vector3.Dot(item.transform.forward, Vector3.up) > .99f, 5, "receiver lies on tray with screen up");
            var settled = item.transform.position;
            var wristAtContact = rightWrist.position;
            yield return Berth04Measure.Until(() => runtime.Customer.GetComponent<RinReceiverHandoff>() == null, 3, "grip released");
            Assert.That(Vector3.Distance(settled, item.transform.position), Is.LessThan(.001f));
            Assert.That(Vector3.Distance(wristAtContact, rightWrist.position), Is.GreaterThan(.12f));
            Assert.That(Quaternion.Angle(leftRest, leftElbow.localRotation), Is.LessThan(.05f));
            var glass = renderers.Single(r => r.name == "RX_ScreenGlass");
            join.Walker.LookAt(glass.bounds.center);
            yield return null;
            Physics.SyncTransforms();
            var ray = join.Eye.ViewportPointToRay(new Vector3(.5f, .5f));
            var hit = Physics.RaycastAll(ray, join.Walker.Reach, ~0, QueryTriggerInteraction.Collide)
                .OrderBy(h => h.distance)
                .First(h => !(h.collider is CharacterController) && h.collider.GetComponent<FirstPersonBlocker>() == null &&
                    (h.collider.GetComponentInParent<ClinicTradeZone>() != null || !h.collider.isTrigger));
            Assert.That(item.transform.parent, Is.SameAs(clinic.ReceiveAnchor));
            var zone = hit.collider.GetComponentInParent<ClinicTradeZone>();
            Assert.That(zone.Action, Is.EqualTo(ClinicTradeAction.Receive));
            Assert.That(zone.Activate(), Is.True, clinic.LastMessage);
            yield return new WaitForSeconds(.6f); // verify that later frames leave pickup ownership intact
            Assert.That(clinic.CarriedItem, Is.SameAs(item));
            Assert.That(clinic.PlaceOnBench(), Is.True, clinic.LastMessage);
            Assert.That(clinic.Station.Inspector.CurrentItem, Is.SameAs(item));

            yield return Berth04Measure.Until(() => rin != null &&
                rin.TryGetComponent<RinWaitingSeat>(out var seat) && seat.Seated, 18, "Rin sits on the B1 waiting bench");
            Assert.That(runtime.Customer, Is.SameAs(rin));
            Assert.That(clinic.TradeState, Is.EqualTo(ClinicTradeState.InRepair));

            RepairWaitingReceiver(item);
            yield return Berth04Measure.Until(() => clinic.DeliverLampState != UnifiedClinicDirector.PadLamp.Off, 5, "repair verified");
            yield return Berth04Measure.Until(() => rin.Walking && gait.Active, 5, "walking back from the bench");
            var chest = bones.Single(t => t.name == "mixamorig:Spine2");
            var freeArm = bones.Single(t => t.name == "mixamorig:LeftArm");
            var chestStart = chest.localRotation;
            var armStart = freeArm.localRotation;
            yield return Berth04Measure.Until(() => rin.Walking && Quaternion.Angle(chestStart, chest.localRotation) > 1f &&
                Quaternion.Angle(armStart, freeArm.localRotation) > 4f, 4, "chest and free arm move with the stride");
            yield return Berth04Measure.Until(() => rin.GetComponent<RinWaitingSeat>() == null && !rin.Walking,
                20, "Rin stands up and walks to collect the receiver");
            Assert.That(runtime.Customer, Is.SameAs(rin));
            Assert.That(item.transform.parent, Is.SameAs(clinic.DeliveryAnchor));
            Assert.That(clinic.Interact(ClinicTradeAction.Deliver), Is.True, clinic.LastMessage);
            Assert.That(clinic.Station.Inspector.CurrentItem, Is.Null);
            Assert.That(clinic.Interact(ClinicTradeAction.Deliver), Is.False, "a handover settles once");
            var onTray = glass.bounds.center;
            yield return Berth04Measure.Until(() => item.activeInHierarchy && glass.bounds.center.y > onTray.y + .045f,
                5, "Rin lifts the receiver before stowing it");
            Assert.That(Vector3.Distance(rightWrist.position, glass.bounds.center), Is.LessThan(.25f));
            yield return Berth04Measure.Until(() => !item.activeInHierarchy, 3, "receiver stowed at the belt");
            Assert.That(rin.Walking, Is.False);
            Assert.That(Vector3.Distance(item.transform.position, rin.transform.position + Vector3.up * .88f), Is.LessThan(.4f));
            yield return Berth04Measure.Until(() => rin.Walking, 2, "Rin leaves empty-handed");
            Assert.That(clinic.PendingReceiveItem, Is.Not.Null);
            yield return new WaitForSeconds(.45f);
            Assert.That(item.activeInHierarchy, Is.False);
            Assert.That(clinic.Interact(ClinicTradeAction.Receive), Is.True, clinic.LastMessage);
            var nextItem = clinic.CarriedItem;
            Assert.That(nextItem, Is.Not.Null.And.Not.SameAs(item));
            yield return Berth04Measure.Until(() => rin == null && item == null, 10, "Rin leaves with the receiver");
            Assert.That(clinic.CarriedItem, Is.SameAs(nextItem));
        }
    }
}
