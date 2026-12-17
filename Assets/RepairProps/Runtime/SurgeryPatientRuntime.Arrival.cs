using System;
using UnityEngine;

namespace BorderRepair.RepairProps
{
    // Morita's way in from the street (MoritaArrival): he walks up to the open gate, knocks on the jamb with the locked
    // hand, and waits there with the dead arm cradled until the player calls him in.
    public sealed partial class SurgeryPatientRuntime
    {
        static readonly Vector3 StreetPoint = new Vector3(.34f, 0, -4.45f), DoorPoint = new Vector3(.50f, 0, -3.74f);
        public static readonly Vector3 DoorJamb = new Vector3(.85f, 1.2f, -3.52f);
        const float KnockEvery = 16f;
        static readonly float[] KnockHits = { .62f, 1.14f };

        bool visiting;
        float doorTime;

        /// <summary>He came through the door as a customer: he does not leave the table before the operation is done.</summary>
        public bool Visiting => visiting;
        /// <summary>Seconds spent in the current phase.</summary>
        public float PhaseTime => phaseTime;
        /// <summary>The player has answered the door: he stops knocking and turns his head to them.</summary>
        public bool Answered { get; set; }
        /// <summary>Keeps him standing at the bedside after the operation (he still has something to say).</summary>
        public bool HoldAtBedside { get; set; }
        /// <summary>What the top line says while he waits at the door (null: nothing).</summary>
        public string DoorHint { get; set; }
        /// <summary>Each time the locked hand hits the jamb.</summary>
        public event Action Knocked;

        /// <summary>Brings him up to the door from the street; he waits there for Invite.</summary>
        public bool BeginAtDoor() => Bring(true);

        /// <summary>Calls him in from the door: he walks to the table and takes the usual way onto it.</summary>
        public bool Invite()
        {
            if (phase != Phase.AtDoor) return false;
            path.Clear();
            path.AddRange(InPath);
            path.Add(StandPoint());
            walkFacing = Vector3.forward;
            Enter(Phase.ComeIn);
            return true;
        }

        void WaitAtDoor()
        {
            float before = doorTime;
            doorTime += Time.deltaTime;
            if (doorTime >= KnockEvery && !Answered) { doorTime = 0; before = -1; }
            float t = doorTime, hit = 0;
            float Ease(float begin, float end) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(begin, end, t));
            foreach (float at in KnockHits)
            {
                hit += Ease(at - .10f, at) - Ease(at, at + .18f);
                if (before < at && t >= at) Knocked?.Invoke();
            }
            float raise = Ease(.10f, .50f) - Ease(1.45f, 2.05f), hold = 1 - raise;

            float turn = 0;
            var view = Camera.main;
            if (Answered && view != null)
            {
                var to = view.transform.position - bones[Bone.Hips].position;
                to.y = 0;
                if (to.sqrMagnitude > .01f) turn = Mathf.Clamp(Vector3.SignedAngle(Vector3.forward, to, Vector3.up), -40, 40);
            }
            var pose = StandingAt(DoorPoint, Vector3.forward);
            pose.Set(Bone.RightUpperArm, -20 * hold - 34 * raise, -7 * hold, -6 * hold + (22 + 8 * hit) * raise)
                .Set(Bone.RightLowerArm, -61 * hold + (-70 + 14 * hit) * raise)
                .Set(Bone.Neck, 8 * hold * (Answered ? 0 : 1), turn);
            Blend(pose, .5f);
            var wrist = bones[Bone.RightLowerArm].TransformPoint(new Vector3(-.019f, -.205f, -.025f));
            PlaceLeftKnuckles(wrist - Vector3.up * .032f, hold * GestureEase(.15f, .75f));
        }
    }
}
