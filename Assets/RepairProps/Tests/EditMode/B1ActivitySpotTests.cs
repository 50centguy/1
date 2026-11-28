using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BorderRepair.RepairProps.Tests
{
    // The first-person activity spots saved in B1_InteriorArt (B1ActivitySpotsMenu): the kettle's base, the tea tin and the
    // free places on the window's low cabinets each stand on a top and leave room for what goes there, clear of what is
    // dressed around them. Both scenes are opened as the game loads them.
    public sealed class B1ActivitySpotTests
    {
        const string District = "Assets/RepairProps/Scenes/Berth04_Playable_District.unity";
        B1ActivitySpot[] spots;
        MeshRenderer[] drawn, dressing;

        [OneTimeSetUp]
        public void Open()
        {
            var district = EditorSceneManager.OpenScene(District, OpenSceneMode.Single);
            var art = EditorSceneManager.OpenScene(Berth04Playable.InteriorArtScene, OpenSceneMode.Additive);
            spots = art.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<B1ActivitySpot>(true)).ToArray();
            // Walls, floors and other room-sized pieces box everything; the small things are what can stand in the way.
            drawn = new[] { district, art }.SelectMany(s => s.GetRootGameObjects())
                .SelectMany(r => r.GetComponentsInChildren<MeshRenderer>(false))
                .Where(r => r.enabled && !r.forceRenderingOff).ToArray();
            dressing = drawn.Where(r => r.bounds.size.x < 1.6f && r.bounds.size.y < 1.6f && r.bounds.size.z < 1.6f).ToArray();
        }

        [OneTimeTearDown]
        public void Close() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        [Test]
        public void EverySpotIsSavedInItsGroup()
        {
            foreach (var (name, place, _, _) in B1ActivitySpot.Defaults)
            {
                var spot = spots.SingleOrDefault(s => s.name == name);
                Assert.That(spot, Is.Not.Null, name);
                Assert.That(spot.place, Is.EqualTo(place), name);
                Assert.That(spot.transform.parent.name, Is.EqualTo(B1ActivitySpot.GroupName), name);
                Assert.That(spot.transform.parent.parent.name, Is.EqualTo(B1ActivitySpot.ArtRoot), name);
            }
            Assert.That(spots.Count(s => s.place == B1ActivityPlace.KettleBase), Is.EqualTo(1));
            Assert.That(spots.Count(s => s.place == B1ActivityPlace.TeaTin), Is.EqualTo(1));
        }

        // What stands there, in the spot's frame (+Z the room): the kettle with its handle and spout, or the tin.
        static Bounds Room(B1ActivitySpot s) => s.place == B1ActivityPlace.TeaTin
            ? new Bounds(new Vector3(0, .058f, 0), new Vector3(.076f, .112f, .076f))
            : new Bounds(new Vector3(0, .116f, .006f), new Vector3(s.place == B1ActivityPlace.KettleBase ? .168f : .14f, .228f, .238f));

        static Bounds World(B1ActivitySpot s, Bounds local)
        {
            var b = new Bounds(s.transform.TransformPoint(local.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                var corner = local.center + Vector3.Scale(local.extents, new Vector3(i & 1, (i >> 1) & 1, (i >> 2) & 1) * 2 - Vector3.one);
                b.Encapsulate(s.transform.TransformPoint(corner));
            }
            return b;
        }

        [Test]
        public void EachSpotStandsOnATop()
        {
            foreach (var s in spots.Where(s => s.place != B1ActivityPlace.Coaster))
            {
                var p = s.transform.position;
                var under = drawn.Where(r => r.bounds.min.x < p.x && r.bounds.max.x > p.x && r.bounds.min.z < p.z && r.bounds.max.z > p.z &&
                    Mathf.Abs(r.bounds.max.y - p.y) < .006f).Select(r => r.name).ToArray();
                Assert.That(under, Is.Not.Empty, $"{s.name} at {p:F3} stands on nothing");
                Assert.That(Vector3.Angle(s.transform.up, Vector3.up), Is.LessThan(.5f), s.name + " upright");
            }
        }

        [Test]
        public void WhatStandsOnASpotIsClearOfTheDressing()
        {
            var failures = new System.Collections.Generic.List<string>();
            foreach (var s in spots.Where(s => s.place != B1ActivityPlace.Coaster))
            {
                var room = World(s, Room(s));
                room.Expand(-.004f);
                foreach (var r in dressing)
                    if (r.bounds.Intersects(room))
                        failures.Add($"{s.name} {room.min:F3}..{room.max:F3} meets {r.name} {r.bounds.min:F3}..{r.bounds.max:F3}");
                // the room-sized pieces only for the record: their boxes take in far more than they draw
                foreach (var r in drawn.Except(dressing))
                    if (r.bounds.Intersects(room)) TestContext.WriteLine($"{s.name}: inside the box of {r.name} {r.bounds.min:F3}..{r.bounds.max:F3}");
            }
            foreach (var a in spots.Where(s => s.place != B1ActivityPlace.Coaster))
                foreach (var b in spots.Where(s => s.place != B1ActivityPlace.Coaster && s != a))
                    if (a.GetInstanceID() < b.GetInstanceID() && World(a, Room(a)).Intersects(World(b, Room(b))))
                        failures.Add($"{a.name} and {b.name} overlap");
            Assert.That(failures, Is.Empty, string.Join("\n", failures));
        }
    }
}
