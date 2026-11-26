using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.EditorTools
{
    // A side street off the far side: the street was one straight run with
    // a closed wall across it, nothing leading away. One tenement bay of the far side (x 12.3..19.5, shuttered, no shop)
    // opens into a lane running south, 14.7 m to an alley across its end, the alley closed by gates at both ends and
    // faced at the end of the lane by more of the same tenement. Seen from the stairhead it is a gap with a lamp down it
    // and lit windows at its end, the first view in the street that goes away from it.
    //   - The lane's walls, the alley's sides and the building at the end are copies of the bay that was opened (its
    //     brick, windows, sills, shutter and snow), turned to face the lane, so nothing new has to match anything.
    //   - Its ground is the street's own (the Surface pavement and road materials, world-mapped), so it takes the snow,
    //     footprints and shovelling like the street; the road a kerb below the pavements as in the street.
    //   - Two of the street's lamp standards (pole, head, light, lamp volume), one down the lane, a dimmer one in the
    //     alley; no signs, nothing lit beyond that and what the copied windows already show.
    //   - Near blocks of the district's background that stood where the lane now runs are moved back behind the end
    //     building, not removed, so the skyline over the lane stays.
    // The east end, the same way: the street ran out at x 30.5 into open ground and haze. It goes on to x 41.1 between
    // more of the bays and ends at a street across it (x 41.1..48.3), faced by a row of bays, closed by gates north and
    // south; the background blocks that stood there move east behind that row. Two more lamps on the far pavement.
    // Walking: colliders on the ground, the copied walls (they keep theirs) and the alley gates; the walk map's edge walls
    // then close what is left.
    public static partial class ExteriorDistrictPass
    {
        const float LaneX0 = 12.3f, LaneX1 = 19.5f, LaneMouth = -14.54f, LaneEnd = -29.2f, AlleyEnd = -32.8f, AlleyX0 = 5.1f, AlleyX1 = 26.7f;
        const float LaneRoadTop = 1.25f, LanePaveTop = 1.35f;

        static void Crossing(Transform holder)
        {
            var done = new List<string>();
            var root = new GameObject("Crossing (generated) - side street south, alley across its end").transform;
            root.SetParent(holder, true);
            root.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var all = holder.GetComponentsInChildren<Renderer>(false).Where(r => r.enabled && !(r is ParticleSystemRenderer)).ToArray();

            // 1. The bay that opens: everything of the far side's facade standing in front of it.
            var bay = all.Where(r =>
            {
                var b = r.bounds; var c = b.center;
                return c.x > LaneX0 && c.x < LaneX1 && c.z < -14.0f && c.z > -16.8f && c.y > 1.0f && b.size.x < 7.6f && b.size.z < 3f;
            }).ToArray();
            if (bay.Length == 0) { log.Append("crossing: the far side's bay was not found\n"); return; }
            var brick = bay.Where(r => r.name == "Opposite ground floor" || r.name == "Street level shopfront").Select(r => r.sharedMaterial).FirstOrDefault(m => m != null)
                        ?? bay[0].sharedMaterial;
            var front = new Vector3((LaneX0 + LaneX1) * .5f, 0, LaneMouth);
            int copies = 0;
            void Bay(string name, Vector3 anchor, float yaw)
            {
                var g = Group(root, name);
                var turn = Quaternion.Euler(0, yaw, 0);
                foreach (var r in bay)
                {
                    var copy = Object.Instantiate(r.gameObject, g);
                    copy.name = r.name;
                    for (int i = copy.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(copy.transform.GetChild(i).gameObject);
                    copy.SetActive(true);
                    copy.transform.SetPositionAndRotation(anchor + turn * (r.transform.position - front), turn * r.transform.rotation);
                    copy.transform.localScale = r.transform.lossyScale;
                }
                copies++;
            }
            // The lane's sides: 3 cm proud of the neighbouring bays' ends, starting behind the street face (so no copy's
            // end shows on the street). Into the alley they sit 10 cm lower (its road is a kerb below the pavements).
            for (int k = 0; k < 2; k++)
            {
                float z = -14.8f - 3.6f - k * 7.2f;
                Bay("Lane west side " + (k + 1), new Vector3(LaneX0 + .03f, 0, z), 90);
                Bay("Lane east side " + (k + 1), new Vector3(LaneX1 - .03f, 0, z), -90);
            }
            Bay("Alley north side, west", new Vector3(AlleyX0 + 3.6f, -.1f, LaneEnd - .03f), 180);
            Bay("Alley north side, east", new Vector3(AlleyX1 - 3.6f, -.1f, LaneEnd - .03f), 180);
            for (int k = 0; k < 3; k++) Bay("End of the lane " + (k + 1), new Vector3(AlleyX0 + 3.6f + k * 7.2f, -.1f, AlleyEnd), 0);
            foreach (var r in bay) r.gameObject.SetActive(false);
            done.Add(bay.Length + " parts of the bay opened, " + copies + " copies of it");

            // 2. What of the background stood in the way goes back behind the end building (only what is wholly behind the
            // street's far side: its bays either side of the lane stay).
            // Roof fittings belong to the block. The east billboard was authored as a sibling of its roof.
            var billboard = all.FirstOrDefault(r => r.name == "Billboard leg" && r.transform.parent.name == "Rooftop billboard - East 2")?.transform.parent;
            Transform MovingBuilding(Renderer r)
            {
                var group = r.transform.parent;
                if (group == billboard) return null;
                if (group == null || !group.name.StartsWith("Block - ", System.StringComparison.Ordinal)) return r.transform;
                return r.name == "Mass" ? group : null;
            }
            void Shift(Transform t, Vector3 delta)
            {
                t.position += delta;
                if (t.name == "Block - East 2" && billboard != null) billboard.position += delta;
            }
            var clear = new Bounds(new Vector3((AlleyX0 + AlleyX1) * .5f, 20, (-14.7f + AlleyEnd - 2.2f) * .5f), new Vector3(AlleyX1 - AlleyX0 + .8f, 40, -14.7f - AlleyEnd + 2.2f));
            foreach (var r in all)
            {
                if (r == null || !r.gameObject.activeInHierarchy || r.transform.IsChildOf(root)) continue;
                var b = r.bounds;
                if (b.max.z > -16.9f || !b.Intersects(clear) || Mathf.Max(b.size.x, b.size.z) < 2 || b.size.y < 2 || Mathf.Max(b.size.x, b.size.z) > 70) continue;
                float dz = clear.min.z - .3f - b.max.z;
                if (dz >= 0) continue;
                var moving = MovingBuilding(r);
                if (moving == null) continue;
                Shift(moving, new Vector3(0, 0, dz));
                done.Add("moved back " + (-dz).ToString("F1") + " m: " + HierPath(r.transform));
            }

            // 3. Ground: the street's own pavement and road.
            var roadMat = all.FirstOrDefault(r => r.name == "Road extension")?.sharedMaterial;
            var paveMat = all.FirstOrDefault(r => r.name == "Far pavement extension")?.sharedMaterial;
            if (roadMat == null || paveMat == null) { log.Append("crossing: street ground materials not found\n"); return; }
            var ground = Group(root, "Ground - lane and alley");
            GameObject Slab(string name, float x0, float x1, float z0, float z1, float top, Material m)
            {
                var go = Box(name, ground, new Vector3((x0 + x1) * .5f, top - .25f, (z0 + z1) * .5f), new Vector3(x1 - x0, .5f, Mathf.Abs(z1 - z0)), m);
                go.AddComponent<BoxCollider>();
                return go;
            }
            const float roadX0 = 13.9f, roadX1 = 18.1f;
            Slab("Lane road", roadX0, roadX1, LaneMouth, LaneEnd, LaneRoadTop, roadMat);
            Slab("Lane pavement west", LaneX0 + .03f, roadX0, LaneMouth, LaneEnd, LanePaveTop, paveMat);
            Slab("Lane pavement east", roadX1, LaneX1 - .03f, LaneMouth, LaneEnd, LanePaveTop, paveMat);
            Slab("Alley road", AlleyX0, AlleyX1, LaneEnd, AlleyEnd, LaneRoadTop, roadMat);

            // 4. The alley's ends: a brick wall with a shut steel gate in it.
            var steel = Worn("Street - dark steel", Hex("#2E3438"), .4f, .6f);
            var snow = SnowMaterial();
            foreach (var (x, inward) in new[] { (AlleyX0 - .2f, 1f), (AlleyX1 + .2f, -1f) })
            {
                var g = Group(root, "Alley end - wall and gate at x " + x.ToString("F1"));
                float zc = (LaneEnd + AlleyEnd) * .5f, w = LaneEnd - AlleyEnd;
                Box("Alley end wall", g, new Vector3(x, 1.0f + 3.2f, zc), new Vector3(.4f, 6.4f, w + .2f), brick).AddComponent<BoxCollider>();
                Box("Gate", g, new Vector3(x + inward * .23f, LaneRoadTop + 1.15f, zc), new Vector3(.06f, 2.3f, w - .9f), steel);
                for (int k = 0; k < 7; k++)
                    Box("Gate rail", g, new Vector3(x + inward * .27f, LaneRoadTop + .2f + k * .33f, zc), new Vector3(.03f, .05f, w - .95f), steel);
                Box("Snow on the wall", g, new Vector3(x, 7.25f, zc), new Vector3(.44f, .06f, w + .2f), snow);
                Mound("Snow drift at the gate", g, new Vector3(x + inward * .45f, LaneRoadTop - .05f, zc), new Vector3(.8f, .32f, w - .4f), snow);
            }

            // 5. Snow along the walls, and a few things left out.
            var drifts = Group(root, "Snow - drifts along the lane");
            foreach (var (x, k) in new[] { (LaneX0 + .3f, 0), (LaneX1 - .3f, 1) })
            {
                Mound("Snow drift along the wall", drifts, new Vector3(x, LanePaveTop - .04f, (LaneMouth + LaneEnd) * .5f - .4f), new Vector3(.7f, .26f, 13.2f), snow);
                Mound("Snow drift, heaped", drifts, new Vector3(x + (k == 0 ? .1f : -.1f), LanePaveTop - .04f, -18.5f - k * 5.1f), new Vector3(1.0f, .45f, 1.6f), snow);
            }
            Mound("Snow banked against the end building", drifts, new Vector3((AlleyX0 + AlleyX1) * .5f, LaneRoadTop - .04f, AlleyEnd + .35f), new Vector3(AlleyX1 - AlleyX0 - 1f, .3f, .8f), snow);
            var things = Group(root, "Things in the lane");
            var bin = Lit("Street - wheelie bin, faded green-grey", Hex("#3F4B44"), .3f);
            var tyre = Lit("Street - tyre", Hex("#161819"), .2f);
            foreach (var z in new[] { -25.4f, -26.2f })
            {
                var c = new Vector3(LaneX1 - .5f, LanePaveTop + .5f, z);
                Box("Wheelie bin", things, c, new Vector3(.72f, 1.0f, .62f), bin, Quaternion.Euler(0, (z > -26 ? 4 : -3), 0)).AddComponent<BoxCollider>();
                Box("Wheelie bin lid", things, c + new Vector3(.02f, .53f, 0), new Vector3(.78f, .05f, .66f), bin);
                Box("Snow on the lid", things, c + new Vector3(.02f, .575f, 0), new Vector3(.7f, .04f, .58f), snow);
                Cyl("Wheel", things, c + new Vector3(.3f, -.42f, -.22f), .08f, .04f, tyre, Quaternion.Euler(90, 0, 0));
                Cyl("Wheel", things, c + new Vector3(.3f, -.42f, .22f), .08f, .04f, tyre, Quaternion.Euler(90, 0, 0));
            }
            {
                // A handcart left on its end against the west wall, snowed over.
                var c = new Vector3(LaneX0 + .45f, LanePaveTop, -24.0f);
                Box("Handcart bed, on its end", things, c + new Vector3(0, .62f, 0), new Vector3(.12f, 1.2f, .7f), Lit("Street - cart, faded blue", Hex("#3C4A55"), .35f), Quaternion.Euler(0, 0, -8));
                Cyl("Handcart wheel", things, c + new Vector3(.18f, .2f, -.3f), .2f, .05f, tyre, Quaternion.Euler(0, 0, 90));
                Cyl("Handcart wheel", things, c + new Vector3(.18f, .2f, .3f), .2f, .05f, tyre, Quaternion.Euler(0, 0, 90));
                Box("Snow on the cart", things, c + new Vector3(.08f, 1.24f, 0), new Vector3(.18f, .05f, .66f), snow);
            }

            // 5b. The east end (see above): the street on to x 41.1, a street across it, bays all round.
            {
                const float ex0 = 30.5f, cx0 = 41.1f, cx1 = 48.3f, cz0 = -21.9f, cz1 = 5.3f, northFront = -3.72f, roadTop = 1.2f;
                var eastClear = new Bounds(new Vector3((26.7f + cx1 + 2) * .5f, 20, (cz0 - 2 + cz1 + 2) * .5f), new Vector3(cx1 + 2 - 26.7f, 40, cz1 - cz0 + 4));
                const float shift = cx1 + 2.3f - 33.4f;
                var moved = new HashSet<Transform>();
                foreach (var r in all)
                {
                    if (r == null || !r.gameObject.activeInHierarchy || r.transform.IsChildOf(root)) continue;
                    var b = r.bounds;
                    if (b.min.x < 33.4f || !b.Intersects(eastClear) || Mathf.Max(b.size.x, b.size.z) < 2 || b.size.y < 2 || Mathf.Max(b.size.x, b.size.z) > 70) continue;
                    bool parentMoved = false;
                    for (var t = r.transform.parent; t != null; t = t.parent) if (moved.Contains(t)) { parentMoved = true; break; }
                    if (parentMoved) continue;
                    var moving = MovingBuilding(r);
                    if (moving == null) continue;
                    Shift(moving, new Vector3(shift, 0, 0));
                    moved.Add(moving);
                    done.Add("moved east " + shift.ToString("F1") + " m: " + HierPath(r.transform));
                }
                // Bays: the far side on to the corner, one on the near side, the cross street's two sides.
                Bay("East - far side 1", new Vector3(30.3f, 0, LaneMouth), 0);
                Bay("East - far side 2", new Vector3(37.5f, 0, LaneMouth), 0);
                Bay("East - near side", new Vector3(37.5f, 0, northFront), 180);
                Box("East - near side, end of the old block", root, new Vector3(33.45f, 6.15f, northFront + .9f), new Vector3(.9f, 9.7f, 1.8f), brick).AddComponent<BoxCollider>();
                Bay("Cross street - west side, north", new Vector3(cx0 + .03f, 0, 1.7f), 90);
                Bay("Cross street - west side, south", new Vector3(cx0 + .03f, 0, LaneMouth - 3.8f), 90);
                for (int k = 0; k < 4; k++) Bay("Cross street - east side " + (k + 1), new Vector3(cx1 - .03f, 0, 1.7f - k * 7.2f), -90);
                // Ground: the street's three bands on to the corner, then the cross street.
                Slab("East - far pavement", ex0, cx0, LaneMouth, -12.96f, LanePaveTop, paveMat);
                Slab("East - road", ex0, cx0, -12.96f, -10.28f, roadTop, roadMat);
                Slab("East - near pavement", ex0, cx0, -10.28f, northFront, LanePaveTop, paveMat);
                // (Between the stairwell's pavement, x 15.5, and here the clinic's side had no ground at all: a black hole
                // along the wall seen down the street.)
                Slab("Near pavement - the missing piece", 15.53f, ex0, -8.66f, northFront, LanePaveTop, paveMat);
                Slab("Cross street - road", cx0 + 1.5f, cx1 - 1.5f, cz0, cz1, roadTop, roadMat);
                Slab("Cross street - west pavement", cx0 + .03f, cx0 + 1.5f, cz0, cz1, LanePaveTop, paveMat);
                Slab("Cross street - east pavement", cx1 - 1.5f, cx1 - .03f, cz0, cz1, LanePaveTop, paveMat);
                // Its ends: a wall and a shut gate across each.
                foreach (var (z, inward) in new[] { (cz1 + .2f, -1f), (cz0 - .2f, 1f) })
                {
                    var g = Group(root, "Cross street end - wall and gate at z " + z.ToString("F1"));
                    float xc = (cx0 + cx1) * .5f, w = cx1 - cx0;
                    Box("Street end wall", g, new Vector3(xc, 1.0f + 3.2f, z), new Vector3(w + .2f, 6.4f, .4f), brick).AddComponent<BoxCollider>();
                    Box("Gate", g, new Vector3(xc, roadTop + 1.15f, z + inward * .23f), new Vector3(w - 3.2f, 2.3f, .06f), steel);
                    for (int k = 0; k < 7; k++)
                        Box("Gate rail", g, new Vector3(xc, roadTop + .2f + k * .33f, z + inward * .27f), new Vector3(w - 3.25f, .05f, .03f), steel);
                    Box("Snow on the wall", g, new Vector3(xc, 7.25f, z), new Vector3(w + .2f, .06f, .44f), snow);
                    Mound("Snow drift at the gate", g, new Vector3(xc, roadTop - .05f, z + inward * .45f), new Vector3(w - .6f, .32f, .8f), snow);
                }
                Mound("Snow drift along the east row", drifts, new Vector3(cx1 - .3f, LanePaveTop - .04f, (cz0 + cz1) * .5f), new Vector3(.7f, .26f, cz1 - cz0 - 1f), snow);
                Mound("Snow drift along the far side, east", drifts, new Vector3((26.7f + cx0) * .5f, LanePaveTop - .04f, LaneMouth + .3f), new Vector3(cx0 - 26.7f - 1f, .24f, .6f), snow);
                done.Add("east end: street on to x " + cx0 + ", cross street x " + cx0 + ".." + cx1 + ", z " + cz0 + ".." + cz1);
            }

            // 6. Lamps: copies of the street's standard at x 10.5 (pole, head and lens, its light and lamp volume).
            var pole = all.FirstOrDefault(r => r.name == "Municipal light standard" && Mathf.Abs(r.bounds.center.x - 10.5f) < .5f);
            if (pole != null)
            {
                var foot = new Vector3(pole.bounds.center.x, pole.bounds.min.y, pole.bounds.center.z);
                var kit = all.Where(r =>
                {
                    var b = r.bounds; var d = new Vector2(b.center.x - foot.x, b.center.z - foot.z);
                    if (r == pole) return true;
                    if (r.name.StartsWith("Lamp volume - street")) return d.magnitude < 1.5f;
                    // (the head reaches over the road, +z; the windows of the bay behind are further back)
                    return d.magnitude < 1.3f && b.center.z > foot.z - .2f && b.center.y > foot.y + 3.2f && Mathf.Max(b.size.x, b.size.z) < 1.6f;
                }).ToArray();
                var lights = holder.GetComponentsInChildren<Light>(false).Where(l => l.type != LightType.Directional
                    && new Vector2(l.transform.position.x - foot.x, l.transform.position.z - foot.z).magnitude < 1.3f && l.transform.position.y > foot.y + 3f).ToArray();
                void Lamp(string name, Vector3 at, float yaw, float level)
                {
                    var g = Group(root, name);
                    var turn = Quaternion.Euler(0, yaw, 0);
                    foreach (var r in kit)
                    {
                        var copy = Object.Instantiate(r.gameObject, g);
                        copy.name = r.name;
                        for (int i = copy.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(copy.transform.GetChild(i).gameObject);
                        copy.transform.SetPositionAndRotation(at + turn * (r.transform.position - foot), turn * r.transform.rotation);
                        copy.transform.localScale = r.transform.lossyScale;
                    }
                    foreach (var l in lights)
                    {
                        var go = new GameObject(l.name);
                        go.transform.SetParent(g, false);
                        go.transform.SetPositionAndRotation(at + turn * (l.transform.position - foot), turn * l.transform.rotation);
                        var copy = go.AddComponent<Light>();
                        copy.type = l.type; copy.color = l.color; copy.intensity = l.intensity * level; copy.range = l.range;
                        copy.spotAngle = l.spotAngle; copy.innerSpotAngle = l.innerSpotAngle; copy.shadows = LightShadows.None;
                        copy.renderMode = l.renderMode; copy.cullingMask = l.cullingMask;
                    }
                }
                // (The standard's arm reaches over the road, +z, from the far pavement.)
                Lamp("Lamp standard - down the lane", new Vector3(LaneX1 - .35f, LanePaveTop, -21.6f), -90, .85f);
                Lamp("Lamp standard - in the alley", new Vector3(AlleyX1 - 4.2f, LaneRoadTop, AlleyEnd + .3f), 0, .6f);
                // The street's own row, 11 m apart, on to the east end; one at the corner of the cross street.
                Lamp("Lamp standard - street, x 21.5", new Vector3(21.5f, foot.y, foot.z), 0, 1f);
                Lamp("Lamp standard - street, x 32.5", new Vector3(32.5f, foot.y, foot.z), 0, .9f);
                Lamp("Lamp standard - cross street", new Vector3(48.3f - .35f, LanePaveTop, -7.6f), -90, .8f);
                done.Add("lamp kit: " + kit.Length + " parts, " + lights.Length + " lights (" + string.Join(", ", kit.Select(r => r.name).Distinct()) + ")");
            }
            else done.Add("no lamp standard at x 10.5");

            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.GetComponent<Renderer>() != null && t.GetComponent<Light>() == null && (GameObjectUtility.GetStaticEditorFlags(t.gameObject) & StaticEditorFlags.BatchingStatic) == 0)
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                if (r.bounds.size.y < .6f && r.bounds.max.y < LanePaveTop + 1.3f) r.shadowCastingMode = ShadowCastingMode.Off;
            log.Append("crossing: ").Append(string.Join("; ", done)).Append('\n');
        }

        // Colliders standing in the lane and the alley (what would stop a walk there).
        public static void InspectCrossingColliders()
        {
            EditorSceneManager.OpenScene(PlayableDistrict, OpenSceneMode.Single);
            var sb = new System.Text.StringBuilder();
            var lane = new Bounds(new Vector3(16f, 2.2f, -23.7f), new Vector3(23f, 1.6f, 19f));
            foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (c.enabled && !c.isTrigger && c.bounds.Intersects(lane))
                    sb.Append(HierPath(c.transform)).Append(" ").Append(c.GetType().Name).Append(" ").Append(c.bounds.min.ToString("F2")).Append(c.bounds.max.ToString("F2")).Append(" layer ").Append(c.gameObject.layer).Append('\n');
            Directory.CreateDirectory(OutDir);
            File.WriteAllText(Path.Combine(OutDir, "crossing_colliders.txt"), sb.ToString());
            Debug.Log("[Exterior] crossing colliders listed");
        }

        // Views of the crossing as the player sees it (the district's own fog and light): <EXTERIOR_OUT>/crossing_*.png.
        public static void InspectCrossingViews()
        {
            EditorSceneManager.OpenScene(PlayableDistrict, OpenSceneMode.Single);
            var atm = Object.FindFirstObjectByType<DistrictAtmosphere>();
            if (atm != null)
            {
                RenderSettings.fog = atm.fog; RenderSettings.fogMode = atm.fogMode; RenderSettings.fogColor = atm.fogColour;
                RenderSettings.fogDensity = atm.fogDensity; RenderSettings.fogStartDistance = atm.fogStart; RenderSettings.fogEndDistance = atm.fogEnd;
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = atm.ambientSky; RenderSettings.ambientEquatorColor = atm.ambientEquator; RenderSettings.ambientGroundColor = atm.ambientGround;
                if (atm.skybox != null) RenderSettings.skybox = atm.skybox;
            }
            var cam = new GameObject("Review camera").AddComponent<Camera>();
            cam.fieldOfView = 62; cam.nearClipPlane = .05f; cam.farClipPlane = 1200;
            var views = new (string name, Vector3 eye, Vector3 at)[]
            {
                ("1 stairhead, looking across", new Vector3(.6f, 2.95f, -8.9f), new Vector3(16f, 3.2f, -22f)),
                ("2 street, the lane opening", new Vector3(6f, 2.95f, -11.4f), new Vector3(16.5f, 3.4f, -24f)),
                ("3 mouth of the lane", new Vector3(16f, 2.95f, -12.2f), new Vector3(16f, 3.0f, -32f)),
                ("4 lane end, alley west", new Vector3(16.5f, 2.85f, -30.6f), new Vector3(4f, 3.0f, -31.2f)),
                ("5 alley, back up the lane", new Vector3(22f, 2.85f, -31.6f), new Vector3(15f, 3.4f, -10f)),
                ("6 street from the east", new Vector3(27f, 2.95f, -9.5f), new Vector3(5f, 3.0f, -12.5f)),
                ("7 street, looking east", new Vector3(4f, 2.95f, -9.2f), new Vector3(40f, 3.4f, -9.6f)),
                ("8 east end, close", new Vector3(22f, 2.95f, -9.2f), new Vector3(40f, 3.0f, -9.6f)),
                ("9 at the corner, cross street north", new Vector3(44.7f, 2.95f, -11f), new Vector3(44.7f, 3.2f, 6f)),
                ("10 at the corner, cross street south", new Vector3(44.7f, 2.95f, -6f), new Vector3(44.7f, 3.0f, -24f)),
            };
            const int w = 1280, h = 720;
            var rt = new RenderTexture(w, h, 24);
            cam.targetTexture = rt;
            Directory.CreateDirectory(OutDir);
            foreach (var v in views)
            {
                cam.transform.SetPositionAndRotation(v.eye, Quaternion.LookRotation(v.at - v.eye));
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
                File.WriteAllBytes(Path.Combine(OutDir, "crossing_" + v.name + ".jpg"), tex.EncodeToJPG(88));
                Object.DestroyImmediate(tex);
            }
            RenderTexture.active = null;
            Debug.Log("[Exterior] crossing views written");
        }

        // A plan view of the playable district (lit flat, no fog), with a 5 m grid: <EXTERIOR_OUT>/playable_plan.png.
        public static void InspectPlan()
        {
            EditorSceneManager.OpenScene(PlayableDistrict, OpenSceneMode.Single);
            RenderSettings.fog = false;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.9f, .9f, .9f);
            var cam = new GameObject("Plan camera").AddComponent<Camera>();
            const float x0 = -70, x1 = 70, z0 = -50, z1 = 20, px = 20;
            cam.orthographic = true;
            cam.orthographicSize = (z1 - z0) * .5f;
            cam.aspect = (x1 - x0) / (z1 - z0);
            cam.transform.SetPositionAndRotation(new Vector3((x0 + x1) * .5f, 120, (z0 + z1) * .5f), Quaternion.Euler(90, 0, 0));
            cam.nearClipPlane = .3f; cam.farClipPlane = 400;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
            int w = Mathf.RoundToInt((x1 - x0) * px), h = Mathf.RoundToInt((z1 - z0) * px);
            var rt = new RenderTexture(w, h, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            for (float x = Mathf.Ceil(x0 / 5) * 5; x < x1; x += 5)
                for (int y = 0; y < h; y++) tex.SetPixel(Mathf.RoundToInt((x - x0) * px), y, x == 0 ? Color.red : (x % 10 == 0 ? new Color(1, 1, 0) : new Color(.5f, .5f, 0)));
            for (float z = Mathf.Ceil(z0 / 5) * 5; z < z1; z += 5)
                for (int x = 0; x < w; x++) tex.SetPixel(x, Mathf.RoundToInt((z - z0) * px), z == 0 ? Color.red : (z % 10 == 0 ? new Color(0, 1, 1) : new Color(0, .5f, .5f)));
            tex.Apply();
            Directory.CreateDirectory(OutDir);
            File.WriteAllBytes(Path.Combine(OutDir, "playable_plan.png"), tex.EncodeToPNG());
            RenderTexture.active = null;
            Debug.Log("[Exterior] plan x " + x0 + ".." + x1 + " z " + z0 + ".." + z1 + ", 10 m lines yellow (x) / cyan (z), red at 0");
        }
            // What stands along the far (south) side of the street: groups and large pieces with their x/z extents.
        public static void InspectSouthSide()
        {
            EditorSceneManager.OpenScene(PlayableDistrict, OpenSceneMode.Single);
            var sb = new System.Text.StringBuilder();
            var area = new Bounds(new Vector3(-10, 5, -17.5f), new Vector3(90, 30, 9));
            foreach (var root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    var rs = t.GetComponentsInChildren<Renderer>(true);
                    if (rs.Length == 0) continue;
                    var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                    if (!area.Intersects(b) || b.center.z > -13.5f) continue;
                    int depth = 0; for (var p = t.parent; p != null; p = p.parent) depth++;
                    bool big = b.size.x > 1.5f || b.size.y > 2.5f;
                    if (depth > 4 && !big) continue;
                    if (depth > 6) continue;
                    sb.Append(new string(' ', depth)).Append(t.name).Append(t.gameObject.activeInHierarchy ? "" : " (off)").Append("  x ").Append(b.min.x.ToString("F1")).Append("..").Append(b.max.x.ToString("F1"))
                      .Append(" y ").Append(b.min.y.ToString("F1")).Append("..").Append(b.max.y.ToString("F1")).Append(" z ").Append(b.min.z.ToString("F1")).Append("..").Append(b.max.z.ToString("F1"))
                      .Append(" r").Append(rs.Length).Append(t.GetComponent<Collider>() != null ? " col" : "").Append('\n');
                }
            Directory.CreateDirectory(OutDir);
            File.WriteAllText(Path.Combine(OutDir, "south_side.txt"), sb.ToString());
            Debug.Log("[Exterior] south side listed");
        }
            // The street's ground (Surface shader: material, kind, extent) and its lamps (paths, lights).
        public static void InspectGroundAndLamps()
        {
            EditorSceneManager.OpenScene(PlayableDistrict, OpenSceneMode.Single);
            var sb = new System.Text.StringBuilder();
            foreach (var root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            {
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    var m = r.sharedMaterial;
                    if (m != null && m.shader.name == "BorderRepair/Exterior/Surface" && r.bounds.size.x > 3 && r.bounds.max.z < 0 && r.bounds.max.y < 2.5f)
                        sb.Append("ground ").Append(HierPath(r.transform)).Append(" | ").Append(m.name).Append(" kind ").Append(m.GetFloat("_Kind")).Append(" | ").Append(r.bounds.min.ToString("F2")).Append(r.bounds.max.ToString("F2"))
                          .Append(r.GetComponent<Collider>() != null ? " col" : "").Append(r.gameObject.isStatic ? " static" : "").Append('\n');
                    if (r.name == "Municipal light standard" || r.name.StartsWith("Lamp volume"))
                        sb.Append("lamp ").Append(HierPath(r.transform)).Append(" | ").Append(m != null ? m.name : "-").Append(" | ").Append(r.bounds.min.ToString("F2")).Append(r.bounds.max.ToString("F2")).Append('\n');
                }
                foreach (var l in root.GetComponentsInChildren<Light>(true))
                    if (l.transform.position.z < -4 && l.transform.position.z > -20 && l.type != LightType.Directional)
                        sb.Append("light ").Append(HierPath(l.transform)).Append(" ").Append(l.type).Append(" ").Append(l.color).Append(" i").Append(l.intensity).Append(" r").Append(l.range)
                          .Append(" at ").Append(l.transform.position.ToString("F2")).Append(" shadows ").Append(l.shadows).Append(l.enabled ? "" : " (off)").Append('\n');
            }
            var std = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var t in std)
                if (t.name.StartsWith("Municipal") || t.name.Contains("light standard"))
                {
                    sb.Append("tree ").Append(HierPath(t)).Append('\n');
                    foreach (Transform c in t.parent) sb.Append("   sibling ").Append(c.name).Append(" at ").Append(c.position.ToString("F2")).Append('\n');
                }
            Directory.CreateDirectory(OutDir);
            File.WriteAllText(Path.Combine(OutDir, "ground_lamps.txt"), sb.ToString());
            Debug.Log("[Exterior] ground and lamps listed");
        }
    }
}
