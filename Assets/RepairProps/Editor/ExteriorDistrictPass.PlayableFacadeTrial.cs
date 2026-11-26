using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BorderRepair.RepairProps.EditorTools
{
    // Facade trial: the south row east of the lane (x 20..40), re-skinned (A) against rebuilt from modules (B).
    public static partial class ExteriorDistrictPass
    {
        const string KbDir = KitRoot + "/KitBash3D/Textures";
        const string GeneratedDir = KitRoot + "/_Generated";   // materials and meshes the trials derive from the kits

        static string Generated()
        {
            if (!AssetDatabase.IsValidFolder(GeneratedDir)) AssetDatabase.CreateFolder(KitRoot, "_Generated");
            return GeneratedDir;
        }
        const string FacadeTrialRoot = "Facade trial";

        // The trial on its own (with the kit trial after it, which hangs its pieces on what it finds), onto the playable
        // district as it was last built, replacing earlier trials.
        public static void ApplyFacadeTrial()
        {
            log = new StringBuilder();
            mats.Clear(); meshCount = 0;
            var scene = EditorSceneManager.OpenScene(PlayableDistrict, OpenSceneMode.Single);
            texDir = TexDir; matDir = PlayableDir + "/Materials"; meshDir = PlayableDir;
            try
            {
                var holder = scene.GetRootGameObjects().Select(g => g.transform).FirstOrDefault(t => t.name.StartsWith("District - moved to meet the clinic door"));
                if (holder == null) { Debug.LogError("[Exterior] no district holder in " + PlayableDistrict); return; }
                foreach (Transform old in holder.Cast<Transform>().Where(t => t.name.StartsWith("Kit trial") || t.name.StartsWith(FacadeTrialRoot)).ToList())
                    Object.DestroyImmediate(old.gameObject);
                // Earlier trials' meshes, and materials of the first facade trial (made before its assets moved to the kit's folder).
                var stale = AssetDatabase.FindAssets("Kit_snow t:Mesh", new[] { PlayableDir }).Select(AssetDatabase.GUIDToAssetPath)
                    .Concat(AssetDatabase.FindAssets("Facade_trial t:Material", new[] { PlayableDir + "/Materials" }).Select(AssetDatabase.GUIDToAssetPath))
                    .Concat(AssetDatabase.IsValidFolder(GeneratedDir) ? AssetDatabase.FindAssets("Kit_snow t:Mesh", new[] { GeneratedDir }).Select(AssetDatabase.GUIDToAssetPath) : Enumerable.Empty<string>())
                    .ToList();
                foreach (var path in stale) AssetDatabase.DeleteAsset(path);
                log.Append("removed ").Append(stale.Count).Append(" stale trial assets\n");
                meshCount = 100000;   // its meshes apart from the build's numbering
                FacadeTrial(holder);
                KitTrial(holder);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                AssetDatabase.SaveAssets();
            }
            finally { texDir = TexDir; matDir = MatDir; meshDir = MeshDir; }
            Directory.CreateDirectory(OutDir);
            File.WriteAllText(Path.Combine(OutDir, "facade_trial.txt"), log.ToString());
            Debug.Log("[Exterior] facade trial applied\n" + log);
        }

        // The plain generated blocks brought up to the kit pieces. Round the clinic door and on the two bays east of the
        // lane the upper floors take faces cut from City Builder modules (ExteriorDistrictPass.PlayableModuleRows.cs);
        // A, the corner block (x 33.9..41.1), keeps its shape and is re-skinned with scanned textures, a string course,
        // coping, window heads and sills, downpipes and wall units.
        static void FacadeTrial(Transform holder)
        {
            if (!AssetDatabase.IsValidFolder(KitRoot + "/CityBuilderUrban") || !AssetDatabase.IsValidFolder(KbDir))
            { log.Append("facade trial: no kit under ").Append(KitRoot).Append(", skipped\n"); return; }
            KbTextures();
            var root = new GameObject(FacadeTrialRoot + " - upper floors from modules round the clinic and east of the lane; A: corner re-skinned (x 33.9..41.1)").transform;
            root.SetParent(holder, true);
            var snow = SnowMaterial();   // the street's own, made before the switch
            string streetMats = matDir, streetMeshes = meshDir;
            matDir = meshDir = Generated();
            var trim = SurfaceMat("Facade trial - trim, dark concrete", null, 3f, 0, new Color(.2f, .22f, .24f), .9f, .15f, .1f, null, baseTex: Kb("ConcreteGrayDark"));
            trim.SetTexture("_NormalMap", Kb("ConcreteGrayDark_n"));
            EditorUtility.SetDirty(trim);
            ModuleRows(holder, root, trim, snow);
            FacadeTrialA(holder, root, trim);
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
            matDir = streetMats; meshDir = streetMeshes;
        }

        static Texture2D Kb(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>(KbDir + "/kb_" + name + ".png");

        // The scanned sets as prepared for the street's surface shader (base maps at a mid-grey mean): normal maps marked
        // as such, 2K, filtered for the grazing angles along a street.
        static void KbTextures()
        {
            foreach (var file in Directory.GetFiles(KbDir, "kb_*.png"))
            {
                var path = file.Replace('\\', '/');
                if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) continue;
                bool normal = path.EndsWith("_n.png"), dirty = false;
                if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; dirty = true; }
                if (ti.maxTextureSize != 2048) { ti.maxTextureSize = 2048; dirty = true; }
                if (ti.anisoLevel != 4) { ti.anisoLevel = 4; dirty = true; }
                if (dirty) ti.SaveAndReimport();
            }
        }

        static bool BelowNamed(Transform t, string name)
        {
            for (var p = t; p != null; p = p.parent) if (p.name == name) return true;
            return false;
        }

        // A: the corner block keeps its shape; its walls take scanned textures (blue-grey block above, old concrete below);
        // trim, window heads and sills, downpipes and wall units give the faces depth.
        static void FacadeTrialA(Transform holder, Transform root, Material trim)
        {
            var a = new GameObject("A - corner re-skinned (KitBash3D textures) with trim, pipes and wall units").transform;
            a.SetParent(root, true);
            var all = holder.GetComponentsInChildren<MeshRenderer>(true).Where(r => !r.transform.IsChildOf(root) && r.gameObject.activeInHierarchy).ToArray();
            const string streetGroup = "East - far side 2", crossGroup = "Cross street - west side, south";
            bool Corner(Renderer r) => BelowNamed(r.transform, streetGroup) || BelowNamed(r.transform, crossGroup);
            var tenStreet = all.FirstOrDefault(r => r.name == "Tenement upper floor" && BelowNamed(r.transform, streetGroup));
            var tenCross = all.FirstOrDefault(r => r.name == "Tenement upper floor" && BelowNamed(r.transform, crossGroup));
            if (tenStreet == null || tenCross == null) { log.Append("facade trial A: corner block not found, skipped\n"); return; }

            Material Reskin(Material source, string name, string tex, float scale, Color tint, float normal)
            {
                var copy = new Material(source);
                copy.SetTexture("_BaseMap", Kb(tex));
                copy.SetTexture("_NormalMap", Kb(tex + "_n"));
                copy.SetFloat("_NormalScale", normal);
                copy.SetFloat("_Scale", scale);
                copy.SetColor("_BaseColor", tint);
                return Save("Facade trial - " + name, copy);
            }
            // The street's own finish for each part (from any block not already in a trial), as the base of the re-skin.
            bool Trial(Material m) => m == null || m.name.StartsWith("Facade trial") || m.name.StartsWith("Facade_trial");
            Material Source(Renderer r) => !Trial(r.sharedMaterial) ? r.sharedMaterial
                : all.Where(o => o.name == r.name).Select(o => o.sharedMaterial).FirstOrDefault(m => !Trial(m));
            var upper = Reskin(Source(tenStreet), "upper walls, blue-grey block", "BetonBlue", 2.4f, new Color(.40f, .38f, .35f), .9f);
            Material lower = null, plinth = null;
            int swapped = 0;
            foreach (var r in all.Where(Corner))
            {
                Material to = null;
                if (r.name == "Tenement upper floor") to = upper;
                else if (r.name == "Street level shopfront") to = lower ??= Reskin(Source(r), "shop walls, old concrete", "ConcreteOld", 3f, new Color(.25f, .27f, .29f), 1f);
                else if (r.name == "Opposite ground floor") to = plinth ??= Reskin(Source(r), "shop surrounds, old concrete", "ConcreteOld", 3f, new Color(.29f, .31f, .32f), 1f);
                if (to == null) continue;
                r.sharedMaterials = r.sharedMaterials.Select(_ => to).ToArray();
                swapped++;
            }

            var st = tenStreet.bounds; var cr = tenCross.bounds;
            float face = st.max.z, x0 = st.min.x, x1 = st.max.x, side = cr.max.x, z0 = cr.min.z, top = st.max.y;
            // String course over the shops and coping on the parapet, along both faces and round the corner.
            Box("String course over the shops", a, new Vector3((x0 + x1 + .1f) * .5f, 5.23f, face + .06f), new Vector3(x1 - x0 + .1f, .24f, .2f), trim);
            Box("String course over the shops, side", a, new Vector3(side + .06f, 5.23f, (z0 + face) * .5f), new Vector3(.2f, .24f, face - z0), trim);
            Box("Parapet coping", a, new Vector3((x0 + x1 + .14f) * .5f, top + .08f, face - .1f), new Vector3(x1 - x0 + .14f, .2f, .36f), trim);
            Box("Parapet coping, side", a, new Vector3(side - .1f, top + .08f, (z0 + face) * .5f), new Vector3(.36f, .2f, face - z0), trim);
            // Window heads and sills: concrete, proud of the wall.
            int windows = 0;
            foreach (var f in all.Where(r => r.name == "Recessed sash frame" && Corner(r)))
            {
                var fb = f.bounds;
                bool onStreet = fb.size.x > fb.size.z;
                Vector3 Out(float along, float y, float proud) => onStreet ? new Vector3(fb.center.x + along, y, face + proud) : new Vector3(side + proud, y, fb.center.z + along);
                Vector3 Size(float w, float h, float d) => onStreet ? new Vector3(w, h, d) : new Vector3(d, h, w);
                float width = onStreet ? fb.size.x : fb.size.z;
                Box("Window head", a, Out(0, fb.max.y + .07f, .05f), Size(width + .18f, .14f, .1f), trim);
                Box("Window sill", a, Out(0, fb.min.y - .045f, .08f), Size(width + .22f, .09f, .16f), trim);
                windows++;
            }
            // Downpipes: one at the party wall with the modules, one round the corner.
            var pipe = Lit("Facade trial - downpipe, galvanised", Hex("#59605F"), .38f, .5f, Kb("SteelGalvanizedB"));
            void Downpipe(Vector3 foot, Vector3 outward)
            {
                Cyl("Downpipe", a, new Vector3(foot.x, (foot.y + top) * .5f, foot.z), .055f, top - foot.y, pipe);
                Box("Rain hopper", a, new Vector3(foot.x, top - .22f, foot.z) + outward * .02f, new Vector3(.22f, .26f, .22f), pipe);
                for (float y = foot.y + 1.2f; y < top - .6f; y += 1.8f) Box("Pipe clip", a, new Vector3(foot.x, y, foot.z) - outward * .045f, new Vector3(.15f, .045f, .15f), pipe);
                Box("Pipe shoe", a, new Vector3(foot.x, foot.y + .08f, foot.z) + outward * .05f, new Vector3(.13f, .13f, .13f) + outward * .06f, pipe);
            }
            Downpipe(new Vector3(x0 + .22f, 1.38f, face + .1f), Vector3.forward);
            Downpipe(new Vector3(side + .1f, 1.38f, face - .28f), Vector3.right);
            // Wall units under upper windows, on brackets, snow on their lids.
            var acBody = all.FirstOrDefault(r => r.name == "Wall AC unit")?.sharedMaterial ?? Lit("Facade trial - wall unit", Hex("#8C9291"), .35f, .1f);
            var guard = all.FirstOrDefault(r => r.name == "Wall AC unit - fan guard")?.sharedMaterial ?? pipe;
            var heads = all.Where(r => r.name == "Recessed sash frame" && Corner(r)).Select(r => r.bounds).ToList();
            int units = 0;
            void Unit(Vector3 c, Vector3 n)
            {
                var rot = Quaternion.LookRotation(n);   // local x along the wall, z out of it
                var along = Vector3.Cross(Vector3.up, n);
                Box("Wall AC unit", a, c, new Vector3(.8f, .55f, .3f), acBody, rot);
                Cyl("Wall AC unit - fan guard", a, c + n * .155f - along * .1f, .2f, .01f, guard, Quaternion.FromToRotation(Vector3.up, n));
                foreach (float k in new[] { -.3f, .3f })
                    Box("Wall unit bracket", a, c + along * k + Vector3.down * .3f - n * .02f, new Vector3(.04f, .04f, .34f), pipe, rot);
                SnowCap(a, c + Vector3.up * .29f, new Vector3(Mathf.Abs(n.z) > .5f ? .8f : .3f, .045f, Mathf.Abs(n.z) > .5f ? .3f : .8f));
                units++;
            }
            float between = 0;
            var row1 = heads.Where(h => h.size.x > h.size.z && h.center.y < 6.5f).OrderBy(h => h.center.x).ToList();
            var row2 = heads.Where(h => h.size.x > h.size.z && h.center.y > 6.5f).ToList();
            if (row1.Count > 0 && row2.Count > 0) between = (row1.Max(h => h.max.y) + row2.Min(h => h.min.y)) * .5f + .02f;
            if (between > 0)
            {
                foreach (var h in new[] { row1.First(), row1.Last() }.Distinct()) Unit(new Vector3(h.center.x, between, face + .17f), Vector3.forward);
                var sideRow = heads.Where(h => h.size.z > h.size.x && h.center.y < 6.5f).OrderBy(h => h.center.z).ToList();
                if (sideRow.Count > 1) Unit(new Vector3(side + .17f, between, sideRow[sideRow.Count / 2].center.z), Vector3.right);
            }
            foreach (var r in a.GetComponentsInChildren<Renderer>(true))
                if (Mathf.Max(r.bounds.size.x, r.bounds.size.y, r.bounds.size.z) < .9f) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            log.Append("facade trial A: ").Append(swapped).Append(" walls re-skinned, ").Append(windows).Append(" windows given heads and sills, 2 downpipes, ")
               .Append(units).Append(" wall units\n");
        }

        static Renderer[] Lod0(GameObject go)
        {
            var lod = go.GetComponentInChildren<LODGroup>();
            var all = go.GetComponentsInChildren<Renderer>();
            if (!lod) return all;
            var lods = lod.GetLODs();
            var later = new HashSet<Renderer>(lods.Skip(1).SelectMany(l => l.renderers).Where(r => r));
            return all.Where(r => !later.Contains(r)).ToArray();
        }

        // Read only (writes nothing into the project): size, parts and two thumbnails of each City Builder module.
        public static void InspectModules()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var dir = KitRoot + "/CityBuilderUrban/Prefabs/MainPrefabs";
            var paths = AssetDatabase.FindAssets("t:Prefab", new[] { dir }).Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => { var n = Path.GetFileNameWithoutExtension(p); return n.StartsWith("Build") || n.StartsWith("Roof") || n.StartsWith("Trim"); })
                .OrderBy(p => p).ToList();
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 1.3f; sun.transform.rotation = Quaternion.Euler(35, -30, 0);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.5f, .52f, .56f);
            var cam = new GameObject("Cam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.18f, .2f, .23f); cam.fieldOfView = 30;
            var rt = new RenderTexture(512, 512, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var tex = new Texture2D(512, 512, TextureFormat.RGB24, false);
            cam.targetTexture = rt;
            var thumbs = Path.Combine(OutDir, "modules");
            Directory.CreateDirectory(thumbs);
            var sb = new StringBuilder();
            foreach (var p in paths)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(p));
                var rs = Lod0(go);
                if (rs.Length == 0) { sb.Append(go.name).Append(": no renderers\n"); Object.DestroyImmediate(go); continue; }
                var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                int tris = rs.Select(r => r.GetComponent<MeshFilter>()).Where(f => f && f.sharedMesh).Sum(f => (int)f.sharedMesh.GetIndexCount(0) / 3);
                sb.Append(Path.GetFileNameWithoutExtension(p)).Append("  size ").Append(b.size.ToString("F2")).Append("  min ").Append(b.min.ToString("F2"))
                  .Append("  renderers ").Append(rs.Length).Append("  tris~").Append(tris).Append("  lod ").Append(go.GetComponentInChildren<LODGroup>() ? "y" : "n").Append('\n');
                foreach (var m in rs.SelectMany(r => r.sharedMaterials).Where(m => m).Distinct())
                    sb.Append("    ").Append(m.name).Append(" | ").Append(m.shader.name).Append('\n');
                foreach (Transform c in go.transform) sb.Append("    - ").Append(c.name).Append(' ').Append(c.localPosition.ToString("F2")).Append(' ').Append(c.localEulerAngles.ToString("F0")).Append('\n');
                foreach (var (tag, from) in new[] { ("minus z", new Vector3(-.45f, .3f, -1f)), ("plus z", new Vector3(.45f, .3f, 1f)) })
                {
                    float dist = b.extents.magnitude / Mathf.Sin(cam.fieldOfView * .5f * Mathf.Deg2Rad);
                    cam.transform.position = b.center + from.normalized * dist;
                    cam.transform.LookAt(b.center);
                    cam.nearClipPlane = .05f; cam.farClipPlane = dist * 3;
                    cam.Render(); cam.Render();
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, 512, 512), 0, 0); tex.Apply();
                    RenderTexture.active = null;
                    File.WriteAllBytes(Path.Combine(thumbs, Path.GetFileNameWithoutExtension(p) + " - " + tag + ".png"), tex.EncodeToPNG());
                }
                Object.DestroyImmediate(go);
            }
            rt.Release();
            File.WriteAllText(Path.Combine(OutDir, "modules.txt"), sb.ToString());
            Debug.Log("[Exterior] modules inspected: " + paths.Count);
        }

        // Read only: what the south row east of the lane is made of, renderer by renderer.
        public static void SurveyFacadeRow()
        {
            EditorSceneManager.OpenScene(PlayableDistrict, OpenSceneMode.Single);
            var area = new Bounds(); area.SetMinMax(new Vector3(19f, -2f, -34f), new Vector3(42f, 40f, -14.1f));
            Vector3 Env(string key, Vector3 fallback)
            {
                var s = System.Environment.GetEnvironmentVariable(key);
                if (string.IsNullOrEmpty(s)) return fallback;
                var f = s.Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                return new Vector3(f[0], f[1], f[2]);
            }
            area.SetMinMax(Env("SURVEY_MIN", area.min), Env("SURVEY_MAX", area.max));
            var sb = new StringBuilder();
            string Path4(Transform t)
            {
                var chain = new List<string>();
                for (var p = t; p != null; p = p.parent) chain.Insert(0, p.name);
                return string.Join(" / ", chain.Skip(1));
            }
            string B(Bounds b) => b.min.ToString("F2") + ".." + b.max.ToString("F2");
            var rs = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(r => r.bounds.Intersects(area)).OrderBy(r => Path4(r.transform)).ToList();
            sb.Append(rs.Count).Append(" renderers in ").Append(B(area)).Append('\n');
            foreach (var r in rs)
            {
                var mf = r.GetComponent<MeshFilter>();
                var mesh = mf ? mf.sharedMesh : null;
                sb.Append(r.enabled && r.gameObject.activeInHierarchy ? "" : "[off] ").Append(Path4(r.transform)).Append("  ").Append(B(r.bounds));
                if (mesh)
                {
                    sb.Append("  v").Append(mesh.vertexCount);
                    var uv = mesh.uv;
                    if (uv.Length > 0)
                    {
                        var u0 = uv.Aggregate(new Vector4(1e9f, 1e9f, -1e9f, -1e9f), (a, q) => new Vector4(Mathf.Min(a.x, q.x), Mathf.Min(a.y, q.y), Mathf.Max(a.z, q.x), Mathf.Max(a.w, q.y)));
                        sb.Append(" uv ").Append((u0.z - u0.x).ToString("F1")).Append('x').Append((u0.w - u0.y).ToString("F1"));
                    }
                    else sb.Append(" no-uv");
                    sb.Append(" mesh '").Append(mesh.name).Append('\'');
                }
                sb.Append(r.GetComponent<Collider>() ? " +col" : "").Append(r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.Off ? " noshadow" : "").Append('\n');
                foreach (var m in r.sharedMaterials)
                {
                    if (!m) { sb.Append("      (null)\n"); continue; }
                    var tex = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : (m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null);
                    sb.Append("      ").Append(m.name).Append(" | ").Append(m.shader.name);
                    if (tex) sb.Append(" | ").Append(tex.name).Append(' ').Append(m.HasProperty("_BaseMap") ? m.GetTextureScale("_BaseMap").ToString("F2") : "");
                    if (m.HasProperty("_BaseColor")) sb.Append(" | col ").Append(ColorUtility.ToHtmlStringRGB(m.GetColor("_BaseColor")));
                    sb.Append('\n');
                }
            }
            var cols = Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Where(c => c.bounds.Intersects(area)).ToList();
            sb.Append("\ncolliders: ").Append(cols.Count).Append('\n');
            foreach (var c in cols.OrderBy(c => Path4(c.transform))) sb.Append("  ").Append(Path4(c.transform)).Append("  ").Append(c.GetType().Name).Append("  ").Append(B(c.bounds)).Append('\n');
            Directory.CreateDirectory(OutDir);
            File.WriteAllText(Path.Combine(OutDir, "facade_row.txt"), sb.ToString());
            Debug.Log("[Exterior] facade row surveyed: " + rs.Count + " renderers");
        }
    }
}
