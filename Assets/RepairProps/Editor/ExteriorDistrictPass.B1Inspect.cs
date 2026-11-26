using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BorderRepair.RepairProps.EditorTools
{
    // Read only: what is drawn inside the B1 (the clinic) in the district and the clinic scenes, grouped by parent, with
    // size, triangles, materials and whether it is the kit's, the project's or generated, to b1_inventory.txt under
    // EXTERIOR_OUT. Saves no scene or asset.
    public static partial class ExteriorDistrictPass
    {
        public static void InspectB1()
        {
            var sb = new StringBuilder();
            var room = B1Room; room.Expand(new Vector3(1.2f, .8f, 1.2f));
            foreach (var sp in new[] { PlayableDistrict, "Assets/RepairProps/Scenes/Berth04_Playable_Clinic.unity" })
            {
                EditorSceneManager.OpenScene(sp, OpenSceneMode.Single);
                sb.Append("\n==== ").Append(sp).Append(" (renderers whose centre is in the B1, by parent; on/off, kind, size, tris, materials)\n");
                var groups = new Dictionary<string, List<Renderer>>();
                foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (r is ParticleSystemRenderer) continue;
                    if (!room.Contains(r.bounds.center) || r.bounds.size.magnitude > 30) continue;
                    var path = new List<string>();
                    for (var p = r.transform.parent; p != null; p = p.parent) path.Insert(0, p.name.Length > 40 ? p.name.Substring(0, 40) : p.name);
                    var key = string.Join(" / ", path.Skip(Mathf.Max(0, path.Count - 3)));
                    if (!groups.TryGetValue(key, out var l)) groups[key] = l = new List<Renderer>();
                    l.Add(r);
                }
                foreach (var kv in groups.OrderBy(k => k.Key))
                {
                    var b = kv.Value[0].bounds; foreach (var r in kv.Value) b.Encapsulate(r.bounds);
                    sb.Append("\n# ").Append(kv.Key).Append(" | ").Append(kv.Value.Count).Append(" renderers | ").Append(b.min.ToString("F2")).Append("..").Append(b.max.ToString("F2")).Append('\n');
                    foreach (var r in kv.Value.Take(40))
                    {
                        var mf = r.GetComponent<MeshFilter>();
                        var mesh = mf != null ? mf.sharedMesh : (r is SkinnedMeshRenderer s ? s.sharedMesh : null);
                        var meshPath = mesh != null ? AssetDatabase.GetAssetPath(mesh) : "";
                        string kind = meshPath.Contains("/ThirdParty/") && !meshPath.Contains("_Generated") ? "kit" : meshPath.Contains("Generated") || meshPath.Contains("Temp_") || meshPath.Contains("/Meshes/") ? "generated" : meshPath.Length == 0 || meshPath.StartsWith("Library") ? "builtin" : "project";
                        int tris = mesh != null && mesh.isReadable ? mesh.triangles.Length / 3 : mesh != null ? (int)Enumerable.Range(0, mesh.subMeshCount).Sum(i => (long)mesh.GetIndexCount(i)) / 3 : 0;
                        sb.Append("   ").Append(r.enabled && r.gameObject.activeInHierarchy ? "on " : "off").Append(' ').Append(r.name).Append(" | ").Append(kind)
                          .Append(" | ").Append(r.bounds.center.ToString("F2")).Append(' ').Append(r.bounds.size.ToString("F2")).Append(" | ").Append(tris)
                          .Append(" | ").Append(string.Join(",", r.sharedMaterials.Select(m => m == null ? "null" : Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(m)))))
                          .Append(" | ").Append(meshPath.Length > 0 ? Path.GetFileName(meshPath) : "").Append('\n');
                    }
                    if (kv.Value.Count > 40) sb.Append("   ... ").Append(kv.Value.Count - 40).Append(" more\n");
                }
            }
            Directory.CreateDirectory(OutDir);
            File.WriteAllText(Path.Combine(OutDir, "b1_inventory.txt"), sb.ToString());
            Debug.Log("[Exterior] B1 inventory written");
        }
    }
}
