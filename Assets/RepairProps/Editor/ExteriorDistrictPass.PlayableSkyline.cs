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
    // Dark City 2 (Assets/ThirdParty/DarkCity2, licensed to the user and kept out of the public repository) in place of the
    // skyline's plain blocks round the district and its four far towers. Each block gets the kit building whose proportions
    // ask the least stretch of it (few repeats), long side along the block's, front to
    // the district, at the kit's middle detail (its _L1 copy: no LOD switching, a known cost); each far tower a kit distance
    // tower to its height. The blocks are hidden, not deleted, and listed (sky_hidden.txt) to be shown again on the next
    // apply. The outer ring (towers in haze, masts, arcology, the elevated road) stays as it is.
    public static partial class ExteriorDistrictPass
    {
        const string DarkCityBuildings = "DarkCity2/Assets/Prefabs/Prefabs buildings/";
        const string DarkCityBackground = "DarkCity2/Assets/Prefabs/Background/";
        const string SkylineRoot = "Dark City skyline";

        static readonly string[] SkylineBuildings =
        {
            "Building_01_B", "Building_02", "Building_03", "Building_03_B", "Building_06", "Building_07", "Building_08", "Building_09",
            "Building_11", "Building_12", "Building_13", "Building_15", "Building_16", "Warehouse_02", "Warehouse_04", "Warehouse_05",
        };

        public static void ApplyDarkCitySkyline()
        {
            log = new StringBuilder();
            hiddenName = "sky_hidden.txt";
            mats.Clear(); meshCount = 300000;
            var scene = EditorSceneManager.OpenScene(PlayableDistrict, OpenSceneMode.Single);
            var holder = scene.GetRootGameObjects().Select(g => g.transform).FirstOrDefault(t => t.name.StartsWith("District - moved to meet the clinic door"));
            if (holder == null) { Debug.LogError("[Exterior] no district holder in " + PlayableDistrict); return; }
            if (!AssetDatabase.IsValidFolder(KitRoot + "/DarkCity2")) { Debug.LogError("[Exterior] no " + KitRoot + "/DarkCity2"); return; }
            var snow = SnowMaterial();
            string streetMats = matDir, streetMeshes = meshDir;
            matDir = meshDir = Generated();
            try
            {
                foreach (Transform old in holder.Cast<Transform>().Where(t => t.name.StartsWith(SkylineRoot)).ToList()) Object.DestroyImmediate(old.gameObject);
                ShowHidden();
                SkylineDress(holder, snow);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                AssetDatabase.SaveAssets();
            }
            finally { matDir = streetMats; meshDir = streetMeshes; hiddenName = "japan_hidden.txt"; }
            Directory.CreateDirectory(OutDir);
            File.WriteAllText(Path.Combine(OutDir, "skyline.txt"), log.ToString());
            Debug.Log("[Exterior] dark city skyline applied\n" + log);
        }

        // The kit piece at a fixed detail: its _L1 copy when it has one.
        static string Detail(string folder, string name)
        {
            var l1 = folder + name + "_L1";
            return AssetDatabase.LoadAssetAtPath<GameObject>(KitRoot + "/" + l1 + ".prefab") != null ? l1 : folder + name;
        }

        static int Tris(GameObject g) => g.GetComponentsInChildren<MeshFilter>(true).Where(m => m.sharedMesh != null).Sum(m => (int)m.sharedMesh.GetIndexCount(0) / 3);

        static void SkylineDress(Transform holder, Material snow)
        {
            var root = new GameObject(SkylineRoot + " - blocks and far towers from Dark City 2 (Assets/ThirdParty, kept out of the repository)").transform;
            root.SetParent(holder, true);
            var placed = new List<GameObject>();

            // the kit buildings' sizes at yaw 0, scale 1 (the background skyscrapers, scaled down, for the tall blocks)
            var sizes = new Dictionary<string, Vector3>();
            var source = new Dictionary<string, string>();
            foreach (var n in SkylineBuildings) source[n] = Detail(DarkCityBuildings, n);
            foreach (var n in new[] { "Skyscraper_01", "Skyscraper_02", "Skyscraper_03", "Skyscraper_04" }) source[n] = DarkCityBackground + n;
            foreach (var n in source.Keys)
            {
                var g = Spawn(source[n], null);
                if (g == null) continue;
                g.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                sizes[n] = KitBounds(g).size;
                log.Append("  kit ").Append(n).Append(' ').Append(sizes[n].ToString("F1")).Append(" tris ").Append(Tris(g)).Append('\n');
                Object.DestroyImmediate(g);
            }

            var blocksGroup = new GameObject("Blocks round the district").transform; blocksGroup.SetParent(root, true);
            var uses = new Dictionary<string, int>();
            foreach (var block in Named(holder, "Block - ").Where(t => t.parent != null && t.parent.name.StartsWith("Skyline - blocks")).ToList())
            {
                var b = Shown(block);
                float W = b.size.x, D = b.size.z, H = b.size.y;
                // the block's height reached (stretching up or down by at most 30%), little stretch, few repeats
                string best = null; float bestErr = float.MaxValue, bestYaw = 0, bestS = 1, bestSy = 1;
                foreach (var kv in sizes)
                    foreach (var yaw in new[] { 0f, 90f })
                    {
                        float bw = yaw == 0 ? kv.Value.x : kv.Value.z, bd = yaw == 0 ? kv.Value.z : kv.Value.x;
                        float s = Mathf.Min(W / bw, D / bd);
                        float sy = Mathf.Clamp(H / kv.Value.y, s * .8f, s * 1.3f);
                        uses.TryGetValue(kv.Key, out var n);
                        float err = 1.5f * Mathf.Abs(Mathf.Log(sy * kv.Value.y / H)) + .5f * Mathf.Abs(Mathf.Log(sy / s)) + .35f * n
                                    + Mathf.Abs(Mathf.Log(Mathf.Min(s * bw / W, s * bd / D)));   // the side it leaves short
                        if (err < bestErr) { bestErr = err; best = kv.Key; bestYaw = yaw; bestS = s; bestSy = sy; }
                    }
                if (best == null) continue;
                uses[best] = uses.TryGetValue(best, out var u) ? u + 1 : 1;
                // front (+z) to the district
                var toCentre = new Vector3(-b.center.x, 0, -b.center.z);
                if (Vector3.Dot(Quaternion.Euler(0, bestYaw, 0) * Vector3.forward, toCentre) < 0) bestYaw += 180;
                Hide(block.gameObject);
                var go = Spawn(source[best], blocksGroup);
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0, bestYaw, 0));
                go.transform.localScale = new Vector3(bestS, bestSy, bestS);
                Set(go, b.center.x, b.min.y, b.center.z);
                go.name = best + " (kit) - for " + block.name;
                placed.Add(go);
                var nb = KitBounds(go);
                log.Append(block.name).Append(": ").Append(best).Append(" yaw ").Append(bestYaw).Append(" scale ").Append(bestS.ToString("F2")).Append('/').Append(bestSy.ToString("F2"))
                   .Append(" | block ").Append(b.size.ToString("F1")).Append(" -> ").Append(nb.size.ToString("F1")).Append(" tris ").Append(Tris(go)).Append('\n');
            }
            // the billboard on East 2's old roof would float over the new one
            foreach (var t in Named(holder, "Rooftop billboard - ").ToList()) Hide(t.gameObject);

            var towersGroup = new GameObject("Far towers").transform; towersGroup.SetParent(root, true);
            int k = 0;
            var distance = new[] { "Skyscraper_distance_2", "Skyscraper_distance_6", "Skyscraper_distance_3", "Skyscraper_distance_8" };
            foreach (var tower in Named(holder, "Far tower - ").ToList())
            {
                var b = Shown(tower);
                var name = distance[k++ % distance.Length];
                var go = Spawn(DarkCityBackground + name, towersGroup);
                if (go == null) continue;
                var toCentre = new Vector3(-b.center.x, 0, -b.center.z);
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.LookRotation(toCentre.normalized));
                var kb = KitBounds(go);
                // its height, and the old tower's footprint (the kit's are squat beside it)
                float sxz = Mathf.Min(b.size.x / kb.size.x, b.size.z / kb.size.z) * 1.15f;
                go.transform.localScale = new Vector3(sxz, b.size.y / kb.size.y, sxz);
                Hide(tower.gameObject);
                Set(go, b.center.x, b.min.y, b.center.z);
                go.name = name + " (kit) - for " + tower.name;
                placed.Add(go);
                log.Append(tower.name).Append(": ").Append(name).Append(" | tower ").Append(b.size.ToString("F1")).Append(" -> ").Append(KitBounds(go).size.ToString("F1")).Append(" tris ").Append(Tris(go)).Append('\n');
            }

            // snow on the blocks' roofs; static like the rest of the skyline
            int capped = 0, unreadable = 0;
            foreach (var p in placed)
            {
                if (p.transform.parent == blocksGroup && KitSnow(p, snow, ref unreadable) != null) capped++;
                foreach (var t in p.GetComponentsInChildren<Transform>(true))
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
                if (p.transform.parent == towersGroup)
                    foreach (var r in p.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = ShadowCastingMode.Off;
            }
            File.WriteAllLines(HiddenList, hidden);
            log.Append("skyline: ").Append(placed.Count).Append(" placed, ").Append(hidden.Count).Append(" hidden, ").Append(capped).Append(" snowed (")
               .Append(unreadable).Append(" unreadable), ").Append(placed.Sum(Tris)).Append(" triangles\n");
        }
    }
}
