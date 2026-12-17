using System.IO;
using System.Text;
using BorderRepair.RepairProps;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

namespace BorderRepair.RepairProps.Editor
{
    // Bake ordinary Unity meshes and materials at import. No model decoding or texture copies during play.
    [ScriptedImporter(1, "b1chair")]
    public sealed class B1ChairImporter : ScriptedImporter
    {
        static string Name(BinaryReader r) => Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32()));
        static Vector3 V(BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        static Quaternion Q(BinaryReader r) => new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        static GameObject Child(Transform parent, string name)
        {
            var o = new GameObject(name);
            o.transform.SetParent(parent, false);
            return o;
        }

        public override void OnImportAsset(AssetImportContext ctx)
        {
            using var r = new BinaryReader(File.OpenRead(ctx.assetPath));
            if (r.ReadInt32() != 1) throw new InvalidDataException("Unknown B1 chair format");
            var root = new GameObject("MoritaChair");
            var fit = root.AddComponent<B1FittedChair>();
            ctx.AddObjectToAsset("chair", root);
            ctx.SetMainObject(root);
            var materials = new Material[r.ReadInt32()];
            for (int i = 0; i < materials.Length; i++)
            {
                var mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) {name = Name(r)};
                string texture = Name(r);
                Vector3 rgb = V(r);
                mat.SetColor("_BaseColor", new Color(rgb.x, rgb.y, rgb.z).gamma);
                mat.SetFloat("_Metallic", r.ReadSingle());
                mat.SetFloat("_Smoothness", 1 - r.ReadSingle());
                if (texture.Length != 0)
                {
                    string path = "Assets/RepairProps/Surgery/ChairTextures/" + texture;
                    ctx.DependsOnSourceAsset(path);
                    mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(path));
                }
                materials[i] = mat;
                ctx.AddObjectToAsset("mat-" + i, mat);
            }
            fit.tracks = new Transform[r.ReadInt32()];
            for (int i = 0; i < fit.tracks.Length; i++)
            {
                var track = Child(root.transform, Name(r));
                fit.tracks[i] = track.transform;
                string label = track.name == "Chest strap" ? "胸带" : track.name == "Pelvis strap" ? "腰带" :
                    track.name == "Shin strap" ? "小腿带" : null;
                if (label == null) continue;
                track.AddComponent<SurgeryTableControl>().Configure(SurgeryControlKind.Strap, label);
                Child(track.transform, track.name + "_Closed");
                Child(track.transform, track.name + "_Open");
            }
            int meshes = r.ReadInt32();
            for (int i = 0; i < meshes; i++)
            {
                var parent = fit.tracks[r.ReadInt32()];
                string state = Name(r);
                var material = materials[r.ReadInt32()];
                int count = r.ReadInt32(), indexCount = r.ReadInt32();
                var verts = new Vector3[count]; var norms = new Vector3[count]; var uv = new Vector2[count];
                for (int j = 0; j < count; j++)
                {
                    verts[j] = V(r); norms[j] = V(r); uv[j] = new Vector2(r.ReadSingle(), r.ReadSingle());
                }
                var indices = new int[indexCount];
                System.Buffer.BlockCopy(r.ReadBytes(indexCount * 4), 0, indices, 0, indexCount * 4);
                if (state != "Body") parent = parent.Find(parent.name + "_" + state);
                var part = Child(parent, material.name);
                var mesh = new Mesh {name = parent.name + " " + material.name,
                    indexFormat = count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16,
                    vertices = verts, normals = norms, uv = uv, triangles = indices};
                mesh.RecalculateBounds();
                ctx.AddObjectToAsset("mesh-" + i, mesh);
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                part.AddComponent<MeshRenderer>().sharedMaterial = material;
                // The padded panels and armrests also block room picking from their far side.
                if (state != "Body" || material.GetTexture("_BaseMap") != null ||
                    material.name == "Bottle-green leatherette")
                    part.AddComponent<MeshCollider>().sharedMesh = mesh;
            }
            int frames = r.ReadInt32();
            fit.jointCount = r.ReadInt32();
            fit.hips = new Vector3[frames];
            fit.joints = new Quaternion[frames * fit.jointCount];
            fit.motion = new B1FittedChair.Sample[frames * fit.tracks.Length];
            for (int f = 0; f < frames; f++)
            {
                for (int j = 0; j < fit.tracks.Length; j++)
                    fit.motion[f * fit.tracks.Length + j] = new B1FittedChair.Sample
                        {position = V(r), rotation = Q(r), scale = V(r)};
                fit.hips[f] = V(r);
                for (int j = 0; j < fit.jointCount; j++) fit.joints[f * fit.jointCount + j] = Q(r);
            }
            if (r.BaseStream.Position != r.BaseStream.Length) throw new InvalidDataException("Unexpected chair data");
            fit.SetRecline(1);
        }
    }
}
