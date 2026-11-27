using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.EditorTools
{
    // The B1 (the clinic) with kit pieces where a kit has one that fits, after the Japan kit and the lane detail: the gate's
    // caged bulb as the Subway kit's tunnel lamp (its light kept), a run of air duct under the ceiling, an oxygen bottle in the
    // surgery bay's corner, a shelf and cartons in the back room through its door, a paper pile on the window worktop. The
    // project's stations (bench, dock, surgery, receiver) and the generated dressing that no kit matches stay as they are.
    // The Cyberpunk Lab kit's materials lost their textures in its conversion to URP (every map slot empty): its pieces get
    // URP Lit copies wired to the textures still in its folders. Hidden stand-ins and changed materials are noted in
    // _Generated/b1_hidden.txt and shown again before each apply. No signs, no new glow but the lamp's amber.
    public static partial class ExteriorDistrictPass
    {
        const string B1KitRoot = "B1 kit";
        const string LabKit = "CyberpunkLab/Art/Prefabs/";
        const string SubwayKit = "SubwayStation/Art/Prefabs/";
        const float B1Ceiling = 2.55f;

        public static void ApplyB1Kit()
        {
            log = new StringBuilder();
            hiddenName = "b1_hidden.txt";
            dimmed.Clear(); labMats.Clear();
            mats.Clear(); meshCount = 500000;
            var scene = EditorSceneManager.OpenScene(PlayableDistrict, OpenSceneMode.Single);
            var holder = scene.GetRootGameObjects().Select(g => g.transform).FirstOrDefault(t => t.name.StartsWith("District - moved to meet the clinic door"));
            if (holder == null) { Debug.LogError("[Exterior] no district holder in " + PlayableDistrict); return; }
            string streetMats = matDir, streetMeshes = meshDir;
            matDir = meshDir = Generated();
            try
            {
                foreach (Transform old in holder.Cast<Transform>().Where(t => t.name.StartsWith(B1KitRoot)).ToList()) Object.DestroyImmediate(old.gameObject);
                ShowHidden();
                B1Dress(holder);
                File.WriteAllLines(HiddenList, hidden);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                AssetDatabase.SaveAssets();
            }
            finally { matDir = streetMats; meshDir = streetMeshes; hiddenName = "japan_hidden.txt"; }
            Directory.CreateDirectory(OutDir);
            File.WriteAllText(Path.Combine(OutDir, "b1_kit.txt"), log.ToString());
            Debug.Log("[Exterior] B1 kit applied\n" + log);
        }

        // ---- the Cyberpunk Lab kit's textures back on its pieces ----

        static readonly Dictionary<Material, Material> labMats = new Dictionary<Material, Material>();

        static Material LabMaterial(Material m)
        {
            if (m == null || !AssetDatabase.GetAssetPath(m).Contains("/CyberpunkLab/")) return m;
            if (labMats.TryGetValue(m, out var have)) return have;
            var file = Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(m));
            var stem = (file.StartsWith("M_") ? file.Substring(2) : file).ToLowerInvariant();
            var texRoot = KitRoot + "/CyberpunkLab/Art/Textures";
            var dir = Directory.GetDirectories(texRoot).FirstOrDefault(d => Path.GetFileName(d).ToLowerInvariant() == "t_" + stem)
                   ?? Directory.GetDirectories(texRoot).FirstOrDefault(d => { var n = Path.GetFileName(d).ToLowerInvariant().Substring(2); return n.StartsWith(stem) || stem.StartsWith(n); });
            var c = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            c.SetFloat("_Smoothness", .35f);
            if (dir == null) { c.SetColor("_BaseColor", new Color(.32f, .33f, .34f)); log.Append("lab material ").Append(file).Append(": no texture folder, plain grey\n"); }
            else
            {
                var files = Directory.GetFiles(dir).Where(f => !f.EndsWith(".meta")).Select(f => f.Replace('\\', '/')).ToList();
                string Find(params string[] tails) => files.FirstOrDefault(f => tails.Any(t => Path.GetFileNameWithoutExtension(f).ToLowerInvariant().EndsWith(t)));
                var baseTex = Find("_b", "__b", "_a", "_albedo", "_basecolor");
                var normal = Find("_n", "_n_", "__n");
                var glow = Find("_emm", "_e", "_emission");
                if (baseTex != null) c.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(baseTex));
                if (normal != null && AssetImporter.GetAtPath(normal) is TextureImporter ti && ti.textureType == TextureImporterType.NormalMap)
                { c.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normal)); c.EnableKeyword("_NORMALMAP"); }
                if (glow != null)
                {
                    c.SetTexture("_EmissionMap", AssetDatabase.LoadAssetAtPath<Texture2D>(glow));
                    c.SetColor("_EmissionColor", new Color(.35f, .35f, .35f));   // screens and LEDs low: the room's light is the lamps'
                    c.EnableKeyword("_EMISSION");
                    c.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                }
                log.Append("lab material ").Append(file).Append(": ").Append(Path.GetFileName(dir)).Append(baseTex != null ? " colour" : " NO colour")
                   .Append(c.GetTexture("_BumpMap") != null ? ", normal" : "").Append(glow != null ? ", glow" : "").Append('\n');
            }
            var made = OwnMaterial("B1 kit - Lab " + file, c);
            labMats[m] = made;
            return made;
        }

        static void LabFix(GameObject go)
        {
            if (go == null) return;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                r.sharedMaterials = r.sharedMaterials.Select(LabMaterial).ToArray();
        }

        // A kit piece turned to `yaw`, scaled so its height is `height` (0 keeps it), centred on (x, z), its foot at y.
        static GameObject B1Piece(Transform parent, string rel, float yaw, float height, float x, float y, float z, float width = 0)
        {
            var go = Spawn(rel, parent);
            if (go == null) return null;
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0, yaw, 0));
            go.transform.localScale = Vector3.one;
            if (height > 0) go.transform.localScale = Vector3.one * (height / Mathf.Max(.01f, KitBounds(go).size.y));
            else if (width > 0) { var s = KitBounds(go).size; go.transform.localScale = Vector3.one * (width / Mathf.Max(.01f, s.x, s.z)); }
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            LabFix(go);
            return Set(go, x, y, z);
        }

        // The room's own surfaces on the kits' scans, kept on the project's interior shader (world mapped, the green dado and
        // the grime at the foot stay, the tints stay so the room keeps its warmth): the walls above the dado as KitBash's dark
        // concrete, the ceiling as the Subway kit's board-marked cast slab with two downstand beams across it and a small pipe
        // bundle along one, the floor as the Subway kit's concrete. Every texture's mean is near mid-grey, as the shader expects.
        static void B1Surfaces(Transform holder, Transform root, List<GameObject> placed)
        {
            string sub = KitRoot + "/SubwayStation/Art/Textures/", kb = KitRoot + "/KitBash3D/Textures/";
            Texture2D T(string path) { var x = AssetDatabase.LoadAssetAtPath<Texture2D>(path); if (x == null) log.Append("surface: missing ").Append(path).Append('\n'); return x; }
            var made = new Dictionary<Material, Material>();
            Material Rescan(Material m, string what, Texture2D baseTex, Texture2D normal, float scale, float normalScale)
            {
                if (m == null) return null;
                if (made.TryGetValue(m, out var have)) return have;
                var c = new Material(m);
                if (baseTex != null) c.SetTexture("_BaseMap", baseTex);
                if (normal != null) c.SetTexture("_NormalMap", normal);
                c.SetFloat("_Scale", scale);
                c.SetFloat("_NormalScale", normalScale);
                return made[m] = OwnMaterial("B1 kit - surface, " + what, c);
            }
            var shell = holder.GetComponentsInChildren<Renderer>(true).Where(x => !UnderKit(x.transform, B1KitRoot)).ToList();
            Renderer Named(string n) => shell.FirstOrDefault(x => x.name == n && B1Room.Contains(x.bounds.center));
            void Swap(Renderer x, System.Func<Material, Material> to)
            {
                if (x == null) return;
                NoteMaterials(x);
                x.sharedMaterials = x.sharedMaterials.Select(to).ToArray();
                log.Append("surface: ").Append(x.name).Append(" -> ").Append(string.Join(",", x.sharedMaterials.Select(mm => mm != null ? mm.name : "null"))).Append('\n');
            }
            Texture2D wallB = T(kb + "kb_ConcreteGrayDark.png"), wallN = T(kb + "kb_ConcreteGrayDark_n.png");
            Texture2D slabB = T(sub + "T_ConcreteWall_B.TGA"), slabN = T(sub + "T_ConcreteWall_N.TGA");
            Texture2D floorB = T(sub + "T_ConcreteTiling_B.TGA"), floorN = T(sub + "T_ConcreteTiling_N.TGA");
            foreach (var n in new[] { "Left wall", "Right wall", "Back wall", "Surgery privacy partition", "Lining left of the gate", "Lining right of the gate", "Lining over the gate" })
                Swap(Named(n), m => Rescan(m, "wall, dark concrete over the dado", wallB, wallN, 2.8f, 1.1f));
            var ceiling = Named("Ceiling");
            Swap(ceiling, m => Rescan(m, "ceiling, board-marked slab", slabB, slabN, 2.4f, .9f));
            Swap(Named("Basement concrete slab"), m => Rescan(m, "floor, worn concrete", floorB, floorN, 3.2f, .8f));
            if (ceiling == null) { log.Append("surface: no ceiling, no beams\n"); return; }

            // two downstand beams across the room, each where nothing already hangs from the ceiling
            var slab = ceiling.sharedMaterial;
            float under = ceiling.bounds.min.y, x0 = -1.99f, x1 = 5.04f;
            // long runs along the walls (conduits, battens, festoon wires) pass under a beam; anything else hanging is in the way
            var hanging = shell.Where(x => x != ceiling && HangsInTheWay(x, under)).Select(x => x.bounds).Concat(placed.Select(KitBounds)).ToList();
            // the surgery gantry's ring hangs from the clinic scene's bed, so nothing in this scene stands for it: a beam over
            // the bay stops at the bay's partition instead of running through the ring
            var ring = SurgeryRingFootprint(holder, under);
            if (!ring.HasValue) log.Append("beams: no gantry ring in the district's clinic assets\n");
            var partition = Named("Surgery privacy partition");
            bool Clear(Bounds b) => !hanging.Any(h => h.Intersects(b));
            Bounds BeamAt(float z) => new Bounds(new Vector3((x0 + x1) * .5f, under - .11f, z), new Vector3(x1 - x0, .22f, .3f));
            float? Pick(float[] zs)
            {
                foreach (var z in zs) if (Clear(BeamAt(z))) return z;
                var b0 = BeamAt(zs[0]);
                foreach (var x in shell.Where(x => x.enabled && x.gameObject.activeInHierarchy && hanging.Contains(x.bounds) && x.bounds.Intersects(b0)).Take(6))
                    log.Append("    in the way at z ").Append(zs[0]).Append(": ").Append(x.name).Append(' ').Append(x.bounds.center.ToString("F2")).Append(' ').Append(x.bounds.size.ToString("F2")).Append('\n');
                return null;
            }
            var beams = new List<float>();
            foreach (var zs in new[] { new[] { -1.0f, -.8f, -1.15f, -2.8f, -2.95f }, new[] { 2.05f, 1.8f, 2.3f, 1.55f } })
            {
                var z = Pick(zs);
                if (z == null) { log.Append("beam near z ").Append(zs[0]).Append(": something hangs in every place tried\n"); continue; }
                var b = BeamAt(z.Value);
                if (ring.HasValue && b.Intersects(ring.Value))
                {
                    var cut = ShortOfRing(b, ring.Value, partition);
                    if (cut == null) { log.Append("beam at z ").Append(z.Value).Append(": crosses the gantry ring, no partition to stop at\n"); continue; }
                    b = cut.Value;
                    log.Append("beam at z ").Append(z.Value).Append(" stops at the surgery bay partition, x ").Append(b.max.x.ToString("F2")).Append('\n');
                }
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "Downstand beam, cast concrete";
                Object.DestroyImmediate(go.GetComponent<Collider>());
                go.transform.SetParent(root, true);
                go.transform.position = b.center; go.transform.localScale = b.size;
                go.GetComponent<Renderer>().sharedMaterial = slab;
                placed.Add(go); hanging.Add(b); beams.Add(z.Value);
                log.Append("beam at z ").Append(z.Value.ToString("F2")).Append('\n');
            }

            // two service pipes along the first beam's room side, in the paint the room's conduit wears, on clips to the slab
            if (beams.Count > 0)
            {
                var conduit = shell.FirstOrDefault(x => x.name == "Ceiling conduit");
                var paint = conduit != null ? conduit.sharedMaterial : slab;
                float z = beams[0] + .15f + .09f;
                foreach (var (dz, radius) in new[] { (0f, .032f), (.085f, .022f) })
                {
                    var pipe = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    pipe.name = "Service pipe along the beam";
                    Object.DestroyImmediate(pipe.GetComponent<Collider>());
                    pipe.transform.SetParent(root, true);
                    pipe.transform.SetPositionAndRotation(new Vector3((x0 + x1) * .5f, under - .06f, z + dz), Quaternion.Euler(0, 0, 90));
                    pipe.transform.localScale = new Vector3(radius * 2, (x1 - x0) * .5f, radius * 2);
                    pipe.GetComponent<Renderer>().sharedMaterial = paint;
                    placed.Add(pipe);
                }
                for (float x = x0 + .45f; x < x1 - .2f; x += 1.1f)
                {
                    var clip = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    clip.name = "Pipe clip";
                    Object.DestroyImmediate(clip.GetComponent<Collider>());
                    clip.transform.SetParent(root, true);
                    clip.transform.position = new Vector3(x, under - .035f, z + .04f);
                    clip.transform.localScale = new Vector3(.025f, .07f, .16f);
                    var rr = clip.GetComponent<Renderer>(); rr.sharedMaterial = paint; rr.shadowCastingMode = ShadowCastingMode.Off;
                    placed.Add(clip);
                }
            }
        }

        static void B1Dress(Transform holder)
        {
            var root = new GameObject(B1KitRoot + " - lamp, duct, oxygen, back room store").transform;
            root.SetParent(holder, true);
            var placed = new List<GameObject>();
            int missed = 0;
            void Put(GameObject g)
            {
                if (g == null) { missed++; return; }
                placed.Add(g);
                var b = KitBounds(g);
                log.Append("    ").Append(g.name).Append(" min ").Append(b.min.ToString("F2")).Append(" max ").Append(b.max.ToString("F2")).Append(" tris ").Append(Tris(g)).Append('\n');
            }
            Transform B1Named(string name) => holder.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name && !UnderKit(t, B1KitRoot));
            B1Surfaces(holder, root, placed);

            // the gate's caged bulb: the tunnel lamp hung where it hung, the light kept
            var bulb = B1Named("Caged bulb inside the gate");
            if (bulb != null)
            {
                var b = Shown(bulb);
                Hide(bulb.gameObject);
                var lamp = B1Piece(root, SubwayKit + "SM_Tunnel_Lamp_01", 0, .42f, b.center.x, 0, b.center.z);
                if (lamp != null) { var lb = KitBounds(lamp); lamp.transform.position += Vector3.up * (B1Ceiling - lb.max.y); }
                Put(lamp);
            }
            else { log.Append("caged bulb: not found\n"); missed++; }

            // a run of air duct under the ceiling, over the dock corner and the stock plank, clear of the battens and the gantry
            const float ductScale = .5f;
            var probe = Spawn(LabKit + "PF_AirDuct", null);
            float seg = probe != null ? KitBounds(probe).size.x * ductScale : .64f, ductH = probe != null ? KitBounds(probe).size.y * ductScale : .35f;
            if (probe != null) Object.DestroyImmediate(probe);
            for (float x = -.9f + seg * .5f; x + seg * .5f <= 2.65f; x += seg)
            {
                var d = B1Piece(root, LabKit + "PF_AirDuct", 0, ductH, x, B1Ceiling - ductH - .01f, 1.15f);
                if (d != null) { d.name = "PF_AirDuct (kit) - run under the ceiling"; Tone(d, .42f); }   // the kit's bright foil to old, dusty sheet
                Put(d);
            }

            // an oxygen bottle in the surgery bay's corner, between the radiator and the gantry
            Put(B1Piece(root, LabKit + "PF_OxigenTankBlue", 0, 1.45f, 4.9f, .005f, .05f));

            Put(B1Piece(root, LabKit + "PF_Shelf", 90, 2f, WestShelfX, .005f, WestShelfZ));
            Put(B1Piece(root, LabKit + "PF_StorageBoxF", 90, 0, WestShelfX, .025f, WestShelfZ - .30f, .62f));
            Put(B1Piece(root, LabKit + "PF_StorageBoxF", 84, 0, WestShelfX, .025f, WestShelfZ + .36f, .56f));
            Put(B1Piece(root, LabKit + "PF_Boxes3m1", 12, .62f, 1.55f, .005f, 5.36f));
            Put(B1Piece(root, LabKit + "PF_Boxes3m2", -14, 0, 2.27f, .005f, 5.36f, .62f));
            FitBedroomKitStock(root);

            // a paper pile on the window worktop, between the radio and the cactus
            var cabinets = B1Named("Under the window - low cabinets");
            var worktop = cabinets != null ? cabinets.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Worktop") : null;
            if (worktop != null) { var wb = Shown(worktop); Put(B1Piece(root, LabKit + "PF_Paper_Pile_02", 8, 0, 3.38f, wb.max.y + .002f, wb.center.z + .02f, .3f)); }
            else { log.Append("worktop: not found\n"); missed++; }

            foreach (var p in placed)
            {
                foreach (var t in p.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
                foreach (var r in p.GetComponentsInChildren<Renderer>(true)) if (KitBounds(p).size.magnitude < .6f) r.shadowCastingMode = ShadowCastingMode.Off;
            }
            log.Append("B1 kit: ").Append(placed.Count).Append(" pieces, ").Append(missed).Append(" missed; ").Append(hidden.Count).Append(" changes noted; ")
               .Append(placed.Sum(Tris)).Append(" triangles\n");
        }
    }
}
