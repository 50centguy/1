using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BorderRepair.RepairProps.EditorTools
{
    // Pieces the B1 passes had put into one another, found by Berth04OverlapScan in the joined scene. Each pass placed its
    // own things without seeing what a later pass, or the clinic scene, puts beside them. The passes now keep them apart.
    // ApplyB1Clearances moves them apart in the saved district without rebuilding it:
    //   - The waiting bench (the kit's Bench2, fitted to the old chairs' length) ran 7 cm into the water dispenser and over
    //     its paper cups. The wall between the dispenser and the drip bucket under the heating pipe's leak is some 17 cm shorter
    //     than the bench, so it is made shorter along its length (1.5 m, still three seats; its seat and back keep their height)
    //     and fitted between the two.
    //   - The sill cabinet's CRT stood half over the mug that was there first. It stands 9 cm further east, short of the radio.
    //   - The string of festive bulbs along the top of the left wall ran through the receiving counter's wall cabinet (the
    //     clinic scene's B1ReceivingCounter) and started inside the front downstand beam. It is taken out, with its fiddle
    //     (DropFestiveBulbs; the interior pass no longer hangs it).
    //   - The back downstand beam ran through the surgery gantry's ring. The ring hangs from the clinic scene's bed, so the
    //     beam pass never had it among the things it looked round. The beam now stops in the bay's partition, which carries
    //     it. Nowhere else on that side of the room is free for a whole beam: the bench's task light hangs just west of the
    //     ring's circle.
    // The authored B1 scene (B1_InteriorArt, see AuthoredInterior) now holds part of the room: the water dispenser, the
    // chairs' solid, the beams and the B1 kit, three of the fiddles. ApplyB1Clearances opens it beside the district, looks
    // through both and saves the ones it changed.
    public static partial class ExteriorDistrictPass
    {
        // Where the B1 cyber pass stands the CRT on the sill cabinet (x of the set's origin; the mug stands west of it, the radio east).
        const float SillCrtX = 2.45f;

        [MenuItem("Border Repair/Berth 04/Clear B1 overlaps in the saved district")]
        public static void ApplyB1Clearances()
        {
            var scene = EditorSceneManager.OpenScene(PlayableDistrict, OpenSceneMode.Single);
            var holder = scene.GetRootGameObjects().Select(g => g.transform).FirstOrDefault(t => t.name.StartsWith("District - moved to meet the clinic door"));
            if (holder == null) { Debug.LogError("[Exterior] no district holder in " + PlayableDistrict); return; }
            var art = System.IO.File.Exists(Berth04Playable.InteriorArtScene) ? EditorSceneManager.OpenScene(Berth04Playable.InteriorArtScene, OpenSceneMode.Additive) : default;
            var roots = new[] { holder }.Concat(art.IsValid() ? art.GetRootGameObjects().Select(g => g.transform) : Enumerable.Empty<Transform>()).ToArray();
            var touched = new System.Collections.Generic.HashSet<UnityEngine.SceneManagement.Scene>();
            var report = new StringBuilder();
            var all = roots.SelectMany(r => r.GetComponentsInChildren<Transform>(true)).ToArray();
            Transform Named(string name) => all.FirstOrDefault(t => t.name == name && B1Room.Contains(BoundsOf(t).center));
            T[] Every<T>() where T : Component => roots.SelectMany(r => r.GetComponentsInChildren<T>(true)).ToArray();

            // the bench, and what rides on it (the newspaper and its fiddle keep their place on the seat)
            var bench = all.FirstOrDefault(t => t.name == "Bench2 (kit)" && t.parent != null && t.parent.name == "B1 - waiting bench and cartons");
            var water = Named("Water dispenser");
            if (bench != null && water != null)
            {
                var before = bench.localToWorldMatrix;
                if (FitBench(bench, water, Named("Drip bucket"), out var what))
                {
                    var map = bench.localToWorldMatrix * before.inverse;
                    touched.Add(bench.gameObject.scene);
                    var riders = new[] { bench.parent.Find(NewsProp) }
                        .Concat(Every<B1Fiddle>().Where(f => f.kind == B1FiddleKind.Newspaper).Select(f => f.transform));
                    foreach (var t in riders.Where(t => t != null)) { Shift(t, map.MultiplyPoint3x4(t.position) - t.position); touched.Add(t.gameObject.scene); }
                    var solid = Every<Collider>().Select(c => c.transform).FirstOrDefault(t => t.name == "Solid - Waiting chairs - three linked");
                    SolidAlong(solid, KitBounds(bench.gameObject));
                    if (solid != null) touched.Add(solid.gameObject.scene);
                    report.Append("bench ").Append(what).Append("; the newspaper, its fiddle and the chairs' solid with it\n");
                }
                else report.Append("bench: between the water dispenser and the drip bucket\n");
            }
            else report.Append("bench or water dispenser: not found\n");

            // the CRT, east of the mug
            var crt = all.FirstOrDefault(t => t.name == "CRT - port notice channel, on the sill cabinet");
            var casing = crt != null ? crt.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name == "Casing") : null;
            if (casing != null)
            {
                // the cyber pass puts the casing's middle 2 cm behind the set's origin, turned 18 degrees
                float dx = SillCrtX - (casing.bounds.center.x - (Quaternion.Euler(0, -18, 0) * new Vector3(0, 0, .02f)).x);
                if (Mathf.Abs(dx) > .005f) { Shift(crt, Vector3.right * dx); touched.Add(crt.gameObject.scene); report.Append("CRT moved ").Append(dx.ToString("F3")).Append(" m east\n"); }
                else report.Append("CRT: in place\n");
            }
            else report.Append("CRT: not found\n");

            // the festive bulbs, out
            foreach (var root in roots)
            {
                var gone = DropFestiveBulbs(root);
                if (!gone.EndsWith("none")) touched.Add(root.gameObject.scene);
                report.Append(root.name).Append(": ").Append(gone).Append('\n');
            }

            // the beams, off the ring: one over the surgery bay stops at the bay's partition (the B1 kit is the district's
            // child, or sits somewhere in the authored scene)
            var kit = all.FirstOrDefault(t => t.name.StartsWith(B1KitRoot) && (t.parent == holder || !t.IsChildOf(holder)) && t.Cast<Transform>().Any(c => c.name == "Downstand beam, cast concrete"));
            var shell = Every<Renderer>().Where(r => B1Room.Contains(r.bounds.center) && !UnderKit(r.transform, B1KitRoot)).ToList();
            var ceiling = shell.FirstOrDefault(r => r.name == "Ceiling");
            var partition = shell.FirstOrDefault(r => r.name == "Surgery privacy partition");
            var ring = ceiling != null ? SurgeryRingFootprint(holder, ceiling.bounds.min.y) : null;
            if (kit != null && ring.HasValue)
                foreach (var beam in kit.Cast<Transform>().Where(t => t.name == "Downstand beam, cast concrete"))
                {
                    var b = beam.GetComponent<Renderer>().bounds;
                    if (!b.Intersects(ring.Value)) continue;
                    var cut = ShortOfRing(b, ring.Value, partition);
                    if (cut == null) { report.Append("beam at z ").Append(b.center.z.ToString("F2")).Append(" crosses the ring, no partition to stop at\n"); continue; }
                    beam.position = cut.Value.center;
                    beam.localScale = cut.Value.size;
                    touched.Add(beam.gameObject.scene);
                    report.Append("beam at z ").Append(b.center.z.ToString("F2")).Append(" now ends at x ").Append(cut.Value.max.x.ToString("F2")).Append(", in the surgery bay partition\n");
                }
            else report.Append("beams: ").Append(kit == null ? "no B1 kit" : "no gantry ring in the district's clinic assets").Append('\n');

            foreach (var s in touched)
            {
                EditorSceneManager.MarkSceneDirty(s);
                EditorSceneManager.SaveScene(s);
            }
            report.Append(touched.Count == 0 ? "nothing to save" : "saved " + string.Join(", ", touched.Select(s => s.path))).Append('\n');
            Debug.Log("[Exterior] B1 clearances\n" + report);
        }

        // The string of festive bulbs the interior pass hung along the top of the left wall, and the fiddle that switched it
        // (a fiddle whose kind B1FiddleKind no longer has).
        static string DropFestiveBulbs(Transform holder)
        {
            var gone = holder.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Old festive bulbs over the counter" && B1Room.Contains(BoundsOf(t).center)).Select(t => t.gameObject)
                .Concat(holder.GetComponentsInChildren<B1Fiddle>(true).Where(f => !System.Enum.IsDefined(typeof(B1FiddleKind), f.kind)).Select(f => f.gameObject))
                .ToList();
            foreach (var go in gone) if (go != null) Object.DestroyImmediate(go);
            return gone.Count == 0 ? "festive bulbs: none" : "festive bulbs: taken out (" + gone.Count + " objects, the string and its fiddle)";
        }

        static void Shift(Transform t, Vector3 by)
        {
            t.position += by;
            if (PrefabUtility.IsPartOfPrefabInstance(t)) PrefabUtility.RecordPrefabInstancePropertyModifications(t);
        }

        // A beam across the room that would run through the ring: from its west end to 2 cm into the surgery bay's
        // partition (a full-height wall between the room and the ring), which carries it. Null if there is no such wall.
        static Bounds? ShortOfRing(Bounds beam, Bounds ring, Renderer partition)
        {
            if (partition == null) return null;
            var p = partition.bounds;
            if (p.max.x > ring.min.x || p.min.x <= beam.min.x || p.max.y < beam.max.y - .05f || p.min.z > beam.min.z || p.max.z < beam.max.z) return null;
            var cut = new Bounds();
            cut.SetMinMax(beam.min, new Vector3(p.min.x + .02f, beam.max.y, beam.max.z));
            return cut;
        }

        // B1Colliders' box for a piece of furniture.
        static Transform SolidOf(Transform holder, string piece) =>
            holder.GetComponentsInChildren<Collider>(true).Select(c => c.transform).FirstOrDefault(t => t.name == "Solid - " + piece);

        // The bench along the wall from 1.5 cm past the water dispenser (and the paper cups on its side) to 1.5 cm short of
        // the drip bucket under the heating pipe's leak. Too long for that, it is shortened along its length only, so its
        // seat and back stay at the height whoever sits on it expects. False if it already fits.
        static bool FitBench(Transform bench, Transform water, Transform bucket, out string what)
        {
            const float gap = .015f, slack = .003f;
            what = "";
            var b = KitBounds(bench.gameObject);
            var along = b.size.x > b.size.z ? Vector3.right : Vector3.forward;
            var w = BoundsOf(water);
            float side = Mathf.Sign(Vector3.Dot(b.center - w.center, along));
            float U(Vector3 p) => side * Vector3.Dot(p, along);   // along the wall, growing away from the dispenser
            float lo = Mathf.Max(U(w.min), U(w.max)) + gap, hi = float.PositiveInfinity;
            if (bucket != null) { var k = BoundsOf(bucket); hi = Mathf.Min(U(k.min), U(k.max)) - gap; }
            float near = Mathf.Min(U(b.min), U(b.max)), far = Mathf.Max(U(b.min), U(b.max));
            if (near >= lo - slack && far <= hi + slack) return false;
            if (far - near > hi - lo)
            {
                float f = (hi - lo) / (far - near);
                // the bench's own axis that lies along the wall
                int axis = Enumerable.Range(0, 3).OrderByDescending(i => Mathf.Abs(Vector3.Dot(bench.rotation * (i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward), along))).First();
                var scale = bench.localScale;
                scale[axis] *= f;
                bench.localScale = scale;
                what = "shortened to " + (hi - lo).ToString("F3") + " m (x" + f.ToString("F3") + "), ";
                b = KitBounds(bench.gameObject);
                near = Mathf.Min(U(b.min), U(b.max));
            }
            var by = along * (side * (lo - near));
            bench.position += by;
            if (PrefabUtility.IsPartOfPrefabInstance(bench)) PrefabUtility.RecordPrefabInstancePropertyModifications(bench);
            what += "moved " + by.ToString("F3");
            return true;
        }

        // The chairs' solid box (B1Colliders) to the bench's length and place along the wall; its height and depth kept.
        static void SolidAlong(Transform solid, Bounds bench)
        {
            var box = solid != null ? solid.GetComponent<BoxCollider>() : null;
            if (box == null) return;
            var along = bench.size.x > bench.size.z ? Vector3.right : Vector3.forward;
            var s = solid.lossyScale;
            var size = box.size;
            if (along == Vector3.right) { size.x = bench.size.x / s.x; solid.position = new Vector3(bench.center.x, solid.position.y, solid.position.z); }
            else { size.z = bench.size.z / s.z; solid.position = new Vector3(solid.position.x, solid.position.y, bench.center.z); }
            box.size = size;
        }

        // What hangs from the B1 ceiling where a beam would go: B1Dress's rule (long runs along the walls pass under a beam,
        // walls and their linings carry it).
        static bool HangsInTheWay(Renderer x, float under) =>
            x.enabled && x.gameObject.activeInHierarchy && Mathf.Max(x.bounds.size.x, x.bounds.size.z) < 2.5f && x.bounds.max.y > under - .4f
            && B1Room.Contains(x.bounds.center) && !x.name.StartsWith("Heating pipe") && x.name != "Pipe bracket"
            && (!(x.bounds.size.x < .03f || x.bounds.size.z < .03f) || x.name == "Housing")
            && !(x.name.Contains("wall") || x.name.Contains("Lining") || x.name.Contains("partition") || x.name.StartsWith("Tile"));

        // The surgery gantry's ring, from the copy of the clinic's assets the district keeps switched off (the clinic scene
        // hangs its gantry over the same bed): its circle 10 cm wider, from 30 cm under it to the ceiling.
        static Bounds? SurgeryRingFootprint(Transform holder, float ceiling)
        {
            var ring = holder.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name == "BGT_Ring" && f.sharedMesh != null);
            if (ring == null) return null;
            var m = ring.sharedMesh.bounds;
            var to = ring.transform.localToWorldMatrix;
            var b = new Bounds(to.MultiplyPoint3x4(m.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
                b.Encapsulate(to.MultiplyPoint3x4(m.center + Vector3.Scale(m.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
            b.SetMinMax(new Vector3(b.min.x - .1f, b.min.y - .3f, b.min.z - .1f), new Vector3(b.max.x + .1f, Mathf.Max(ceiling, b.max.y), b.max.z + .1f));
            return b;
        }
    }
}
