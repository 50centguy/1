using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace BorderRepair.RepairProps.EditorTools
{
    // Read only: a look at a third-party kit before using it. A thumbnail of each of its prefabs, views and a placement
    // list of its sample scene (how the publisher dresses a street), and a list of what the playable scenes have now that
    // a kit piece could stand in for. Writes under EXTERIOR_OUT; saves no scene or asset.
    public static partial class ExteriorDistrictPass
    {
        // CATALOG_KIT: the kit's folder under Assets/ThirdParty (default the Japan kit); CATALOG_CONVERT=1 first turns its
        // built-in-pipeline materials into URP Lit (KitMaterials), which does write the kit's materials.
        static string CatalogKit => KitRoot + "/" + (System.Environment.GetEnvironmentVariable("CATALOG_KIT") ?? "CityBuilderJapan");

        public static void CatalogJapanKit()
        {
            if (System.Environment.GetEnvironmentVariable("CATALOG_CONVERT") == "1") Debug.Log("[Exterior] converted " + KitMaterials(CatalogKit, true) + " materials in " + CatalogKit);
            var outDir = Path.Combine(OutDir, "catalog");
            Directory.CreateDirectory(outDir);
            var sb = new StringBuilder();

            // ---- thumbnails ----
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sun = new GameObject("sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 1.6f; sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(42, -35, 0);
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.42f, .44f, .48f);
            var cam = new GameObject("cam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.16f, .17f, .19f);
            cam.fieldOfView = 30; cam.nearClipPlane = .05f; cam.farClipPlane = 2000;
            var rt = new RenderTexture(320, 320, 24, RenderTextureFormat.ARGB32); cam.targetTexture = rt;
            var tex = new Texture2D(320, 320, TextureFormat.RGB24, false);
            int i = 0;
            sb.Append("prefabs (index | path | size | tris | shaders):\n");
            var lodLevel = new System.Text.RegularExpressions.Regex(@"_L[0-9]$");   // a kit's per-LOD copies of a piece
            foreach (var path in AssetDatabase.FindAssets("t:Prefab", new[] { CatalogKit }).Select(AssetDatabase.GUIDToAssetPath)
                         .Where(p => !lodLevel.IsMatch(Path.GetFileNameWithoutExtension(p))).OrderBy(p => p))
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path));
                var rs = go.GetComponentsInChildren<Renderer>(true).Where(r => !(r is ParticleSystemRenderer)).ToArray();
                if (rs.Length == 0) { Object.DestroyImmediate(go); continue; }
                var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                float radius = Mathf.Max(b.extents.magnitude, .05f);
                var dir = Quaternion.Euler(18, 215, 0) * Vector3.forward;
                cam.transform.position = b.center - dir * radius / Mathf.Sin(cam.fieldOfView * .5f * Mathf.Deg2Rad) * 1.05f;
                cam.transform.rotation = Quaternion.LookRotation(dir);
                cam.Render();
                RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 320, 320), 0, 0); tex.Apply(); RenderTexture.active = null;
                File.WriteAllBytes(Path.Combine(outDir, i.ToString("D3") + ".png"), tex.EncodeToPNG());
                int tris = go.GetComponentsInChildren<MeshFilter>(true).Where(m => m.sharedMesh != null).Sum(m => (int)(m.sharedMesh.triangles.Length / 3));
                var shaders = rs.SelectMany(r => r.sharedMaterials).Select(m => m == null ? "MISSING" : m.shader.name + (m.shader.isSupported ? "" : "(unsupported)")).Distinct();
                sb.Append(i.ToString("D3")).Append(" | ").Append(path.Substring(CatalogKit.Length + 1)).Append(" | ").Append(b.size.ToString("F2")).Append(" | ").Append(tris)
                  .Append(" | ").Append(string.Join(", ", shaders)).Append('\n');
                Object.DestroyImmediate(go);
                i++;
            }

            // ---- the sample scene ----
            var samplePath = AssetDatabase.FindAssets("t:Scene", new[] { CatalogKit }).Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault();
            if (samplePath != null)
            {
                var scene = EditorSceneManager.OpenScene(samplePath, OpenSceneMode.Single);
                var all = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Where(r => !(r is ParticleSystemRenderer)).ToArray();
                var sb2 = all[0].bounds; foreach (var r in all) sb2.Encapsulate(r.bounds);
                sb.Append("\nsample scene ").Append(samplePath).Append(" bounds centre ").Append(sb2.center.ToString("F1")).Append(" size ").Append(sb2.size.ToString("F1")).Append('\n');
                // placement: each prefab instance root, by prefab
                var roots = new Dictionary<string, List<Transform>>();
                foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (!PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject)) continue;
                    var src = PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject);
                    var key = src != null ? src.name : t.name;
                    if (!roots.TryGetValue(key, out var l)) roots[key] = l = new List<Transform>();
                    l.Add(t);
                }
                foreach (var kv in roots.OrderByDescending(k => k.Value.Count))
                {
                    sb.Append("  ").Append(kv.Key).Append(" x").Append(kv.Value.Count).Append(':');
                    foreach (var t in kv.Value.Take(12))
                        sb.Append(" (").Append(t.position.x.ToString("F1")).Append(',').Append(t.position.y.ToString("F1")).Append(',').Append(t.position.z.ToString("F1"))
                          .Append(" r").Append(t.eulerAngles.y.ToString("F0")).Append(" s").Append(t.lossyScale.x.ToString("F2")).Append(')');
                    sb.Append('\n');
                }
                var scam = new GameObject("catalog cam").AddComponent<Camera>();
                var main = Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).FirstOrDefault(c => c != scam);
                scam.nearClipPlane = .1f; scam.farClipPlane = 3000; scam.fieldOfView = 62;
                if (main != null) { scam.clearFlags = main.clearFlags; scam.backgroundColor = main.backgroundColor; }
                var big = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32); scam.targetTexture = big;
                var btex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
                var views = new List<(string, Vector3, Vector3, bool)>();
                var c = sb2.center; var e = sb2.extents;
                views.Add(("overhead", c + Vector3.up * (Mathf.Max(e.x, e.z) * 1.1f + e.y), c, true));
                if (main != null) views.Add(("its camera", main.transform.position, main.transform.position + main.transform.forward, false));
                // street level: rays down a grid, take spots on the ground among buildings, look along both axes
                var ground = new List<Vector3>();
                var temp = new List<Collider>();
                foreach (var r in all)
                {
                    if (r.GetComponent<Collider>() != null) continue;
                    var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue;
                    var mc = r.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; temp.Add(mc);
                }
                Physics.SyncTransforms();
                for (float x = sb2.min.x + 4; x < sb2.max.x; x += Mathf.Max(4, e.x / 6))
                    for (float z = sb2.min.z + 4; z < sb2.max.z; z += Mathf.Max(4, e.z / 6))
                        if (Physics.Raycast(new Vector3(x, sb2.max.y + 5, z), Vector3.down, out var hit, sb2.size.y + 10) && hit.point.y < sb2.min.y + 3)
                            ground.Add(hit.point);
                int n = 0;
                foreach (var g in ground.OrderBy(p => (p - c).sqrMagnitude).Where((p, k) => k % 3 == 0).Take(6))
                {
                    foreach (var d in new[] { Vector3.forward, Vector3.right })
                        views.Add(("street " + n + (d.z > 0 ? " along z" : " along x"), g + Vector3.up * 1.7f, g + Vector3.up * 3.2f + d * 10, false));
                    n++;
                }
                foreach (var tc in temp) Object.DestroyImmediate(tc);
                int vi = 0;
                foreach (var (name, at, look, ortho) in views)
                {
                    scam.orthographic = ortho;
                    if (ortho) { scam.orthographicSize = Mathf.Max(e.x, e.z) * 1.05f; scam.transform.SetPositionAndRotation(at, Quaternion.Euler(90, 0, 0)); }
                    else scam.transform.SetPositionAndRotation(at, Quaternion.LookRotation(look - at));
                    scam.Render();
                    RenderTexture.active = big; btex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); btex.Apply(); RenderTexture.active = null;
                    File.WriteAllBytes(Path.Combine(outDir, "sample_" + vi.ToString("D2") + ".png"), btex.EncodeToJPG(88));
                    sb.Append("  view ").Append(vi.ToString("D2")).Append(' ').Append(name).Append(" at ").Append(at.ToString("F1")).Append('\n');
                    vi++;
                }
            }

            // ---- what the playable scenes have now ----
            var words = new[] { "lamp", "light", "pole", "wire", "cable", "barrier", "bollard", "cone", "fence", "rail", "sign", "vending", "bin", "trash",
                "rubbish", "condenser", "air con", "aircon", "a/c", "bench", "crate", "box", "lantern", "planter", "plant", "pipe", "canopy", "awning",
                "balcony", "shelf", "cabinet", "chair", "stool", "table", "desk", "monitor", "screen", "fan", "heater", "clock", "poster", "bottle", "can ",
                "bag", "barrel", "pallet", "tank", "vent", "meter", "mailbox", "post box", "bike", "bicycle", "cart" };
            foreach (var sp in new[] { PlayableDistrict, "Assets/RepairProps/Scenes/Berth04_Playable_Clinic.unity" })
            {
                EditorSceneManager.OpenScene(sp, OpenSceneMode.Single);
                sb.Append("\nin ").Append(sp).Append(" (group path | count | example | size | tris, active only):\n");
                var groups = new Dictionary<string, (int n, string ex, Vector3 size, int tris, Vector3 at)>();
                foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (!r.enabled) continue;
                    var t = r.transform; var nm = t.name.ToLowerInvariant();
                    var parent = t.parent != null ? t.parent.name.ToLowerInvariant() : "";
                    if (!words.Any(w => nm.Contains(w) || parent.Contains(w))) continue;
                    // group by the path to the first ancestor whose name holds a word, else the parent
                    var path = new List<string>();
                    for (var p = t.parent; p != null; p = p.parent) path.Insert(0, p.name.Length > 48 ? p.name.Substring(0, 48) : p.name);
                    var key = string.Join(" / ", path.Skip(Mathf.Max(0, path.Count - 3)));
                    var mf = r.GetComponent<MeshFilter>();
                    int tr = mf != null && mf.sharedMesh != null ? (int)(mf.sharedMesh.triangles.Length / 3) : 0;
                    if (groups.TryGetValue(key, out var gv)) groups[key] = (gv.n + 1, gv.ex, Vector3.Max(gv.size, r.bounds.size), gv.tris + tr, gv.at);
                    else groups[key] = (1, t.name, r.bounds.size, tr, r.bounds.center);
                }
                foreach (var kv in groups.OrderBy(k => k.Key))
                    sb.Append("  ").Append(kv.Key).Append(" | ").Append(kv.Value.n).Append(" | ").Append(kv.Value.ex).Append(" | ").Append(kv.Value.size.ToString("F2"))
                      .Append(" | ").Append(kv.Value.tris).Append(" | at ").Append(kv.Value.at.ToString("F1")).Append('\n');
            }

            File.WriteAllText(Path.Combine(OutDir, "catalog.txt"), sb.ToString());
            Debug.Log("[Exterior] kit catalogued: " + i + " prefabs");
        }
    }
}
