using System.Linq;
using BorderRepair.TwoNight;
using UnityEngine;

namespace BorderRepair.RepairProps
{
    [AddComponentMenu("")]
    public sealed class RinReceiverCollection : MonoBehaviour
    {
        ClinicNpc npc;
        Transform item;
        RinReceiverHandoff.RightArm arm;
        Vector3 centerLocal, trayCenter;
        const float StowedAt = 2.30f;
        const float LeaveAt = StowedAt + .38f;
        Quaternion trayRotation;
        float halfWidth, frontDepth, elapsed;
        Vector3[] exit;
        ReceiverDeliveryBeat story;
        bool departing;

        internal void Prepare(ClinicNpc actor, Transform receiver, Renderer shell, UnifiedClinicDirector clinic, Vector3 forward)
        {
            npc = actor;
            item = receiver;
            centerLocal = item.InverseTransformPoint(shell.transform.TransformPoint(shell.localBounds.center));
            halfWidth = shell.localBounds.extents.x * shell.transform.lossyScale.x;
            frontDepth = shell.localBounds.extents.z * shell.transform.lossyScale.z;
            var frame = Quaternion.LookRotation(forward);
            trayRotation = frame * Quaternion.Euler(-90f, -8f, 0);
            item.rotation = trayRotation;
            var anchor = clinic.DeliveryAnchor;
            var destination = anchor.position + frame * new Vector3(.029f, 0, -.058f);
            item.position += destination - item.TransformPoint(centerLocal);
            var surfaces = item.GetComponentsInChildren<Renderer>().Where(r => r.enabled && r.gameObject.activeInHierarchy);
            item.position += Vector3.up * (clinic.TradeSupportWorldY(anchor) - surfaces.Min(r => r.bounds.min.y));
            trayCenter = item.TransformPoint(centerLocal);
        }

        internal void Claim(Vector3[] route, TwoNightCounterDirector counter)
        {
            exit = route;
            item.SetParent(transform.parent, true);
            foreach (var collider in item.GetComponentsInChildren<Collider>()) collider.enabled = false;
            var face = item.GetComponent<ReceiverFace>();
            if (counter != null && face?.ShowsOriginalRecord == true)
                story = new ReceiverDeliveryBeat(npc, counter, face);
        }

        void LateUpdate()
        {
            if (exit == null) return;
            if (item == null) { story?.Finish(); return; }
            bool atCounter = !npc.Walking && GetComponent<RinWaitingSeat>() == null;
            if (story?.HoldWhilePlaying(atCounter) == true) return;
            if (departing)
            {
                if (!npc.Walking) Destroy(gameObject);
                return;
            }
            if (!atCounter) return;
            if (arm == null) arm = new RinReceiverHandoff.RightArm(GetComponentsInChildren<Transform>());
            elapsed += Time.deltaTime;
            if (!item.gameObject.activeSelf)
            {
                arm.Retract(Mathf.InverseLerp(StowedAt, LeaveAt, elapsed));
                if (elapsed >= LeaveAt)
                {
                    departing = true;
                    npc.LookTarget = null;
                    npc.WalkTo(exit, exit.Last() - transform.position);
                }
                return;
            }
            var forward = npc.ModelForward;
            var frame = Quaternion.LookRotation(forward);
            var lift = Ramp(.88f, 1.22f);
            var draw = Ramp(1.08f, 1.78f);
            var carry = transform.position + frame * new Vector3(.115f, 1.085f, .135f);
            var center = Vector3.Lerp(trayCenter + Vector3.up * (.11f * lift), carry, draw);
            var carryRotation = frame * Quaternion.Euler(-53f, 6f, 0);
            float tuck = Ramp(1.62f, StowedAt);
            var belt = transform.position + frame * new Vector3(.17f, .88f, .065f);
            center = Vector3.Lerp(center, belt, tuck);
            carryRotation = Quaternion.Slerp(carryRotation, frame * Quaternion.Euler(-9f, 58f, -7f), tuck);
            item.rotation = Quaternion.Slerp(trayRotation, carryRotation, draw);
            item.position += center - item.TransformPoint(centerLocal);

            var right = frame * Vector3.right;
            var edge = center + item.rotation * new Vector3(halfWidth, 0, frontDepth);
            float open = 1f - Ramp(.51f, .79f);
            arm.Grip(edge + Vector3.up * (.05f * (1f - Ramp(.30f, .55f))), item.rotation,
                right * .36f - forward * .32f + Vector3.down, open, 0);
            arm.BlendFromRest(Ramp(0, .53f));
            npc.HandlingLookTarget = elapsed < 1.5f ? item : null;
            if (elapsed >= StowedAt)
            {
                arm.Remember();
                item.gameObject.SetActive(false);
            }
        }

        float Ramp(float begin, float end) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(begin, end, elapsed));

        void OnDisable() => story?.Finish();

        void OnDestroy()
        {
            if (exit != null && item != null) Destroy(item.gameObject);
        }
    }
}