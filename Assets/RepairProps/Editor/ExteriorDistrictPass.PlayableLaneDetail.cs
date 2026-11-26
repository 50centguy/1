using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace BorderRepair.RepairProps.EditorTools
{
    // The street's smaller life from the third-party kits (Assets/ThirdParty, licensed to the user and kept out of the
    // public repository), after the Japan kit and the skyline. The rooms lit across the street are turned down; over the
    // clinic a few windows get a dim lamp behind the curtain. Dark City's banner boxes stand in for the blade signs; wires
    // are slung between the buildings as the Japan kit's street hangs them; pipes, fire escapes, wall boxes, a street
    // terminal or two and a server cabinet go on the walls and pavements; the manholes are Cyberpunk City kit's; litter
    // (cigarette packets, food boxes, cans, paper) lies along the kerbs and in the lane. The plain blocks at the lane's end
    // and down the cross street's east side become Dark City buildings. Everything glowing from the kits is kept low.
    // What is changed is listed (lane_hidden.txt beside the generated meshes) and put back before the next apply.
    public static partial class ExteriorDistrictPass
    {
        const string LaneRoot = "Lane detail";
        const string DarkCityStreet = "DarkCity2/Assets/Prefabs/Street Props/";
        const string DarkCityBanners = "DarkCity2/Assets/Prefabs/Billboards/";
        const string CyberKit = "CyberpunkCityKit/Prefabs/";
        const string DarkCityText = KitRoot + "/DarkCity2/Assets/Source/Shaders/";

        public static void ApplyLaneDetail()
        {
            log = new StringBuilder();
            hiddenName = "lane_hidden.txt";
            dimmed.Clear(); bracketMat = null;
            mats.Clear(); meshCount = 400000;
            var scene = EditorSceneManager.OpenScene(PlayableDistrict, OpenSceneMode.Single);
            var holder = scene.GetRootGameObjects().Select(g => g.transform).FirstOrDefault(t => t.name.StartsWith("District - moved to meet the clinic door"));
            if (holder == null) { Debug.LogError("[Exterior] no district holder in " + PlayableDistrict); return; }
            if (!AssetDatabase.IsValidFolder(KitRoot + "/DarkCity2") || !AssetDatabase.IsValidFolder(KitRoot + "/CyberpunkCityKit"))
            { Debug.LogError("[Exterior] no Dark City or Cyberpunk City kit under " + KitRoot); return; }
            var snow = SnowMaterial();
            string streetMats = matDir, streetMeshes = meshDir;
            matDir = meshDir = Generated();
            try
            {
                foreach (Transform old in holder.Cast<Transform>().Where(t => t.name.StartsWith(LaneRoot)).ToList()) Object.DestroyImmediate(old.gameObject);
                ShowHidden();
                LaneDress(holder, snow);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                AssetDatabase.SaveAssets();
            }
            finally { matDir = streetMats; meshDir = streetMeshes; hiddenName = "japan_hidden.txt"; }
            Directory.CreateDirectory(OutDir);
            File.WriteAllText(Path.Combine(OutDir, "lane_detail.txt"), log.ToString());
            Debug.Log("[Exterior] lane detail applied\n" + log);
        }

        // ---- finding surfaces ----

        // Temporary mesh colliders on what is drawn near the street (not glass or cut-outs), so rays find the faces one sees.
        static List<Collider> SurfaceColliders(Transform holder)
        {
            var temp = new List<Collider>();
            foreach (var r in holder.GetComponentsInChildren<MeshRenderer>(false))
            {
                if (!r.enabled || r.GetComponent<Collider>() != null) continue;
                var c = r.bounds.center;
                if (c.x < -45 || c.x > 75 || c.z < -55 || c.z > 25 || r.bounds.size.magnitude > 300) continue;
                if (r.sharedMaterials.Any(mm => mm == null || mm.renderQueue >= 2450)) continue;
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || mf.sharedMesh.vertexCount < 3) continue;
                var mc = r.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; temp.Add(mc);
            }
            Physics.SyncTransforms();
            return temp;
        }

        // The nearest visible face along a ray (colliders of hidden or bodiless things passed through).
        static bool Seen(Vector3 from, Vector3 dir, float max, out RaycastHit hit)
        {
            hit = default;
            foreach (var h in Physics.RaycastAll(from, dir, max, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
            {
                var r = h.collider.GetComponent<Renderer>();
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                hit = h; return true;
            }
            return false;
        }

        // The ground (or the snow on it) at x, z: the first upward face from above, ignoring anything standing on it.
        static float Floor(float x, float z, float fallback)
        {
            var hits = Physics.RaycastAll(new Vector3(x, 12f, z), Vector3.down, 20f, ~0, QueryTriggerInteraction.Ignore)
                .Where(h => { var r = h.collider.GetComponent<Renderer>(); return r != null && r.enabled && h.normal.y > .75f; }).OrderByDescending(h => h.point.y).ToList();
            if (hits.Count == 0) return fallback;
            float low = hits.Min(h => h.point.y);
            return hits.First(h => h.point.y < low + .45f).point.y;
        }

        // A wall's face at height y, looking from `from` along `dir`; its normal is -dir (the walls here are square to the axes).
        static bool Wall(Vector3 from, Vector3 dir, out Vector3 at)
        {
            at = default;
            if (!Seen(from, dir, 12f, out var hit)) return false;
            at = hit.point; return true;
        }

        // ---- placing ----

        // A piece whose outward side is its +x (Dark City's wall pieces), its back to the wall through `wall` facing `n`.
        static GameObject OutX(Transform parent, string rel, Vector3 wall, Vector3 n, float foot, Vector3 scale, float gap = .03f)
        {
            var go = Spawn(rel, parent);
            if (go == null) return null;
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.LookRotation(new Vector3(-n.z, 0, n.x)));
            go.transform.localScale = scale;
            return Back(go, wall, n, foot, gap);
        }

        // A piece whose front is its +z, facing `n`, its back to the wall through `wall`.
        static GameObject FrontZ(Transform parent, string rel, Vector3 wall, Vector3 n, float foot, Vector3 scale, float gap = .03f)
        {
            var go = Spawn(rel, parent);
            if (go == null) return null;
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.LookRotation(n));
            go.transform.localScale = scale;
            return Back(go, wall, n, foot, gap);
        }

        // A wire slung from a to b: the Japan kit's wire, stretched to the span, its sag in proportion, turned along it.
        static GameObject Sling(Transform parent, Vector3 a, Vector3 b)
        {
            var go = Spawn(JapanKit + "Wire", parent);
            if (go == null) return null;
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            go.transform.localScale = Vector3.one;
            var pts = new List<Vector3>();
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                try { var m = mf.transform.localToWorldMatrix; pts.AddRange(mf.sharedMesh.vertices.Select(v => m.MultiplyPoint3x4(v))); }
                catch { break; }
            }
            if (pts.Count < 2) { Object.DestroyImmediate(go); return null; }
            var e0 = pts.OrderBy(p => p.x).First(); var e1 = pts.OrderByDescending(p => p.x).First();
            float span = Vector3.Distance(a, b), own = Mathf.Max(.1f, e1.x - e0.x), ownSag = Mathf.Max(.05f, Mathf.Max(e0.y, e1.y) - pts.Min(p => p.y));
            float sag = .35f + span * .045f;
            go.transform.localScale = new Vector3(span / own, sag / ownSag, 1f);
            go.transform.rotation = Quaternion.FromToRotation(Vector3.right, (b - a).normalized);
            // the scaled, turned end that should meet a
            var end0 = go.transform.position + go.transform.rotation * Vector3.Scale(e0, go.transform.localScale);
            go.transform.position += a - end0;
            go.name = "Wire (kit) - " + a.ToString("F1") + " to " + b.ToString("F1");
            return go;
        }

        // A wire's wall bracket: a plate on the wall, an arm out along `n` with a brace under it and an insulator at its tip
        // (the wire hangs from the tip, never from the wall itself). Returns the tip.
        static Material bracketMat;
        static Vector3 Anchor(Transform parent, Vector3 at, Vector3 n, List<GameObject> made)
        {
            if (bracketMat == null)
            {
                var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                m.SetColor("_BaseColor", new Color(.15f, .16f, .17f));
                m.SetFloat("_Metallic", .55f);
                m.SetFloat("_Smoothness", .32f);
                bracketMat = OwnMaterial("Lane detail - wire bracket, galvanised", m);
            }
            var g = new GameObject("Wire bracket");
            g.transform.SetParent(parent, true);
            g.transform.SetPositionAndRotation(at, Quaternion.LookRotation(new Vector3(n.x, 0, n.z).normalized));
            void Box(string name, Vector3 c, Vector3 s, float pitch)
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
                b.name = name;
                Object.DestroyImmediate(b.GetComponent<Collider>());
                b.transform.SetParent(g.transform, false);
                b.transform.localPosition = c; b.transform.localRotation = Quaternion.Euler(pitch, 0, 0); b.transform.localScale = s;
                var rr = b.GetComponent<MeshRenderer>();
                rr.sharedMaterial = bracketMat; rr.shadowCastingMode = ShadowCastingMode.Off;
            }
            Box("Plate", new Vector3(0, -.04f, .01f), new Vector3(.12f, .26f, .02f), 0);
            Box("Arm", new Vector3(0, 0, .17f), new Vector3(.035f, .035f, .32f), 0);
            Box("Brace", new Vector3(0, -.075f, .1f), new Vector3(.025f, .025f, .24f), -35);
            Box("Insulator", new Vector3(0, -.03f, .31f), new Vector3(.055f, .08f, .055f), 0);
            made.Add(g);
            return g.transform.TransformPoint(new Vector3(0, -.06f, .31f));
        }

        static Material OwnMaterial(string name, Material m)
        {
            var path = Generated() + "/" + Safe(name) + ".mat";
            var old = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (old != null) { old.shader = m.shader; old.CopyPropertiesFromMaterial(m); old.shaderKeywords = m.shaderKeywords; old.globalIlluminationFlags = m.globalIlluminationFlags; EditorUtility.SetDirty(old); return old; }
            m.name = name;
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        // The banner's lettering: the kit's text sheet on a dark panel, glowing low.
        static Material BannerText(string text, Color glow)
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(DarkCityText + text + ".tif");
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetColor("_BaseColor", new Color(.05f, .055f, .06f));
            m.SetFloat("_Smoothness", .7f);
            if (tex != null)
            {
                m.SetTexture("_EmissionMap", tex);
                // the banner's plane shows the texture's top band, where Text_05 has its line; the others have theirs at the middle
                if (text != "Text_05") m.SetTextureOffset("_BaseMap", new Vector2(0, -.388f));
                m.SetColor("_EmissionColor", glow);
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;   // URP 17 re-derives _EMISSION from this: None switched it off
            }
            return OwnMaterial("Lane detail - banner lettering " + text, m);
        }

        static IEnumerable<Transform> LaneNamed(Transform holder, string prefix) => Named(holder, prefix).Where(t => !UnderKit(t, LaneRoot));

        // ---- the dressing ----

        static void LaneDress(Transform holder, Material snow)
        {
            var root = new GameObject(LaneRoot + " - wires, pipes, fire escapes, banners, terminals, manholes, litter, two Dark City buildings (Assets/ThirdParty, kept out of the repository)").transform;
            root.SetParent(holder, true);
            var outdoor = new List<GameObject>();   // snowed
            var small = new List<GameObject>();     // litter, wires: no snow, no shadow
            int missed = 0;
            void Note(GameObject g) { var b = KitBounds(g); log.Append("    ").Append(g.name).Append(" min ").Append(b.min.ToString("F2")).Append(" max ").Append(b.max.ToString("F2")).Append(" tris ").Append(Tris(g)).Append('\n'); }
            void Out(GameObject g) { if (g != null) { outdoor.Add(g); Note(g); } else missed++; }
            void Small(GameObject g) { if (g != null) { small.Add(g); } else missed++; }
            Transform Group(string name) { var g = new GameObject(name).transform; g.SetParent(root, true); return g; }

            // ---- windows: across the street turned down; over the clinic a few lamps behind curtains ----
            int dimmedFaces = 0;
            foreach (var r in holder.GetComponentsInChildren<MeshRenderer>(false).Where(r => r.enabled && (r.name.StartsWith("Facade - S") || r.name.StartsWith("Facade - B "))).ToList())
            {
                var ms = r.sharedMaterials;
                if (ms.Length < 4) continue;
                NoteMaterials(r);
                ms[2] = Dimmed(ms[2], .16f, .65f); ms[3] = Dimmed(ms[3], .16f, .65f);
                r.sharedMaterials = ms;
                dimmedFaces++;
            }
            log.Append("rooms turned down on ").Append(dimmedFaces).Append(" faces across the street and east of the lane\n");
            var n2 = holder.GetComponentsInChildren<MeshRenderer>(false).FirstOrDefault(r => r.enabled && r.name == "Facade - N2 clinic block");
            if (n2 != null) LampsOverTheClinic(n2); else { log.Append("no N2 face over the clinic\n"); missed++; }

            var temp = SurfaceColliders(holder);
            try
            {
                // ---- banners for the blade signs: Dark City's banner boxes under the string course, lettering low ----
                var banners = Group("Banners");
                var bannerSpots = new[]
                {
                    (x: -14.2f, south: true, y: 4.3f, model: "Banner_Moving_01", text: "Text_12", glow: new Color(.75f, .75f, .75f)),
                    (x: 26.6f, south: true, y: 4.3f, model: "Banner_Moving_02", text: "Text_15", glow: new Color(.75f, .75f, .75f)),
                    (x: 15.4f, south: false, y: 6.2f, model: "Banner_Moving_03", text: "Text_05", glow: new Color(.6f, .6f, .6f)),
                };
                foreach (var s in bannerSpots)
                {
                    var dir = s.south ? Vector3.back : Vector3.forward;
                    if (!Wall(new Vector3(s.x, s.y + .35f, -9.3f), dir, out var at)) { log.Append("banner at x ").Append(s.x).Append(": no wall\n"); missed++; continue; }
                    var go = OutX(banners, DarkCityBanners + s.model, at, -dir, s.y, Vector3.one * .62f, .05f);
                    if (go == null) { missed++; continue; }
                    DimGlow(go, .2f);
                    var lettering = BannerText(s.text, s.glow);
                    foreach (var rr in go.GetComponentsInChildren<Renderer>(true).Where(rr => rr.name.StartsWith("Text_Plane"))) rr.sharedMaterial = lettering;
                    Out(go);
                }

                // ---- wires between the buildings, across the street, the lane and the cross street ----
                var wires = Group("Wires between the buildings");
                var brackets = new List<GameObject>();
                void Span(string what, Vector3 fromA, Vector3 dirA, Vector3 fromB, Vector3 dirB)
                {
                    // an end with no wall straight ahead (a gap, a set-back) looks a little along the wall and up or down for one
                    bool Near(Vector3 from, Vector3 dir, out Vector3 at)
                    {
                        var along = Vector3.Cross(Vector3.up, dir).normalized;
                        foreach (var dy in new[] { 0f, -1f, 1f })
                            foreach (var ds in new[] { 0f, .8f, -.8f, 1.6f, -1.6f, 2.4f, -2.4f })
                                if (Wall(from + along * ds + Vector3.up * dy, dir, out at)) return true;
                        at = default; return false;
                    }
                    bool okA = Near(fromA, dirA, out var a), okB = Near(fromB, dirB, out var b);
                    if (!okA || !okB) { log.Append(what).Append(": no wall at ").Append(okA ? "the far end" : okB ? "the near end" : "either end").Append('\n'); missed++; return; }
                    Small(Sling(wires, Anchor(wires, a, -dirA, brackets), Anchor(wires, b, -dirB, brackets)));
                }
                var streetSpans = new[] { (-17.0f, 9.2f, -14.6f, 9.0f), (-12.5f, 11.8f, -9.0f, 8.4f), (-3.5f, 13.4f, -6.5f, 11.2f), (-8.2f, 12.4f, -1.8f, 10.6f), (11.5f, 10.9f, 6.2f, 9.5f), (18.4f, 9.8f, 22.4f, 8.9f), (24.2f, 10.6f, 28.4f, 9.7f), (30.4f, 12.0f, 25.2f, 10.4f), (34.0f, 11.2f, 36.8f, 9.9f) };
                foreach (var (xn, yn, xs, ys) in streetSpans)
                    Span("street wire at x " + xn, new Vector3(xn, yn, -9.3f), Vector3.forward, new Vector3(xs, ys, -9.3f), Vector3.back);
                var laneSpans = new[] { (-17.2f, 8.6f, -19.0f, 7.7f), (-22.0f, 9.7f, -21.0f, 8.5f), (-25.6f, 7.9f, -24.2f, 9.1f), (-29.4f, 8.8f, -30.6f, 8.2f) };
                foreach (var (zw, yw, ze, ye) in laneSpans)
                    Span("lane wire at z " + zw, new Vector3(16f, yw, zw), Vector3.left, new Vector3(16f, ye, ze), Vector3.right);
                var crossSpans = new[] { (-17.5f, 8.4f, -15.5f, 7.6f), (4.4f, 7.4f, 3.0f, 8.8f) };
                foreach (var (zw, yw, ze, ye) in crossSpans)
                    Span("cross street wire at z " + zw, new Vector3(44.7f, yw, zw), Vector3.left, new Vector3(44.7f, ye, ze), Vector3.right);
                // service drops: from the two utility poles' cross-arms to a bracket on the wall either side
                foreach (var (px, nx, sx) in new[] { (-17.5f, -16.4f, -18.6f), (14.5f, 13.4f, 11.4f) })
                {
                    var armN = new Vector3(px, 9.55f, -9.25f); var armS = new Vector3(px, 9.55f, -10.75f);
                    if (Wall(new Vector3(nx, 8.4f, -9.3f), Vector3.forward, out var a)) Small(Sling(wires, Anchor(wires, a, Vector3.back, brackets), armN));
                    else { log.Append("drop from the pole at x ").Append(px).Append(" north: no wall\n"); missed++; }
                    if (Wall(new Vector3(sx, 8.0f, -9.3f), Vector3.back, out var b)) Small(Sling(wires, armS, Anchor(wires, b, Vector3.forward, brackets)));
                    else { log.Append("drop from the pole at x ").Append(px).Append(" south: no wall\n"); missed++; }
                }
                foreach (var g in brackets) Small(g);

                // ---- on the walls: fire escapes, pipes, wall boxes ----
                var walls = Group("Fire escapes, pipes and wall boxes");
                void OnWall(string rel, Vector3 from, Vector3 dir, float foot, bool outX, Vector3 scale, float gap = .03f)
                {
                    if (!Wall(from, dir, out var at)) { log.Append(rel).Append(" at ").Append(from.ToString("F1")).Append(": no wall\n"); missed++; return; }
                    var go = outX ? OutX(walls, rel, at, -dir, foot, scale, gap) : FrontZ(walls, rel, at, -dir, foot, scale, gap);
                    if (go != null && (rel.Contains("Pipe_group") || rel.Contains("Duct"))) Tone(go, .4f, "Metal_01_a", "Metal_02_a");   // the kit's yellow paint to a cold, dirty olive
                    Out(go);
                }
                float laneFloor = Floor(16f, -20f, 1.3f), streetFloor = Floor(0f, -9.5f, 1.35f), crossFloor = Floor(44.7f, -10f, 1.3f);
                OnWall(DarkCityBuildings + "FireEscape_01", new Vector3(16f, 8f, -20.6f), Vector3.left, 5.35f, true, Vector3.one, .05f);
                OnWall(DarkCityBuildings + "FireEscape_01", new Vector3(16f, 8f, -24.2f), Vector3.right, 5.35f, true, Vector3.one, .05f);
                OnWall(DarkCityBuildings + "FireEscape_01", new Vector3(-20.6f, 8f, -9.3f), Vector3.back, 5.35f, true, Vector3.one, .05f);
                OnWall(DarkCityBuildings + "Pipe_group1", new Vector3(16f, 3f, -25.6f), Vector3.left, laneFloor - .02f, true, Vector3.one);
                OnWall(DarkCityBuildings + "Pipe_group2", new Vector3(16f, 3f, -16.8f), Vector3.right, laneFloor - .02f, true, Vector3.one);
                OnWall(DarkCityBuildings + "Duct_01", new Vector3(44.7f, 3f, -19.6f), Vector3.left, crossFloor - .02f, true, Vector3.one);
                // a pipe on its steel rack along the cross street's east wall, carried by three wall brackets
                if (Wall(new Vector3(44.7f, 7f, -6f), Vector3.right, out var rackWall))
                {
                    float rackFoot = crossFloor + 5.6f;
                    GameObject rackTop = null;
                    foreach (var dz in new[] { -6.5f, 0f, 6.5f })
                    {
                        if (!Wall(new Vector3(44.7f, 7f, -6f + dz), Vector3.right, out var bw)) continue;
                        var br = FrontZ(walls, DarkCityBuildings + "PipelineFrame_01_D1", bw, Vector3.left, rackFoot - 2.0f, Vector3.one, .02f);
                        if (br != null) { Tone(br, .5f); Out(br); }
                    }
                    rackTop = FrontZ(walls, DarkCityBuildings + "Pipeline_03", rackWall, Vector3.left, rackFoot, Vector3.one, .12f);
                    if (rackTop != null) Tone(rackTop, .28f);   // the kit's pale grey steel to the street's dark, wet steel
                    Out(rackTop);
                }
                else { log.Append("pipe rack: no wall\n"); missed++; }
                OnWall(DarkCityBuildings + "Electrics_03", new Vector3(16f, 2.6f, -21.6f), Vector3.left, 2.1f, false, Vector3.one);
                OnWall(DarkCityBuildings + "Electrics_01", new Vector3(16f, 2.6f, -18.6f), Vector3.right, 2.2f, false, Vector3.one);
                OnWall(DarkCityBuildings + "Electrics_04", new Vector3(28.6f, 2.6f, -9.3f), Vector3.back, 2.2f, false, Vector3.one);

                // ---- on the pavements: street terminals, a server cabinet ----
                var kerb = Group("Terminals and a server cabinet");
                void Stand(string rel, Vector3 from, Vector3 dir, float gap)
                {
                    if (!Wall(from, dir, out var at)) { log.Append(rel).Append(" at ").Append(from.ToString("F1")).Append(": no wall\n"); missed++; return; }
                    var go = FrontZ(kerb, rel, at, -dir, Floor(at.x - dir.x * gap, at.z - dir.z * gap, streetFloor) - .01f, Vector3.one, gap);
                    if (go != null) Tone(go, .3f, "Monitor_01");   // screens dark, not white
                    Out(go);
                }
                Stand(DarkCityStreet + "Terminal_01B", new Vector3(23.6f, 2.4f, -9.3f), Vector3.back, .12f);
                Stand(DarkCityStreet + "Terminal_02", new Vector3(22.6f, 2.4f, -9.3f), Vector3.forward, .12f);
                Stand(DarkCityStreet + "Terminal_01", new Vector3(44.7f, 2.4f, -17.4f), Vector3.left, .1f);
                Stand(DarkCityStreet + "Street_Server", new Vector3(16f, 2.2f, -27.6f), Vector3.left, .06f);

                // ---- manholes: the street's own becomes the kit's, two more down the street, one in the lane ----
                var holes = Group("Manholes");
                var lukeSpots = new List<(float x, float z, float size)>();
                foreach (var t in LaneNamed(holder, "Manhole cover").ToList())
                {
                    var b = Shown(t);
                    Hide(t.gameObject);
                    lukeSpots.Add((b.center.x, b.center.z, Mathf.Max(b.size.x, b.size.z)));
                }
                lukeSpots.Add((19.2f, -10.3f, .7f)); lukeSpots.Add((31.2f, -8.8f, .7f)); lukeSpots.Add((15.8f, -21.8f, .7f));
                int li = 0;
                foreach (var (x, z, size) in lukeSpots)
                {
                    var go = Spawn(CyberKit + "Road roads/" + (li++ % 2 == 0 ? "Luke" : "Luke_2"), holes);
                    if (go == null) { missed++; continue; }
                    go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0, li * 47f, 0));
                    go.transform.localScale = Vector3.one * (size / .62f);
                    DimGlow(go, 0, .01f);
                    Small(Set(go, x, Floor(x, z, streetFloor) - .045f, z));
                }

                // ---- litter along the kerbs, under the vending machines, in the lane and the cross street ----
                var litter = Group("Litter");
                var bits = new (string rel, float x, float z)[]
                {
                    ("Trash/Pack of cigarettes", 5.3f, -13.3f), ("Trash/Canned food", 5.0f, -13.8f), ("Trash/Packaging_4", 8.6f, -13.5f), (DarkCityStreet + "Garbage1", 9.1f, -13.9f),
                    ("Decal/Newspaper/Newspaper_2", -3.6f, -13.0f), ("Trash/Pack of cigarettes_2", -9.2f, -13.6f), ("Trash/Canned food_2", -10.1f, -13.3f), ("Trash/Packaging_6", 2.8f, -13.7f),
                    ("Trash/Canned food_3", 3.7f, -5.0f), ("Trash/Pack of cigarettes_3", 8.1f, -4.7f), ("Trash_2/Cardboard_2", -6.6f, -4.8f), (DarkCityStreet + "Garbage3", 11.6f, -4.8f),
                    (DarkCityStreet + "Garbage_Paper1", 13.3f, -18.2f), ("Trash_2/Cardboard", 18.6f, -21.2f), ("Trash/Packaging_2", 13.1f, -23.0f), ("Trash/Canned food", 18.8f, -27.4f),
                    ("Decal/Newspaper/Newspaper_4", 14.1f, -27.6f), ("Trash/Pack of cigarettes", 16.6f, -25.2f), ("Trash/Packaging_5", 12.9f, -19.6f),
                    (DarkCityStreet + "Garbage1", 42.3f, -8.2f), ("Trash/Packaging_5", 47.2f, -12.1f), ("Decal/Newspaper/Newspaper_1", 42.1f, -3.2f),
                    ("Trash/Pack of cigarettes_2", 22.6f, -13.8f), ("Trash/Packaging_3", 27.6f, -13.7f), ("Trash/Canned food_2", 30.1f, -4.7f), (DarkCityStreet + "Garbage3", 34.6f, -13.6f),
                    ("Trash/Packaging", -15.6f, -13.9f), ("Trash/Canned food_3", -18.8f, -4.6f),
                };
                int bi = 0;
                foreach (var (rel, x, z) in bits)
                {
                    var go = Spawn(rel.StartsWith("DarkCity2") ? rel : CyberKit + rel, litter);
                    if (go == null) { missed++; continue; }
                    go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0, (bi++ * 137.5f) % 360f, 0));
                    DimGlow(go, 0, .01f);
                    Small(Set(go, x, Floor(x, z, streetFloor) - .005f, z));
                }
            }
            finally { foreach (var c in temp) if (c != null) Object.DestroyImmediate(c); Physics.SyncTransforms(); }

            // ---- two Dark City buildings for the plain blocks: the lane's end, the cross street's east side ----
            var buildings = Group("Dark City buildings");
            GameObject Building(string name, string[] blocks, float yaw, Vector3 scale, System.Func<Bounds, Bounds, Vector3> place)
            {
                var olds = blocks.SelectMany(n => LaneNamed(holder, n)).Where(t => t.parent != null && t.parent.name.StartsWith("Crossing (generated)")).ToList();
                if (olds.Count == 0) { log.Append(name).Append(": blocks not found\n"); missed++; return null; }
                var ob = Shown(olds[0]); foreach (var t in olds.Skip(1)) ob.Encapsulate(Shown(t));
                foreach (var t in olds) Hide(t.gameObject);
                var go = Spawn(Detail(DarkCityBuildings, name), buildings);
                if (go == null) { missed++; return null; }
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0, yaw, 0));
                go.transform.localScale = scale;
                go.transform.position += place(ob, KitBounds(go));
                go.name = name + " (kit) - for " + string.Join(", ", blocks);
                log.Append(go.name).Append(": blocks ").Append(ob.min.ToString("F1")).Append("..").Append(ob.max.ToString("F1")).Append(" -> ").Append(KitBounds(go).min.ToString("F1")).Append("..").Append(KitBounds(go).max.ToString("F1")).Append('\n');
                return go;
            }
            // the lane's end: its shop side (the kit's -z) to the alley, the width of the three blocks, a shallower body
            var laneEnd = Building("Building_12", new[] { "End of the lane 1", "End of the lane 2", "End of the lane 3" }, 180f, new Vector3(1.16f, 1.03f, .6f),
                (ob, kb) => new Vector3(ob.center.x - kb.center.x, ob.min.y - kb.min.y, ob.max.z - kb.max.z));
            if (laneEnd != null) { DimGlow(laneEnd, .25f); Out(laneEnd); }
            // the cross street's east side: the frames and stairs (the kit's +x) to the street, the length of the four blocks
            var crossEast = Building("Building_05a", new[] { "Cross street - east side 1", "Cross street - east side 2", "Cross street - east side 3", "Cross street - east side 4" }, 180f, new Vector3(.62f, .8f, 1.1f),
                (ob, kb) => new Vector3(ob.min.x - kb.min.x, ob.min.y - kb.min.y, ob.center.z - kb.center.z));
            if (crossEast != null) { DimGlow(crossEast, .25f); Out(crossEast); }

            // the glow on what came from the kits, kept low
            foreach (var p in outdoor.Concat(small))
                foreach (var rr in p.GetComponentsInChildren<Renderer>(true))
                {
                    var ms = rr.sharedMaterials; bool any = false;
                    for (int i = 0; i < ms.Length; i++) if (UnmappedGlow(ms[i])) { ms[i] = Dimmed(ms[i], 0); any = true; }
                    if (any) rr.sharedMaterials = ms;
                }
            foreach (var p in outdoor) DimGlow(p, .25f);

            // snow on what faces up outside; static; small pieces cast no shadow
            int capped = 0, unreadable = 0;
            foreach (var p in outdoor)
            {
                if (KitSnow(p, snow, ref unreadable) != null) capped++;
                foreach (var t in p.GetComponentsInChildren<Transform>(true))
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
            }
            foreach (var p in small)
                foreach (var t in p.GetComponentsInChildren<Transform>(true))
                {
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
                    var rr = t.GetComponent<Renderer>();
                    if (rr != null) rr.shadowCastingMode = ShadowCastingMode.Off;
                }
            File.WriteAllLines(HiddenList, hidden);
            log.Append("lane detail: ").Append(outdoor.Count).Append(" pieces, ").Append(small.Count).Append(" wires, manholes and litter, ").Append(missed).Append(" missed; ")
               .Append(hidden.Count).Append(" changes noted; ").Append(capped).Append(" snowed (").Append(unreadable).Append(" unreadable); ")
               .Append(outdoor.Concat(small).Sum(Tris)).Append(" triangles\n");
            foreach (Transform g in root) log.Append("  ").Append(g.name).Append(": ").Append(g.childCount).Append('\n');
        }

        // Over the clinic: about one window in ten of the N2 face with a dim lamp behind the curtain (a flat warm glow that
        // reads from the street below, where the rooms' interior mapping shows their ceilings); a copy of its mesh with
        // those windows on a fifth material.
        static void LampsOverTheClinic(MeshRenderer face)
        {
            var mf = face.GetComponent<MeshFilter>();
            var src = mf != null ? mf.sharedMesh : null;
            if (src == null || src.subMeshCount < 4) { log.Append("N2: no module face mesh\n"); return; }
            var v = src.vertices;
            var subs = Enumerable.Range(0, src.subMeshCount).Select(k => src.GetTriangles(k).ToList()).ToArray();
            // window triangles (dark, cool, warm), joined into panes by shared corners, panes into windows by nearness
            var tris = new List<(int sub, int a, int b, int c)>();
            for (int k = 1; k <= 3; k++)
                for (int i = 0; i + 2 < subs[k].Count; i += 3) tris.Add((k, subs[k][i], subs[k][i + 1], subs[k][i + 2]));
            var parent = Enumerable.Range(0, tris.Count).ToArray();
            int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
            var corner = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < tris.Count; i++)
                foreach (var vi in new[] { tris[i].a, tris[i].b, tris[i].c })
                {
                    var key = Vector3Int.RoundToInt(v[vi] * 1000f);
                    if (corner.TryGetValue(key, out var j)) parent[Find(i)] = Find(j); else corner[key] = i;
                }
            var panes = new Dictionary<int, Bounds>();
            for (int i = 0; i < tris.Count; i++)
            {
                int p = Find(i);
                var bb = new Bounds(v[tris[i].a], Vector3.zero); bb.Encapsulate(v[tris[i].b]); bb.Encapsulate(v[tris[i].c]);
                if (panes.TryGetValue(p, out var have)) { have.Encapsulate(bb); panes[p] = have; } else panes[p] = bb;
            }
            var keys = panes.Keys.ToList();
            var win = keys.ToDictionary(k => k, k => k);
            int W(int k) { while (win[k] != k) k = win[k] = win[win[k]]; return k; }
            for (int i = 0; i < keys.Count; i++)
                for (int j = i + 1; j < keys.Count; j++)
                {
                    var a = panes[keys[i]]; a.Expand(.3f);
                    if (a.Intersects(panes[keys[j]])) win[W(keys[i])] = W(keys[j]);
                }
            var windows = keys.Select(W).Distinct().ToList();
            var centre = windows.ToDictionary(w => w, w => { var b = default(Bounds); bool first = true; foreach (var k in keys.Where(k => W(k) == w)) { if (first) { b = panes[k]; first = false; } else b.Encapsulate(panes[k]); } return b.center; });
            // about one in ten, spread: a hash of each window's place
            var lit = new HashSet<int>(windows.Where(w => { var c = centre[w]; uint h = (uint)(Mathf.RoundToInt(c.x * 10) * 73856093 ^ Mathf.RoundToInt(c.y * 10) * 19349663); h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15; return (h % 1000) < 160; }));
            var lamp = new List<int>();
            var keep = new[] { new List<int>(), new List<int>(), new List<int>(), new List<int>() };
            keep[0].AddRange(subs[0]);
            for (int i = 0; i < tris.Count; i++)
            {
                var list = lit.Contains(W(Find(i))) ? lamp : keep[tris[i].sub];
                list.Add(tris[i].a); list.Add(tris[i].b); list.Add(tris[i].c);
            }
            var mesh = Object.Instantiate(src);
            mesh.name = "Lane - N2 clinic block, a few lamps lit";
            // The module's panes sit .26-.6 m into the wall, behind the clinic scene's own upper-floor block (its front at
            // z -3.4): the lamp panes are copies brought forward into the openings, just behind the face's front.
            var front = face.transform.InverseTransformPoint(new Vector3(0, 0, face.bounds.min.z + .14f)).z;
            var vs = new List<Vector3>(); mesh.GetVertices(vs);
            var ns = new List<Vector3>(); mesh.GetNormals(ns);
            var ts = new List<Vector4>(); mesh.GetTangents(ts);
            var uv0 = new List<Vector2>(); mesh.GetUVs(0, uv0);
            var uv1 = new List<Vector2>(); mesh.GetUVs(1, uv1);
            var copyOf = new Dictionary<int, int>();
            for (int i = 0; i < lamp.Count; i++)
            {
                if (!copyOf.TryGetValue(lamp[i], out var ni))
                {
                    int o = lamp[i]; ni = vs.Count; copyOf[o] = ni;
                    var p = vs[o]; vs.Add(new Vector3(p.x, p.y, Mathf.Min(p.z, front)));
                    if (ns.Count > 0) ns.Add(ns[o]);
                    if (ts.Count > 0) ts.Add(ts[o]);
                    if (uv0.Count > 0) uv0.Add(uv0[o]);
                    if (uv1.Count > 0) uv1.Add(uv1[o]);
                }
                lamp[i] = ni;
            }
            if (vs.Count > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(vs);
            if (ns.Count > 0) mesh.SetNormals(ns);
            if (ts.Count > 0) mesh.SetTangents(ts);
            if (uv0.Count > 0) mesh.SetUVs(0, uv0);
            if (uv1.Count > 0) mesh.SetUVs(1, uv1);
            mesh.subMeshCount = 5;
            for (int k = 0; k < 4; k++) mesh.SetTriangles(keep[k], k);
            mesh.SetTriangles(lamp, 4);
            mesh.RecalculateBounds();
            var path = Generated() + "/Lane_N2_clinic_block_lamps.asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(path) != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            // the face's own warm rooms (interior mapping: a room, its curtain, depth), a little brighter than the others
            var warm = face.sharedMaterials.Length > 3 ? face.sharedMaterials[3] : null;
            if (warm == null || !warm.HasProperty("_Emission")) { log.Append("N2: no warm rooms material\n"); return; }
            var m = new Material(warm);
            m.SetFloat("_Emission", warm.GetFloat("_Emission") * .25f);
            if (m.HasProperty("_WindowTint")) m.SetColor("_WindowTint", m.GetColor("_WindowTint") * .5f);
            var lampMat = OwnMaterial("Lane detail - window, a lamp behind the curtain", m);
            NoteMesh(mf); NoteMaterials(face);
            mf.sharedMesh = mesh;
            face.sharedMaterials = face.sharedMaterials.Take(4).Concat(new[] { lampMat }).ToArray();
            log.Append("N2 over the clinic: ").Append(windows.Count).Append(" windows, ").Append(lit.Count).Append(" with a lamp behind the curtain at ")
               .Append(string.Join(" ", lit.Select(w => face.transform.TransformPoint(centre[w]).ToString("F2")))).Append("; the face's front at z ")
               .Append(face.bounds.min.z.ToString("F2")).Append('\n');
        }
    }
}
