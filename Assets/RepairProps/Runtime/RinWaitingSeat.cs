using System.Linq;
using UnityEngine;

namespace BorderRepair.RepairProps
{
    // The B1 bench faces the counter. Work from its visible seat, not the old hidden proxy chairs.
    [AddComponentMenu("")]
    public sealed class RinWaitingSeat : MonoBehaviour
    {
        ClinicNpc npc;
        Transform hips, spine;
        Vector3 restHips, seat, front;
        Quaternion restSpine;
        Limb[] legs, arms;
        float lower;
        RinWalkCycle walk;
        bool returning;
        Vector3[] onward;
        Vector3 onwardFacing;
        public bool Seated => !returning && lower >= 1f;

        internal static bool FindBench(out Vector3 middle)
        {
            middle = default;
            var group = GameObject.Find("B1 - waiting bench and cartons");
            var bench = group != null ? group.transform.Find("Bench2 (kit)") : null;
            if (bench == null || !bench.TryGetComponent<Renderer>(out var renderer)) return false;
            var b = renderer.bounds;
            middle = new Vector3(b.center.x - .05f, b.min.y + .57f * b.size.y, b.center.z);
            if (bench.TryGetComponent<MeshCollider>(out var surface) &&
                surface.Raycast(new Ray(middle + Vector3.up, Vector3.down), out var hit, 1.5f))
                middle.y = hit.point.y;
            return true;
        }

        internal void Enter(ClinicNpc actor, Vector3 middle, Vector3 aisle, bool resume)
        {
            npc = actor;
            seat = middle;
            front = Vector3.left;
            walk = actor.GetComponent<RinWalkCycle>();
            var feet = seat + front * .405f;
            feet.y = aisle.y;
            if (resume)
            {
                transform.position = feet;
                npc.Face(front);
                lower = 1f;
            }
            else npc.WalkTo(new[] { aisle, feet }, feet - aisle);
        }

        void BindSeatPose()
        {
            var bones = npc.GetComponentsInChildren<Transform>();
            Transform Bone(string name) => bones.First(t => t.name == "mixamorig:" + name);
            hips = Bone("Hips");
            spine = Bone("Spine");
            restHips = hips.localPosition;
            restSpine = spine.localRotation;
            legs = new Limb[2];
            arms = new Limb[2];
            for (int i = 0; i < 2; ++i)
            {
                string side = i == 0 ? "Left" : "Right";
                legs[i] = new Limb(Bone(side+"UpLeg"), Bone(side+"Leg"), Bone(side+"Foot"));
            }
        }

        internal void WalkOn(Vector3[] path, Vector3 facing)
        {
            returning = true;
            onward = path;
            onwardFacing = facing;
            if (lower <= 0f) StartOnward();
        }

        void StartOnward()
        {
            npc.WalkTo(onward, onwardFacing);
            onward = null;
        }

        void LateUpdate()
        {
            if (npc == null) return;
            var f = npc.ModelForward;
            if (npc.Walking || (returning && onward == null))
            {
                if (returning && !npc.Walking && !walk.Active) Destroy(this);
                return;
            }
            if (walk.Active) return;
            if (legs == null) BindSeatPose();
            // Pivot in the clear space in front of the seat, then lower the pelvis behind planted boots.
            float turn = Vector3.SignedAngle(f, front, Vector3.up);
            npc.Face(Quaternion.AngleAxis(Mathf.Clamp(turn, -180f*Time.deltaTime, 180f*Time.deltaTime), Vector3.up) * f);
            if (Mathf.Abs(turn) < 6f || returning)
                lower = Mathf.MoveTowards(lower, returning ? 0f : 1f, Time.deltaTime / .78f);
            float sit = Mathf.SmoothStep(0, 1, lower);
            PoseLegs(npc.ModelForward, sit);
            if (sit > 0 || arms[0] != null) PoseUpperBody(npc.ModelForward, sit);
            if (returning && lower == 0f) StartOnward();
        }

        void PoseLegs(Vector3 f, float sit)
        {
            hips.localPosition = restHips;
            var mid = (legs[0].Root.position + legs[1].Root.position) * .5f;
            hips.position += (seat + Vector3.up * .080f - mid) * sit;
            for (int i = 0; i < 2; ++i)
            {
                var leg = legs[i];
                leg.Reset();
                var ankle = leg.Tip.position - (seat + Vector3.up * .080f - mid) * sit;
                var rotation = leg.Tip.rotation;
                if (sit > 0)
                {
                    leg.Reach(ankle, f);
                    leg.Tip.rotation = rotation;
                }
            }
        }

        void PoseUpperBody(Vector3 f, float sit)
        {
            spine.localRotation = restSpine;
            var side = Vector3.Cross(Vector3.up, f);
            spine.rotation = Quaternion.AngleAxis((5f + 11f*Mathf.Sin(Mathf.PI*sit))*sit, side) * spine.rotation;
            if (arms[0] == null)
            {
                var bones = npc.GetComponentsInChildren<Transform>();
                Transform Joint(string suffix) => bones.First(t=>t.name=="mixamorig:"+suffix);
                for (int i=0; i<2; ++i)
                {
                    string s=i==0?"Left":"Right";
                    arms[i]=new Limb(Joint(s+"Arm"),Joint(s+"ForeArm"),Joint(s+"Hand"));
                    var hand=arms[i].Tip;
                    var fingers=Joint(s+"HandMiddle1").position-hand.position;
                    var across=Joint(s+"HandIndex1").position-Joint(s+"HandPinky1").position;
                    arms[i].PalmBasis=Quaternion.Inverse(hand.rotation)*Quaternion.LookRotation(fingers,
                        Vector3.Cross(fingers,across)*(i==0?-1f:1f));
                }
            }
            for (int i=0;i<2;++i)
            {
                var arm=arms[i];
                arm.Reset();
                if (sit <= 0f) continue;
                var knee=legs[i].Mid.position;
                var target=knee-f*.16f+Vector3.up*.125f+side*(i==0?-.025f:.025f);
                var relaxed=arm.Tip.rotation;
                arm.Reach(Vector3.Lerp(arm.Tip.position,target,sit),-f+side*(i==0?-.65f:.65f)-Vector3.up*.4f);
                arm.Tip.rotation=Quaternion.Slerp(relaxed,Quaternion.LookRotation(f-Vector3.up*.18f,Vector3.down)
                    *Quaternion.Inverse(arm.PalmBasis),sit);
            }
        }

        sealed class Limb
        {
            public readonly Transform Root, Mid, Tip;
            readonly Quaternion rootRest, midRest, tipRest;
            public Quaternion PalmBasis;
            public Limb(Transform root, Transform mid, Transform tip)
            {
                Root=root; Mid=mid; Tip=tip;
                rootRest=root.localRotation; midRest=mid.localRotation; tipRest=tip.localRotation;
            }
            public void Reset()
            {
                Root.localRotation=rootRest; Mid.localRotation=midRest; Tip.localRotation=tipRest;
            }
            public void Reach(Vector3 target, Vector3 bend)
            {
                var line=target-Root.position;
                var dir=line.normalized;
                float a=Vector3.Distance(Root.position,Mid.position), b=Vector3.Distance(Mid.position,Tip.position);
                float dist=Mathf.Clamp(line.magnitude,Mathf.Abs(a-b)+.0001f,a+b-.0001f);
                float along=(a*a+dist*dist-b*b)/(2f*dist);
                var toMid=dir*along + Vector3.ProjectOnPlane(bend,dir).normalized*Mathf.Sqrt(Mathf.Max(0,a*a-along*along));
                Root.rotation=Quaternion.FromToRotation(Mid.position-Root.position,toMid)*Root.rotation;
                Mid.rotation=Quaternion.FromToRotation(Tip.position-Mid.position,Root.position+dir*dist-Mid.position)*Mid.rotation;
            }
        }
    }
}
