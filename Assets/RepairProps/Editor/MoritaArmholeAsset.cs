using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BorderRepair.RepairProps.Editor
{
    internal static class MoritaArmholeAsset
    {
        const string Source = "Assets/RepairProps/Surgery/Morita/Resources/Morita/MoritaPatient.fbx";
        const string Output = "Assets/RepairProps/Surgery/Resources/MoritaSwap/MoritaBodySocket.asset";

        // Socket space is in metres, with +X pointing out through the right shoulder.
        // Bring the closed end of the imported sleeve inside the fixed shoulder bearing.
        // The shoulder crest keeps more cloth than the underside of the socket.
        static Vector3 FitSleeve(Vector3 p)
        {
            float crest = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-.035f, .060f, p.y));
            float seam = Mathf.Lerp(-.056f, -.016f, crest);
            float excess = p.x - seam;
            if (excess <= 0) return p;
            float heightMask = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-.22f, -.15f, p.y)) *
                               Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.14f, .08f, p.y));
            float depthMask = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.125f, .074f, Mathf.Abs(p.z)));
            // Smooth, monotonic falloff. Adjacent panels keep their order as the cloth turns in.
            const float turn = .017f;
            float folded = turn * (1 - Mathf.Exp(-excess / turn)) + .12f * excess;
            p.x -= heightMask * depthMask * Mathf.Max(0, excess - folded);
            return p;
        }

        [MenuItem("Tools/Repair Props/Morita/Rebuild fitted sleeve from patient")]
        public static void Build()
        {
            var original = AssetDatabase.LoadAssetAtPath<GameObject>(Source);
            var body = original.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r => r.name == "Morita_Body");
            var nodes = original.GetComponentsInChildren<Transform>(true);
            Transform Joint(string name) => nodes.Single(t => t.name == name);
            var shoulder = Joint("RightUpperArm");
            var up = Joint("Neck").position - Joint("Hips").position;
            var right = shoulder.position - Joint("LeftUpperArm").position;
            var basis = Quaternion.LookRotation(Vector3.Cross(right, up), up);
            float scale = .50f / up.magnitude;
            var toSocket = Matrix4x4.TRS(shoulder.position, basis, Vector3.one / scale).inverse * body.transform.localToWorldMatrix;
            var fromSocket = toSocket.inverse;
            var source = body.sharedMesh;
            var mesh = UnityEngine.Object.Instantiate(source);
            mesh.name = "Morita_Body • continuous fitted workwear";
            var vertices = source.vertices;
            var normals = source.normals;
            var tangents = source.tangents;
            int fitted = 0;
            for (int i = 0; i < vertices.Length; i++)
            {
                var p = toSocket.MultiplyPoint3x4(vertices[i]);
                var q = FitSleeve(p);
                if ((q - p).sqrMagnitude < 1e-14f) continue;
                fitted++;
                vertices[i] = fromSocket.MultiplyPoint3x4(q);
                const float step = .0001f;
                Vector3 Derivative(Vector3 axis) => (FitSleeve(p + step * axis) - FitSleeve(p - step * axis)) / (2 * step);
                var gradient = Matrix4x4.identity;
                gradient.SetColumn(0, Derivative(Vector3.right));
                gradient.SetColumn(1, Derivative(Vector3.up));
                gradient.SetColumn(2, Derivative(Vector3.forward));
                var localGradient = fromSocket * gradient * toSocket;
                normals[i] = localGradient.inverse.transpose.MultiplyVector(normals[i]).normalized;
                var direction = localGradient.MultiplyVector(tangents[i]).normalized;
                tangents[i] = new Vector4(direction.x, direction.y, direction.z, tangents[i].w);
            }
            if (fitted == 0 || fitted > vertices.Length / 8) throw new InvalidOperationException($"Unexpected sleeve fit: {fitted} vertices");
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.tangents = tangents;
            mesh.bounds = source.bounds;
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(Output);
            if (existing != null)
            {
                EditorUtility.CopySerialized(mesh, existing);
                UnityEngine.Object.DestroyImmediate(mesh);
                EditorUtility.SetDirty(existing);
            }
            else AssetDatabase.CreateAsset(mesh, Output);
            AssetDatabase.SaveAssets();
            Debug.Log($"MORITA_SLEEVE_FIT fitted={fitted} originalTriangles={source.triangles.Length / 3} vertices={source.vertexCount}");
        }
    }
}

