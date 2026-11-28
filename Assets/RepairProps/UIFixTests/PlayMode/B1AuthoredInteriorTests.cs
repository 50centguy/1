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
    }
}
#endif
