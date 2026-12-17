using UnityEngine;

namespace BorderRepair.RepairProps
{
    /// <summary>Rigid chair mechanisms and the companion patient pose sampled from the same fitted Blender scene.</summary>
    public sealed class B1FittedChair : MonoBehaviour
    {
        [System.Serializable]
        public struct Sample
        {
            public Vector3 position;
            public Quaternion rotation;
            public Vector3 scale;
        }

        public Transform[] tracks;
        public Sample[] motion;
        public Vector3[] hips;
        public Quaternion[] joints;
        public int jointCount;
        float last = -1;

        void Frames(float seated, out int a, out int b, out float t)
        {
            float frame = (1 - Mathf.Clamp01(seated)) * (hips.Length - 1);
            a = Mathf.FloorToInt(frame);
            b = Mathf.Min(a + 1, hips.Length - 1);
            t = frame - a;
        }

        public void SetRecline(float seated)
        {
            if (seated == last) return;
            last = seated;
            Frames(seated, out var a, out var b, out var t);
            for (int i = 0; i < tracks.Length; i++)
            {
                var start = motion[a * tracks.Length + i];
                var end = motion[b * tracks.Length + i];
                tracks[i].SetLocalPositionAndRotation(Vector3.Lerp(start.position, end.position, t),
                    Quaternion.Slerp(start.rotation, end.rotation, t));
                tracks[i].localScale = Vector3.Lerp(start.scale, end.scale, t);
            }
        }

        public Vector3 HipPosition(float seated)
        {
            Frames(seated, out var a, out var b, out var t);
            return transform.TransformPoint(Vector3.Lerp(hips[a], hips[b], t));
        }

        public Quaternion JointRotation(SurgeryPatientRuntime.Bone bone, float seated)
        {
            Frames(seated, out var a, out var b, out var t);
            return Quaternion.Slerp(joints[a * jointCount + (int)bone], joints[b * jointCount + (int)bone], t);
        }
    }
}
