using System;
using System.Collections.Generic;
using UnityEngine;
using Bone = BorderRepair.RepairProps.SurgeryPatientRuntime.Bone;

namespace BorderRepair.RepairProps
{
    /// <summary>Mounts the painted Morita on the live surgery joints while the patient is still in bind pose.</summary>
    [AddComponentMenu("")]
    public sealed class MoritaPatientArt : MonoBehaviour
    {
        const string Resource = "Morita/MoritaPatient";

        public void Mount(SurgeryPatientRuntime patient)
        {
            var asset = Resources.Load<GameObject>(Resource);
            if (asset == null)
            {
                Debug.LogWarning("Missing Morita/MoritaPatient. Using the jointed patient.", this);
                return;
            }

            var model = Instantiate(asset, transform, false);
            model.name = "Morita_PaintedHead_v3";
            var joints = new Dictionary<Bone, Transform>();
            Transform shellBone = null;
            foreach (var node in model.GetComponentsInChildren<Transform>(true))
            {
                if (Enum.TryParse(node.name, out Bone bone)) joints.Add(bone, node);
                else if (node.name == "LeasedShell") shellBone = node;
            }

            var skins = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var shell = Array.Find(skins, skin => skin.name == "Morita_LeasedForearm");
            var carrier = patient.CyberArm;
            // Validate the import before taking any visuals off the fallback rig.
            if (shellBone == null || shell == null || carrier == null || carrier.Find("Shell") == null ||
                Array.Find(skins, skin => skin.name == "Morita_Body") == null ||
                Array.Find(skins, skin => skin.name == "Morita_Head") == null ||
                !joints.ContainsKey(Bone.Hips) || !joints.ContainsKey(Bone.Neck) ||
                !joints.ContainsKey(Bone.RightUpperArm) || !joints.ContainsKey(Bone.LeftUpperArm))
            {
                Debug.LogWarning("Morita's imported rig is incomplete. Using the jointed patient.", this);
                model.SetActive(false);
                Destroy(model);
                return;
            }

            // FBX import can introduce a root basis and unit conversion. Register the authored rest
            // skeleton using its shoulders, hip and neck, before walking starts.
            var hips = patient.BoneTransform(Bone.Hips);
            var neck = patient.BoneTransform(Bone.Neck);
            Vector3 modelUp = joints[Bone.Neck].position - joints[Bone.Hips].position;
            Vector3 modelRight = joints[Bone.RightUpperArm].position - joints[Bone.LeftUpperArm].position;
            var modelFacing = Quaternion.LookRotation(Vector3.Cross(modelRight, modelUp), modelUp);
            model.transform.rotation = hips.rotation * Quaternion.Inverse(modelFacing) * model.transform.rotation;
            model.transform.localScale *= Vector3.Distance(hips.position, neck.position) / modelUp.magnitude;
            model.transform.position += hips.position - joints[Bone.Hips].position;

            // Preserve the imported inverse bind matrices, including bone roll. Each matching joint
            // now drives its weighted vertices through the existing approach, sitting and table poses.
            foreach (var pair in joints)
                pair.Value.SetParent(patient.BoneTransform(pair.Key), true);

            // The shell and its only deform bone must both travel with the leased arm onto the tray.
            // Its original MeshFilter remains the close-up pick hull. The art adds no pick shapes.
            shellBone.SetParent(carrier, true);
            shell.transform.SetParent(carrier, true);
            shell.rootBone = shellBone;
            carrier.Find("Shell").GetComponent<Renderer>().forceRenderingOff = true;
            var stripe = carrier.Find("LeaseStripe");
            if (stripe != null) stripe.GetComponent<Renderer>().forceRenderingOff = true;
            foreach (var skin in skins)
            {
                if (skin != shell) skin.rootBone = joints[Bone.Hips];
                skin.updateWhenOffscreen = true;
                skin.quality = SkinQuality.Bone4;
            }

            foreach (Bone bone in Enum.GetValues(typeof(Bone)))
            {
                // The source ends at the right shoulder cap. Keep the support down to the elbow socket.
                if (bone == Bone.RightUpperArm) continue;
                foreach (Transform child in patient.BoneTransform(bone))
                    if (child.name == bone + "_Mesh") child.gameObject.SetActive(false);
            }
        }
    }
}

