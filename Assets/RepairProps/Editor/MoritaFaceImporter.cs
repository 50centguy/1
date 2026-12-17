using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BorderRepair.RepairProps.Editor
{
    // Work in metres relative to the head pivot, independent of FBX root scale and bone roll.
    sealed class MoritaFaceImporter : AssetPostprocessor
    {
        public override uint GetVersion() => 1;

        void OnPostprocessModel(GameObject root)
        {
            if (assetPath != "Assets/RepairProps/Surgery/Morita/Resources/Morita/MoritaPatient.fbx") return;
            var skin = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r => r.name == "Morita_Head");
            var nodes = root.GetComponentsInChildren<Transform>(true);
            Vector3 Joint(string name) => nodes.First(t => t.name == name).position;
            var head = Joint("Head");
            var up = Joint("Neck") - Joint("Hips");
            float metres = up.magnitude / .50f;
            var right = (Joint("RightUpperArm") - Joint("LeftUpperArm")).normalized;
            var basis = Quaternion.LookRotation(Vector3.Cross(right, up), up);
            var mesh = skin.sharedMesh;
            var vertices = mesh.vertices;
            var brace = new Vector3[vertices.Length];
            var breathe = new Vector3[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                var v = Quaternion.Inverse(basis) * (skin.transform.TransformPoint(vertices[i]) - head) / metres;
                float front = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.055f, .080f, v.z));
                if (front == 0) continue;
                float Mask(float x, float y, float z, float rx, float ry, float rz)
                {
                    var distance = new Vector3((Mathf.Abs(v.x) - x) / rx, (v.y - y) / ry, (v.z - z) / rz);
                    return Mathf.Exp(-distance.sqrMagnitude) * front;
                }
                float brow = Mask(.024f,.117f,.120f,.031f,.014f,.030f);
                float eye = Mask(.030f,.101f,.107f,.025f,.013f,.030f);
                float corner = Mask(.024f,.032f,.117f,.016f,.012f,.030f);
                float lip = Mask(0,.020f,.124f,.035f,.016f,.030f);
                float side = Mathf.Sign(v.x);
                Vector3 Delta(float x, float y, float z) => skin.transform.InverseTransformVector(basis * new Vector3(x,y,z) * metres);
                brace[i] = Delta(side * (-.004f*brow + .005f*corner),
                    -.009f*brow - .78f*(v.y-.100f)*eye - .005f*corner + .002f*lip, .002f*lip);
                breathe[i] = Delta(-side*.002f*corner, .004f*brow - .002f*eye - .006f*lip, .002f*lip);
            }
            mesh.AddBlendShapeFrame("Brace", 100, brace, null, null);
            mesh.AddBlendShapeFrame("Exhale", 100, breathe, null, null);
        }
    }
}
