using System;
using UnityEngine;

namespace BorderRepair.RepairProps
{
    [DisallowMultipleComponent]
    public sealed class B1BenchToolRestPoints : MonoBehaviour
    {
        [Serializable]
        struct Placement
        {
            [Tooltip("Name of the B1 repair bench prop created by the existing bench setup.")]
            public string tool;
            [Tooltip("Move or rotate this Transform in the Scene view to set where the tool rests.")]
            public Transform point;
        }

        [SerializeField] Placement[] placements = Array.Empty<Placement>();

        public bool TryGetPose(string tool, out Pose pose)
        {
            if (TryGetPoint(tool, out var point))
            {
                pose = new Pose(point.position, point.rotation);
                return true;
            }
            pose = Pose.identity;
            return false;
        }

        public bool TryGetPoint(string tool, out Transform point)
        {
            foreach (var placement in placements)
            {
                if (placement.tool != tool || !placement.point) continue;
                point = placement.point;
                return true;
            }
            point = null;
            return false;
        }

#if UNITY_EDITOR
        public void ReplacePoint(Transform previous, Transform replacement)
        {
            for (int i = 0; i < placements.Length; i++)
                if (placements[i].point == previous) placements[i].point = replacement;
        }

        [UnityEditor.DrawGizmo(UnityEditor.GizmoType.Selected | UnityEditor.GizmoType.InSelectionHierarchy)]
        static void DrawRestPoints(B1BenchToolRestPoints authoring, UnityEditor.GizmoType gizmoType)
        {
            if (Application.isPlaying) return;
            var old = Gizmos.color;
            Gizmos.color = new Color(.28f, .9f, .77f);
            foreach (var placement in authoring.placements)
            {
                if (!placement.point) continue;
                var point = placement.point;
                Gizmos.DrawWireSphere(point.position, .025f);
                Gizmos.DrawRay(point.position, point.forward * .07f);
                UnityEditor.Handles.Label(point.position + Vector3.up * .068f, point.name);
            }
            Gizmos.color = old;
        }
#endif
    }
}
