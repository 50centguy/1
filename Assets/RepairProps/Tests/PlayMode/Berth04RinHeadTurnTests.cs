using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using BorderRepair.FirstOrder;
using BorderRepair.TwoNight;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.Tests
{
    // Rin at the B1 counter turning her head. Her head mesh used to shear at the jaw and tear the hair at her nape into
    // long wedges down to the collar (the auto-rig spread it over the head, the neck and the chest); ClinicNpc now binds
    // it to the head bone alone. For each gaze, the stretch of every edge against the straight-ahead pose (edge length
    // ratio) on the head, neck and workwear meshes; the head mesh below the eyes must not stretch at all. Writes
    // rin_head.txt and frames from the front, three-quarters and behind.
    public sealed partial class Berth04PlayableTests
    {
        static readonly (string name, float yaw, float pitch)[] RinGazes =
        {
            ("yaw +30", 30, 0), ("yaw +55", 55, 0), ("yaw -30", -30, 0), ("yaw -55", -55, 0),
            ("down 22", 0, -22), ("up 18", 0, 18), ("yaw +55 down 22", 55, -22),
        };

        // The imported skins are not readable; a baked copy is, triangles and all.
        static Vector3[] BakeWorld(SkinnedMeshRenderer s, List<(int, int)> edgesOut = null)
        {
            var m = new Mesh();
            try
            {
                s.BakeMesh(m, true);
                var v = m.vertices;
                for (int i = 0; i < v.Length; i++) v[i] = s.transform.TransformPoint(v[i]);
                if (edgesOut != null) edgesOut.AddRange(Edges(m));
                return v;
            }
            finally { Object.Destroy(m); }
        }

        static List<(int, int)> Edges(Mesh mesh)
        {
            var set = new HashSet<long>();
            var list = new List<(int, int)>();
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                var t = mesh.GetTriangles(sub);
                for (int i = 0; i < t.Length; i += 3)
                    for (int k = 0; k < 3; k++)
                    {
                        int a = t[i + k], b = t[i + (k + 1) % 3];
                        if (a > b) (a, b) = (b, a);
                        if (set.Add(((long)a << 32) | (uint)b)) list.Add((a, b));
                    }
            }
            return list;
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator Rin_TurningHerHead_KeepsHeadMeshWhole()
        {
            var clinic = Object.FindFirstObjectByType<UnifiedClinicDirector>();
            var sku = RepairPropSupplyPolicy.SkuFor(RepairPropKind.Receiver);
            Assert.That(ClinicSupplies.Purchase(clinic.State, new Dictionary<string, int> { { sku, 1 } }, System.Guid.NewGuid().ToString("N"), out string reason), Is.True, reason);
            var join = Berth04Playable.Current.Join;
            var stand = Berth04Measure.Standpoints[0];
            join.Walker.PlaceAt(stand.feet + Vector3.back * .68f, stand.yaw, stand.pitch);
            var runtime = ClinicNpcRuntime.Current;
            yield return Berth04Measure.Until(() => runtime.Customer != null && !runtime.Customer.Walking, 65, "customer reaches counter");
            var rin = runtime.Customer;
            yield return Berth04Measure.Until(() => rin.GetComponent<RinReceiverHandoff>() == null && rin.GetComponent<RinCounterGreeting>() == null, 20, "greeting and handoff done");
            yield return new WaitForSeconds(.5f);
            // The runtime points her gaze at the player every frame; held still here, the test sets it.
            runtime.enabled = false;
            try
            {
                foreach (var r in rin.GetComponentsInChildren<Renderer>()) r.enabled = true;
                var head = rin.Head;
                var forward = rin.ModelForward;
                var side = Vector3.Cross(Vector3.up, forward).normalized;
                var skins = rin.GetComponentsInChildren<SkinnedMeshRenderer>();
                var headSkin = skins.Single(s => s.name == "Rin_Head");
                Assert.That(headSkin.sharedMesh.name, Does.EndWith("(head bone only)"), "the head mesh is rebound to the head bone");
                var sb = new StringBuilder("== Rin head turn\n");

                bool async = Berth04Measure.SyncShaders();
                var cam = Berth04Measure.MeasuringCamera();
                cam.fieldOfView = 34;
                var edges = skins.ToDictionary(s => s, s => new List<(int, int)>());
                rin.LookTarget = head.position + forward * 1.4f;
                yield return new WaitForSeconds(1.3f);
                var rest = skins.ToDictionary(s => s, s => BakeWorld(s, edges[s]));
                float restY = head.position.y;
                var worst = new Dictionary<string, float>();
                foreach (var (name, yaw, pitch) in RinGazes)
                {
                    var dir = Quaternion.AngleAxis(yaw, Vector3.up) * (Quaternion.AngleAxis(-pitch, side) * forward);
                    rin.LookTarget = head.position + dir * 1.4f;
                    yield return new WaitForSeconds(1.3f);
                    var now = skins.ToDictionary(s => s, s => BakeWorld(s));
                    sb.AppendFormat("-- {0}: eye toward {1}\n", name, (rin.Eye.position - head.position).normalized.ToString("F2"));
                    foreach (var s in skins)
                    {
                        var p = now[s]; var q = rest[s];
                        var ratios = new List<float>();
                        foreach (var (a, b) in edges[s])
                        {
                            // Below the eyes only on the head: a blink moves the lids and is not a stretch.
                            if (s == headSkin && q[a].y > restY + .02f && q[b].y > restY + .02f) continue;
                            float l0 = (q[a] - q[b]).magnitude;
                            if (l0 < 1e-5f) continue;
                            float r = (p[a] - p[b]).magnitude / l0;
                            ratios.Add(Mathf.Max(r, 1 / r));
                        }
                        ratios.Sort((x, y) => y.CompareTo(x));
                        float P(float f) => ratios.Count == 0 ? 1 : ratios[Mathf.Min(ratios.Count - 1, (int)(ratios.Count * f))];
                        sb.AppendFormat("   {0,-14} max {1:F2}  p0.1% {2:F2}  p1% {3:F2}  edges >1.25: {4}\n", s.name, P(0), P(.001f), P(.01f), ratios.Count(x => x > 1.25f));
                        worst[s.name] = Mathf.Max(worst.TryGetValue(s.name, out var w) ? w : 1, P(0));
                    }
                    if (Mathf.Abs(yaw) > 50)
                    {
                        var eye = head.position + Vector3.up * .06f;
                        foreach (var (view, offset) in new[] { ("front", forward * .62f), ("three-quarter", (forward + side).normalized * .62f), ("back three-quarter", (side - forward).normalized * .62f) })
                        {
                            cam.transform.position = eye + offset + Vector3.up * .02f;
                            cam.transform.LookAt(eye - Vector3.up * .05f);
                            Berth04Measure.Frame(cam, $"rin head - {Berth04Measure.Safe(name.Replace("+", "p").Replace("-", "m"))} - {view}.jpg");
                        }
                    }
                }
                Object.Destroy(cam.gameObject);
                Berth04Measure.RestoreShaders(async);
                Berth04Measure.Append("rin_head.txt", sb.ToString());
                // Before: the head mesh stretched up to x4.5-8 at the nape and jaw; the neck skin and the collar flex a little.
                Assert.That(worst["Rin_Head"], Is.LessThan(1.05f), "head mesh turns as one piece\n" + sb);
                Assert.That(worst["Rin_Neck"], Is.LessThan(1.35f), sb.ToString());
                Assert.That(worst["Rin_Workwear"], Is.LessThan(1.6f), sb.ToString());
            }
            finally { runtime.enabled = true; }
        }
    }
}
