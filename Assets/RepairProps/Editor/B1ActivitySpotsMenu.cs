using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BorderRepair.RepairProps.EditorTools
{
    // Puts the first-person activity spots (B1ActivitySpot) into B1_InteriorArt: where the electric kettle's base and the
    // tea tin stand on the window's low cabinets, and two free places on that worktop to put a mug or the kettle down.
    // They go in one group under the art root; move them in the scene as you like. Running it again only adds the spots
    // that are missing (by name) and never moves one that is there.
    public static class B1ActivitySpotsMenu
    {
        const string Root = B1ActivitySpot.ArtRoot;
        const string Group = B1ActivitySpot.GroupName;

        [MenuItem("Border Repair/Berth 04/Place B1 activity spots")]
        static void Menu()
        {
            var scene = SceneManager.GetSceneByPath(Berth04Playable.InteriorArtScene);
            bool opened = !scene.isLoaded;
            if (opened)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                scene = EditorSceneManager.OpenScene(Berth04Playable.InteriorArtScene, OpenSceneMode.Additive);
            }
            int added = Place(scene);
            if (added > 0) EditorSceneManager.SaveScene(scene);
            Debug.Log($"[B1 activity spots] {added} added to {scene.path}");
            var group = scene.GetRootGameObjects().FirstOrDefault(r => r.name == Root)?.transform.Find(Group);
            if (group != null) Selection.activeTransform = group;
        }

        // Batch: Unity -batchmode -executeMethod BorderRepair.RepairProps.EditorTools.B1ActivitySpotsMenu.PlaceBatch -quit
        public static void PlaceBatch()
        {
            var scene = EditorSceneManager.OpenScene(Berth04Playable.InteriorArtScene, OpenSceneMode.Single);
            int added = Place(scene);
            if (added > 0 && !EditorSceneManager.SaveScene(scene)) throw new System.Exception("could not save " + scene.path);
            Debug.Log($"[B1 activity spots] {added} added to {scene.path}");
        }

        public static int Place(Scene scene)
        {
            var root = scene.GetRootGameObjects().FirstOrDefault(r => r.name == Root);
            if (root == null) throw new System.Exception($"no root '{Root}' in {scene.path}");
            var group = root.transform.Find(Group);
            if (group == null)
            {
                group = new GameObject(Group).transform;
                Undo.RegisterCreatedObjectUndo(group.gameObject, "B1 activity spots");
                group.SetParent(root.transform, false);
            }
            int added = 0;
            foreach (var (name, place, at, yaw) in B1ActivitySpot.Defaults)
            {
                if (group.Find(name) != null) continue;
                var go = new GameObject(name);
                Undo.RegisterCreatedObjectUndo(go, "B1 activity spots");
                go.transform.SetParent(group, false);
                go.transform.SetPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
                go.AddComponent<B1ActivitySpot>().place = place;
                added++;
            }
            if (added > 0) EditorSceneManager.MarkSceneDirty(scene);
            return added;
        }
    }
}
