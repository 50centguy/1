using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.EditorTools
{
    public static partial class ExteriorDistrictPass
    {
        // The independently saved B1 scene owns these interior objects. The passes can still use
        // their original stand-ins while building the street and its boundaries.
        const string B1Interior = "09 Interior pass - B1 clinic";
        const string B1Bedroom = "01 Basement shell and open entrance/Back room - store and night shift (generated)";

        static List<Transform> AuthoredInteriorRoots(Transform district)
        {
            var roots = new List<Transform>();
            void Add(string path)
            {
                var item = district.Find(path);
                if (item) roots.Add(item);
            }

            void Children(string path, params string[] keepInDistrict)
            {
                var group = district.Find(path);
                if (!group) return;
                foreach (Transform item in group)
                    if (!keepInDistrict.Contains(item.name)) roots.Add(item);
            }

            Add(B1Interior + "/Light - fixtures");
            Add(B1Interior + "/Customer side - entrance and waiting chairs");
            Add(B1Interior + "/Surgery bay - curtain, tile, cart");
            Children(B1Interior + "/Workshop - counter back, dock, life", "Rag drying", "Left wall - coat and calendar");
            Children(B1Interior + "/Layout - shelving, dock corner, staff gate", "Plank on blocks under the floor stock", "Staff gate");
            Add(B1Bedroom + "/Shelving - stock and parts");
            Add(B1Bedroom + "/Back room bulb (warm)");
            Add(B1Bedroom + "/Bulb");
            Add(B1Bedroom + "/Bulb flex");
            Add(B1Bedroom + "/Night clerk - off shift");
            Add("B1 partition - recessed rack");
            Add("B1 bedroom - plank and dry stock");
            Add("B1 kit - lamp, duct, oxygen, back room store");
            return roots;
        }

        static List<(Transform companion, Transform parent)> InteriorCompanions(Transform district, List<Transform> roots)
        {
            var result = new List<(Transform, Transform)>();
            bool InArt(Transform item) => roots.Any(root => item.IsChildOf(root));
            var solids = district.Find("B1 collision (generated)");
            if (solids)
            {
                var names = district.GetComponentsInChildren<Transform>(true).ToLookup(item => item.name);
                foreach (Transform solid in solids)
                {
                    const string prefix = "Solid - ";
                    if (!solid.name.StartsWith(prefix, StringComparison.Ordinal)) continue;
                    var item = names[solid.name.Substring(prefix.Length)]
                        .Where(t => t.GetComponentInChildren<Renderer>(true))
                        .OrderBy(t => (BoundsOf(t).center - solid.position).sqrMagnitude).FirstOrDefault();
                    if (item && InArt(item)) result.Add((solid, item));
                }
            }

            foreach (var fiddle in district.GetComponentsInChildren<B1Fiddle>(true))
            {
                if (!fiddle.item || !InArt(fiddle.item)) continue;
                var parent = fiddle.item;
                var together = fiddle.glows.Where(glow => glow).Select(glow => glow.transform).ToList();
                if (fiddle.second) together.Add(fiddle.second);
                if (fiddle.lamp) together.Add(fiddle.lamp.transform);
                while (parent && together.Any(item => !item.IsChildOf(parent))) parent = parent.parent;
                if (!parent || !InArt(parent))
                {
                    // Leave a linked fixture in its original group if it shares scene references across groups.
                    foreach (var item in together.Append(fiddle.item))
                        roots.RemoveAll(root => item.IsChildOf(root));
                    continue;
                }
                result.Add((fiddle.transform, parent));
            }

            result.RemoveAll(binding => !InArt(binding.Item2));
            return result;
        }

        static Transform DistrictHolder(Scene scene) =>
            scene.GetRootGameObjects().Single(g => g.name == "District - moved to meet the clinic door").transform;

        static bool InteriorArtIsRegistered() => EditorBuildSettings.scenes
            .Any(scene => scene.enabled && scene.path == Berth04Playable.InteriorArtScene);

        [MenuItem("Border Repair/Berth 04/Open B1 Interior for Editing")]
        public static void OpenB1InteriorForEditing()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode ||
                !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var clinic = EditorSceneManager.OpenScene(Berth04Playable.PlayableClinicScene, OpenSceneMode.Single);
            EditorSceneManager.OpenScene(PlayableDistrict, OpenSceneMode.Additive);
            var art = EditorSceneManager.OpenScene(Berth04Playable.InteriorArtScene, OpenSceneMode.Additive);
            SceneManager.SetActiveScene(art);
            Selection.activeGameObject = B1WorkshopAuthoringEditor.Open(art, clinic);
        }

        static void KeepAuthoredInterior()
        {
            if (!System.IO.File.Exists(Berth04Playable.InteriorArtScene)) return;
            var scene = EditorSceneManager.OpenScene(PlayableDistrict, OpenSceneMode.Single);
            var district = DistrictHolder(scene);
            var roots = AuthoredInteriorRoots(district);
            foreach (var (companion, _) in InteriorCompanions(district, roots)) Object.DestroyImmediate(companion.gameObject);
            foreach (var root in roots) Object.DestroyImmediate(root.gameObject);
            if (!EditorSceneManager.SaveScene(scene))
                throw new System.IO.IOException("Could not save the district after excluding authored B1 objects.");
        }
    }
}
