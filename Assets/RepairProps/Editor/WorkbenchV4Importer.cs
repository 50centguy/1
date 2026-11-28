using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace BorderRepair.RepairProps.Editor
{
    // Consumes the calibrated Blender game copies. The archived FBX files stay independent.
    public static class WorkbenchV4Importer
    {
        const string Root = "Assets/RepairProps/Resources/WorkbenchV4";
        public static void Import()
        {
            string stage = Environment.GetEnvironmentVariable("WORKBENCH_V4_SOURCE");
            if (!Directory.Exists(stage)) throw new DirectoryNotFoundException(stage);
            Directory.CreateDirectory(Root + "/Art");
            AssetDatabase.Refresh();
            foreach (string path in Directory.GetFiles(stage, "*.meshbin"))
            {
                string key = Path.GetFileNameWithoutExtension(path);
                string finish = key == "bath-dry" ? "bath" : key;
                string matPath = Root + "/Art/" + finish + ".mat";
                string texPath = Root + "/Art/" + finish + ".jpg";
                File.Copy(Path.Combine(stage, finish + "-game.jpg"), texPath, true);
                AssetDatabase.ImportAsset(texPath);
                var tex = (TextureImporter)AssetImporter.GetAtPath(texPath);
                tex.mipmapEnabled = true;
                tex.maxTextureSize = finish == "bath" || finish == "meter" || finish == "loupe" ? 1024 : 512;
                tex.SaveAndReimport();
                var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null)
                {
                    mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) {name = finish};
                    AssetDatabase.CreateAsset(mat,matPath);
                }
                mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
                mat.SetFloat("_Smoothness", finish == "airbrush" || finish == "bath" ? .43f : .23f);
                EditorUtility.SetDirty(mat);
                string meshPath = Root + "/Art/" + key + ".asset";
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
                if (mesh == null) { mesh = new Mesh {name = key}; AssetDatabase.CreateAsset(mesh, meshPath); }
                using (var r = new BinaryReader(File.OpenRead(path)))
                {
                    int count = r.ReadInt32(), elements = r.ReadInt32();
                    var points = new Vector3[count]; var normals = new Vector3[count]; var uv = new Vector2[count];
                    Vector3 Read3() => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    for (int i=0; i<count; i++) { points[i]=Read3(); normals[i]=Read3(); uv[i]=new Vector2(r.ReadSingle(),r.ReadSingle()); }
                    var indices = new int[elements];
                    for (int i=0; i<elements; i++) indices[i]=r.ReadInt32();
                    mesh.Clear(); mesh.vertices=points; mesh.normals=normals; mesh.uv=uv; mesh.triangles=indices;
                    mesh.RecalculateBounds();
                }
                EditorUtility.SetDirty(mesh);
                var go = new GameObject("V4 " + key,typeof(MeshRenderer),typeof(MeshFilter));
                go.GetComponent<MeshFilter>().sharedMesh=mesh;
                go.GetComponent<MeshRenderer>().sharedMaterial=mat;
                string markers = Path.Combine(stage,key+".markers");
                if (File.Exists(markers))
                    foreach (var line in File.ReadAllLines(markers))
                    {
                        var w=line.Split(' ');
                        float F(int i) => float.Parse(w[i], System.Globalization.CultureInfo.InvariantCulture);
                        var t=new GameObject(w[0]).transform; t.SetParent(go.transform,false);
                        t.localPosition=new Vector3(F(1),F(2),F(3));
                        if(w.Length==7)t.localRotation=Quaternion.Euler(F(4),F(5),F(6));
                    }
                PrefabUtility.SaveAsPrefabAsset(go,Root+"/"+key+".prefab");
                UnityEngine.Object.DestroyImmediate(go);
            }
            AssetDatabase.SaveAssets();
        }
    }
}
