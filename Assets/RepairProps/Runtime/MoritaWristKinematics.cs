using UnityEngine;

namespace BorderRepair.RepairProps
{
    internal static class MoritaWristKinematics
    {
        internal const float Upper = .145f, Fore = .155f, Slide = .132f;
        // The rod has fixed length Slide. Its exposed travel changes as it moves
        // inside the fore sleeve. Unreachable requests stop at the physical limit.
        internal static void Solve(Vector3 mount, Vector3 target, Vector3 pole, float a, float b,
            float maxSlide, out Vector3 elbow, out Vector3 end, out float travel)
        {
            var delta = target - mount;
            float distance = delta.magnitude;
            var forward = distance > .00001f ? delta / distance : Vector3.down;
            travel = Mathf.Clamp(distance - (a + b) * .91f, 0, maxSlide);
            float lower = b + travel;
            float reach = Mathf.Clamp(distance, Mathf.Abs(a - lower) + .00001f, a + lower - .00001f);
            end = mount + forward * reach;
            var bend = Vector3.ProjectOnPlane(pole, forward);
            if (bend.sqrMagnitude < .00001f) bend = Vector3.ProjectOnPlane(Vector3.right, forward);
            if (bend.sqrMagnitude < .00001f) bend = Vector3.ProjectOnPlane(Vector3.forward, forward);
            float along = Mathf.Clamp((a*a + reach*reach - lower*lower)/(2*reach), -a, a);
            elbow = mount + forward * along + bend.normalized * Mathf.Sqrt(Mathf.Max(0, a*a-along*along));
        }
    }
}
