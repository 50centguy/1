#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.UI.Tests
{
    public sealed class B1AuthoredInteriorTests
    {
        [UnityTest]
        public IEnumerator AuthoredHomesAndFurnitureLoadOnceAndFollowTheSavedScene()
        {
            var oldTutorial = Berth04Playable.StartTutorial;
            Berth04Playable.StartTutorial = false;
            try
            {
                yield return EditorSceneManager.LoadSceneAsyncInPlayMode(Berth04Playable.EntryScene,
                    new LoadSceneParameters(LoadSceneMode.Single));
                float deadline = Time.realtimeSinceStartup + 40;
                while (!Berth04Playable.Current || !Berth04Playable.Current.Ready)
                {
                    Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), "B1 entry did not finish loading");
                    yield return null;
                }

                var art = SceneManager.GetSceneByPath(Berth04Playable.InteriorArtScene);
                Assert.That(art.isLoaded, Is.True);
                Assert.That(Enumerable.Range(0, SceneManager.sceneCount).Count(i =>
                    SceneManager.GetSceneAt(i).path == Berth04Playable.InteriorArtScene), Is.EqualTo(1));

                var all = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None);
                foreach (var name in new[] { "Batten - workshop light", "B1 partition - recessed rack", "Instrument cart" })
                {
                    var item = all.Single(t => t.name == name);
                    Assert.That(item.gameObject.scene, Is.EqualTo(art), name);
                }
                var rackSolid = all.Single(t => t.name == "ZC_Racking - solid");
                Assert.That(rackSolid.GetComponent<BoxCollider>().enabled, Is.True);
                Assert.That(rackSolid.IsChildOf(all.Single(t => t.name == "B1 partition - recessed rack")), Is.True);

                var points = all.Single(t => t.GetComponent<B1BenchToolRestPoints>()).GetComponent<B1BenchToolRestPoints>();
                var runtime = RepairBenchV2Runtime.Current;
                var authoredStation = B1WorkshopAuthoring.FindInScene(art);
                Assert.That(authoredStation, Is.Not.Null, "The B1 scene should contain editable stations.");
                Assert.That(authoredStation.gameObject.activeInHierarchy, Is.False, "Only the live stations render in Play.");
                var savedSurface = authoredStation.transform.Find("维修台本体/" + B1WorkshopAuthoring.SurfaceName);
                var liveSurface = runtime.Bench.transform.Find(B1WorkshopAuthoring.SurfaceName);
                SamePose(savedSurface, liveSurface);
                SamePose(savedSurface.Find("B1 wall-side parts terminal"), liveSurface.Find("B1 wall-side parts terminal"));
                var paintStation = authoredStation.transform.Find("B1 Corner Workshop/" + B1CornerWorkshop.PaintStationName);
                var savedBooth = paintStation.Find("B1 Paint Booth");
                var liveBooth = runtime.GetComponent<B1CornerWorkshop>().PaintBooth;
                SamePose(savedBooth, liveBooth);
                SamePose(paintStation, liveBooth.parent);
                // The continuous right return is part of the fitted L desk, while the booth has its own mount.
                const string deskShell = "右转 L 型维修桌/DeskBody";
                SamePose(savedSurface.Find(deskShell), liveSurface.Find(deskShell));
                SamePose(savedBooth.Find("Paint Booth Shell/转盘总成"), liveBooth.Find("Paint Booth Shell/转盘总成"));
                var dock = "Paint Booth Shell/Airbrush dock";
                SamePose(savedBooth.Find(dock), liveBooth.Find(dock));
                SamePose(liveBooth.Find(dock), liveBooth.Find(dock + "/V4 airbrush"));
                var savedShell = savedBooth.Find("Paint Booth Shell");
                var hose = savedShell.Find("Airbrush hose").GetComponent<LineRenderer>();
                Assert.That(hose.useWorldSpace, Is.False);
                Vector3 SavedVertex(int index) => hose.transform.TransformPoint(hose.GetPosition(index));
                var savedGun = savedBooth.Find(dock + "/V4 airbrush");
                Assert.That(Vector3.Distance(SavedVertex(0), savedShell.Find("Air supply").position), Is.LessThan(.001f));
                Assert.That(Vector3.Distance(SavedVertex(hose.positionCount-1), savedGun.TransformPoint(new Vector3(-.00133f,-.04317f,0))), Is.LessThan(.001f));
                var savedLights = savedBooth.GetComponentsInChildren<Light>(true);
                var liveLights = liveBooth.GetComponentsInChildren<Light>(true);
                Assert.That(liveLights.Length, Is.EqualTo(savedLights.Length));
                for (int i = 0; i < liveLights.Length; i++)
                {
                    SamePose(savedLights[i].transform, liveLights[i].transform);
                    Assert.That(liveLights[i].intensity, Is.EqualTo(savedLights[i].intensity).Within(.001f));
                }
                var liveTop = liveSurface.Find("右转 L 型维修桌/BV2_Top");
                Assert.That(liveTop.GetComponent<Collider>().enabled, Is.True, "Tabletop collision follows the authored surface.");
                foreach (var name in new[] { "Screwdriver", "Spudger", "Cleaner", "Solvent", "Scraper", "Meter", "Loupe" })
                {
                    var prop = runtime.FindProp("BV2_Tool_" + name);
                    Assert.That(prop, Is.Not.Null, name);
                    Assert.That(points.TryGetPose(prop.name, out var pose), Is.True, name);
                    var assembly = name == "Loupe" ? prop.transform.parent : prop.transform;
                    Assert.That(Vector3.Distance(pose.position, assembly.position), Is.LessThan(.001f), name);
                    Assert.That(Quaternion.Angle(pose.rotation, assembly.rotation), Is.LessThan(.1f), name);
                }
                var meter = runtime.FindProp("BV2_Tool_Meter");
                for (var i = 0; i < 2; i++)
                {
                    var colour = i == 0 ? "Red" : "Black";
                    var jack = meter.GetComponentsInChildren<Transform>().Single(t => t.name == "BV2_Tool_Meter_Jack" + colour);
                    var cable = runtime.Leads.Cable(i);
                    Assert.That(Vector3.Distance(cable[0], jack.position), Is.LessThan(.001f), colour);
                    Assert.That(Vector3.Distance(cable[cable.Length - 1], runtime.Leads.Probe(i).position), Is.LessThan(.001f), colour);
                }

                yield return EditorSceneManager.LoadSceneAsyncInPlayMode(
                    "Assets/BorderRepair/Scenes/UnifiedClinic/UnifiedClinic_Menu.unity", new LoadSceneParameters(LoadSceneMode.Single));
                Assert.That(SceneManager.GetSceneByPath(Berth04Playable.InteriorArtScene).isLoaded, Is.False);
            }
            finally
            {
                Berth04Playable.StartTutorial = oldTutorial;
            }
        }

        static void SamePose(Transform saved, Transform live)
        {
            Assert.That(saved, Is.Not.Null);
            Assert.That(live, Is.Not.Null, saved.name);
            Assert.That(Vector3.Distance(saved.position, live.position), Is.LessThan(.001f), saved.name);
            Assert.That(Quaternion.Angle(saved.rotation, live.rotation), Is.LessThan(.1f), saved.name);
        }
    }
}
#endif
