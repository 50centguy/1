using System.Linq;
using UnityEngine;

namespace BorderRepair.RepairProps
{
    // Calibrates one metre-authored rigid skin against a station's existing BGT
    // transforms. Solver, ring and tool selection remain on the existing gantry.
    internal sealed class MoritaArmSkin
    {
        static readonly string[] RequiredParts =
        {
            "FrameShoulder", "FrameElbow", "FrameUp", "FrameCoupler", "UpperLink", "ForeLink",
            "ShoulderCollar", "RailCarriage", "DrillHome", "DrillSpindle", "ProbeHome", "GripperHome"
        };
        internal Transform coupling;
        Transform home, spindle;
        readonly Transform rotAnchor;
        readonly Vector3 homeAt, spindleAt;
        readonly Quaternion spindleRest;
        float sleeve;

        MoritaArmSkin(Transform coupling, Transform home, Transform spindle)
        {
            this.coupling = coupling; this.home = home; this.spindle = spindle;
            rotAnchor = coupling.parent;
            if (home != null) homeAt = rotAnchor.InverseTransformPoint(home.position);
            if (spindle != null)
            {
                spindleAt = rotAnchor.InverseTransformPoint(spindle.position);
                spindleRest = Quaternion.Inverse(rotAnchor.rotation) * spindle.rotation;
            }
        }

        internal static Material CreateFinish()
        {
            var atlas = Resources.Load<Texture2D>("MoritaService/MoritaArm_BaseColor");
            var mask = Resources.Load<Texture2D>("MoritaService/MoritaArm_MetalSmooth");
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (atlas == null || mask == null || shader == null) return null;
            var finish = new Material(shader) { name = "Morita service finish" };
            finish.SetTexture("_BaseMap", atlas);
            finish.SetTexture("_MetallicGlossMap", mask);
            finish.SetFloat("_Metallic", 1);
            finish.SetFloat("_Smoothness", 1);
            finish.EnableKeyword("_METALLICSPECGLOSSMAP");
            return finish;
        }

        internal static bool IsAuxiliary(string tool) => tool == "Scanner" || tool == "Cutter" || tool == "Suction";

        // Each auxiliary head was authored in the elbow frame. Align using named FBX
        // datums to account for importer basis/units, then attach its working end at
        // the same measured point the scanner beam and bedside actions already use.
        static bool TryFitHead(string tool, Vector3 reach, Vector3 tip, Transform spin,
            Material finish, out Transform housing, out Transform wheel)
        {
            housing = null;
            wheel = null;
            var asset = Resources.Load<GameObject>("MoritaService/MoritaServiceHeads");
            if (asset == null || (tool == "Cutter" && spin == null)) return false;
            var model = Object.Instantiate(asset);
            var nodes = model.GetComponentsInChildren<Transform>(true).ToDictionary(t => t.name);
            if (!nodes.TryGetValue("Ref_Origin", out var origin) ||
                !nodes.TryGetValue("Ref_Head", out var forward) || !nodes.TryGetValue("Ref_Up", out var up) ||
                !nodes.TryGetValue(tool + "Tip", out var contact) || !nodes.TryGetValue(tool + "Head", out housing) ||
                housing.GetComponent<MeshRenderer>() == null ||
                (tool == "Cutter" && (!nodes.TryGetValue("CutterWheel", out wheel) || wheel.GetComponent<MeshRenderer>() == null)))
            {
                model.SetActive(false);
                Object.Destroy(model);
                return false;
            }
            var axis = forward.position - origin.position;
            float metre = axis.magnitude;
            var vertical = up.position - origin.position;
            if (metre < .00001f || Vector3.Cross(axis.normalized, vertical.normalized).sqrMagnitude < .0001f)
            {
                model.SetActive(false);
                Object.Destroy(model);
                return false;
            }
            var basis = Quaternion.LookRotation(axis, vertical);
            model.transform.rotation = Quaternion.LookRotation(reach, Vector3.up) * Quaternion.Inverse(basis) * model.transform.rotation;
            model.transform.localScale *= reach.magnitude / (.48f * metre);
            model.transform.position += tip - contact.position;
            // Detach only the selected pieces; the other head templates are discarded.
            housing.SetParent(null, true);
            housing.GetComponent<MeshRenderer>().sharedMaterial = finish;
            if (wheel != null)
            {
                wheel.SetParent(null, true);
                wheel.position = spin.position;
                wheel.GetComponent<MeshRenderer>().sharedMaterial = finish;
            }
            model.SetActive(false);
            Object.Destroy(model);
            return true;
        }

        public static MoritaArmSkin Fit(string tool, Transform carriage, Transform shoulder, Transform fore,
            Transform spin, Vector3 tip, Material finish)
        {
            bool auxiliary = IsAuxiliary(tool);
            if (carriage == null || fore == null || shoulder == null || (!auxiliary && tool != "Drill" && tool != "Probe" && tool != "Gripper")) return null;
            var source = Resources.Load<GameObject>("MoritaService/MoritaOverheadSkin");
            if (source == null || finish == null) return null;
            var skin = Object.Instantiate(source);
            var parts = skin.GetComponentsInChildren<Transform>(true).ToDictionary(t => t.name);
            Transform head = null, wheel = null;
            if (!RequiredParts.All(parts.ContainsKey) ||
                (auxiliary && !TryFitHead(tool, fore.position - shoulder.position, tip, spin, finish, out head, out wheel)))
            {
                skin.SetActive(false);
                Object.Destroy(skin);
                return null;
            }
            var origin = parts["FrameShoulder"];
            var restReach = parts["FrameElbow"].position - origin.position;
            var restUp = parts["FrameUp"].position - origin.position;
            var direction = fore.position - shoulder.position;
            skin.transform.rotation = Quaternion.LookRotation(direction, Vector3.up) *
                Quaternion.Inverse(Quaternion.LookRotation(restReach, restUp)) * skin.transform.rotation;
            skin.transform.localScale *= direction.magnitude / restReach.magnitude;
            skin.transform.position += shoulder.position - origin.position;
            foreach (var renderer in skin.GetComponentsInChildren<MeshRenderer>(true))
            {
                renderer.enabled = true;
                renderer.sharedMaterial = finish;
            }
            // Only replace original drawables after all visual resources have been acquired.
            foreach (var renderer in shoulder.GetComponentsInChildren<MeshRenderer>(true)) renderer.forceRenderingOff = true;
            foreach (var renderer in carriage.GetComponentsInChildren<MeshRenderer>(true)) renderer.forceRenderingOff = true;
            var cap = parts["FrameCoupler"];
            var selected = auxiliary ? null : parts[tool + "Home"];
            Transform rotor = tool == "Drill" ? parts["DrillSpindle"] : null;
            foreach (string name in new[] { "DrillHome", "ProbeHome", "GripperHome", "DrillSpindle" })
                if (parts[name] != selected && parts[name] != rotor) parts[name].gameObject.SetActive(false);
            if (head != null) head.SetParent(fore, true);
            if (wheel != null) wheel.SetParent(spin, true);
            var upper = parts["UpperLink"]; var lower = parts["ForeLink"];
            lower.SetParent(fore,true); upper.SetParent(shoulder,true);
            parts["ShoulderCollar"].SetParent(shoulder,true);
            parts["RailCarriage"].SetParent(carriage,true);
            Object.Destroy(skin);
            return new MoritaArmSkin(cap, selected, rotor);
        }

        public void Pose(float spinAngle, float retraction)
        {
            if (home == null) return; // Direct-drive heads follow their original forearm and spindle.
            sleeve = Mathf.MoveTowards(sleeve, retraction, Time.unscaledDeltaTime * 5f);
            // The cartridge slides into its metal socket at a constant size.
            var inward = (rotAnchor.position - coupling.position).normalized;
            var translation = inward * (.20f * sleeve);
            bool visible = sleeve < .98f;
            if (home.gameObject.activeSelf != visible) home.gameObject.SetActive(visible);
            home.position = rotAnchor.TransformPoint(homeAt) + translation;
            if (spindle == null) return;
            if (spindle.gameObject.activeSelf != visible) spindle.gameObject.SetActive(visible);
            spindle.SetPositionAndRotation(rotAnchor.TransformPoint(spindleAt) + translation,
                Quaternion.AngleAxis(spinAngle, inward) * rotAnchor.rotation * spindleRest);
        }

    }
}
