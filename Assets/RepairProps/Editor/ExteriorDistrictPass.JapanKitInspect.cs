using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BorderRepair.RepairProps.EditorTools
{
    // Read only: the generated stand-ins a kit piece could replace, item by item (each child of the groups below: its
    // bounds, turn, renderers, lights, colliders), for placing the replacements. Writes japan_targets.txt; saves nothing.
    public static partial class ExteriorDistrictPass
    {
        static readonly string[] JapanTargetGroups =
        {
            "Utility pole - carries the wires' end", "Utility pole and the wires over the street", "Cables across the street",
            "Lamp standard - ", "05 Street exterior study", "Kerb - concrete barriers", "Bollards", "Vending machines", "Bins and bags",
            "Street - boxes and bins in the snow", "Things in the lane", "Clinic side - things against the wall", "Cyber - devices people use",
            "Waiting chairs - three linked", "Shelving - stock and parts", "Shop across - noodle bar", "Shop across - convenience store",
            "Light - lamp volumes and far lights",
        };

        // Read only: the skyline groups child by child (env SKY_GROUPS, comma separated name prefixes), to sky_targets.txt.
        public static void InspectSkyline()
        {
            EditorSceneManager.OpenScene(PlayableDistrict, OpenSceneMode.Single);
            var sb = new StringBuilder();
            var groups = (System.Environment.GetEnvironmentVariable("SKY_GROUPS") ?? "Skyline - ").Split(',');
            var all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var g in all.Where(t => groups.Any(p => t.name.StartsWith(p))).OrderBy(t => Path_(t)))
            {
                var gb = Shown(g);
                sb.Append("== ").Append(Path_(g)).Append(g.gameObject.activeInHierarchy ? "" : " (inactive)").Append(" | min ").Append(gb.min.ToString("F1")).Append(" max ").Append(gb.max.ToString("F1")).Append('\n');
                foreach (Transform c in g)
                {
                    var b = Shown(c);
                    int tris = c.GetComponentsInChildren<MeshFilter>(false).Where(m => m.sharedMesh != null).Sum(m => (int)m.sharedMesh.GetIndexCount(0) / 3);
                    sb.Append("   ").Append(c.name.Length > 50 ? c.name.Substring(0, 50) : c.name).Append(c.gameObject.activeInHierarchy ? "" : " (off)")
                      .Append(" | min ").Append(b.min.ToString("F1")).Append(" max ").Append(b.max.ToString("F1")).Append(" | kids ").Append(c.childCount)
                      .Append(" tris ").Append(tris).Append(" lights ").Append(c.GetComponentsInChildren<Light>(false).Length).Append('\n');
                }
            }
            Directory.CreateDirectory(OutDir);
            File.WriteAllText(Path.Combine(OutDir, "sky_targets.txt"), sb.ToString());
            Debug.Log("[Exterior] skyline inspected");
        }

        // Read only: the district's emissive materials near the street (who uses them, where, how bright) and the holder's
        // tree to depth 3 with bounds, to street_lights.txt and holder_tree.txt.
        public static void InspectStreetLights()
        {
            var scene = EditorSceneManager.OpenScene(PlayableDistrict, OpenSceneMode.Single);
            var holder = scene.GetRootGameObjects().Select(g => g.transform).First(t => t.name.StartsWith("District - moved to meet the clinic door"));
            var sb = new StringBuilder();
            var byMat = new System.Collections.Generic.Dictionary<Material, System.Collections.Generic.List<Renderer>>();
            foreach (var r in holder.GetComponentsInChildren<Renderer>(false))
            {
                if (!r.enabled) continue;
                var c = r.bounds.center;
                if (c.x < -30 || c.x > 60 || c.z < -50 || c.z > 20) continue;
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || !m.HasProperty("_EmissionColor")) continue;
                    var e = m.GetColor("_EmissionColor");
                    if (!m.IsKeywordEnabled("_EMISSION") && m.shader.name.StartsWith("Universal")) continue;
                    if (e.maxColorComponent < .02f) continue;
                    if (!byMat.TryGetValue(m, out var l)) byMat[m] = l = new System.Collections.Generic.List<Renderer>();
                    if (!l.Contains(r)) l.Add(r);
                }
            }
            foreach (var kv in byMat.OrderByDescending(k => k.Key.GetColor("_EmissionColor").maxColorComponent))
            {
                var e = kv.Key.GetColor("_EmissionColor");
                sb.Append("== ").Append(kv.Key.name).Append(" | ").Append(AssetDatabase.GetAssetPath(kv.Key)).Append(" | emit ").Append(e.r.ToString("F2")).Append(',').Append(e.g.ToString("F2")).Append(',').Append(e.b.ToString("F2"))
                  .Append(" | base ").Append(kv.Key.HasProperty("_BaseColor") ? kv.Key.GetColor("_BaseColor").ToString("F2") : "-").Append(" | ").Append(kv.Value.Count).Append(" renderers\n");
                foreach (var r in kv.Value.Take(12))
                    sb.Append("   ").Append(Path_(r.transform)).Append(" | ").Append(r.bounds.center.ToString("F1")).Append(r.bounds.size.ToString("F1")).Append('\n');
            }
            Directory.CreateDirectory(OutDir);
            File.WriteAllText(Path.Combine(OutDir, "street_lights.txt"), sb.ToString());
            var tree = new StringBuilder();
            void Walk(Transform t, int depth)
            {
                if (!t.gameObject.activeInHierarchy) return;
                var b = Shown(t);
                int tris = t.GetComponentsInChildren<MeshFilter>(false).Where(m => m.sharedMesh != null).Sum(m => (int)m.sharedMesh.GetIndexCount(0) / 3);
                tree.Append(new string(' ', depth * 3)).Append(t.name.Length > 70 ? t.name.Substring(0, 70) : t.name).Append(" | min ").Append(b.min.ToString("F1")).Append(" max ").Append(b.max.ToString("F1"))
                    .Append(" | kids ").Append(t.childCount).Append(" tris ").Append(tris).Append('\n');
                if (depth < 3) foreach (Transform c in t) Walk(c, depth + 1);
            }
            Walk(holder, 0);
            File.WriteAllText(Path.Combine(OutDir, "holder_tree.txt"), tree.ToString());
            Debug.Log("[Exterior] street lights inspected");
        }

        public static void InspectJapanTargets()
        {
            EditorSceneManager.OpenScene(PlayableDistrict, OpenSceneMode.Single);
            var sb = new StringBuilder();
            var all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var prefix in JapanTargetGroups)
                foreach (var g in all.Where(t => t.name.StartsWith(prefix)).OrderBy(t => t.name))
                {
                    sb.Append("== ").Append(Path_(g)).Append(g.gameObject.activeInHierarchy ? "" : " (inactive)").Append('\n');
                    foreach (Transform c in g)
                    {
                        var rs = c.GetComponentsInChildren<Renderer>(false).Where(r => r.enabled).ToArray();
                        var b = rs.Length > 0 ? rs[0].bounds : new Bounds(c.position, Vector3.zero);
                        foreach (var r in rs) b.Encapsulate(r.bounds);
                        var lights = c.GetComponentsInChildren<Light>(false);
                        int cols = c.GetComponentsInChildren<Collider>(false).Length;
                        sb.Append("   ").Append(c.name.Length > 60 ? c.name.Substring(0, 60) : c.name).Append(c.gameObject.activeInHierarchy ? "" : " (off)")
                          .Append(" | min ").Append(b.min.ToString("F2")).Append(" max ").Append(b.max.ToString("F2"))
                          .Append(" | yaw ").Append(c.eulerAngles.y.ToString("F0")).Append(" | r ").Append(rs.Length).Append(" col ").Append(cols)
                          .Append(lights.Length > 0 ? " | lights " + string.Join(",", lights.Select(l => l.type + "@" + l.transform.position.ToString("F1"))) : "")
                          .Append(" | kids ").Append(string.Join(",", c.Cast<Transform>().Take(6).Select(k => k.name))).Append('\n');
                    }
                }
            Directory.CreateDirectory(OutDir);
            File.WriteAllText(Path.Combine(OutDir, "japan_targets.txt"), sb.ToString());
            Debug.Log("[Exterior] japan targets inspected");
        }

        static string Path_(Transform t)
        {
            var s = t.name.Length > 50 ? t.name.Substring(0, 50) : t.name;
            for (var p = t.parent; p != null && p.parent != null; p = p.parent) s = (p.name.Length > 30 ? p.name.Substring(0, 30) : p.name) + " / " + s;
            return s;
        }
    }
}
