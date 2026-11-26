using System.Linq;
using UnityEngine;

namespace BorderRepair.RepairProps
{
    // Evaluate before the seat and hand IK layers in LateUpdate. The clip animates only
    // the body, leaving the existing gaze, facial performance and finger contacts intact.
    [DefaultExecutionOrder(-40)]
    [AddComponentMenu("")]
    public sealed class RinWalkCycle : MonoBehaviour
    {
        internal const float Speed = .83f;
        const float StrideLength = .94f;
        ClinicNpc npc;
        AnimationClip clip;
        Transform hips;
        Transform[] joints;
        Quaternion[] neutral;
        float[] travel;
        Vector3 hipRest, previous;
        float weight, cycle;
        bool tracking;
        public bool Active => weight > 0f;

        void Awake()
        {
            npc = GetComponent<ClinicNpc>();
            clip = Resources.Load<AnimationClip>("Npcs/RinWalk");
            hips = GetComponentsInChildren<Transform>().First(t => t.name == "mixamorig:Hips");
            joints = hips.GetComponentsInChildren<Transform>().Where(t => IsWalkJoint(t.name)).ToArray();
            neutral = joints.Select(t => t.localRotation).ToArray();
            travel = joints.Select(t => WalkAmplitude(t.name)).ToArray();
            hipRest = hips.localPosition;
        }

        static bool IsWalkJoint(string name)
        {
            if (!name.StartsWith("mixamorig:")) return false;
            var bone = name.Substring(10).Replace("Left", "").Replace("Right", "");
            return bone == "Hips" || bone.StartsWith("Spine") || bone == "Shoulder" || bone == "Arm" ||
                   bone == "ForeArm" || bone == "Hand" || bone == "UpLeg" || bone == "Leg" || bone == "Foot" || bone == "ToeBase";
        }

        static float WalkAmplitude(string name)
        {
            if (name.EndsWith("Arm") || name.EndsWith("Hand") || name.EndsWith("Shoulder")) return .48f;
            if (name.EndsWith("Hips") || name.Contains("Spine")) return .65f;
            return .79f;
        }

        void LateUpdate()
        {
            if (clip == null) return;
            var here = transform.position;
            float distance = tracking ? Vector3.Distance(previous, here) : 0f;
            previous = here;
            tracking = true;
            if (!npc.Walking && weight == 0) return;
            weight = Mathf.MoveTowards(weight, npc.Walking ? 1f : 0f, Time.deltaTime / .22f);
            // One stride advances with the walked distance, including on the turns at the counter.
            cycle = Mathf.Repeat(cycle + distance / StrideLength, 1f);
            clip.SampleAnimation(gameObject, cycle * clip.length);
            float blend = Mathf.SmoothStep(0, 1, weight);
            hips.localPosition = Vector3.Lerp(hipRest, hips.localPosition, blend * .65f);
            for (int i = 0; i < joints.Length; ++i)
                joints[i].localRotation = Quaternion.Slerp(neutral[i], joints[i].localRotation, blend * travel[i]);
            if (weight == 0f) cycle = 0;
        }
    }
}
