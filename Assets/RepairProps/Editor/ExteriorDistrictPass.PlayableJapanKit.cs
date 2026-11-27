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
    // City Builder Urban 2 Japan (Assets/ThirdParty/CityBuilderJapan, licensed to the user and kept out of the public
    // repository) in place of the street furniture the passes generated: the lamp standards (their lights and lamp
    // volumes stay; the kit lamp's head goes where the light is), the utility poles (the generated cross arms, insulators
    // and wires stay, so the wires still land), bollards and kerb barriers, vending machines, bins and bags, boxes in the
    // snow, the wall units, the noodle bar's lanterns; in the B1, the waiting bench and the back room's cartons. The bins
    // are one plain kind (Cyberpunk City kit's urn); the vending displays and their glow are kept low. The stand-ins are hidden, not deleted: a stand-in
    // with a collider keeps it (only its renderer goes), so where the player can walk does not change; what was hidden is
    // listed (japan_hidden.txt beside the generated meshes) and shown again before the next apply.
    public static partial class ExteriorDistrictPass
    {
        const string JapanKit = "CityBuilderJapan/Prefabs/Models/";
        const string JapanRoot = "Japan kit";

        public static void ApplyJapanKit()
        {
            log = new StringBuilder();
            hiddenName = "japan_hidden.txt";
            dimmed.Clear(); vendPaint = null;
            mats.Clear(); meshCount = 200000;   // its meshes apart from the build's numbering
            var scene = EditorSceneManager.OpenScene(PlayableDistrict, OpenSceneMode.Single);
            var holder = scene.GetRootGameObjects().Select(g => g.transform).FirstOrDefault(t => t.name.StartsWith("District - moved to meet the clinic door"));
            if (holder == null) { Debug.LogError("[Exterior] no district holder in " + PlayableDistrict); return; }
            if (!AssetDatabase.IsValidFolder(KitRoot + "/CityBuilderJapan")) { Debug.LogError("[Exterior] no " + KitRoot + "/CityBuilderJapan"); return; }
            var snow = SnowMaterial();
            string streetMats = matDir, streetMeshes = meshDir;
            matDir = meshDir = Generated();
            try
            {
                foreach (Transform old in holder.Cast<Transform>().Where(t => t.name.StartsWith(JapanRoot)).ToList()) Object.DestroyImmediate(old.gameObject);
                foreach (var stale in AssetDatabase.FindAssets("Japan_snow t:Mesh", new[] { GeneratedDir }).Select(AssetDatabase.GUIDToAssetPath)) AssetDatabase.DeleteAsset(stale);
                ShowHidden();
                JapanDress(holder, snow);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                AssetDatabase.SaveAssets();
            }
            finally { matDir = streetMats; meshDir = streetMeshes; }
            Directory.CreateDirectory(OutDir);
            File.WriteAllText(Path.Combine(OutDir, "japan_kit.txt"), log.ToString());
            Debug.Log("[Exterior] japan kit applied\n" + log);
        }

        // ---- hiding the stand-ins, and showing them again ----

        static string hiddenName = "japan_hidden.txt";   // one list per dressing (the skyline keeps its own)
        static string HiddenList => GeneratedDir + "/" + hiddenName;
        static bool dressingFreshDistrict;
        static readonly List<string> hidden = new List<string>();

        static void ShowHidden()
        {
            hidden.Clear();
            if (dressingFreshDistrict) return;
            if (!File.Exists(HiddenList)) return;
            int shown = 0;
            foreach (var line in File.ReadAllLines(HiddenList))
            {
                if (line.Length < 3) continue;
                // "K id" or "K id|what it was": R renderer off, G object off, M a renderer's materials (asset paths, tab
                // separated), F a mesh filter's mesh (asset path), L a light's intensity
                string rest = line.Substring(2), was = null;
                int bar = rest.IndexOf('|');
                if (bar >= 0) { was = rest.Substring(bar + 1); rest = rest.Substring(0, bar); }
                if (!GlobalObjectId.TryParse(rest, out var id)) continue;
                var o = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id);
                if (line[0] == 'R' && o is Renderer r) { r.enabled = true; shown++; }
                else if (line[0] == 'G' && o is GameObject g) { g.SetActive(true); shown++; }
                else if (line[0] == 'M' && o is Renderer mr && was != null)
                { mr.sharedMaterials = was.Split('\t').Select(AssetDatabase.LoadAssetAtPath<Material>).ToArray(); shown++; }
                else if (line[0] == 'F' && o is MeshFilter mf && was != null) { mf.sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(was); shown++; }
                else if (line[0] == 'L' && o is Light l && float.TryParse(was, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v))
                { l.intensity = v; shown++; }
            }
            File.Delete(HiddenList);
            log.Append("shown again from the last apply: ").Append(shown).Append('\n');
        }

        // Hidden from view: a piece with a collider keeps it (its renderers go off), the rest is switched off.
        static void Hide(GameObject g)
        {
            if (g == null || !g.activeInHierarchy) return;
            if (g.GetComponentsInChildren<Collider>(false).Length > 0 || g.GetComponentsInChildren<Light>(false).Length > 0)
            {
                foreach (var r in g.GetComponentsInChildren<Renderer>(false))
                    if (r.enabled) { r.enabled = false; hidden.Add("R " + GlobalObjectId.GetGlobalObjectIdSlow(r)); }
            }
            else { g.SetActive(false); hidden.Add("G " + GlobalObjectId.GetGlobalObjectIdSlow(g)); }
        }

        // A renderer's materials, a mesh filter's mesh, a light's intensity, noted before they change (shown again with the rest).
        static void NoteMaterials(Renderer r) =>
            hidden.Add("M " + GlobalObjectId.GetGlobalObjectIdSlow(r) + "|" + string.Join("\t", r.sharedMaterials.Select(AssetDatabase.GetAssetPath)));
        static void NoteMesh(MeshFilter f) => hidden.Add("F " + GlobalObjectId.GetGlobalObjectIdSlow(f) + "|" + AssetDatabase.GetAssetPath(f.sharedMesh));
        static void NoteLight(Light l) => hidden.Add("L " + GlobalObjectId.GetGlobalObjectIdSlow(l) + "|" + l.intensity.ToString(System.Globalization.CultureInfo.InvariantCulture));

        // A copy of a kit material with its glow scaled by `k` (URP's emission colour, or the City Builder graphs' _Emission)
        // and its colour by `baseK`, kept beside the generated meshes; one per material and factors.
        static readonly Dictionary<string, Material> dimmed = new Dictionary<string, Material>();
        static Material Dimmed(Material m, float k, float baseK = 1)
        {
            if (m == null) return null;
            var srcPath = AssetDatabase.GetAssetPath(m);
            if (Path.GetFileName(srcPath).StartsWith("Dimmed_")) return m;   // already a copy
            var key = m.GetInstanceID() + "/" + k + "/" + baseK;
            if (dimmed.TryGetValue(key, out var have) && have != null) return have;
            var srcName = srcPath.Length > 0 ? Path.GetFileNameWithoutExtension(srcPath) : m.name;
            var copy = new Material(m) { name = srcName + " - dimmed " + k.ToString("F2") + (baseK != 1 ? " " + baseK.ToString("F2") : "") };
            if (copy.HasProperty("_EmissionColor")) copy.SetColor("_EmissionColor", copy.GetColor("_EmissionColor") * k);
            if (UnmappedGlow(m)) copy.SetColor("_EmissionColor", Color.black);   // a Dark City steel glowing flat over every face
            if (copy.HasProperty("_Emission") && copy.GetTexture("_Emission") == null) copy.SetFloat("_Emission", copy.GetFloat("_Emission") * k);
            if (baseK != 1 && copy.HasProperty("_BaseColor")) { var c = copy.GetColor("_BaseColor"); copy.SetColor("_BaseColor", new Color(c.r * baseK, c.g * baseK, c.b * baseK, c.a)); }
            if (baseK != 1 && copy.HasProperty("_WindowTint")) { var c = copy.GetColor("_WindowTint"); copy.SetColor("_WindowTint", new Color(c.r * baseK, c.g * baseK, c.b * baseK, c.a)); }
            var path = Generated() + "/" + Safe("Dimmed - " + copy.name) + ".mat";
            var old = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (old != null) { old.shader = copy.shader; old.CopyPropertiesFromMaterial(copy); old.shaderKeywords = copy.shaderKeywords; EditorUtility.SetDirty(old); copy = old; }
            else AssetDatabase.CreateAsset(copy, path);
            dimmed[key] = copy;
            return copy;
        }

        // A Dark City material with an emission colour but no emission map (its map reference missing): URP glows it
        // evenly over every face, a flat grey at night that no light shapes (Metal_02_a on the pipe racks and pipe groups).
        static bool UnmappedGlow(Material m) =>
            m != null && m.shader != null && m.shader.name.StartsWith("Universal") && m.HasProperty("_EmissionMap") && m.GetTexture("_EmissionMap") == null
            && m.GetColor("_EmissionColor").maxColorComponent > 0 && AssetDatabase.GetAssetPath(m).Contains("/DarkCity2/");

        // How much a material glows (URP emission where it is on, or the City Builder graphs' _Emission).
        static float Glow(Material m)
        {
            if (m == null) return 0;
            float g = m.HasProperty("_EmissionColor") && (m.IsKeywordEnabled("_EMISSION") || !m.shader.name.StartsWith("Universal")) ? m.GetColor("_EmissionColor").maxColorComponent : 0;
            if (m.HasProperty("_Emission") && m.GetTexture("_Emission") == null) g = Mathf.Max(g, m.GetFloat("_Emission") * 4);
            return g;
        }

        // Every glowing material on a placed piece swapped for its dimmed copy.
        static void DimGlow(GameObject go, float k, float threshold = .3f)
        {
            foreach (var rr in go.GetComponentsInChildren<Renderer>(true))
            {
                var ms = rr.sharedMaterials;
                bool any = false;
                for (int i = 0; i < ms.Length; i++)
                    if (ms[i] != null && Glow(ms[i]) >= threshold) { ms[i] = Dimmed(ms[i], k); any = true; }
                if (any) rr.sharedMaterials = ms;
            }
        }

        // A piece's materials of these names toned down (their colour scaled by `baseK`).
        static void Tone(GameObject go, float baseK, params string[] names)
        {
            foreach (var rr in go.GetComponentsInChildren<Renderer>(true))
            {
                var ms = rr.sharedMaterials;
                bool any = false;
                for (int i = 0; i < ms.Length; i++)
                    if (ms[i] != null && (names.Length == 0 || names.Contains(ms[i].name))) { ms[i] = Dimmed(ms[i], Glow(ms[i]) >= .3f ? .25f : 1, baseK); any = true; }   // (its glow too: a toned copy is not dimmed again)
                if (any) rr.sharedMaterials = ms;
            }
        }

        // The vending machines quieter: the bottle displays low, the paint (the kit's HDRP graph has no tint) as URP Lit
        // over the same maps at half its colour.
        static Material vendPaint;
        static void QuietVending(GameObject go)
        {
            foreach (var rr in go.GetComponentsInChildren<Renderer>(true))
            {
                var ms = rr.sharedMaterials;
                for (int i = 0; i < ms.Length; i++)
                {
                    if (ms[i] == null) continue;
                    if (ms[i].name == "Windows11") ms[i] = Dimmed(ms[i], .12f, .5f);
                    else if (ms[i].name == "Props2Paint_Albedo")
                    {
                        if (vendPaint == null)
                        {
                            var p = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                            p.SetTexture("_BaseMap", ms[i].GetTexture("_BaseColorMap"));
                            p.SetColor("_BaseColor", new Color(.5f, .5f, .53f));
                            var n = ms[i].GetTexture("_NormalMap");
                            if (n != null) { p.SetTexture("_BumpMap", n); p.EnableKeyword("_NORMALMAP"); }
                            p.SetFloat("_Smoothness", .45f);
                            var path = Generated() + "/Japan_kit_-_vending_paint__half.mat";
                            var old = AssetDatabase.LoadAssetAtPath<Material>(path);
                            if (old != null) { old.shader = p.shader; old.CopyPropertiesFromMaterial(p); old.shaderKeywords = p.shaderKeywords; EditorUtility.SetDirty(old); vendPaint = old; }
                            else { p.name = "Japan kit - vending paint, half"; AssetDatabase.CreateAsset(p, path); vendPaint = p; }
                        }
                        ms[i] = vendPaint;
                    }
                }
                rr.sharedMaterials = ms;
            }
        }

        // The street's one kind of bin (Cyberpunk City kit's urn, its trim not lit), standing where `b` stood.
        const string StreetBin = "CyberpunkCityKit/Prefabs/Box/Urn";
        static GameObject Bin(Transform parent, Bounds b, float height)
        {
            var go = Spawn(StreetBin, parent);
            if (go == null) return null;
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0, 180, 0));
            go.transform.localScale = Vector3.one * (height / Mathf.Max(.1f, KitBounds(go).size.y));
            DimGlow(go, 0, .01f);
            return Set(go, b.center.x, b.min.y - .01f, b.center.z);
        }

        // The stand-ins' groups by name, never the kit's own (some of its groups start with the same words).
        static IEnumerable<Transform> Named(Transform root, string prefix) =>
            root.GetComponentsInChildren<Transform>(true).Where(t => t.gameObject.activeInHierarchy && t.name.StartsWith(prefix) && !UnderKit(t, JapanRoot));

        static bool UnderKit(Transform t, string rootPrefix) { for (; t != null; t = t.parent) if (t.name.StartsWith(rootPrefix)) return true; return false; }

        static Bounds Shown(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>(false).Where(r => r.enabled).ToArray();
            var b = rs.Length > 0 ? rs[0].bounds : new Bounds(t.position, Vector3.zero);
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        // ---- placing ----

        // A kit piece turned so its front (the kit's +z) faces `front`, at `scale`, unplaced.
        static GameObject Kit(Transform parent, string model, Vector3 front, Vector3 scale)
        {
            var go = Spawn(JapanKit + model, parent);
            if (go == null) return null;
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.LookRotation(new Vector3(front.x, 0, front.z).normalized));
            go.transform.localScale = scale;
            return go;
        }

        static float HeightScale(string model, float height)
        {
            var go = Spawn(JapanKit + model, null);
            if (go == null) return 1;
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            float h = KitBounds(go).size.y;
            Object.DestroyImmediate(go);
            return h > 1e-3f ? height / h : 1;
        }

        // Centred on (x, z), its foot at y.
        static GameObject Set(GameObject go, float x, float y, float z)
        {
            if (go == null) return null;
            var b = KitBounds(go);
            go.transform.position += new Vector3(x - b.center.x, y - b.min.y, z - b.center.z);
            return go;
        }

        // Its back `gap` off a wall through `wall` facing `normal`, centred on the wall point along the wall, its foot at y.
        static GameObject Back(GameObject go, Vector3 wall, Vector3 normal, float y, float gap = .03f)
        {
            if (go == null) return null;
            var b = KitBounds(go);
            var n = new Vector3(normal.x, 0, normal.z).normalized;
            float back = float.MaxValue;
            for (int i = 0; i < 8; i++)
            {
                var c = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                back = Mathf.Min(back, Vector3.Dot(c - wall, n));
            }
            var tangent = Vector3.Cross(Vector3.up, n);
            go.transform.position += n * (gap - back) + tangent * Vector3.Dot(wall - b.center, tangent) + Vector3.up * (y - b.min.y);
            return go;
        }

        // The kit lamp's foot (the mean of its lowest vertices) and the underside of its head (the top vertices farthest
        // out from the foot), as it stands.
        static bool LampShape(GameObject go, out Vector3 foot, out Vector3 head)
        {
            foot = head = Vector3.zero;
            var pts = new List<Vector3>();
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                try { var m = mf.transform.localToWorldMatrix; pts.AddRange(mf.sharedMesh.vertices.Select(v => m.MultiplyPoint3x4(v))); }
                catch { return false; }
            }
            if (pts.Count < 8) return false;
            float lo = pts.Min(p => p.y), hi = pts.Max(p => p.y);
            var low = pts.Where(p => p.y < lo + .3f).ToList();
            foot = new Vector3(low.Average(p => p.x), lo, low.Average(p => p.z));
            var f = foot;
            var top = pts.Where(p => p.y > hi - 1.0f).ToList();
            float far = top.Max(p => Flat(p - f).magnitude);
            var tip = top.Where(p => Flat(p - f).magnitude > far - .25f).ToList();
            head = new Vector3(tip.Average(p => p.x), tip.Min(p => p.y), tip.Average(p => p.z));
            return true;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);

        // ---- the dressing ----

        static void JapanDress(Transform holder, Material snow)
        {
            var root = new GameObject(JapanRoot + " - street furniture and signs from City Builder Urban 2 Japan (Assets/ThirdParty, kept out of the repository)").transform;
            root.SetParent(holder, true);
            var outdoor = new List<GameObject>();
            var indoor = new List<GameObject>();
            int missed = 0;
            void Note(GameObject g) { var b = KitBounds(g); log.Append("    ").Append(g.name).Append(" min ").Append(b.min.ToString("F2")).Append(" max ").Append(b.max.ToString("F2")).Append('\n'); }
            void Out(GameObject g) { if (g != null) { outdoor.Add(g); Note(g); } else missed++; }
            void In(GameObject g) { if (g != null) { indoor.Add(g); Note(g); } else missed++; }
            Transform Group(string name) { var g = new GameObject(name).transform; g.SetParent(root, true); return g; }

            // Lamp standards: each sodium light keeps its place; the generated standard round it goes.
            var lamps = Group("Lamp standards");
            var lampParts = new[] { "Municipal light standard", "Lamp arm", "Hood", "Diffuser", "Icicles - lamp hood" };
            foreach (var light in holder.GetComponentsInChildren<Light>(false).Where(l => l.name.StartsWith("Aged sodium street lamp")).ToList())
            {
                var at = light.transform.position;
                var parts = holder.GetComponentsInChildren<Renderer>(false).Where(r => r.enabled && !UnderKit(r.transform, JapanRoot) && lampParts.Any(p => r.name.StartsWith(p)) && Flat(r.bounds.center - at).magnitude < 1.4f && Mathf.Abs(r.bounds.center.y - at.y) < 4.5f).ToList();
                var pole = parts.FirstOrDefault(r => r.name.StartsWith("Municipal light standard"));
                if (pole == null) { log.Append("lamp at ").Append(at.ToString("F1")).Append(": no standard found\n"); missed++; continue; }
                var poleFoot = new Vector3(pole.bounds.center.x, pole.bounds.min.y, pole.bounds.center.z);
                foreach (var r in parts) Hide(r.gameObject);
                var go = Kit(lamps, "Lamp1", Vector3.forward, Vector3.one);
                if (go == null || !LampShape(go, out var foot, out var head)) { if (go != null) Object.DestroyImmediate(go); missed++; continue; }
                // turn the arm towards the light, size it so the head's underside sits just over the light
                var want = Flat(at - poleFoot); var has = Flat(head - foot);
                go.transform.rotation = Quaternion.FromToRotation(has.normalized, want.normalized) * go.transform.rotation;
                float s = (at.y + .22f - poleFoot.y) / Mathf.Max(.5f, head.y - foot.y);
                go.transform.localScale = Vector3.one * s;
                LampShape(go, out foot, out head);
                go.transform.position += poleFoot - foot;
                go.name = "Lamp1 (kit) - for the light at " + at.x.ToString("F1") + ", " + at.z.ToString("F1");
                Out(go);
            }

            // Utility poles: the shaft goes, the hardware at the top and the wires stay.
            var poles = Group("Utility poles");
            foreach (var g in Named(holder, "Utility pole - carries the wires' end").Concat(Named(holder, "Utility pole and the wires over the street")).ToList())
            {
                var lower = g.Cast<Transform>().FirstOrDefault(t => t.name == "Pole - lower");
                var upper = g.Cast<Transform>().FirstOrDefault(t => t.name == "Pole - upper");
                var arm = g.Cast<Transform>().Where(t => t.name.StartsWith("Cross arm")).ToList();
                if (lower == null || upper == null) { missed++; continue; }
                var lb = Shown(lower); float top = arm.Count > 0 ? arm.Min(a => Shown(a).min.y) + .25f : Shown(upper).max.y;
                foreach (Transform t in g.Cast<Transform>().ToList())
                    if (t.name.StartsWith("Pole - ") || t.name.StartsWith("Step bolt")) Hide(t.gameObject);
                float y = Ground(lb.center.x, lb.center.z);
                var go = Kit(poles, "PowerPoll", Vector3.forward, Vector3.one * HeightScale("PowerPoll", top - y));
                Out(Set(go, lb.center.x, y - .05f, lb.center.z));
            }

            // Bollards and the kerb barriers by the stairhead.
            var kerb = Group("Bollards and kerb rails");
            foreach (var g in Named(holder, "Bollards").ToList())
                foreach (var b in g.Cast<Transform>().ToList())
                {
                    var bb = Shown(b);
                    Hide(b.gameObject);
                    if (!b.name.StartsWith("Bollard") || b.name.Contains("snow")) continue;
                    Out(Set(Kit(kerb, "SmallBlockade 1", Vector3.forward, Vector3.one * HeightScale("SmallBlockade 1", .8f)), bb.center.x, bb.min.y - .02f, bb.center.z));
                }
            foreach (var g in Named(holder, "Kerb - concrete barriers").ToList())
            {
                var bars = g.Cast<Transform>().Where(t => t.name.StartsWith("Concrete barrier")).Select(Shown).ToList();
                foreach (Transform t in g.Cast<Transform>().ToList()) Hide(t.gameObject);
                if (bars.Count == 0) continue;
                float x0 = bars.Min(b => b.min.x), x1 = bars.Max(b => b.max.x), z = bars.Average(b => b.center.z), y = bars.Min(b => b.min.y);
                int n = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / 1.52f));
                for (int i = 0; i < n; i++)
                    Out(Set(Kit(kerb, "Fence2", Vector3.forward, Vector3.one), Mathf.Lerp(x0, x1, (i + .5f) / n), y, z));
            }

            // Vending machines against the north wall, front to the street.
            var vend = Group("Vending machines");
            var vendModels = new[] { "Vending1", "Vending3", "Vending2", "Vending4" };
            int vi = 0;
            foreach (var g in Named(holder, "Vending machines").ToList())
            {
                var cabs = g.Cast<Transform>().Where(t => t.name.StartsWith("Vending cabinet")).Select(Shown).ToList();
                foreach (Transform t in g.Cast<Transform>().ToList()) if (!t.name.StartsWith("Vending glow")) Hide(t.gameObject);
                foreach (var c in cabs)
                {
                    var m = vendModels[vi++ % vendModels.Length];
                    var go = Kit(vend, m, Vector3.back, Vector3.one * HeightScale(m, c.size.y));
                    if (go != null) QuietVending(go);   // the street's light stays the clinic's
                    Out(Back(go, new Vector3(c.center.x, c.min.y, c.max.z), Vector3.back, c.min.y));
                }
                foreach (var l in g.GetComponentsInChildren<Light>(false)) { NoteLight(l); l.intensity *= .4f; }
            }

            // Bins and bags by the shops across; boxes in the snow.
            var bins = Group("Bins, bags and boxes");
            foreach (var g in Named(holder, "Bins and bags").ToList())
            {
                int k = 0;
                foreach (var t in g.Cast<Transform>().ToList())
                {
                    var b = Shown(t);
                    Hide(t.gameObject);
                    if (t.name == "Bin") Out(Bin(bins, b, 1.0f));
                    else if (t.name == "Rubbish bag")
                    {
                        var m = "TrashBag" + (1 + (k++ % 3));
                        var go = Kit(bins, m, Quaternion.Euler(0, t.eulerAngles.y, 0) * Vector3.forward, Vector3.one * HeightScale(m, b.size.y * 1.1f));
                        Out(Set(go, b.center.x, b.min.y - .02f, b.center.z));
                    }
                }
            }
            foreach (var g in Named(holder, "Street - boxes and bins in the snow").ToList())
            {
                int k = 0;
                foreach (var t in g.Cast<Transform>().ToList())
                {
                    if (t.name.StartsWith("Tape") || t.name.StartsWith("Snow on the box") || t.name.StartsWith("Bin lid") || t.name.StartsWith("Snow on the lid")) { Hide(t.gameObject); continue; }
                    if (t.name == "Bin") { var bb = Shown(t); Hide(t.gameObject); Out(Bin(bins, bb, .86f)); continue; }
                    if (!t.name.StartsWith("Box, half in the snow")) continue;
                    var b = Shown(t);
                    Hide(t.gameObject);
                    var m = "Box" + (1 + (k++ % 3));
                    var go = Kit(bins, m, Quaternion.Euler(0, t.eulerAngles.y, 0) * Vector3.forward, Vector3.one);
                    var kb = KitBounds(go);
                    go.transform.localScale = Vector3.one * Mathf.Min(b.size.y / kb.size.y, Mathf.Max(b.size.x, b.size.z) / Mathf.Max(kb.size.x, kb.size.z)) * 1.05f;
                    Out(Set(go, b.center.x, b.min.y, b.center.z));
                }
            }

            // The lane's wheelie bins: the same plain bin, a little larger (their colliders stay).
            foreach (var g in Named(holder, "Things in the lane").ToList())
                foreach (var t in g.Cast<Transform>().Where(t => t.name.StartsWith("Wheelie bin") || t.name == "Wheel" || (t.name == "Snow on the lid" && Shown(t).center.x > 18)).ToList())
                {
                    var b = Shown(t);
                    Hide(t.gameObject);
                    if (t.name == "Wheelie bin") Out(Bin(bins, b, 1.0f));
                }

            // The small wall units over the street become the kit's condensers, back to the same wall.
            var units = Group("Wall condensers");
            var acModels = new[] { "AirCon4", "AirCon1", "AirCon5", "AirCon2" };
            int ai = 0;
            foreach (var t in Named(holder, "External unit ").ToList())
            {
                var b = Shown(t);
                bool north = b.center.z > -9;   // the north row faces the street towards -z
                var n = north ? Vector3.back : Vector3.forward;
                Hide(t.gameObject);
                var m = acModels[ai++ % acModels.Length];
                Out(Back(Kit(units, m, n, Vector3.one * .85f), new Vector3(b.center.x, b.min.y, north ? b.max.z : b.min.z), n, b.min.y - .05f));
            }

            // The noodle bar's paper lanterns.
            var lant = Group("Noodle bar lanterns");
            foreach (var g in Named(holder, "Shop across - noodle bar").ToList())
            {
                foreach (var t in g.Cast<Transform>().Where(t => t.name.StartsWith("Lantern cap")).ToList()) Hide(t.gameObject);
                foreach (var t in g.Cast<Transform>().Where(t => t.name.StartsWith("Paper lantern")).ToList())
                {
                    var b = Shown(t);
                    Hide(t.gameObject);
                    var go = Kit(lant, "Lantern2", Vector3.forward, Vector3.one * HeightScale("Lantern2", .62f));
                    if (go == null) { missed++; continue; }
                    var kb = KitBounds(go);
                    Out(Set(go, b.center.x, b.max.y + .08f - kb.size.y, b.center.z));
                }
            }

            // In the B1: the waiting bench (three linked seats, back to the wall), the back room's cartons.
            var b1 = Group("B1 - waiting bench and cartons");
            foreach (var g in Named(holder, "Waiting chairs - three linked").ToList())
            {
                var b = Shown(g);
                var backs = g.Cast<Transform>().Where(t => t.name == "Back").Select(Shown).ToList();
                var seats = g.Cast<Transform>().Where(t => t.name == "Seat").Select(Shown).ToList();
                foreach (Transform t in g.Cast<Transform>().ToList()) Hide(t.gameObject);
                var face = backs.Count > 0 && seats.Count > 0 ? Flat(seats.Average(s => s.center.x) * Vector3.right + seats.Average(s => s.center.z) * Vector3.forward
                                                                    - backs.Average(s => s.center.x) * Vector3.right - backs.Average(s => s.center.z) * Vector3.forward) : Vector3.left;
                face = Mathf.Abs(face.x) > Mathf.Abs(face.z) ? new Vector3(Mathf.Sign(face.x), 0, 0) : new Vector3(0, 0, Mathf.Sign(face.z));
                var go = Kit(b1, "Bench2", face, Vector3.one);
                var kb = KitBounds(go);
                go.transform.localScale = Vector3.one * (Mathf.Max(b.size.x, b.size.z) / Mathf.Max(kb.size.x, kb.size.z));
                In(Set(go, b.center.x, b.min.y, b.center.z));
                // Fitted to the chairs' length it ran into the water dispenser by the front wall: it fits between the
                // dispenser and the drip bucket under the heating pipe's leak, and the chairs' solid box (B1Colliders) with it.
                Transform B1Thing(string name) => holder.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name && B1Room.Contains(BoundsOf(t).center));
                var water = B1Thing("Water dispenser");
                if (water != null && FitBench(go.transform, water, B1Thing("Drip bucket"), out _)) SolidAlong(SolidOf(holder, g.name), KitBounds(go));
                SeatNewspaper(holder, go);
            }
            foreach (var g in Named(holder, "Shelving - stock and parts").ToList())
            {
                int k = 0;
                foreach (var t in g.Cast<Transform>().Where(t => t.name == "Carton").ToList())
                {
                    if (!t.gameObject.activeSelf) continue;
                    var b = Shown(t);
                    Hide(t.gameObject);
                    var go = Kit(b1, "Box" + (1 + (k++ % 3)), Vector3.forward, Vector3.one);
                    var kb = KitBounds(go);
                    go.transform.localScale = new Vector3(b.size.x / kb.size.x, b.size.y / kb.size.y, b.size.z / kb.size.z) * .98f;
                    In(Set(go, b.center.x, b.min.y, b.center.z));
                }
            }

            // Snow on what faces up outside; static like the rest; small pieces cast no shadow.
            int capped = 0, unreadable = 0;
            foreach (var p in outdoor.Concat(indoor))
            {
                if (outdoor.Contains(p) && KitSnow(p, snow, ref unreadable) != null) capped++;
                foreach (var t in p.GetComponentsInChildren<Transform>(true))
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
                var bb = KitBounds(p);
                if (Mathf.Max(bb.size.x, bb.size.y, bb.size.z) < .9f)
                    foreach (var rr in p.GetComponentsInChildren<Renderer>(true)) rr.shadowCastingMode = ShadowCastingMode.Off;
            }
            File.WriteAllLines(HiddenList, hidden);
            int tris = outdoor.Concat(indoor).Sum(p => p.GetComponentsInChildren<MeshFilter>(true).Where(m => m.sharedMesh != null).Sum(m => (int)m.sharedMesh.GetIndexCount(0) / 3));
            log.Append("japan kit: ").Append(outdoor.Count).Append(" outside, ").Append(indoor.Count).Append(" in the B1, ").Append(missed).Append(" missed; ")
               .Append(hidden.Count).Append(" stand-ins hidden; ").Append(capped).Append(" snowed (").Append(unreadable).Append(" unreadable); ").Append(tris).Append(" triangles\n");
            foreach (Transform g in root)
                log.Append("  ").Append(g.name).Append(": ").Append(g.childCount).Append('\n');
        }
    }
}
