using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.Tests
{
    // Read only: frames of the Japan kit pieces in place of the generated street furniture (ExteriorDistrictPass.
    // PlayableJapanKit.cs), from the street at eye height and in the B1. JAPAN_TAG names the frames (default "japan").
    public sealed partial class Berth04PlayableTests
    {
        [UnityTest, Explicit("diagnostic dump; run by name"), Timeout(600000)]
        public IEnumerator Diagnose_JapanKit()
        {
            for (int i = 0; i < 30; i++) yield return null;
            var tag = System.Environment.GetEnvironmentVariable("JAPAN_TAG") ?? "japan";
            var join = Berth04Playable.Current.Join;
            var m = Berth04Measure.MeasuringCamera();
            var views = new (string name, Vector3 at, Vector3 look, float fov)[]
            {
                ("street east from the stairhead", new Vector3(-6f, 2.9f, -9.5f), new Vector3(20f, 4.5f, -10f), 66),
                ("street west from the lane", new Vector3(14f, 2.9f, -9.5f), new Vector3(-18f, 4.5f, -10f), 66),
                ("stairhead kerb and pole", new Vector3(-1f, 2.8f, -12.6f), new Vector3(-4f, 3.2f, -9.6f), 70),
                ("vending and bollards", new Vector3(5.5f, 2.8f, -12.4f), new Vector3(5.5f, 2.6f, -4.2f), 70),
                ("bins and noodle bar", new Vector3(1f, 2.8f, -8.5f), new Vector3(2.5f, 2.6f, -14.2f), 72),
                ("lamps and signs south", new Vector3(-4f, 2.8f, -5.8f), new Vector3(10f, 7f, -14f), 66),
                ("signs and units north", new Vector3(-2f, 2.8f, -12.8f), new Vector3(-16f, 8f, -4f), 66),
                ("lane and alley lamps", new Vector3(16f, 2.8f, -12f), new Vector3(20f, 4f, -30f), 66),
                ("cross street", new Vector3(36f, 2.8f, -10.5f), new Vector3(48f, 4f, -7.5f), 66),
                ("B1 waiting bench", new Vector3(2.4f, 1.55f, -0.2f), new Vector3(4.9f, .7f, -2.3f), 74),
                ("B1 back room shelving", new Vector3(.6f, 1.5f, 2.6f), new Vector3(.6f, 1f, 5.1f), 74),
            };
            foreach (var v in views)
            {
                m.fieldOfView = v.fov;
                m.transform.SetPositionAndRotation(v.at, Quaternion.LookRotation(v.look - v.at));
                join.Evaluate(m);
                yield return null;
                Berth04Measure.Frame(m, tag + " - " + v.name + ".jpg", () => join.Evaluate(m));
            }
            Object.Destroy(m.gameObject);
        }

        // Read only: the skyline from the street and the quay (SKY_TAG names the frames, default "sky").
        [UnityTest, Explicit("diagnostic dump; run by name"), Timeout(600000)]
        public IEnumerator Diagnose_DarkCitySkyline()
        {
            for (int i = 0; i < 30; i++) yield return null;
            var tag = System.Environment.GetEnvironmentVariable("SKY_TAG") ?? "sky";
            var join = Berth04Playable.Current.Join;
            var m = Berth04Measure.MeasuringCamera();
            var views = new (string name, Vector3 at, Vector3 look, float fov)[]
            {
                ("east down the street", new Vector3(-6f, 2.9f, -9.5f), new Vector3(60f, 14f, -10f), 66),
                ("east over the cross street", new Vector3(36f, 2.9f, -10f), new Vector3(60f, 18f, -12f), 70),
                ("south up the lane", new Vector3(16f, 2.9f, -12f), new Vector3(16f, 22f, -45f), 70),
                ("north over the clinic", new Vector3(2f, 2.9f, -13.5f), new Vector3(-5f, 28f, 50f), 72),
                ("west from the quay", new Vector3(-20f, 2.9f, -8f), new Vector3(-60f, 20f, -30f), 70),
                ("north-west over the harbour", new Vector3(-24f, 2.9f, -4f), new Vector3(-80f, 50f, 110f), 70),
                ("east far tower", new Vector3(20f, 2.9f, -9.5f), new Vector3(150f, 60f, -10f), 60),
            };
            foreach (var v in views)
            {
                m.fieldOfView = v.fov;
                m.transform.SetPositionAndRotation(v.at, Quaternion.LookRotation(v.look - v.at));
                join.Evaluate(m);
                yield return null;
                Berth04Measure.Frame(m, tag + " - " + v.name + ".jpg", () => join.Evaluate(m));
            }
            Object.Destroy(m.gameObject);
        }

        // Read only: the lane detail (ExteriorDistrictPass.PlayableLaneDetail.cs) and the Japan kit's changes after it:
        // windows, banners, wires, fire escapes, pipes, terminals, manholes, litter, bins, the two Dark City buildings.
        // LANE_TAG names the frames (default "lane").
        [UnityTest, Explicit("diagnostic dump; run by name"), Timeout(600000)]
        public IEnumerator Diagnose_LaneDetail()
        {
            for (int i = 0; i < 30; i++) yield return null;
            var tag = System.Environment.GetEnvironmentVariable("LANE_TAG") ?? "lane";
            var join = Berth04Playable.Current.Join;
            var m = Berth04Measure.MeasuringCamera();
            var views = new (string name, Vector3 at, Vector3 look, float fov)[]
            {
                ("street east from the stairhead", new Vector3(-6f, 2.9f, -9.5f), new Vector3(20f, 5.5f, -10f), 66),
                ("street west from the lane", new Vector3(14f, 2.9f, -9.5f), new Vector3(-18f, 5.5f, -10f), 66),
                ("windows across the street", new Vector3(2f, 2.9f, -5.2f), new Vector3(-2f, 8.5f, -14.5f), 74),
                ("windows over the clinic", new Vector3(2f, 2.9f, -13.6f), new Vector3(1.5f, 15f, -3.7f), 74),
                ("bins and litter", new Vector3(4.5f, 2.6f, -10.5f), new Vector3(7f, 1.4f, -14f), 70),
                ("vending", new Vector3(5.8f, 2.7f, -9.5f), new Vector3(5.8f, 2.4f, -4.2f), 70),
                ("wires overhead", new Vector3(12f, 2.9f, -9.5f), new Vector3(-12f, 11f, -9.5f), 70),
                ("banner south", new Vector3(-13f, 2.9f, -9.5f), new Vector3(-17.6f, 4.8f, -14.5f), 66),
                ("banner north and terminals", new Vector3(20f, 2.9f, -10.5f), new Vector3(17f, 4.5f, -4f), 70),
                ("terminal south", new Vector3(20.5f, 2.7f, -9.5f), new Vector3(24f, 2.2f, -14.3f), 66),
                ("lane south", new Vector3(16f, 2.9f, -13f), new Vector3(16f, 5f, -33f), 70),
                ("lane fire escapes", new Vector3(16.5f, 2.6f, -15.5f), new Vector3(13f, 8.5f, -21.5f), 74),
                ("lane end building", new Vector3(16f, 2.7f, -27f), new Vector3(16f, 6f, -34f), 74),
                ("cross street", new Vector3(36f, 2.9f, -10.5f), new Vector3(48f, 6f, -7.5f), 66),
                ("cross street east", new Vector3(43f, 2.8f, -19f), new Vector3(48f, 9f, -4f), 74),
                ("manhole and steam", new Vector3(-3f, 2.7f, -9f), new Vector3(-5f, 1.2f, -11.2f), 66),
                ("banner close", new Vector3(26.6f, 3.0f, -10.5f), new Vector3(26.6f, 4.7f, -14.5f), 60),
                ("wires up", new Vector3(-10f, 2.9f, -9.5f), new Vector3(-9f, 12f, -9.6f), 84),
                ("over the clinic from across", new Vector3(1.5f, 6.5f, -14.2f), new Vector3(1.5f, 15.5f, -3.7f), 66),
                ("over the clinic level", new Vector3(1.5f, 15f, -14.2f), new Vector3(1.5f, 15f, -3.7f), 70),
                ("pipe rack", new Vector3(43f, 3f, -17f), new Vector3(47.5f, 7.2f, -6f), 70),
                ("wire ends", new Vector3(-10.5f, 7.8f, -7.6f), new Vector3(-12.5f, 11.4f, -3.9f), 60),
                ("pole drops", new Vector3(-13.5f, 3f, -12.5f), new Vector3(-17.5f, 9f, -9f), 72),
                ("bracket close", new Vector3(-15.2f, 7.4f, -6.4f), new Vector3(-16.4f, 8.3f, -4.0f), 50),
                ("bracket close 2", new Vector3(-11.2f, 10.2f, -6.8f), new Vector3(-12.5f, 11.6f, -4.0f), 50),
            };
            foreach (var v in views)
            {
                m.fieldOfView = v.fov;
                m.transform.SetPositionAndRotation(v.at, Quaternion.LookRotation(v.look - v.at));
                join.Evaluate(m);
                yield return null;
                Berth04Measure.Frame(m, tag + " - " + v.name + ".jpg", () => join.Evaluate(m));
            }
            Object.Destroy(m.gameObject);
        }

        // Read only: what lies between a camera across the street and the N2 lamp windows, and the N2 face's state, into the log.
        [UnityTest, Explicit("diagnostic dump; run by name"), Timeout(600000)]
        public IEnumerator Diagnose_N2Lamps()
        {
            for (int i = 0; i < 30; i++) yield return null;
            var sb = new System.Text.StringBuilder("[N2Lamps]\n");
            var from = new Vector3(1.5f, 15f, -14.2f);
            var targets = new[] { new Vector3(-5.89f, 15.22f, -3.09f), new Vector3(6.91f, 15.22f, -3.42f), new Vector3(0.38f, 10.31f, -3.42f) };
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (r.name.StartsWith("Facade - N2"))
                {
                    var mf = r.GetComponent<MeshFilter>();
                    sb.Append("N2 face ").Append(r.name).Append(" active ").Append(r.gameObject.activeInHierarchy).Append(" on ").Append(r.enabled).Append(" off ").Append(r.forceRenderingOff)
                      .Append(" mesh ").Append(mf != null && mf.sharedMesh != null ? mf.sharedMesh.name + " subs " + mf.sharedMesh.subMeshCount : "none").Append(" static batched ").Append(r.isPartOfStaticBatch)
                      .Append(" mats ").Append(string.Join(",", System.Linq.Enumerable.Select(r.sharedMaterials, mm => mm == null ? "null" : mm.name + "/" + mm.shader.name))).Append('\n');
                }
                if (!r.enabled || !r.gameObject.activeInHierarchy || r is ParticleSystemRenderer) continue;
                foreach (var t in targets)
                {
                    var d = t - from;
                    if (r.bounds.IntersectRay(new Ray(from, d.normalized), out var dist) && dist < d.magnitude - .05f)
                        sb.Append("  before ").Append(t.ToString("F1")).Append(" at ").Append(dist.ToString("F1")).Append(": ").Append(r.name).Append(" <- ").Append(r.transform.parent != null ? r.transform.parent.name : "").Append(" bounds ").Append(r.bounds.min.ToString("F1")).Append("..").Append(r.bounds.max.ToString("F1")).Append('\n');
                }
            }
            Debug.Log(sb.ToString());
            System.IO.File.WriteAllText(System.IO.Path.Combine(Application.dataPath, "../Temp/n2lamps.txt"), sb.ToString());
        }

        // Read only: the B1 (the clinic) from inside, for the interior replacement. B1_TAG names the frames (default "b1").
        [UnityTest, Explicit("diagnostic dump; run by name"), Timeout(600000)]
        public IEnumerator Diagnose_B1Interior()
        {
            for (int i = 0; i < 30; i++) yield return null;
            var tag = System.Environment.GetEnvironmentVariable("B1_TAG") ?? "b1";
            var join = Berth04Playable.Current.Join;
            var m = Berth04Measure.MeasuringCamera();
            var views = new (string name, Vector3 at, Vector3 look, float fov)[]
            {
                ("in from the gate", new Vector3(0f, 1.6f, -3.0f), new Vector3(1.5f, 1.1f, 2.5f), 80),
                ("front from the back", new Vector3(-1.4f, 1.6f, 2.2f), new Vector3(3f, 1.1f, -3.2f), 80),
                ("waiting side", new Vector3(2.4f, 1.6f, -1.3f), new Vector3(5f, .9f, -2.6f), 78),
                ("surgery bay", new Vector3(2.0f, 1.6f, -.6f), new Vector3(4.6f, 1.1f, 1.9f), 78),
                ("workshop bench", new Vector3(.6f, 1.6f, -.2f), new Vector3(-2f, 1f, .7f), 78),
                ("dock corner", new Vector3(1.2f, 1.6f, -1.2f), new Vector3(-.3f, .8f, 2.6f), 78),
                ("ceiling", new Vector3(1.5f, 1.2f, -.8f), new Vector3(1.6f, 2.8f, .9f), 90),
                ("window and cabinets", new Vector3(2.6f, 1.6f, -1.0f), new Vector3(2.8f, .9f, -3.4f), 78),
                ("back wall and door", new Vector3(2.4f, 1.6f, -.8f), new Vector3(1.8f, 1.1f, 2.7f), 78),
            };
            foreach (var v in views)
            {
                m.fieldOfView = v.fov;
                m.transform.SetPositionAndRotation(v.at, Quaternion.LookRotation(v.look - v.at));
                join.Evaluate(m);
                yield return null;
                Berth04Measure.Frame(m, tag + " - " + v.name + ".jpg", () => join.Evaluate(m));
            }
            Object.Destroy(m.gameObject);
        }

        // Read only: the state of the kit pieces once the joined scene runs (active, renderers on, switched off by a
        // runtime, layer, shaders), into the log.
        [UnityTest, Explicit("diagnostic dump; run by name"), Timeout(600000)]
        public IEnumerator Diagnose_JapanKitState()
        {
            for (int i = 0; i < 30; i++) yield return null;
            var sb = new System.Text.StringBuilder("[JapanState]\n");
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!t.name.Contains("(kit)") || !(t.name.StartsWith("Vending") || t.name.StartsWith("SmallBlockade") || t.name.StartsWith("AirCon") || t.name.StartsWith("TrashCan1"))) continue;
                sb.Append(t.name).Append(" active ").Append(t.gameObject.activeInHierarchy).Append(" layer ").Append(t.gameObject.layer).Append(" at ").Append(t.position.ToString("F2")).Append(" scale ").Append(t.lossyScale.ToString("F2")).Append('\n');
                foreach (var r in t.GetComponentsInChildren<Renderer>(true))
                    sb.Append("   ").Append(r.name).Append(" on ").Append(r.enabled).Append(" off ").Append(r.forceRenderingOff).Append(" layer ").Append(r.gameObject.layer)
                      .Append(" mask ").Append(r.renderingLayerMask).Append(" bounds ").Append(r.bounds.center.ToString("F2")).Append(r.bounds.size.ToString("F2"))
                      .Append(" mats ").Append(string.Join(",", System.Linq.Enumerable.Select(r.sharedMaterials, mm => mm == null ? "null" : mm.name + "/" + mm.shader.name + "/q" + mm.renderQueue))).Append('\n');
            }
            Debug.Log(sb.ToString());
        }
    }
}
