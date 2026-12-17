using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BorderRepair.RepairProps.Tests
{
    // Pieces in the saved district that Berth04OverlapScan found inside one another, kept apart (see
    // ExteriorDistrictPass.PlayableClearances): the waiting bench, the water dispenser and the drip bucket, the sill cabinet's mug and CRT,
    // the downstand beams and the surgery gantry's ring (taken from the district's switched-off copy of the clinic's assets);
    // and the string of festive bulbs, which ran through the receiving counter's wall cabinet, taken out.
    // The authored B1 scene (B1_InteriorArt) now holds part of the room (the water dispenser, the chairs' solid, the beams,
    // three of the fiddles), so both are opened, as the game loads them.
    public sealed class B1ClearanceTests
    {
        const string District = "Assets/RepairProps/Scenes/Berth04_Playable_District.unity";
        Transform[] all;

        [OneTimeSetUp]
        public void Open()
        {
            var scenes = new[] { EditorSceneManager.OpenScene(District, OpenSceneMode.Single) }.ToList();
            if (System.IO.File.Exists(Berth04Playable.InteriorArtScene))
                scenes.Add(EditorSceneManager.OpenScene(Berth04Playable.InteriorArtScene, OpenSceneMode.Additive));
            all = scenes.SelectMany(s => s.GetRootGameObjects()).SelectMany(r => r.GetComponentsInChildren<Transform>(true)).ToArray();
        }

        [OneTimeTearDown]
        public void Close() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        Transform One(string name)
        {
            var t = all.Where(x => x.name == name).ToList();
            Assert.That(t, Has.Count.EqualTo(1), name);
            return t[0];
        }

        static Bounds Drawn(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled).ToArray();
            Assert.That(rs, Is.Not.Empty, t.name + " draws nothing");
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        [Test]
        public void ParkedUnit07AndItsStand_ClearThePaintTrayInSceneView()
        {
            var clinic = EditorSceneManager.OpenScene(Berth04Playable.PlayableClinicScene, OpenSceneMode.Additive);
            try
            {
                var parts = clinic.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Transform>()).ToArray();
                var tray = Drawn(One("Spill pan"));
                tray.Expand(.04f);
                foreach (var name in new[] { "UNIT07_RobotV4_DockReady", "Unit07ServiceDock" })
                {
                    var station = parts.Single(t => t.name == name);
                    Assert.That(Drawn(station).Intersects(tray), Is.False, name + " overlaps the spray tray in Edit mode");
                }
            }
            finally { EditorSceneManager.CloseScene(clinic, true); }
        }

        [Test]
        public void WaitingBench_FitsBetweenTheWaterDispenserAndTheDripBucket()
        {
            var bench = Drawn(One("Bench2 (kit)"));
            foreach (var name in new[] { "Water dispenser", "Drip bucket" })
            {
                var other = Drawn(One(name));
                other.Expand(.02f);
                Assert.That(bench.Intersects(other), Is.False, "bench " + bench.min.ToString("F3") + ".." + bench.max.ToString("F3") + ", " + name + " " + other.min.ToString("F3") + ".." + other.max.ToString("F3"));
            }
            var solid = One("Solid - Waiting chairs - three linked").GetComponent<BoxCollider>().bounds;
            Assert.That(Mathf.Abs(solid.size.z - bench.size.z) < .02f && Mathf.Abs(solid.center.z - bench.center.z) < .02f, Is.True,
                "the chairs' solid " + solid.min.ToString("F3") + ".." + solid.max.ToString("F3") + " follows the bench");
        }

        [Test]
        public void FestiveBulbs_AreTakenOut_WithTheirFiddle()
        {
            Assert.That(all.Where(t => t.name == "Old festive bulbs over the counter"), Is.Empty, "the string of festive bulbs");
            var kinds = all.Select(t => t.GetComponent<B1Fiddle>()).Where(f => f != null).Select(f => f.kind).ToList();
            Assert.That(kinds.Where(k => !System.Enum.IsDefined(typeof(B1FiddleKind), k)), Is.Empty, "fiddles of a kind that is gone: " + string.Join(", ", kinds));
            Assert.That(kinds.Distinct().Count(), Is.EqualTo(System.Enum.GetValues(typeof(B1FiddleKind)).Length), "the other fiddles stay: " + string.Join(", ", kinds));
        }

        [Test]
        public void SillMug_StandsBesideTheCrt()
        {
            var mug = Drawn(all.Single(t => t.name == "Mug" && t.parent.name == "Under the window - low cabinets"));
            var crt = Drawn(One("CRT - port notice channel, on the sill cabinet"));
            Assert.That(mug.Intersects(crt), Is.False, "mug " + mug.min.ToString("F3") + ".." + mug.max.ToString("F3") + ", CRT " + crt.min.ToString("F3") + ".." + crt.max.ToString("F3"));
        }

        [Test]
        public void DownstandBeams_KeepOffTheGantryRing()
        {
            var ring = all.Select(t => t.GetComponent<MeshFilter>()).Single(f => f != null && f.name == "BGT_Ring" && f.sharedMesh != null);
            var m = ring.sharedMesh.bounds;
            var to = ring.transform.localToWorldMatrix;
            var circle = new Bounds(to.MultiplyPoint3x4(m.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
                circle.Encapsulate(to.MultiplyPoint3x4(m.center + Vector3.Scale(m.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
            var beams = all.Where(t => t.name == "Downstand beam, cast concrete").Select(t => t.GetComponent<Renderer>().bounds).ToList();
            Assert.That(beams, Has.Count.EqualTo(2));
            foreach (var b in beams)
                Assert.That(b.Intersects(circle), Is.False, "beam at z " + b.center.z.ToString("F2") + " crosses the ring " + circle.min.ToString("F2") + ".." + circle.max.ToString("F2"));
        }
    }
}
