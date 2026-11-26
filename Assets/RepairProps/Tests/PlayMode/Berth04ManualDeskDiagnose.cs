using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using BorderRepair.TwoNight;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.Tests
{
    // Diagnostic: the printed service manual on the B1 bench. What it rests on (a ray down from each corner of its
    // board), and how it looks from where the player stands and from the bench close-up.
    public sealed partial class Berth04PlayableTests
    {
        [UnityTest, Explicit("diagnostic; run by name"), Timeout(600000)]
        public IEnumerator Diagnose_ManualDesk()
        {
            for (int i = 0; i < 30; i++) yield return null;
            var sb = new StringBuilder("== service manual on the bench\n");
            var manual = RepairBenchV2Runtime.Current != null ? RepairBenchV2Runtime.Current.Manual : null;
            sb.AppendFormat("manual {0}, desk {1}\n", manual != null, manual != null && manual.DeskProp != null);
            Assert.IsNotNull(manual, "service manual installed on the B1 bench");
            var desk = manual.DeskProp.transform;
            var board = desk.GetComponentsInChildren<Collider>(true).First(c => c.enabled);
            var b = board.bounds;
            sb.AppendFormat("board centre {0}, size {1}, active {2}\n", b.center.ToString("F3"), b.size.ToString("F3"), desk.gameObject.activeInHierarchy);
            var points = new List<(string, Vector3)> { ("centre", b.center) };
            // Corners of the board's world bounds (the board lies flat, so these are its own corners), just inside.
            foreach (var (n, x, z) in new[] { ("-x -z", -1, -1), ("+x -z", 1, -1), ("-x +z", -1, 1), ("+x +z", 1, 1) })
                points.Add((n, new Vector3(b.center.x + x * b.extents.x * .9f, b.center.y, b.center.z + z * b.extents.z * .9f)));
            foreach (var (n, p) in points)
            {
                var from = new Vector3(p.x, b.min.y + .05f, p.z);
                var hit = Physics.RaycastAll(from, Vector3.down, .8f, ~0, QueryTriggerInteraction.Ignore)
                    .Where(h => !h.transform.IsChildOf(desk)).OrderBy(h => h.distance).FirstOrDefault();
                sb.AppendFormat("  {0,-10} {1}  -> {2}\n", n, p.ToString("F3"),
                    hit.collider != null ? hit.collider.name + " gap " + (b.min.y - hit.point.y).ToString("F3") + " m" : "nothing within .8 m");
            }
            // What else stands on the bench top: everything within 30 cm above it, in the bench's own frame
            // (x along the lip, z toward the player), to find a clear patch for the board.
            var bench = RepairBenchV2Runtime.Current.Bench.transform;
            var top = bench.GetComponentsInChildren<Renderer>(true).Where(r => r.name == "BV2_Top").Select(r => r.bounds).FirstOrDefault();
            sb.AppendFormat("BV2_Top {0} .. {1}; desk local {2}, forward {3}\n", top.min.ToString("F3"), top.max.ToString("F3"),
                bench.InverseTransformPoint(b.center).ToString("F3"), desk.forward.ToString("F2"));
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                var rb = r.bounds;
                if (!r.enabled || r.forceRenderingOff || !r.gameObject.activeInHierarchy || rb.max.y < top.max.y + .002f || rb.min.y > top.max.y + .3f) continue;
                if (rb.max.x < top.min.x - .3f || rb.min.x > top.max.x + .3f || rb.max.z < top.min.z - .3f || rb.min.z > top.max.z + .3f) continue;
                if (rb.size.x > 3 || rb.size.z > 3) continue;
                sb.AppendFormat("  on top: {0,-34} x {1:F3}..{2:F3}  z {3:F3}..{4:F3}  y {5:F3}..{6:F3}\n", r.name, rb.min.x, rb.max.x, rb.min.z, rb.max.z, rb.min.y, rb.max.y);
            }
            bool async = Berth04Measure.SyncShaders();
            var clinic = Object.FindFirstObjectByType<UnifiedClinicDirector>();
            {
                // Straight down over the bench.
                var c = clinic.RoomCamera;
                var keep = (c.transform.position, c.transform.rotation, c.fieldOfView);
                c.transform.SetPositionAndRotation(new Vector3(top.center.x, top.max.y + 1.6f, top.center.z), Quaternion.Euler(90, 0, 0));
                c.fieldOfView = 60;
                Berth04Measure.Frame(c, "manual - bench from above.jpg");
                c.transform.SetPositionAndRotation(keep.position, keep.rotation); c.fieldOfView = keep.fieldOfView;
            }
            var walker = Berth04Playable.Current.Join.Walker;
            var approach = b.center - desk.forward * .53f;
            approach.y = clinic.BenchStandPoint.y;
            walker.PlaceAt(approach, 0);
            walker.LookAt(b.center);
            for (int i = 0; i < 6; i++) yield return null;
            sb.AppendFormat("walking aim {0}, reach {1:F2}, hint {2}\n", clinic.CanAimAtWorkSurface, clinic.WalkingReach, GameObject.Find("RX_DeskHint") != null);
            Berth04Measure.Frame(clinic.RoomCamera, "manual - from the player.jpg");
            // Low and from the side, to see whether the board rests on a top or hangs in the air.
            var cam = clinic.RoomCamera;
            var pose = (cam.transform.position, cam.transform.rotation, cam.fieldOfView);
            cam.transform.position = b.center + desk.right * .55f + Vector3.up * .08f - desk.forward * .15f;
            cam.transform.LookAt(b.center);
            cam.fieldOfView = 50;
            Berth04Measure.Frame(cam, "manual - side, low.jpg");
            cam.transform.SetPositionAndRotation(pose.position, pose.rotation); cam.fieldOfView = pose.fieldOfView;
            // At the bench with the receiver in, from the close-up camera's own pose.
            string sku = RepairPropSupplyPolicy.SkuFor(RepairPropKind.Receiver);
            ClinicSupplies.Purchase(clinic.State, new Dictionary<string, int> { { sku, 1 } }, System.Guid.NewGuid().ToString("N"), out _);
            clinic.Interact(ClinicTradeAction.Receive);
            yield return null;
            clinic.PlaceOnBench();
            for (int i = 0; i < 40; i++) yield return null;
            var view = clinic.Station.Inspector.ViewCamera;
            var onScreen = view.WorldToScreenPoint(b.center);
            sb.AppendFormat("bench view: paper at screen {0} of {1}x{2}\n", onScreen.ToString("F0"), view.pixelWidth, view.pixelHeight);
            Berth04Measure.Frame(view, "manual - bench close-up.jpg");
            Berth04Measure.RestoreShaders(async);
            Berth04Measure.Append("manual_desk.txt", sb.ToString());
        }
    }
}
