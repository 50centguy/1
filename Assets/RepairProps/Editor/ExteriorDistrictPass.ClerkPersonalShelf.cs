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
        const string ClerkArt = "Assets/RepairProps/Art/NightClerkBedroom/";
        const string ClerkScene = "Assets/RepairProps/Scenes/B1_InteriorArt.unity";
        const string ClerkDressing = "Night clerk - personal shelf and berth";

        // Run on the existing authored interior. The legacy district generator is not its owner.
        [MenuItem("Border Repair/Berth 04/Apply night clerk personal shelf")]
        public static void ApplyClerkPersonalShelf()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Apply the bedroom dressing in Edit Mode.");
            foreach (string key in new[] {"02-clerk-jacket","03-work-boots","04-steel-trunk","05-lunch-tin","06-shaving-brush"})
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ClerkArt + key + ".fbx");
                var meshes = prefab ? prefab.GetComponentsInChildren<MeshFilter>() : Array.Empty<MeshFilter>();
                if (meshes.Length == 0 || meshes.Any(m => !m.sharedMesh || !m.sharedMesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0)))
                    throw new InvalidOperationException("Missing mesh or UV for " + key);
                var axes = prefab.GetComponentsInChildren<Transform>(true);
                var front = axes.Single(axis => axis.name == "DisplayFront");
                var up = axes.Single(axis => axis.name == "DisplayUp");
                if (!front.parent || front.parent != up.parent)
                    throw new InvalidOperationException("Invalid display axes on " + key);
                ClerkMaterial(key);
            }
            ClerkMaterial("Night-ferry-print");
            var scene = SceneManager.GetSceneByPath(ClerkScene);
            if (!scene.isLoaded) scene = EditorSceneManager.OpenScene(ClerkScene, OpenSceneMode.Additive);
            if (scene.isDirty) throw new InvalidOperationException("Save the current interior edits before applying the bedroom dressing.");
            var nodes = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Transform>(true)).ToArray();
            var room = nodes.Single(t => t.name == RestGroup);
            var rack = nodes.Single(t => t.name == "Shelving - stock and parts");
            var steel = rack.Find("Upright").GetComponent<Renderer>().sharedMaterial;
            var linen = room.Find("Linen pillow");
            var cotton = room.Find("Clean folded linen").GetComponent<Renderer>().sharedMaterial;
            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Apply night clerk shelf");
            Undo.RegisterFullObjectHierarchyUndo(room.gameObject, "Update bedroom");
            Undo.RegisterFullObjectHierarchyUndo(rack.gameObject, "Update shelf decks");
            try
            {
                DressPersonalBerth(room,rack,steel,linen,cotton);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save bedroom scene.");
                Undo.CollapseUndoOperations(undoGroup);
            }
            catch
            {
                Undo.RevertAllDownToGroup(undoGroup);
                throw;
            }
            Debug.Log("Night clerk bedroom applied: five Tripo models. " + scene.path);
        }

        // The district owns two kit-prefab carton drawings on the rear shelf.
        // Keep their GameObjects and collision active when the two scenes load together.
        public static void RetireClerkShelfCartons()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Carton overrides require Edit Mode.");
            var district = SceneManager.GetSceneByPath(PlayableDistrict);
            if (!district.isLoaded) district = EditorSceneManager.OpenScene(PlayableDistrict, OpenSceneMode.Additive);
            if (district.isDirty) throw new InvalidOperationException("Save the current district edits first.");
            var waiting = district.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Transform>(true))
                .Single(t => t.name == "B1 - waiting bench and cartons");
            var boxes = waiting.Cast<Transform>().Where(t => t.name == "Box1 (kit)" && t.gameObject.activeSelf).ToList();
            var targets = new List<Renderer>();
            var authorizedBoxes = new Dictionary<ulong, Vector3>
            {
                {27823216, new Vector3(-.73239f,.73658f,5.50656f)},
                {874119893, new Vector3(-.37939f,.20760f,5.52813f)}
            };
            foreach (var entry in authorizedBoxes)
            {
                var box = boxes.Single(t => GlobalObjectId.GetGlobalObjectIdSlow(t.gameObject).targetPrefabId == entry.Key);
                if (Vector3.Distance(box.position, entry.Value) >= .01f)
                    throw new InvalidOperationException("District carton moved: " + entry.Key);
                var renderers = box.GetComponentsInChildren<MeshRenderer>(true);
                if (renderers.Length == 0) throw new InvalidOperationException("No renderer on district carton " + entry.Key);
                targets.AddRange(renderers);
            }
            foreach (var renderer in targets.Where(r => r.enabled))
            {
                Undo.RecordObject(renderer, "Hide old bedroom carton drawing");
                renderer.enabled = false;
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            }
            EditorSceneManager.MarkSceneDirty(district);
            if (!EditorSceneManager.SaveScene(district)) throw new InvalidOperationException("Could not save carton overrides.");
            Debug.Log("Bedroom carton overlays retired: " + targets.Count + " renderers on two instances.");
        }

        public static void ApplyClerkBedroomBatch()
        {
            ApplyClerkPersonalShelf();
            RetireClerkShelfCartons();
        }

        static void DressPersonalBerth(Transform room, Transform rack, Material steel, Transform linen, Material cotton)
        {
            var old = room.Find(ClerkDressing);
            if (old) Undo.DestroyObjectImmediate(old.gameObject);
            var dressing = Group(room, ClerkDressing);
            Undo.RegisterCreatedObjectUndo(dressing.gameObject, "Create personal shelf and berth");
            var wardrobe = Group(dressing, "Personal shelf");
            var retired = new HashSet<string> {
                "Night clerk's overshirt", "Slack sleeve", "Button cuff", "Left collar leaf", "Right collar leaf",
                "Breast patch pocket", "Pocket hem", "Button stand", "Shirt button", "Hanger hook", "Hanger hook crown",
                "Hanger hook return", "Beech hanger shoulder", "Wardrobe rail", "Rail upright", "Rail return",
                "Toothbrush beaker", "Brush handle", "Toothbrush head", "Bristles", "Cot head rail top", "Cot head rail", "Canvas sling"
            };
            foreach (Transform item in room)
                if (retired.Contains(item.name)) item.gameObject.SetActive(false);
            foreach (Transform item in rack)
            {
                if (item.name == "Shelf" && Mathf.Abs(item.position.y - 1.56f) < .01f)
                    item.position += Vector3.up * .33f;
                if (item.name == "Carton" || item.name == "Parts bin" || item.name == "Cable coil" || item.name == "Robot head shell, spare")
                    item.gameObject.SetActive(false);
            }
            Rod("Hanging rail", wardrobe, new Vector3(-1.08f,1.854f,5.47f), new Vector3(.88f,1.854f,5.47f), .012f, steel);
            foreach (float x in new[]{-1.08f,.88f})
                Rod("Rail bracket", wardrobe, new Vector3(x,1.854f,5.47f), new Vector3(x,1.854f,5.70f), .012f, steel);
            Rod("Rack rear brace", wardrobe, new Vector3(-1.08f,.14f,5.693f), new Vector3(.88f,1.88f,5.693f), .012f, steel);
            Rod("Rack rear brace", wardrobe, new Vector3(.88f,.14f,5.704f), new Vector3(-1.08f,1.88f,5.704f), .012f, steel);

            PlaceClerkProp(wardrobe, "02-clerk-jacket", new Vector3(.47f,1.854f,5.47f), new Vector3(.71f,.759f,.39f), 0, true);
            PlaceClerkProp(wardrobe, "03-work-boots", new Vector3(.42f,.133f,5.485f), new Vector3(.46f,.35f,.395f), -4);
            PlaceClerkProp(wardrobe, "04-steel-trunk", new Vector3(-.34f,.133f,5.50f), new Vector3(.85f,.41f,.43f), 0);
            PlaceClerkProp(wardrobe, "05-lunch-tin", new Vector3(-.42f,.613f,5.45f), new Vector3(.35f,.16f,.25f), 4);
            PlaceClerkProp(wardrobe, "06-shaving-brush", new Vector3(.21f,.613f,5.45f), new Vector3(.095f,.145f,.095f), 0);

            // The original blanket already has folds and both edge drops. Reuse it at hand-towel scale.
            var throwMesh = room.Find("Striped wool throw").GetComponent<MeshFilter>().sharedMesh;
            var towel = MeshObj("Hand towel on basin lip", wardrobe, throwMesh, cotton,
                new Vector3(.585f,.713f,5.309f), Quaternion.Euler(0,-18,0));
            towel.transform.localScale = new Vector3(.101f,.38f,.098f);

            var bed = Group(dressing, "Wall bed fittings");
            Box("Folding bed backplate", bed, new Vector3(3.065f,.781f,5.20f), new Vector3(.034f,.80f,.705f), steel);
            var pad = linen.GetComponent<MeshFilter>().sharedMesh;
            foreach (float y in new[]{.716f,.885f})
                foreach (float z in new[]{4.99f,5.20f,5.41f})
                {
                    var cushion = MeshObj("Quilted canvas pad", bed, pad, cotton, new Vector3(3.025f,y,z), Quaternion.Euler(0,0,90));
                    cushion.transform.localScale = new Vector3(.17f,.09f,.211f);
                }
            foreach (float z in new[]{4.872f,5.528f})
            {
                var low = new Vector3(2.51f,.395f,z);
                var high = new Vector3(3.038f,.916f,z);
                var mid = Vector3.Lerp(low,high,.55f);
                Rod("Folding bed gas spring",bed,low,mid,.018f,steel);
                Rod("Gas spring rod",bed,mid,high,.010f,steel);
                Cyl("Upper hinge pin",bed,high,.028f,.027f,steel,Quaternion.Euler(90,0,0));
                Cyl("Lower hinge pin",bed,low,.028f,.027f,steel,Quaternion.Euler(90,0,0));
            }

            var print = ClerkMaterial("Night-ferry-print");
            Decal("Taped ferry print", dressing, new Vector3(1.494f,1.55f,5.742f),Vector3.back,.46f,.58f,print);
            if (dressing.GetComponentsInChildren<Collider>(true).Length != 0)
                throw new InvalidOperationException("Unexpected collision on bedroom dressing.");

        }

        static Bounds ClerkBounds(Renderer[] renderers)
        {
            var bounds = renderers.First().bounds;
            foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
            return bounds;
        }

        static Material ClerkMaterial(string key)
        {
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(ClerkArt + key + ".png");
            if (!texture) throw new InvalidOperationException("Missing bedroom texture " + key);
            string path = ClerkArt + key + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material,path);
            }
            material.SetTexture("_BaseMap",texture);
            material.SetFloat("_Smoothness",.23f);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        static void PlaceClerkProp(Transform parent, string key, Vector3 contact, Vector3 envelope, float yaw, bool hang = false)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ClerkArt + key + ".fbx");
            if (!model) throw new InvalidOperationException("Missing Tripo model " + key);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, parent);
            instance.name = key;
            var axes = instance.GetComponentsInChildren<Transform>(true);
            var front = axes.Single(axis => axis.name == "DisplayFront");
            var up = axes.Single(axis => axis.name == "DisplayUp");
            var sourceFacing = Quaternion.LookRotation(front.position-front.parent.position,up.position-up.parent.position);
            var shelfFacing = Quaternion.Euler(0,yaw,0) * Quaternion.LookRotation(Vector3.back,Vector3.up);
            instance.transform.rotation = shelfFacing * Quaternion.Inverse(sourceFacing) * instance.transform.rotation;
            var renderers = instance.GetComponentsInChildren<MeshRenderer>();
            var mat = ClerkMaterial(key);
            foreach (var renderer in renderers)
            {
                renderer.sharedMaterials = Enumerable.Repeat(mat,renderer.GetComponent<MeshFilter>().sharedMesh.subMeshCount).ToArray();
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            }
            var size = ClerkBounds(renderers).size;
            float scale = Mathf.Min(envelope.x / size.x,envelope.y / size.y,envelope.z / size.z);
            instance.transform.localScale *= scale;
            var bounds = ClerkBounds(renderers);
            instance.transform.position += contact - new Vector3(bounds.center.x,hang ? bounds.max.y : bounds.min.y,bounds.center.z);
            PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
            Debug.Log(key + " fitted bounds " + ClerkBounds(renderers));
        }
    }
}
