using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BorderRepair.RepairProps.Editor
{
    internal static class MoritaArmholeAsset
    {
        const string Source="Assets/RepairProps/Surgery/Morita/Resources/Morita/MoritaPatient.fbx";
        const string Output="Assets/RepairProps/Surgery/Resources/MoritaSwap/MoritaBodySocket.asset";

        [MenuItem("Tools/Repair Props/Morita/Rebuild fitted sleeve from patient")]
        public static void Build()
        {
            var original=AssetDatabase.LoadAssetAtPath<GameObject>(Source);
            var body=original.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r=>r.name=="Morita_Body");
            var nodes=original.GetComponentsInChildren<Transform>(true);
            Transform Joint(string n)=>nodes.Single(t=>t.name==n);
            var shoulder=Joint("RightUpperArm");
            var up=Joint("Neck").position-Joint("Hips").position;
            var right=shoulder.position-Joint("LeftUpperArm").position;
            var basis=Quaternion.Inverse(Quaternion.LookRotation(Vector3.Cross(right,up),up));
            float scale=.50f/up.magnitude;
            // Keep the imported skin, vertex streams, bindposes, normals and material assignments.
            // Only triangles underneath the opaque shoulder fitting are hidden.
            var source=body.sharedMesh;
            var mesh=UnityEngine.Object.Instantiate(source);
            mesh.name="Morita_Body • original skin and fitted armhole";
            var vertices=source.vertices;
            if(vertices.Length!=source.vertexCount)throw new InvalidOperationException("Cannot read imported body in Edit Mode");
            var socket=new Vector3[vertices.Length];
            for(int i=0;i<vertices.Length;i++)socket[i]=basis*(body.transform.TransformPoint(vertices[i])-shoulder.position)*scale;
            int removed=0,total=0;
            for(int s=0;s<source.subMeshCount;s++)
            {
                var indices=source.GetTriangles(s);total+=indices.Length/3;
                var keep=new List<int>(indices.Length);
                for(int i=0;i<indices.Length;i+=3)
                {
                    var p=(socket[indices[i]]+socket[indices[i+1]]+socket[indices[i+2]])/3;
                    float y=(p.y+.004f)/.071f,z=p.z/.067f;
                    // The original single-piece worker mesh includes a short right sleeve below the socket.
                    // Trim only its outboard cloth, following the angular edge of the replacement side frame.
                    float lower=(p.y+.094f)/.064f;
                    bool oldSleeve=p.x>-.050f && lower*lower+p.z*p.z/(.078f*.078f)<1;
                    if(p.x<.125f && (p.x>-.053f && y*y+z*z<1 || oldSleeve)) { removed++;continue; }
                    keep.Add(indices[i]);keep.Add(indices[i+1]);keep.Add(indices[i+2]);
                }
                mesh.SetTriangles(keep,s,false);
            }
            if(removed==0 || removed>total*.075f)throw new InvalidOperationException($"Unexpected sleeve cut {removed}/{total}");
            mesh.bounds=source.bounds;
            var existing=AssetDatabase.LoadAssetAtPath<Mesh>(Output);
            if(existing!=null){EditorUtility.CopySerialized(mesh,existing);UnityEngine.Object.DestroyImmediate(mesh);EditorUtility.SetDirty(existing);}
            else AssetDatabase.CreateAsset(mesh,Output);
            AssetDatabase.SaveAssets();
            Debug.Log($"MORITA_ORIGINAL_BODY vertices={vertices.Length} triangles={total} sleeveOnlyRemoved={removed} bones={source.bindposes.Length}");
        }
    }
}

