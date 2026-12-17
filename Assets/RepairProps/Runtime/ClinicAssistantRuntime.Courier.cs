using System.Collections;
using System.Linq;
using BorderRepair.TwoNight;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BorderRepair.RepairProps
{
    // UNIT 07 at the door, in the B1: after the first order nobody walks in with the next one. A drone brings it to the
    // gate, UNIT 07 takes it there and sets it on the receiving pad; a repaired item goes out the same way. It carries by a
    // lifting bar in its right jaws, the item strapped below (its arm fills the parts tray).
    //   item handed over (and Morita gone) -> [finished item off the delivery pad] -> doorway -> [drone takes it, comes back
    //   with] the next order -> receiving pad -> dock.
    // Until it is on the pad, UnifiedClinicDirector.NextOrderHeld keeps the order back. Whatever interrupts the trip
    // (the counter closing, F5, a run-out clock) puts the order on the pad, so the night can always go on.
    public sealed partial class ClinicAssistantRuntime
    {
        public const string Fetching = "七号去门口接下一件了，马上回来。";
        const float PadGap = .42f;        // the grip short of the pad, over the customers' side
        const float Reach = .14f;         // the drone's hook in front of the grip: its line clears the body
        // Where the right jaws hold a bar, in the hold anchor's frame (the parts tray's handle; Y along the bar, Z up).
        static readonly Vector3 GripLocal = new Vector3(.1516f, .0302f, .092f);
        // Around the open end of the counter, over the angled wing, to the customers' side and the doorway (root positions).
        static readonly Vector3 WingTop = new Vector3(1.10f, 1.62f, -1.12f), WingOut = new Vector3(1.10f, 1.34f, -1.90f),
            WingDown = new Vector3(1.0f, 1.12f, -2.20f), MidFloor = new Vector3(.30f, 1.12f, -2.62f), TurnFloor = new Vector3(-.15f, 1.12f, -2.78f);
        static readonly Vector3 DoorGrip = new Vector3(-.05f, 1.20f, -3.82f);
        const float DoorLimit = -3.58f;   // the engines stay inside the door frame
        static readonly Quaternion South = Quaternion.Euler(0, 180, 0), North = Quaternion.identity;

        /// <summary>The orders after the first come by drone and go out with UNIT 07.</summary>
        public static bool CourierOn => MoritaArrival.Enabled && Current != null && Current.engaged && Current.CanFetch;
        bool CanFetch => InB1 && robot != null && holdAnchor != null && overlay != null &&
            Berth04Playable.Current != null && Berth04Playable.Current.Ready;

        /// <summary>The next order is still to be fetched.</summary>
        public bool TripDue => tripDue || trip != null && !tripSettled;

        bool tripDue, tripSettled;
        float tripAge, pace = 1;
        Coroutine trip;
        CourierDrone drone;
        CourierCargo outbound, inbound;
        CargoSling sling;
        Transform bar;
        Transform parcelParent;
        Vector3 parcelPosition, parcelScale;
        Quaternion parcelRotation;
        Collider[] parcelColliders;

        void BindCourier()
        {
            if (clinic == null) return;
            clinic.ItemDelivered += OnItemDelivered;
            if (clinic.Counter != null) clinic.Counter.IntakeNote = data => CourierOn && data != null && ClinicNpcRuntime.NpcForCase(data.caseId) != "Rin" ? "寄修单　" : null;
        }

        void UnbindCourier()
        {
            if (clinic == null) return;
            clinic.ItemDelivered -= OnItemDelivered;
            if (clinic.Counter != null) clinic.Counter.IntakeNote = null;
        }

        /// <summary>The order on the pad or on the bench came by drone.</summary>
        bool CourierOrder => CourierOn && clinic.State.ActiveTrade != null && clinic.State.ActiveTrade.queueIndex > 0;

        // Runs inside the hand-over, before the next order's parcel would be put on the tray.
        void OnItemDelivered(string caseId, GameObject item)
        {
            if (!CourierOn || tripDue || trip != null && !tripSettled || clinic.State.phase != TwoNightPhase.Night1Counter || !clinic.NextOrderDue) return;
            var cases = clinic.Station.Session.Shift.cases;
            int next = clinic.State.ActiveTrade.queueIndex + 1;
            if (next >= cases.Count || ClinicNpcRuntime.NpcForCase(cases[next].caseId) == "Rin") return;
            if (item != null && ClinicNpcRuntime.NpcForCase(caseId) != "Rin")
            {
                foreach (var c in item.GetComponentsInChildren<Collider>()) c.enabled = false;
                outbound = Wrap(item, gameObject.scene);
            }
            if (clinic.NextOrderHeld == null) clinic.NextOrderHeld = Fetching;
            tripDue = true; tripAge = 0;
        }

        void CourierUpdate()
        {
            if (!TripDue || Time.timeScale == 0 || ClinicStartScreenRuntime.Blocking || MoritaArrival.HoldsCalls && trip == null) return;
            tripAge += Time.deltaTime;
            if (trip == null)
            {
                var npcs = ClinicNpcRuntime.Current;
                if (tripAge > .8f && !Busy && (npcs == null || !npcs.Collecting))
                {
                    tripDue = tripSettled = false; tripAge = 0; Busy = true;
                    trip = StartCoroutine(Fetch());
                }
                else if (tripAge > 75) SkipTrip();
            }
            else if (tripAge > 90) SkipTrip();
        }

        /// <summary>Puts the next order on the pad at once (also the F5 play-test key).</summary>
        public bool SkipTrip()
        {
            if (!TripDue || MoritaArrival.HoldsCalls) return false;
            bool flying = trip != null;
            EndTrip();
            if (!flying) return true;
            StopAllCoroutines();
            Busy = false;
            robot.SetPositionAndRotation(homePosition, homeRotation);
            overlay.RightWeight = overlay.LeftWeight = 0; overlay.JawOpen = 0;
            return true;
        }

        // Nothing left in the air, the order on the pad.
        void EndTrip()
        {
            bool owed = TripDue;
            tripDue = false; tripSettled = true; trip = null; pace = 1;
            if (outbound != null) { if (outbound.pivot != null) Destroy(outbound.pivot.gameObject); outbound = null; }
            SettleParcel();
            if (drone != null) Destroy(drone.gameObject);
            drone = null;
            DropBar();
            if (owed && clinic != null && clinic.NextOrderHeld == Fetching) clinic.NextOrderHeld = null;
        }

        // ---- the trip -----------------------------------------------------------------------------------------------

        IEnumerator Fetch()
        {
            lastActivity = Time.unscaledTime;
            bool carryOut = outbound != null;
            SayGroup(carryOut ? "courier-out" : "courier-go");
            TakeBar();
            yield return Blend(Unfold, 0, 1, .9f);
            pace = 1.4f;
            var overDock = new Vector3(homePosition.x, DockOut.y, homePosition.z);
            yield return Fly(homeRotation, homePosition, overDock, DockOut, WestLane, EastLane, CounterLane);
            yield return Turn(homeRotation, South, CounterLane);
            // Where the jaws are, from the robot (carry pose).
            var hold = Quaternion.Inverse(South) * (Grip - CounterLane);
            var door = DoorGrip - South * hold;
            door = new Vector3(Mathf.Clamp(door.x, -.2f, .2f), Mathf.Clamp(door.y, 1.0f, 1.25f), Mathf.Max(door.z, DoorLimit));

            drone = CourierDrone.Launch();
            if (drone == null)
            {
                // No drone over this street: the order is simply there.
                yield return Fly(South, CounterLane, EastLane, WestLane, DockOut, overDock, homePosition);
                yield return Docked();
                yield break;
            }
            if (!carryOut) TakeParcel();
            StartCoroutine(drone.Arrive());

            yield return Fly(South, CounterLane, WingTop, WingOut, WingDown, MidFloor);
            if (carryOut)
            {
                yield return Turn(South, North, MidFloor);
                var pickUp = Stand(outbound, hold);
                yield return Fly(North, MidFloor, pickUp);
                if (outbound.pivot != null)
                {
                    sling.Reach(outbound);
                    yield return new WaitForSeconds(.45f);
                    yield return Carry(outbound, CargoSling.Hang(Grip, outbound), North);
                    sling.Take(outbound, 0);
                }
                yield return Fly(North, pickUp, TurnFloor);
                yield return Turn(North, South, TurnFloor);
                yield return GiveWay(door);
                yield return Fly(South, TurnFloor, door);
            }
            else
            {
                yield return GiveWay(door);
                yield return Fly(South, MidFloor, door);
            }

            // In the doorway. The drone is over the landing by now, or nearly.
            yield return new WaitForSeconds(.4f);
            while (!drone.Waiting) yield return null;
            yield return drone.Over(Exchange);
            if (carryOut)
            {
                yield return drone.Hoist(drone.DropTo(Exchange.y), 1f);
                if (outbound.pivot != null)
                {
                    sling.Let();
                    drone.Attach(outbound, .6f);
                    yield return new WaitForSeconds(.75f);
                }
                yield return drone.Hoist(CourierDrone.CarryDrop, .8f);
                yield return drone.BackToStreet();
                drone.Detach();
                if (outbound.pivot != null) Destroy(outbound.pivot.gameObject);
                outbound = null;
                TakeParcel();
                yield return drone.ReturnFromStreet();
                yield return drone.Over(Exchange);
            }
            yield return drone.Hoist(drone.DropTo(Exchange.y), 1.1f);
            if (inbound != null)
            {
                drone.Detach();
                sling.Take(inbound, .6f);
                yield return new WaitForSeconds(.75f);
            }
            yield return drone.Hoist(CourierDrone.CarryDrop, .6f);
            StartCoroutine(drone.Leave());
            SayGroup("courier-back");

            yield return Fly(South, door, TurnFloor);
            yield return Turn(South, North, TurnFloor);
            if (inbound != null)
            {
                var setDown = Stand(inbound, hold);
                yield return GiveWay(setDown);
                yield return Fly(North, TurnFloor, setDown);
                sling.Reach(inbound);
                yield return Carry(inbound, inbound.basePosition, North);
                sling.Let();
                yield return new WaitForSeconds(.4f);
                SettleParcel();
            }
            tripSettled = true;
            if (clinic.NextOrderHeld == Fetching) clinic.NextOrderHeld = null;

            yield return Fly(North, robot.position, MidFloor, WingDown, WingOut, WingTop, CounterLane);
            yield return Turn(North, homeRotation, CounterLane);
            yield return Fly(homeRotation, CounterLane, EastLane, WestLane, DockOut, overDock, homePosition);
            yield return Docked();
        }

        IEnumerator Docked()
        {
            yield return Blend(Unfold, 1, 0, .9f);
            DropBar();
            robot.SetPositionAndRotation(homePosition, homeRotation);
            pace = 1; Busy = false;
            lastActivity = Time.unscaledTime;
            if (!tripSettled) EndTrip();
            trip = null;
        }

        void Unfold(float k)
        {
            overlay.RightWeight = overlay.LeftWeight = k;
            if (bar != null) bar.localScale = Vector3.one * Mathf.Max(.001f, k);
        }

        // Hovering on the customers' side with the cargo just above a pad's edge, facing it.
        Vector3 Stand(CourierCargo cargo, Vector3 hold)
        {
            var at = new Vector3(cargo.basePosition.x, cargo.basePosition.y + .05f + cargo.size.y + CargoSling.Drop, cargo.basePosition.z - PadGap) - North * hold;
            at.x = Mathf.Max(at.x, -1.15f);   // off the left wall
            return at;
        }

        Vector3 Grip => holdAnchor.TransformPoint(GripLocal);
        Vector3 Exchange => Grip + Vector3.ProjectOnPlane(robot.forward, Vector3.up).normalized * Reach;

        // The lifting bar in the jaws, its two reels below it.
        void TakeBar()
        {
            overlay.JawOpen = 0;
            bar = new GameObject("UNIT07 lifting bar").transform;
            bar.SetParent(holdAnchor, false);
            bar.localPosition = GripLocal;
            var rod = CourierDrone.Part(PrimitiveType.Cylinder, bar, crateMaterial);
            rod.localScale = new Vector3(.010f, .075f, .010f);
            foreach (float y in new[] { -.062f, .062f })
            {
                var reel = CourierDrone.Part(PrimitiveType.Cube, bar, stripeMaterial);
                reel.localPosition = new Vector3(0, y, -.012f);
                reel.localScale = new Vector3(.026f, .022f, .030f);
            }
            sling = new CargoSling(transform, stripeMaterial);
        }

        void DropBar()
        {
            if (bar != null) Destroy(bar.gameObject);
            bar = null;
            sling?.Dispose();
            sling = null;
        }

        // Waits a little while the player stands where it wants to go.
        IEnumerator GiveWay(Vector3 spot)
        {
            for (float t = 0; t < 8 && clinic.RoomCamera != null; t += Time.deltaTime)
            {
                var to = clinic.RoomCamera.transform.position - spot; to.y = 0;
                if (to.magnitude > .95f) yield break;
                yield return null;
            }
        }

        // ---- cargo ----------------------------------------------------------------------------------------------------

        static CourierCargo Wrap(GameObject item, Scene scene)
        {
            var b = new Bounds(item.transform.position, Vector3.zero);
            bool any = false;
            foreach (var r in item.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || !(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
                if (any) b.Encapsulate(r.bounds); else { b = r.bounds; any = true; }
            }
            var pivot = new GameObject("UNIT07 cargo").transform;
            SceneManager.MoveGameObjectToScene(pivot.gameObject, scene);
            pivot.position = new Vector3(b.center.x, b.min.y, b.center.z);
            item.transform.SetParent(pivot, true);
            return new CourierCargo { pivot = pivot, item = item, size = b.size, basePosition = pivot.position };
        }

        // The next order's parcel, as it will lie on the pad, hung on the drone.
        void TakeParcel()
        {
            var parcel = clinic.BringNextOrder();
            if (parcel == null) return;
            parcelParent = parcel.transform.parent;
            parcelPosition = parcel.transform.localPosition; parcelRotation = parcel.transform.localRotation; parcelScale = parcel.transform.localScale;
            parcelColliders = parcel.GetComponentsInChildren<Collider>().Where(c => c.enabled).ToArray();
            foreach (var c in parcelColliders) c.enabled = false;
            inbound = Wrap(parcel, drone.gameObject.scene);   // the street's scene: never hidden by the door's culling
            drone.Attach(inbound);
        }

        void SettleParcel()
        {
            if (inbound == null) return;
            if (inbound.item != null && parcelParent != null)
            {
                var t = inbound.item.transform;
                t.SetParent(parcelParent, false);
                t.localPosition = parcelPosition; t.localRotation = parcelRotation; t.localScale = parcelScale;
                foreach (var c in parcelColliders) if (c != null) c.enabled = true;
            }
            if (inbound.pivot != null) Destroy(inbound.pivot.gameObject);
            inbound = null;
        }

        void SeatCargo()
        {
            if (sling == null || holdAnchor == null) return;
            var forward = Vector3.ProjectOnPlane(robot.forward, Vector3.up);
            sling.Tick(Grip, Quaternion.LookRotation(forward.sqrMagnitude > 1e-4f ? forward : Vector3.forward), Time.deltaTime);
        }

        // Straight up, across, straight down (as TransferCrate).
        IEnumerator Carry(CourierCargo cargo, Vector3 target, Quaternion rotation)
        {
            Vector3 start = cargo.pivot.position;
            float clearance = Mathf.Max(start.y, target.y) + .03f;
            var path = new[] { start, new Vector3(start.x, clearance, start.z), new Vector3(target.x, clearance, target.z), target };
            float length = 0;
            for (int i = 1; i < path.Length; i++) length += Vector3.Distance(path[i - 1], path[i]);
            var fromRotation = cargo.pivot.rotation;
            yield return Blend(t =>
            {
                if (cargo.pivot != null) cargo.pivot.SetPositionAndRotation(Along(path, length * t), Quaternion.Slerp(fromRotation, rotation, t));
            }, 0, 1, length / Speed + .4f);
        }
    }
}
