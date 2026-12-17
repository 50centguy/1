using UnityEngine;

namespace BorderRepair.RepairProps
{
    public sealed partial class SurgeryPatientRuntime
    {
        // Each motion starts at the pose supplied by the chair/approach. Enter() captures
        // the last evaluated pose, so sitting down or standing up blends from the actual gesture.
        float GestureEase(float begin, float end) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(begin, end, phaseTime));

        void TapLockedWrist()
        {
            var pose = StandingAt(StandPoint(), SideDir);
            float present = GestureEase(.06f, .78f) - .37f * GestureEase(2.74f, 3.25f);
            float glance = GestureEase(1.94f, 2.38f);
            pose.Set(Bone.Chest, 0, 16 * present);
            pose.Set(Bone.RightUpperArm, -25 * present, -9 * present, 6 - 16 * present)
                .Set(Bone.RightLowerArm, -76 * present)
                .Set(Bone.Neck, 20 * glance, 10 * glance, 3 * glance);
            SetPose(pose);

            float reach = GestureEase(.32f, .96f) - GestureEase(2.48f, 3.22f);
            float taps = GestureEase(1.04f, 1.16f) - GestureEase(1.18f, 1.36f)
                       + GestureEase(1.48f, 1.60f) - GestureEase(1.63f, 1.84f);
            var forearm = bones[Bone.RightLowerArm];
            var contact = forearm.TransformPoint(new Vector3(-.028f, -.208f, .025f));
            PlaceLeftKnuckles(contact + bones[Bone.Hips].up * (.069f * (1 - taps)), reach);
        }

        void TryLightArm()
        {
            var pose = SitEdge();
            float load = GestureEase(.12f, .50f);
            float overshoot = GestureEase(.46f, .86f);
            float settle = GestureEase(1.26f, 1.94f);
            float retry = GestureEase(2.40f, 3.29f);
            float rest = GestureEase(3.58f, 4.57f);
            pose.Set(Bone.Spine, 6 - 8 * load + 8 * settle)
                .Set(Bone.Chest, 4, -6 * (load - settle), -5 * (load - settle))
                .Set(Bone.RightUpperArm, -38 - 24 * overshoot + 20 * settle - 13 * retry + 17 * rest, 0, 10)
                .Set(Bone.RightLowerArm, -46 - 34 * overshoot + 37 * settle - 19 * retry + 16 * rest)
                .Set(Bone.Neck, -6 + 18 * (GestureEase(.85f, 1.15f) - rest), 14 * (overshoot - rest));
            SetPose(pose);

            float support = GestureEase(.91f, 1.37f) - GestureEase(2.13f, 2.65f);
            var wrist = bones[Bone.RightLowerArm].TransformPoint(new Vector3(-.019f, -.205f, -.025f));
            PlaceLeftKnuckles(wrist - Vector3.up * .032f, support);
        }

        // Solve in world space against the moving right forearm. The painted mesh extends
        // beyond the imported left wrist pivot; the contact point is on the fingers.
        void PlaceLeftKnuckles(Vector3 goal, float weight, bool followElbow = false)
        {
            if (weight <= 0) return;
            var upper = bones[Bone.LeftUpperArm];
            var lower = bones[Bone.LeftLowerArm];
            var hand = bones[Bone.LeftHand];
            Vector3 tip = hand.TransformPoint(Vector3.down * .075f);
            Vector3 target = Vector3.Lerp(tip, goal, weight);
            float arm = Vector3.Distance(upper.position, lower.position);
            float forearm = Vector3.Distance(lower.position, tip);
            Vector3 direction = (target - upper.position).normalized;
            float distance = Mathf.Clamp(Vector3.Distance(target, upper.position),
                Mathf.Abs(arm - forearm) + .001f, arm + forearm - .001f);
            float along = (arm * arm - forearm * forearm + distance * distance) / (2 * distance);
            var hips = bones[Bone.Hips];
            Vector3 pole = Vector3.ProjectOnPlane(-hips.right - hips.up * .60f + hips.forward * .12f, direction).normalized;
            if (followElbow)
            {
                var currentBend = Vector3.ProjectOnPlane(lower.position - upper.position, direction);
                if (currentBend.sqrMagnitude > .000001f) pole = currentBend.normalized;
            }
            Vector3 elbow = upper.position + direction * along + pole * Mathf.Sqrt(Mathf.Max(0, arm * arm - along * along));
            upper.rotation = Quaternion.FromToRotation(lower.position - upper.position, elbow - upper.position) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(hand.TransformPoint(Vector3.down * .075f) - lower.position,
                upper.position + direction * distance - lower.position) * lower.rotation;
        }
    }
}
