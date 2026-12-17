using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BorderRepair.RepairProps.EditorTools
{
    // Used for the initial conversion of the saved B1 art scene, including a measured
    // mesh gate before writing the editable scene. Called by a background editor.
    static class B1LDeskInstall
    {
        const string ModelPath = "Assets/RepairProps/Bench/Resources/B1Desk/B1_RX_LDesk.fbx";

        [Serializable] sealed class Measurements
        {
            public Vector3 min, max, size;
            public float mainMin, mainMax, returnMin, returnMax, seamMax;
            public int triangles, mainSamples, returnSamples;
        }

        public static void Run()
        {
            BindDeskMaterial();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (!prefab) throw new InvalidOperationException("L desk FBX missing: " + ModelPath);
            var report = Measure(prefab.transform);
            var output = Environment.GetEnvironmentVariable("B1_LDESK_PROOF");
            if (!string.IsNullOrEmpty(output))
            {
                Directory.CreateDirectory(output);
                File.WriteAllText(Path.Combine(output, "unity-model-metres.json"), JsonUtility.ToJson(report,true));
            }
            if ((report.size - new Vector3(3,.9f,1.8f)).magnitude > .003f ||
                Mathf.Abs(report.min.y) > .001f || report.mainMin < .898f || report.mainMax > .902f ||
                report.returnMin < .898f || report.returnMax > .902f || report.seamMax > .00101f)
                throw new InvalidOperationException("L desk mesh does not fit. " + JsonUtility.ToJson(report));

            var art = EditorSceneManager.OpenScene(Berth04Playable.InteriorArtScene, OpenSceneMode.Single);
            var author = B1WorkshopAuthoring.FindInScene(art);
            if (!author || !author.HasPreview) throw new InvalidOperationException("Missing editable B1 workstations.");
            if (B1WorkshopAuthoringEditor.UpgradeDesk(art,author) && !EditorSceneManager.SaveScene(art))
                throw new IOException("Could not save B1 interior art.");
        }

        static void BindDeskMaterial()
        {
            const string texturePath = "Assets/RepairProps/Bench/B1DeskArt/B1-RX-LDesk_BaseColor.jpg";
            const string materialPath = "Assets/RepairProps/Bench/B1DeskArt/B1_RX_LDesk_Tripo.mat";
            var image = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            if (!image) throw new InvalidOperationException("Missing the original baked colour map.");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (!mat)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                if (!shader) throw new InvalidOperationException("Project Lit shader unavailable.");
                mat = new Material(shader) { name = "B1_RX_LDesk_Tripo", mainTexture = image };
                mat.SetTexture("_BaseMap", image);
                mat.SetFloat("_Metallic", .23f);
                mat.SetFloat("_Smoothness", .28f);
                AssetDatabase.CreateAsset(mat,materialPath);
            }
            var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            var source = new AssetImporter.SourceAssetIdentifier(typeof(Material), "B1_RX_LDesk_Tripo");
            var remaps = importer.GetExternalObjectMap();
            if (!remaps.TryGetValue(source,out var current) || current!=mat || !importer.isReadable ||
                importer.importAnimation || importer.addCollider)
            {
                importer.AddRemap(source,mat);
                importer.isReadable=true;
                importer.importAnimation=false;
                importer.addCollider=false;
                importer.SaveAndReimport();
            }
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (!model || model.GetComponentsInChildren<MeshRenderer>(true).SelectMany(r=>r.sharedMaterials)
                .Any(material=>material!=mat))
                throw new InvalidOperationException("Desk meshes did not bind their original colour map.");
        }

        static Measurements Measure(Transform model)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = filter.sharedMesh;
                if (!mesh) continue;
                int offset = vertices.Count;
                var local = model.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                foreach (var v in mesh.vertices) vertices.Add(local.MultiplyPoint3x4(v));
                foreach (var index in mesh.triangles) triangles.Add(offset + index);
            }
            if (vertices.Count == 0) throw new InvalidOperationException("Desk has no vertices.");
            var bounds = new Bounds(vertices[0], Vector3.zero);
            foreach (var v in vertices) bounds.Encapsulate(v);
            var result = new Measurements { min=bounds.min, max=bounds.max, size=bounds.size, triangles=triangles.Count/3 };
            float Top(float x, float z)
            {
                float height = float.NegativeInfinity;
                for (int i=0;i<triangles.Count;i+=3)
                {
                    var a=vertices[triangles[i]]; var u=vertices[triangles[i+1]]-a; var v=vertices[triangles[i+2]]-a;
                    float determinant=u.x*v.z-v.x*u.z;
                    if (Mathf.Abs(determinant)<1e-10f) continue;
                    float s=((x-a.x)*v.z-(z-a.z)*v.x)/determinant;
                    float t=(u.x*(z-a.z)-u.z*(x-a.x))/determinant;
                    if (s>=-1e-5f && t>=-1e-5f && s+t<=1.00001f)
                        height=Mathf.Max(height,a.y+s*u.y+t*v.y);
                }
                return height;
            }
            (float low, float high, int count) Span(float xmin,float xmax,float zmin,float zmax)
            {
                float low=float.PositiveInfinity, high=float.NegativeInfinity;
                int count=0;
                for(int xi=0;xi<9;xi++) for(int zi=0;zi<7;zi++)
                {
                    float x=Mathf.Lerp(xmin,xmax,xi/8f), z=Mathf.Lerp(zmin,zmax,zi/6f);
                    var top=Top(x,z);
                    if(float.IsNegativeInfinity(top)) throw new InvalidOperationException($"Missing worktop at {x:F3}, {z:F3}");
                    low=Mathf.Min(low,top); high=Mathf.Max(high,top); count++;
                }
                return (low,high,count);
            }
            (result.mainMin,result.mainMax,result.mainSamples)=Span(-1.47f,.77f,.13f,.87f);
            (result.returnMin,result.returnMax,result.returnSamples)=Span(.83f,1.47f,-.87f,.87f);
            for(int i=0;i<11;i++)
            {
                float z=Mathf.Lerp(.13f,.87f,i/10f), a=Top(.785f,z), b=Top(.815f,z);
                if(float.IsNegativeInfinity(a)||float.IsNegativeInfinity(b)) throw new InvalidOperationException("Missing L desk seam.");
                result.seamMax=Mathf.Max(result.seamMax,Mathf.Abs(a-b));
            }
            if(Top(0,-.40f)>.85f) throw new InvalidOperationException("The inner corner is filled or mirrored.");
            return result;
        }
    }
}

