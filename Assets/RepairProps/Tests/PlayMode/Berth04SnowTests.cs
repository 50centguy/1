using System.Collections;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BorderRepair.RepairProps.Tests
{
    public sealed partial class Berth04PlayableTests
    {
        // The snow lies on the street as geometry, on the ground that is walked. The shovel at the stairhead can be aimed
        // at and taken; held down and walked, it clears a strip of the street to the ground, and what it gathered is left
        // on a heap where the push ends. Walking leaves trodden prints. Taken down the stairs, the shovel is left back at
        // the stairhead. Frames before, during and after are kept.
        [UnityTest, Timeout(300000)]
        public IEnumerator Street_SnowCanBeShovelledAndTrodden()
        {
            var snow = Berth04Snow.Current;
            Assert.That(snow, Is.Not.Null, "snow runtime");
            Assert.That(snow.Ready, Is.True, "track map built");
            Assert.That(snow.Shovel, Is.Not.Null, "the stairhead shovel");
            var join = Berth04Playable.Current.Join;
            var walker = join.Walker;
            var cc = walker.GetComponent<CharacterController>();
            var log = new StringBuilder("snow:\n");
            log.Append("  map ").Append(snow.MapRect).Append(", shovel at ").Append(snow.ShovelHome.ToString("F2")).Append('\n');

            // The snow is there as geometry over the whole street (as far as the cross street at the east end), standing
            // on the ground the player walks on.
            log.Append("  layer: ").Append(snow.LayerChunkCount).Append(" chunks, detail now ").Append(snow.LayerDetailCounts).Append('\n');
            Assert.That(snow.LayerChunkCount, Is.GreaterThan(40), "the snow layer");
            Assert.That(snow.MapRect.xMax, Is.GreaterThan(47f), "the map reaches the cross street");
            foreach (var at in new[] { new Vector3(.05f, 1.9f, -12.5f), new Vector3(-6f, 1.9f, -9.4f), new Vector3(16f, 1.9f, -24f), new Vector3(44.7f, 1.9f, -6f) })
            {
                Assert.That(Physics.Raycast(at, Vector3.down, out var hit, 4f, ~0, QueryTriggerInteraction.Ignore), Is.True, "ground at " + at);
                float under = snow.LayerGroundAt(at);
                log.Append("  ground at ").Append(at.ToString("F1")).Append(": collider ").Append(hit.collider.name).Append(" ").Append(hit.point.y.ToString("F3")).Append(", layer's ").Append(under.ToString("F3")).Append('\n');
                Assert.That(under, Is.EqualTo(hit.point.y).Within(.04f), "the layer stands on the walked ground at " + at);
            }

            // Aim at it from a step away and take it.
            var home = snow.ShovelHome;
            var feet = home + new Vector3(0, 0, -1.0f);
            feet.y = home.y - .1f;
            cc.enabled = false; walker.PlaceAt(feet, 0); cc.enabled = true;
            walker.LookAt(home);
            for (float t = 0; t < .5f; t += Time.unscaledDeltaTime) yield return null;
            log.Append("  aimed hint: ").Append(snow.HintText ?? "-").Append('\n');
            Berth04Measure.Frame(join.Eye, "snow - shovel at the stairhead.jpg");
            Assert.That(snow.PickUp(), Is.True, "taken");
            Assert.That(snow.Holding, Is.True);
            cc.enabled = false; walker.PlaceAt(new Vector3(.05f, 1.25f, -12.5f), 90, 14); cc.enabled = true;
            for (float t = 0; t < .4f; t += Time.unscaledDeltaTime) yield return null;
            Berth04Measure.Frame(join.Eye, "snow - carrying.jpg");

            // Out on the street; push along it, whichever way is open.
            var street = new Vector3(.05f, 1.25f, -12.5f);
            float bestArea = 0; int bestYaw = 90;
            foreach (int yaw in new[] { 90, 270 })
            {
                cc.enabled = false; walker.PlaceAt(street, yaw, 40); cc.enabled = true;
                for (float t = 0; t < .3f; t += Time.unscaledDeltaTime) yield return null;
                float before = snow.ClearedArea;
                snow.ScriptedPush = true;
                walker.ScriptedMove = new Vector2(0, 1);
                for (float t = 0; t < 1.6f; t += Time.unscaledDeltaTime) yield return null;
                if (yaw == 90) Berth04Measure.Frame(join.Eye, "snow - pushing.jpg");
                log.Append("  scrape level while pushing ").Append(snow.ScrapeLevel.ToString("F2")).Append('\n');
                walker.ScriptedMove = null;
                snow.ScriptedPush = false;
                for (int i = 0; i < 4; i++) yield return null;
                float area = snow.ClearedArea - before;
                log.Append("  push yaw ").Append(yaw).Append(": cleared ").Append(area.ToString("F2")).Append(" m2, heaps ").Append(snow.HeapCount)
                    .Append(", heap volume ").Append(snow.HeapVolume.ToString("F3")).Append(" m3, ended at ").Append(walker.transform.position.ToString("F2")).Append('\n');
                if (area > bestArea) { bestArea = area; bestYaw = yaw; }
            }
            Assert.That(bestArea, Is.GreaterThan(.25f), "a push clears a strip");
            Assert.That(snow.HeapCount, Is.GreaterThanOrEqualTo(1), "what it gathered is on a heap");
            Assert.That(snow.HeapVolume, Is.GreaterThan(.01f).And.LessThan(1f), "heap volume");
            Assert.That(snow.Carried, Is.EqualTo(0).Within(1e-4f), "nothing left on the blade");
            var heapGo = GameObject.Find("Shovelled heap (runtime)");
            Assert.That(heapGo != null && heapGo.GetComponent<Collider>() != null && heapGo.GetComponent<Collider>().enabled, Is.True, "the heap is solid");

            // Look back over the cleared strip.
            cc.enabled = false; walker.PlaceAt(street + new Vector3(bestYaw == 90 ? -1.2f : 1.2f, 0, -.6f), bestYaw, 38); cc.enabled = true;
            for (float t = 0; t < .4f; t += Time.unscaledDeltaTime) yield return null;
            Berth04Measure.Frame(join.Eye, "snow - cleared strip and heap.jpg");
            // Along the strip, low: its sides are the cut snow.
            cc.enabled = false; walker.PlaceAt(street + new Vector3(bestYaw == 90 ? -2.4f : 2.4f, 0, .25f), bestYaw, 16); cc.enabled = true;
            for (float t = 0; t < .4f; t += Time.unscaledDeltaTime) yield return null;
            Berth04Measure.Frame(join.Eye, "snow - along the cleared strip.jpg");

            // Put down where the player stands.
            var kbFree = walker.transform.position;
            snow.PutDown(false);
            Assert.That(snow.Holding, Is.False);
            Assert.That(Vector3.Distance(Flat(snow.Shovel.position), Flat(kbFree)), Is.LessThan(1.2f), "put down by the player");

            // Footprints: a walk without the shovel treads the snow.
            cc.enabled = false; walker.PlaceAt(street + new Vector3(0, 0, .9f), bestYaw == 90 ? 270 : 90, 30); cc.enabled = true;
            for (float t = 0; t < .3f; t += Time.unscaledDeltaTime) yield return null;
            var start = walker.transform.position;
            walker.ScriptedMove = new Vector2(0, 1);
            for (float t = 0; t < 1.4f; t += Time.unscaledDeltaTime) yield return null;
            walker.ScriptedMove = null;
            var end = walker.transform.position;
            float Trodden()
            {
                float most = 0;
                for (float s = .15f; s <= .85f; s += .05f)
                {
                    var p = Vector3.Lerp(start, end, s);
                    var right = Vector3.Cross(Vector3.up, Flat(end - start).normalized);
                    most = Mathf.Max(most, Mathf.Max(snow.TrackAt(p + right * .11f).x, snow.TrackAt(p - right * .11f).x));
                }
                return most;
            }
            float trodden = Trodden();
            log.Append("  walked ").Append(Vector3.Distance(start, end).ToString("F2")).Append(" m, trodden max ").Append(trodden.ToString("F2")).Append('\n');
            Assert.That(trodden, Is.GreaterThan(.3f), "footprints");
            cc.enabled = false; walker.PlaceAt(start + Flat(start - end).normalized * .9f, bestYaw == 90 ? 270 : 90, 30); cc.enabled = true;
            for (float t = 0; t < .4f; t += Time.unscaledDeltaTime) yield return null;
            Berth04Measure.Frame(join.Eye, "snow - footprints.jpg");

            // Snow keeps falling: a minute on, the prints are shallower; four minutes on, gone.
            snow.Settle(60);
            float minute = Trodden();
            snow.Settle(180);
            float later = Trodden();
            log.Append("  trodden after 1 min ").Append(minute.ToString("F2")).Append(", after 4 min ").Append(later.ToString("F2")).Append('\n');
            Assert.That(minute, Is.LessThan(trodden - .1f).And.GreaterThan(.05f), "filling in");
            Assert.That(later, Is.LessThan(.02f), "filled in");

            // Taken back down into the B1, it is left at the stairhead.
            snow.PickUp();
            cc.enabled = false; walker.PlaceAt(new Vector3(.1f, .05f, -.15f), 180); cc.enabled = true;
            for (float t = 0; t < .5f && snow.Holding; t += Time.unscaledDeltaTime) yield return null;
            Assert.That(snow.Holding, Is.False, "left outside");
            Assert.That(Vector3.Distance(snow.Shovel.position, home), Is.LessThan(.01f), "back at the stairhead");
            Berth04Measure.Append("snow.txt", log.ToString());
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
    }
}
