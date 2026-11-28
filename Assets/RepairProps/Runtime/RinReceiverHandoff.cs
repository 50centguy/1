using System.Linq;
using BorderRepair.TwoNight;
using UnityEngine;

namespace BorderRepair.RepairProps
{
    // The receiver stays under its trade zone. Pickup can interrupt the gesture at any time.
    [AddComponentMenu("")]
    public sealed class RinReceiverHandoff : MonoBehaviour
    {
        const float SetDown = 1.18f;
        const float LetGo = SetDown + .24f;
        const float ClearTray = LetGo + .38f;
        UnifiedClinicDirector clinic;
        ClinicNpc npc;
        RightArm arm;
        Transform item;
        GameObject settledReceiver;
        Renderer[] surfaces;
        Vector3 shellCenter, initialPosition;
        float halfWidth, frontDepth, elapsed, release;
        Quaternion initialRotation;
        bool retracting;

        public void Bind(UnifiedClinicDirector director, ClinicNpc customer)
        {
            clinic = director;
            npc = customer;
            arm = new RightArm(GetComponentsInChildren<Transform>());
        }

        void LateUpdate()
        {
            if (clinic == null || npc == null) return;
            if (retracting)
            {
                release = Mathf.MoveTowards(release, 1f, Time.deltaTime / .48f);
                arm.Retract(release);
                if (release >= 1f)
                {
                    // An early pickup may already have sent Rin to the waiting bench.
                    if (settledReceiver != null && clinic.PendingReceiveItem == settledReceiver &&
                        !npc.Walking && gameObject.scene.path == Berth04Playable.PlayableClinicScene)
                    {
                        var aside = ClinicLayout.D(ClinicLayout.Station.Counter, new Vector3(-.10f, 0f, .76f));
                        var facePlayer = ClinicLayout.D(ClinicLayout.Station.Counter, new Vector3(-.30f, 0f, -1f));
                        npc.WalkTo(new[] { transform.position + aside }, facePlayer);
                    }
                    Destroy(this);
                }
                return;
            }
            if (!clinic.Initialized) return;
            var pending = clinic.ReceiveLampState == UnifiedClinicDirector.PadLamp.On ? clinic.PendingReceiveItem : null;
            if (pending == null || (item != null && item != pending.transform))
            {
                if (item != null) EndOffer();
                return;
            }
            if (item == null) Take(pending.transform);
            if (!npc.Walking)
            {
                elapsed += Time.deltaTime;
                npc.HandlingLookTarget = elapsed < SetDown + .12f ? item : null;
                float concentrate = Ramp(.03f, .42f) * (1f - Ramp(SetDown, LetGo + .10f));
                float blink = Ramp(LetGo - .04f, LetGo + .045f) * (1f - Ramp(LetGo + .085f, LetGo + .22f));
                npc.FacePerformance?.SetHandling(concentrate, blink, Ramp(LetGo + .07f, ClearTray));
            }
            PlaceReceiver();
            if (elapsed >= ClearTray)
            {
                var repairCase = clinic.Station.Session.CurrentCase;
                RinCounterGreeting.Play(npc, repairCase?.customerStatement, item);
                // The tray now owns the resting pose. Leave it there while the right hand withdraws.
                settledReceiver = item.gameObject;
                item = null;
                EndOffer();
            }
        }

        float Ramp(float start, float end) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, elapsed));

        void Take(Transform pending)
        {
            item = pending;
            initialPosition = item.localPosition;
            initialRotation = item.localRotation;
            surfaces = item.GetComponentsInChildren<Renderer>().Where(r => r.enabled && r.gameObject.activeInHierarchy).ToArray();
            var shell = surfaces.First(r => r.name == "RX_FrontShell");
            shellCenter = item.InverseTransformPoint(shell.transform.TransformPoint(shell.localBounds.center));
            halfWidth = shell.localBounds.extents.x * shell.transform.lossyScale.x;
            frontDepth = shell.localBounds.extents.z * shell.transform.lossyScale.z;
        }

        void PlaceReceiver()
        {
            var forward = npc.ModelForward;
            var right = Vector3.Cross(Vector3.up, forward);
            var frame = Quaternion.LookRotation(forward);
            float extend = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.10f, .90f, elapsed));
            float lower = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.64f, SetDown, elapsed));
            var carry = transform.position + frame * new Vector3(.115f, 1.085f, .135f);
            item.rotation = frame * Quaternion.Euler(Mathf.Lerp(-53f, -90f, extend), Mathf.Lerp(6f, -8f, extend), 0);
            var destination = clinic.ReceiveAnchor.position - forward * .058f + right * .029f;
            var center = Vector3.Lerp(carry, destination, extend);
            center.y = carry.y + .042f * Mathf.Sin(Mathf.PI * extend);
            item.position += center - item.TransformPoint(shellCenter);
            if (lower > 0f)
            {
                float bottom = float.PositiveInfinity;
                foreach (var r in surfaces) bottom = Mathf.Min(bottom, r.bounds.min.y);
                item.position += Vector3.up * ((clinic.TradeSupportWorldY(clinic.ReceiveAnchor) - bottom) * lower);
            }

            // Work in the receiver's frame so the finger pads stay planted through the tilt.
            var edge = item.TransformPoint(shellCenter) + item.rotation * new Vector3(halfWidth, 0f, frontDepth);
            float open = Mathf.InverseLerp(LetGo, LetGo + .19f, elapsed);
            float pull = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(LetGo + .13f, ClearTray, elapsed));
            var away = (right * .052f + Vector3.up * .063f - forward * .095f) * pull;
            arm.Grip(edge + away, item.rotation, right * .36f - forward * .32f + Vector3.down, open, pull);
        }

        public void EndOffer()
        {
            if (retracting || arm == null) return;
            retracting = true;
            npc.HandlingLookTarget = null;
            npc.FacePerformance?.FinishHandling();
            arm.Remember();
            RestorePending();
        }

        void RestorePending()
        {
            if (item != null && clinic != null && item.parent == clinic.ReceiveAnchor)
                item.SetLocalPositionAndRotation(initialPosition, initialRotation);
            item = null;
        }

        void OnDestroy()
        {
            if (npc != null)
            {
                npc.HandlingLookTarget = null;
                npc.FacePerformance?.FinishHandling();
            }
            RestorePending();
        }

        internal sealed class RightArm
        {
            readonly Transform upper, elbow, hand;
            readonly Quaternion palmBasis;
            readonly Vector3 wristToKnuckle;
            readonly Finger[] digits;
            readonly Transform[] joints;
            readonly Quaternion[] rest, last;

            public RightArm(Transform[] bones)
            {
                Transform Joint(string suffix) => bones.First(t => t.name == "mixamorig:Right" + suffix);
                upper = Joint("Arm"); elbow = Joint("ForeArm"); hand = Joint("Hand");
                var knuckles = Joint("HandMiddle1").position - hand.position;
                var across = Joint("HandIndex1").position - Joint("HandPinky1").position;
                var palm = Vector3.Cross(knuckles, across).normalized;
                palmBasis = Quaternion.Inverse(hand.rotation) * Quaternion.LookRotation(knuckles, palm);
                wristToKnuckle = Quaternion.Inverse(hand.rotation) * knuckles;
                digits = new[] {
                    new Finger(Joint("HandThumb1"), new Vector3(-.014f, .044f, .005f), true),
                    new Finger(Joint("HandIndex1"), new Vector3(.007f, -.023f, -.011f)),
                    new Finger(Joint("HandMiddle1"), new Vector3(.007f, -.006f, -.019f)),
                    new Finger(Joint("HandRing1"), new Vector3(.007f, .014f, -.020f)),
                    new Finger(Joint("HandPinky1"), new Vector3(.007f, .033f, -.015f))
                };
                joints = new[] { upper, elbow, hand }.Concat(digits.SelectMany(d => d.Bones)).ToArray();
                rest = joints.Select(j => j.localRotation).ToArray();
                last = new Quaternion[joints.Length];
            }

            public void Grip(Vector3 edge, Quaternion frame, Vector3 pole, float open, float pull)
            {
                var wrist = frame * Quaternion.LookRotation(new Vector3(.1f, -.65f, -.75f),
                    new Vector3(-.97f, -.15f, -.1f)) * Quaternion.Inverse(palmBasis);
                var target = edge + frame * new Vector3(.028f, .018f, .024f) - wrist * wristToKnuckle;
                upper.localRotation = rest[0];
                elbow.localRotation = rest[1];
                float a = Vector3.Distance(upper.position, elbow.position);
                float b = Vector3.Distance(elbow.position, hand.position);
                var line = target - upper.position;
                var direction = line.normalized;
                float distance = Mathf.Clamp(line.magnitude, Mathf.Abs(a - b) + .001f, a + b - .001f);
                float along = (a * a + distance * distance - b * b) / (2f * distance);
                var bend = Vector3.ProjectOnPlane(pole, direction).normalized;
                var joint = upper.position + direction * along + bend * Mathf.Sqrt(Mathf.Max(0, a * a - along * along));
                upper.rotation = Quaternion.FromToRotation(elbow.position - upper.position, joint - upper.position) * upper.rotation;
                elbow.rotation = Quaternion.FromToRotation(hand.position - elbow.position, target - elbow.position) * elbow.rotation;
                hand.rotation = wrist;
                foreach (var digit in digits) digit.Place(edge, frame, open, pull);
            }

            // Solve the two proximal links towards the last knuckle, then aim the glove pad at
            // its own contact. Rin has a thumb end marker, but the other four chains end at DIP.
            sealed class Finger
            {
                public Transform[] Bones { get; }
                readonly Quaternion[] neutral;
                readonly Vector3 padDirection, contact;
                readonly bool thumb;
                readonly float padLength;

                public Finger(Transform root, Vector3 contact, bool thumb = false)
                {
                    var mid = root.GetChild(0);
                    var distal = mid.GetChild(0);
                    Bones = new[] { root, mid, distal };
                    neutral = Bones.Select(b => b.localRotation).ToArray();
                    this.contact = contact;
                    this.thumb = thumb;
                    var tip = distal.childCount > 0 ? distal.GetChild(0).position - distal.position
                        : (distal.position - mid.position) * .78f;
                    padDirection = Quaternion.Inverse(distal.rotation) * tip.normalized;
                    padLength = tip.magnitude;
                }

                public void Place(Vector3 edge, Quaternion frame, float open, float pull)
                {
                    for (int i = 0; i < Bones.Length; ++i) Bones[i].localRotation = neutral[i];
                    var root = Bones[0]; var mid = Bones[1]; var distal = Bones[2];
                    float lift = Mathf.SmoothStep(0f, 1f, thumb ? Mathf.InverseLerp(.24f, 1f, open) : open);
                    var clear = thumb ? new Vector3(.005f, .003f, .022f) : new Vector3(.026f, -.010f, .004f);
                    var pad = edge + frame * (contact + clear * lift);
                    var endDirection = frame * (thumb ? new Vector3(-.62f, -.24f, -.75f)
                        : new Vector3(-.83f + lift * .65f, -.38f, -.40f - lift * .50f)).normalized;
                    var line = pad - endDirection * padLength - root.position;
                    float a = Vector3.Distance(root.position, mid.position);
                    float b = Vector3.Distance(mid.position, distal.position);
                    float distance = Mathf.Clamp(line.magnitude, Mathf.Abs(a - b) + .0001f, a + b - .0001f);
                    var direction = line.normalized;
                    float along = (a * a + distance * distance - b * b) / (2f * distance);
                    var outward = frame * (thumb ? new Vector3(-.35f, -.9f, .35f) : new Vector3(1f, -.30f, .18f));
                    var bend = Vector3.ProjectOnPlane(outward, direction).normalized;
                    var toMid = direction * along + bend * Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
                    root.rotation = Quaternion.FromToRotation(mid.position - root.position, toMid) * root.rotation;
                    mid.rotation = Quaternion.FromToRotation(distal.position - mid.position,
                        root.position + direction * distance - mid.position) * mid.rotation;
                    distal.rotation = Quaternion.FromToRotation(distal.rotation * padDirection, endDirection) * distal.rotation;
                    for (int i = 0; i < Bones.Length; ++i)
                        Bones[i].localRotation = Quaternion.Slerp(Bones[i].localRotation, neutral[i], pull);
                }
            }

            public void BlendFromRest(float weight)
            {
                for (int i = 0; i < joints.Length; ++i)
                    joints[i].localRotation = Quaternion.Slerp(rest[i], joints[i].localRotation, weight);
            }

            public void Remember()
            {
                for (int i = 0; i < joints.Length; i++) last[i] = joints[i].localRotation;
            }

            public void Retract(float t)
            {
                for (int i = 0; i < joints.Length; i++)
                {
                    float blend = i >= 3 ? Mathf.SmoothStep(0f, 1f, t * 2.5f) : Mathf.SmoothStep(0f, 1f, t);
                    joints[i].localRotation = Quaternion.Slerp(last[i], rest[i], blend);
                }
            }
        }
    }
}
