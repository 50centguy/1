using System.Linq;
using UnityEngine;

namespace BorderRepair.RepairProps
{
    // Rigid tool profiles are authored along local Y after FBX frame alignment.
    // The approach and release belong to the visual wrist; the bedside procedure
    // remains the sole owner of work progress, moving parts and contact anchors.
    internal sealed class MoritaPrecisionWrist : MonoBehaviour
    {
        Transform link, chuck, drill, probe, left, right, heel, lower, slider, braceLink;
        Transform[] frameParts;
        string tool;
        int stage;
        float extension, closure, spin, inset;
        bool withdrawing;
        Vector3 offset, axis, side, heelOffset;
        bool keeper, heelVisible;

        internal bool NeedsPose => tool != null;

        internal bool ReadyFor(string request, int step) => link == null ||
            (!withdrawing && tool == request && stage == step && extension >= .999f);

        internal bool HasContact => link == null || (extension >= .999f && inset <= .001f &&
            (tool != "Gripper" || closure >= .98f));

        public void Build()
        {
            var asset = Resources.Load<GameObject>("MoritaService/MoritaToolProfiles");
            if (asset == null) return;
            var model = Instantiate(asset);
            var nodes = model.GetComponentsInChildren<Transform>();
            Transform Find(string name) => nodes.First(t => t.name == name);
            float unit = Vector3.Distance(Find("Ref_Origin").position, Find("Ref_Up").position);
            model.transform.localScale /= unit;
            SurgeryTableV2Runtime.AlignToBed(model, Vector3.zero, Vector3.forward);
            var finish = SurgeryGantryV2Runtime.Current?.ServiceFinish;
            Transform Bind(string mesh, string label)
            {
                var handle = new GameObject(label).transform;
                var part = Find(mesh);
                var renderer = part.GetComponent<MeshRenderer>();
                if (finish != null) renderer.sharedMaterial = finish;
                part.SetParent(handle, true);
                handle.SetParent(transform, false);
                return handle;
            }
            link = Bind("OffsetLink", "Offset wrist");
            chuck = Bind("Chuck", "Chuck");
            drill = Bind("DrillBit", "Service tip");
            probe = Bind("ProbeTip", "Electrical probe");
            left = Bind("JawLeft", "Jaw L");
            right = Bind("JawRight", "Jaw R");
            heel = Instantiate(left, transform); heel.name = "Unloading shoe";
            lower = Instantiate(link, transform); lower.name = "Fore sleeve";
            slider = Instantiate(probe, transform); slider.name = "Sliding quill";
            braceLink = Instantiate(link, transform); braceLink.name = "Support linkage";
            void Size(Transform part, float radius, float length) => part.localScale = new Vector3(radius, length * .5f, radius);
            Size(link, .0075f, MoritaWristKinematics.Upper); Size(lower, .0063f, MoritaWristKinematics.Fore);
            Size(slider, .0042f, MoritaWristKinematics.Slide); Size(chuck, .0068f, .048f);
            Size(drill, .0018f, .038f); Size(probe, .0013f, .038f);
            Size(left, .0022f, .038f); Size(right, .0022f, .038f);
            Size(braceLink, .0035f, .080f); Size(heel, .004f, .080f);
            frameParts = new[] {link, lower, slider, chuck};
            Destroy(model);
            gameObject.SetActive(false);
        }

        // Each stroke starts with its jaw/bit folded into the mount. Changing
        // targets retracts the old tool before extending a new one.
        public void Pose(SurgeryGantryV2Runtime gantry, string request, int nextStage, bool ready,
            Vector3 contact, Vector3 outward, Vector3 gripSide, bool innerKeeper, bool working,
            bool support, Vector3 supportPoint)
        {
            if (link == null || gantry == null) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, .1f);
            if (tool != null && (tool != request || stage != nextStage)) withdrawing = true;
            if (withdrawing)
            {
                extension = Mathf.MoveTowards(extension, 0, dt * 3.8f);
                closure = Mathf.MoveTowards(closure, 0, dt * 8);
                if (extension <= 0)
                {
                    gantry.SetPrecision(tool, 0);
                    tool = null; withdrawing = false; gameObject.SetActive(false);
                }
            }
            if (tool == null)
            {
                if (request == null) return;
                tool = request; stage = nextStage; inset = .022f; closure = 0; extension = 0;
                gameObject.SetActive(true);
            }
            var mount = gantry.PrecisionMount(tool);
            if (!withdrawing)
            {
                offset = contact - mount; axis = outward.normalized;
                side = Vector3.ProjectOnPlane(gripSide, axis).normalized;
                if (side.sqrMagnitude < .01f) side = Vector3.Cross(axis, Vector3.up).normalized;
                if (side.sqrMagnitude < .01f) side = Vector3.Cross(axis, Vector3.right).normalized;
                keeper = innerKeeper; heelVisible = support; heelOffset = supportPoint - contact;
                extension = Mathf.MoveTowards(extension, ready ? 1 : 0, dt * 3.8f);
                inset = Mathf.MoveTowards(inset, working ? 0 : .013f, dt * .15f);
                closure = Mathf.MoveTowards(closure, working ? 1 : 0, dt * 8);
            }
            gantry.SetPrecision(tool, extension);
            // Parked cartridge uses the original gantry tip. Hand over coaxially
            // after the carousel has arrived and retract along the same path.
            float t = Mathf.SmoothStep(0, 1, extension);
            var parked = gantry.TipPoint(tool);
            var parkedAxis = (mount - parked).normalized;
            if (parkedAxis.sqrMagnitude < .01f) parkedAxis = Vector3.up;
            var toolAxis = Vector3.Slerp(parkedAxis, axis, t).normalized;
            var jawSide = Vector3.ProjectOnPlane(side, toolAxis).normalized;
            if (jawSide.sqrMagnitude < .01f) jawSide = Vector3.Cross(toolAxis, Vector3.forward).normalized;
            if (jawSide.sqrMagnitude < .01f) jawSide = Vector3.Cross(toolAxis, Vector3.right).normalized;
            var desired = Vector3.Lerp(parked, mount + offset + axis * inset, t);
            float exposed = keeper ? .011f : .038f;
            var chuckAxis = keeper ? Vector3.Slerp(toolAxis, Vector3.up, t).normalized : toolAxis;
            var wantedSocket = desired + toolAxis * exposed + chuckAxis * .048f;
            MoritaWristKinematics.Solve(mount, wantedSocket, Vector3.up + jawSide * .5f,
                MoritaWristKinematics.Upper, MoritaWristKinematics.Fore, .115f, out var elbow, out var socket, out _);
            var lowerAxis = (socket - elbow).normalized;
            var rim = socket - chuckAxis * .048f;
            var at = rim - toolAxis * exposed;
            SetRod(link, mount, elbow, jawSide);
            SetRod(lower, elbow, elbow + lowerAxis * MoritaWristKinematics.Fore, jawSide);
            SetRod(slider, socket - lowerAxis * MoritaWristKinematics.Slide, socket, jawSide);
            SetRod(chuck, socket, rim, jawSide);
            bool visible = extension > .005f;
            foreach (var part in frameParts) part.gameObject.SetActive(visible);
            bool grip = tool == "Gripper";
            drill.gameObject.SetActive(visible && tool == "Drill"); probe.gameObject.SetActive(visible && tool == "Probe");
            left.gameObject.SetActive(visible && grip); right.gameObject.SetActive(visible && grip);
            bool brace = visible && grip && heelVisible;
            heel.gameObject.SetActive(brace); braceLink.gameObject.SetActive(brace);
            if (grip)
            {
                // Both finger bodies retain their length, sliding symmetrically in the yoke.
                float opening = Mathf.Lerp(.0125f, .0032f, closure);
                var leftTip = at + jawSide * opening; var rightTip = at - jawSide * opening;
                SetRod(left, leftTip + toolAxis*.038f, leftTip, jawSide);
                SetRod(right, rightTip + toolAxis*.038f, rightTip, jawSide);
                if (brace)
                {
                    MoritaWristKinematics.Solve(socket, at + heelOffset, -toolAxis, .080f, .080f, 0,
                        out var joint, out var pad, out _);
                    SetRod(braceLink, socket, joint, jawSide);
                    SetRod(heel, joint, pad, jawSide);
                }
            }
            else
            {
                if (tool == "Drill" && working && !withdrawing) spin = (spin + dt * 720f) % 360f;
                SetRod(tool == "Drill" ? drill : probe, at + toolAxis * .038f, at,
                    tool == "Drill" ? Quaternion.AngleAxis(spin, toolAxis) * jawSide : jawSide);
            }
        }

        // Imported meshes are sized exactly once at assembly. Only rigid pose
        // changes are permitted here, including the bit sliding into the chuck.
        static void SetRod(Transform part, Vector3 from, Vector3 to, Vector3 rightAxis)
        {
            var up = (to - from).normalized;
            var forward = Vector3.Cross(rightAxis, up);
            var rotation = forward.sqrMagnitude > .00001f ? Quaternion.LookRotation(forward, up) : Quaternion.FromToRotation(Vector3.up, up);
            part.SetPositionAndRotation((from + to) * .5f, rotation);
        }


        void OnDestroy()
        {
            if (tool != null) SurgeryGantryV2Runtime.Current?.SetPrecision(tool, 0);
        }
    }
}
