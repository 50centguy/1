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
    static class B1WorkshopAuthoringEditor
    {
        const string RootName = "B1 可编辑工位";
        const string BenchPrefabPath = "Assets/RepairProps/Bench/Resources/RepairBenchV2.prefab";
        const string PreviewAssetsPath = "Assets/RepairProps/Scenes/B1_InteriorArtAssets/B1_WorkstationPreview.asset";

        const string Unset = "<unset>";
        const string PreviousPlayScene = "B1Workshop.PreviousPlayScene";

        static LineRenderer previewHose;
        static Transform hoseInlet, dockedBrush;

        [InitializeOnLoadMethod]
        static void WatchEditingScene()
        {
            // A layout can already be open when these scripts are imported. Upgrade it
            // in memory without reopening or saving over the designer's other edits.
            EditorApplication.delayCall += () => UpgradeDock(SceneManager.GetSceneByPath(Berth04Playable.PlayableClinicScene));
            EditorSceneManager.sceneOpened += (scene, _) => UpgradeDock(scene);
            SceneView.duringSceneGui += _ =>
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode && Event.current.type == EventType.Repaint)
                    RefreshPreviewHose(SceneManager.GetSceneByPath(Berth04Playable.InteriorArtScene));
            };
            EditorSceneManager.sceneSaving += (scene, _) => RefreshPreviewHose(scene);
            EditorSceneManager.sceneClosing += (closing, _) =>
            {
                if (closing.path != Berth04Playable.InteriorArtScene || EditorApplication.isPlayingOrWillChangePlaymode)
                    return;
                var previous = SessionState.GetString(PreviousPlayScene, Unset);
                if (previous == Unset) return;
                if (AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene) == Berth04Playable.EntryScene)
                    EditorSceneManager.playModeStartScene = string.IsNullOrEmpty(previous) ? null :
                        AssetDatabase.LoadAssetAtPath<SceneAsset>(previous);
                SessionState.EraseString(PreviousPlayScene);
            };
        }

        static void UpgradeDock(Scene clinic)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !clinic.isLoaded ||
                clinic.path != Berth04Playable.PlayableClinicScene) return;
            foreach (var root in clinic.GetRootGameObjects())
            {
                if (!root.TryGetComponent<ClinicLayout>(out var layout)) continue;
                if (layout.BakeDockPlacement(PrefabUtility.RecordPrefabInstancePropertyModifications))
                {
                    EditorSceneManager.MarkSceneDirty(clinic);
                    Debug.Log("B1: aligned UNIT 07 and its service dock with the delivery route in Scene view.", layout);
                }
                break;
            }
        }

        static void RefreshPreviewHose(Scene art)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !art.isLoaded || art.path != Berth04Playable.InteriorArtScene) return;
            if (!previewHose || previewHose.gameObject.scene != art)
            {
                var workshop = B1WorkshopAuthoring.FindInScene(art);
                if (!workshop) return;
                var shell = workshop.transform.Find("B1 Corner Workshop/" + B1CornerWorkshop.PaintStationName + "/B1 Paint Booth/Paint Booth Shell");
                if (!shell) return;
                previewHose = shell.Find("Airbrush hose")?.GetComponent<LineRenderer>();
                hoseInlet = shell.Find("Air supply");
                dockedBrush = shell.Find("Airbrush dock/V4 airbrush");
            }
            if (!previewHose || !hoseInlet || !dockedBrush) return;
            previewHose.useWorldSpace = false;
            B1CornerWorkshop.UpdateAirHose(previewHose, hoseInlet, dockedBrush);
        }

        static void UsePlayableEntry()
        {
            if (SessionState.GetString(PreviousPlayScene, Unset) == Unset)
                SessionState.SetString(PreviousPlayScene, AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene) ?? "");
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(Berth04Playable.EntryScene);
        }

        public static GameObject Open(Scene artScene, Scene clinic)
        {
            var support = clinic.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<Transform>(true))
                .First(t => t.name == "Bench_Top");
            var originals = RepairBenchV2Runtime.OldBenchRenderers(support).ToArray();
            var root = B1WorkshopAuthoring.FindInScene(artScene);
            if (root == null)
                root = CreatePreview(artScene, support, originals);
            UpgradeDesk(artScene, root);
            if (UpgradePegboard(root.transform.Find("维修台本体"),support,originals))
                EditorSceneManager.MarkSceneDirty(artScene);

            SceneVisibilityManager.instance.Hide(originals.Select(renderer => renderer.gameObject).Distinct().ToArray(), false);
            UsePlayableEntry();
            return root.gameObject;
        }

        static bool UpgradePegboard(Transform bench, Transform support, Renderer[] originals)
        {
            var surface = bench.Find(B1WorkshopAuthoring.SurfaceName);
            var desk = surface.Find("B1 desk accessories");
            if (!desk) return false;
            if (!surface.Find(B1PegboardLayout.KitPath))
            {
                // The original editable B1 predates the full-width shelf. Copy the same
                // dressing that the game builds, keeping the artist's mat and tool homes.
                var temporary = new GameObject("B1 shelf preview source");
                try
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BenchPrefabPath);
                    var source = Object.Instantiate(prefab,temporary.transform,false).transform;
                    RepairBenchV2Runtime.AlignToBenchTop(source,support);
                    RepairBenchV2Runtime.BuildB1Visuals(source,temporary.transform,originals);
                    var kit = source.Find(B1WorkshopAuthoring.SurfaceName + "/" + B1PegboardLayout.KitPath);
                    var copied = Object.Instantiate(kit.gameObject,desk,false);
                    copied.name = kit.name;
                    string path = AssetDatabase.GenerateUniqueAssetPath(
                        "Assets/RepairProps/Scenes/B1_InteriorArtAssets/B1_ShelfPreview.asset");
                    SavePreviewAssets(copied,path);
                    foreach (Transform item in desk)
                        if (item.name == "Power supply shelf" || item.name == "Shelf bracket" || item.name == "Hand tool rail" ||
                            item.name == "Tester and drawer plinth" || item.name == "W40 D11" || item.name == "W40 D20" || item.name == "W40 D28")
                            item.gameObject.SetActive(false);
                }
                finally { Object.DestroyImmediate(temporary); }
            }
            if (!B1PegboardLayout.Install(bench)) return false;
            var oldFixture = surface.Find("外部测试仪");
            if (oldFixture)
                foreach (var renderer in oldFixture.GetComponentsInChildren<Renderer>(true)) renderer.enabled=false;
            return true;
        }

        internal static bool UpgradeDesk(Scene art, B1WorkshopAuthoring root)
        {
            if (!RepairBenchV2Runtime.UpgradeLDeskPreview(root.transform.Find("维修台本体"),
                root.transform.Find("B1 Corner Workshop"))) return false;
            EditorSceneManager.MarkSceneDirty(art);
            return true;
        }

        static B1WorkshopAuthoring CreatePreview(Scene art, Transform support, Renderer[] originals)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BenchPrefabPath);
            if (prefab == null) throw new InvalidOperationException("RepairBenchV2 prefab is missing.");
            var group = new GameObject(RootName);
            SceneManager.MoveGameObjectToScene(group, art);
            var interior = art.GetRootGameObjects().FirstOrDefault(item => item.name == "B1 室内美术");
            if (interior) group.transform.SetParent(interior.transform, true);
            string assetPath = AssetDatabase.GenerateUniqueAssetPath(PreviewAssetsPath);
            try
            {
                var bench = Object.Instantiate(prefab, group.transform, false).transform;
                bench.name = "维修台本体";
                RepairBenchV2Runtime.AlignToBenchTop(bench, support);
                RepairBenchV2Runtime.BuildB1Visuals(bench, group.transform, originals);
                var authoring = group.AddComponent<B1WorkshopAuthoring>();
                authoring.Configure(bench, group.transform.Find("B1 Corner Workshop"));
                SavePreviewAssets(group, assetPath);
                AttachToolVisuals(art, bench);
                EditorSceneManager.MarkSceneDirty(art);
                return authoring;
            }
            catch
            {
                Object.DestroyImmediate(group);
                if (AssetDatabase.LoadMainAssetAtPath(assetPath) != null) AssetDatabase.DeleteAsset(assetPath);
                throw;
            }
        }

        static void AttachToolVisuals(Scene art, Transform bench)
        {
            var rests = art.GetRootGameObjects().Select(root => root.GetComponentInChildren<B1BenchToolRestPoints>())
                .FirstOrDefault(points => points != null);
            if (rests == null) return;

            var tools = new GameObject("可移动工具").transform;
            tools.SetParent(bench.Find(B1WorkshopAuthoring.SurfaceName), false);
            foreach (var prop in bench.GetComponentsInChildren<RepairBenchProp>())
            {
                if (!rests.TryGetPoint(prop.name, out var point)) continue;
                var visual = prop.name == "BV2_Tool_Loupe" ? prop.transform.parent : prop.transform;
                visual.SetPositionAndRotation(point.position, point.rotation);
                visual.SetParent(tools, true);
                visual.name = point.name;
                rests.ReplacePoint(point, visual);
                Object.DestroyImmediate(point.gameObject);
            }
            EditorUtility.SetDirty(rests);
            foreach (var prop in tools.GetComponentsInChildren<RepairBenchProp>(true))
                Object.DestroyImmediate(prop);
        }

        static void SavePreviewAssets(GameObject group, string assetPath)
        {
            var assets = new HashSet<Object>();
            void Collect(Object asset)
            {
                if (asset != null && !EditorUtility.IsPersistent(asset)) assets.Add(asset);
            }
            foreach (var renderer in group.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.forceRenderingOff) renderer.enabled = false;
                foreach (var material in renderer.sharedMaterials) Collect(material);
            }
            foreach (var filter in group.GetComponentsInChildren<MeshFilter>(true))
                Collect(filter.sharedMesh);

            var primary = assets.OfType<Mesh>().FirstOrDefault() ?? assets.First();
            AssetDatabase.CreateAsset(primary, assetPath);
            foreach (var asset in assets)
                if (asset != primary) AssetDatabase.AddObjectToAsset(asset, assetPath);
            AssetDatabase.SaveAssets();

            foreach (var behaviour in group.GetComponentsInChildren<MonoBehaviour>(true))
                if (behaviour != null && behaviour is not B1WorkshopAuthoring &&
                    !behaviour.GetType().Namespace.StartsWith("UnityEngine", StringComparison.Ordinal))
                    if (behaviour is not RepairBenchProp) Object.DestroyImmediate(behaviour);
            foreach (var collider in group.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(collider);
        }
    }
}
