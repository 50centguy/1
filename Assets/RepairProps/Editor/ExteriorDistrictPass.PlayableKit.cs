using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BorderRepair.RepairProps.EditorTools
{
    // A trial of third-party kit pieces (Assets/ThirdParty: store assets licensed to the user and kept out of the public
    // repository) dressed onto the playable street. Everything it places is under one holder, so the trial can be switched
    // off or dropped whole; without the kit folder it does nothing.
    public static partial class ExteriorDistrictPass
    {
        const string KitRoot = "Assets/ThirdParty";

        // Read only: the street's walls and roofs (rays across and down the street against temporary colliders) and the
        // kit's prefabs (size, triangles, shaders), for placing the trial.
        public static void InspectKit()
        {
            var scene = EditorSceneManager.OpenScene(PlayableDistrict, OpenSceneMode.Single);
            var sb = new StringBuilder();
            var temp = new List<Collider>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!r.enabled || r.GetComponent<Collider>() != null) continue;
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var c = r.gameObject.AddComponent<MeshCollider>(); c.sharedMesh = mf.sharedMesh; temp.Add(c);
            }
            Physics.SyncTransforms();
            sb.Append("walls across the street (rays from z -11.7, at heights 3, 7, 12):\n");
            for (float x = -48; x <= 46; x += 2)
            {
                sb.Append("  x ").Append(x.ToString("F0")).Append(':');
                foreach (var dir in new[] { Vector3.forward, Vector3.back })
                    foreach (float y in new[] { 3f, 7f, 12f })
                    {
                        var o = new Vector3(x, y, -11.7f);
                        if (Physics.Raycast(o, dir, out var hit, 30f, ~0, QueryTriggerInteraction.Ignore))
                        {
                            var rr = hit.collider.GetComponent<Renderer>();
                            sb.Append(dir.z > 0 ? " N" : " S").Append(y.ToString("F0")).Append(" z ").Append(hit.point.z.ToString("F2")).Append(" n(").Append(hit.normal.x.ToString("F1")).Append(',').Append(hit.normal.z.ToString("F1"))
                              .Append(") top ").Append(rr != null ? rr.bounds.max.y.ToString("F1") : "?").Append(" [").Append(hit.collider.name).Append(']');
                        }
                        else sb.Append(dir.z > 0 ? " N" : " S").Append(y.ToString("F0")).Append(" -");
                    }
                sb.Append('\n');
            }
            sb.Append("roofs (ray down from 60 m at z -1, -3, -18, -20):\n");
            for (float x = -48; x <= 46; x += 4)
            {
                sb.Append("  x ").Append(x.ToString("F0")).Append(':');
                foreach (float z in new[] { -1f, -3f, -18f, -20f })
                    if (Physics.Raycast(new Vector3(x, 60, z), Vector3.down, out var hit, 70f, ~0, QueryTriggerInteraction.Ignore))
                        sb.Append(" z").Append(z.ToString("F0")).Append(" y ").Append(hit.point.y.ToString("F1")).Append(" [").Append(hit.collider.name).Append(']');
                    else sb.Append(" z").Append(z.ToString("F0")).Append(" -");
                sb.Append('\n');
            }
            foreach (var c in temp) Object.DestroyImmediate(c);

            sb.Append("kit prefabs:\n");
            foreach (var path in AssetDatabase.FindAssets("t:Prefab", new[] { KitRoot }).Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var rs = go.GetComponentsInChildren<Renderer>(true);
                var b = rs.Length > 0 ? rs[0].bounds : new Bounds();
                foreach (var r in rs) b.Encapsulate(r.bounds);
                int tris = go.GetComponentsInChildren<MeshFilter>(true).Where(m => m.sharedMesh != null).Sum(m => (int)m.sharedMesh.GetIndexCount(0) / 3);
                var shaders = rs.SelectMany(r => r.sharedMaterials).Select(m => m == null ? "MISSING" : (m.shader == null ? "noshader" : m.shader.name) + (m.shader != null && !m.shader.isSupported ? "(unsupported)" : "")).Distinct();
                var comps = go.GetComponentsInChildren<Component>(true).Where(c => c == null || !(c is Transform || c is MeshFilter || c is Renderer || c is Collider)).Select(c => c == null ? "MISSING SCRIPT" : c.GetType().Name).Distinct();
                sb.Append("  ").Append(path.Substring(KitRoot.Length + 1)).Append(" | size ").Append(b.size.ToString("F2")).Append(" centre ").Append(b.center.ToString("F2"))
                  .Append(" | tris ").Append(tris).Append(" | renderers ").Append(rs.Length).Append(" colliders ").Append(go.GetComponentsInChildren<Collider>(true).Length)
                  .Append(" | ").Append(string.Join(", ", shaders)).Append(" | ").Append(string.Join(", ", comps)).Append('\n');
                Object.DestroyImmediate(go);
            }
            Directory.CreateDirectory(OutDir);
            File.WriteAllText(Path.Combine(OutDir, "kit_inspect.txt"), sb.ToString());
            Debug.Log("[Exterior] kit inspected");
        }

        // ---- the trial ----

        // The trial on its own, onto the playable district as it was last built (replacing an earlier trial), without
        // rebuilding the rest of it.
        public static void ApplyKitTrial()
        {
            log = new StringBuilder();
            mats.Clear(); meshCount = 0;
            var scene = EditorSceneManager.OpenScene(PlayableDistrict, OpenSceneMode.Single);
            texDir = TexDir; matDir = PlayableDir + "/Materials"; meshDir = PlayableDir;
            try
            {
                var holder = scene.GetRootGameObjects().Select(g => g.transform).FirstOrDefault(t => t.name.StartsWith("District - moved to meet the clinic door"));
                if (holder == null) { Debug.LogError("[Exterior] no district holder in " + PlayableDistrict); return; }
                foreach (Transform old in holder.Cast<Transform>().Where(t => t.name.StartsWith("Kit trial")).ToList()) Object.DestroyImmediate(old.gameObject);
                foreach (var stale in AssetDatabase.FindAssets("Kit_snow t:Mesh", new[] { PlayableDir }).Select(AssetDatabase.GUIDToAssetPath)) AssetDatabase.DeleteAsset(stale);
                meshCount = 100000;   // its meshes apart from the build's numbering
                KitTrial(holder);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                AssetDatabase.SaveAssets();
            }
            finally { texDir = TexDir; matDir = MatDir; meshDir = MeshDir; }
            Directory.CreateDirectory(OutDir);
            File.WriteAllText(Path.Combine(OutDir, "kit_trial.txt"), log.ToString());
            Debug.Log("[Exterior] kit trial applied\n" + log);
        }

        // The kit dressed onto the street: utility pipes and boxes down the south lane, exterior stairs on two of the south
        // blocks' upper floors, condensers along the south roof edge, and works at the east end (crowd barriers, blocks,
        // cones). Each piece goes against a wall, on the ground or on a roof found by
        // rays, its box set off the surface (so a kit piece's own pivot does not matter); each gets snow on its upward faces.
        static void KitTrial(Transform holder)
        {
            if (!AssetDatabase.IsValidFolder(KitRoot)) { log.Append("kit trial: no ").Append(KitRoot).Append(", skipped\n"); return; }
            int converted = KitMaterials();
            // What the trial derives from the kit (snow sheets over its pieces) stays with the kit, out of the repository.
            var snow = SnowMaterial();   // the street's own, made before the switch
            string streetMats = matDir, streetMeshes = meshDir;
            matDir = meshDir = Generated();
            var root = new GameObject("Kit trial - third-party pieces (Assets/ThirdParty, kept out of the repository)").transform;
            root.SetParent(holder, true);
            var temp = new List<Collider>();
            foreach (var r in holder.GetComponentsInChildren<MeshRenderer>(false))
            {
                if (!r.enabled || r.GetComponent<Collider>() != null) continue;
                if (r.sharedMaterials.Any(m => m == null || m.renderQueue >= 2450)) continue;   // lamp cones, glass, haze
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || mf.sharedMesh.vertexCount < 3) continue;
                var c = r.gameObject.AddComponent<MeshCollider>(); c.sharedMesh = mf.sharedMesh; temp.Add(c);
            }
            Physics.SyncTransforms();
            var tempSet = new HashSet<Collider>(temp);
            var pieces = new List<GameObject>();
            int missed = 0;
            void Keep(GameObject g) { if (g != null) pieces.Add(g); else missed++; }
            // The ground the player walks on (the street's own colliders, not the temporary ones).
            float Floor(float x, float z)
            {
                foreach (var h in Physics.RaycastAll(new Vector3(x, 2.9f, z), Vector3.down, 4f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
                    if (!tempSet.Contains(h.collider)) return h.point.y;
                return Ground(x, z);
            }
            float Roof(float x, float z) => Physics.Raycast(new Vector3(x, 40, z), Vector3.down, out var h, 45f, ~0, QueryTriggerInteraction.Ignore) ? h.point.y : float.NaN;
            bool Wall(Vector3 from, Vector3 dir, out Vector3 point, out Vector3 normal)
            {
                point = normal = Vector3.zero;
                if (!Physics.Raycast(from, dir, out var h, 30f, ~0, QueryTriggerInteraction.Ignore) || Vector3.Dot(h.normal, -dir) < .9f) return false;
                point = h.point; normal = -dir; return true;
            }
            try
            {
                // The south lane (x 13..19, to the alley at z -32): pipe runs along both walls, boxes at their feet, the
                // odds and ends of a back lane where it meets the alley.
                var lane = new GameObject("South lane - pipe runs, boxes").transform; lane.SetParent(root, true);
                if (Wall(new Vector3(16, 3.6f, -21), Vector3.left, out var lw, out var ln))
                {
                    Keep(OnWall(lane, "SubwayStation/Art/Prefabs/SM_Tunnel_Pipe_Bundle_01", Along(lw, -18.6f), ln, 3.5f));
                    Keep(OnWall(lane, "SubwayStation/Art/Prefabs/SM_Tunnel_Pipe_Bundle_03", Along(lw, -23.7f), ln, 3.5f));
                    Keep(OnWall(lane, "SubwayStation/Art/Prefabs/SM_Tunnel_Pipe_Bundle_Small_01", Along(lw, -18.6f), ln, 2.75f));
                    Keep(OnWall(lane, "SubwayStation/Art/Prefabs/SM_Tunnel_Pipe_Bundle_Small_03", Along(lw, -23.7f), ln, 2.75f));
                    Keep(OnWall(lane, "SubwayStation/Art/Prefabs/SM_Tunnel_Electric_Box", Along(lw, -21.2f), ln, Floor(lw.x + .6f, -21.2f)));
                }
                else log.Append("kit trial: no west lane wall\n");
                if (Wall(new Vector3(16, 3.6f, -22), Vector3.right, out var ew, out var en))
                {
                    Keep(OnWall(lane, "SubwayStation/Art/Prefabs/SM_Tunnel_Pipe_Bundle_02", Along(ew, -20.1f), en, 3.1f));
                    Keep(OnWall(lane, "SubwayStation/Art/Prefabs/SM_Tunnel_Pipe_Bundle_02", Along(ew, -25.2f), en, 3.1f));
                    Keep(OnWall(lane, "SubwayStation/Art/Prefabs/SM_Tunnel_Electric_Box_02", Along(ew, -18.4f), en, 1.75f));
                }
                else log.Append("kit trial: no east lane wall\n");
                Keep(OnGround(lane, "SubwayStation/Art/Prefabs/SM_Toolbox_02", 14.1f, -29.4f, 23, Floor));
                Keep(OnGround(lane, "SubwayStation/Art/Prefabs/SM_Plank", 17.7f, -27.2f, 84, Floor));
                Keep(OnGround(lane, "SubwayStation/Art/Prefabs/SM_Debris_Can_Pile_01", 13.8f, -26.4f, 0, Floor));

                // Exterior stairs on the south blocks' upper floors (the shopfronts stop at 5.2 m).
                var stairs = new GameObject("South blocks - exterior stairs").transform; stairs.SetParent(root, true);
                foreach (float x in new[] { -9.2f, 25.6f })
                    if (Wall(new Vector3(x, 7.5f, -11.7f), Vector3.back, out var sw, out var sn)) Keep(OnWall(stairs, "CityBuilderUrban/Prefabs/MainPrefabs/FireEscape", sw, sn, 5.0f));
                    else log.Append("kit trial: no south wall at x ").Append(x).Append('\n');

                // Condensers along the south roofs' street edge, where they show from the far pavement.
                var roofs = new GameObject("South roofs - condensers").transform; roofs.SetParent(root, true);
                var units = new[] { ("RoofAirConSmall1", -15.4f), ("RoofAirConSmall2", -12.9f), ("RoofAirConSmall1", -2.8f), ("RoofAirConSmall2", 6.9f), ("RoofAirConTall", 22.4f), ("RoofAirConSmall1", 29.8f) };
                foreach (var (kind, x) in units)
                {
                    float y = Roof(x, -16.2f);
                    if (float.IsNaN(y) || y < 8) { log.Append("kit trial: no roof at x ").Append(x).Append('\n'); missed++; continue; }
                    Keep(OnGround(roofs, "CityBuilderUrban/Prefabs/MainPrefabs/" + kind, x, -16.4f, kind == "RoofAirConTall" ? 90 : 0, (_, __) => y));
                }

                // Works at the east end: a stretch of pavement fenced off, blocks and cones (the scaffolding that stood against
                // the east block went: it read as a stray piece).
                var works = new GameObject("East end - works").transform; works.SetParent(root, true);
                foreach (float x in new[] { 25.9f, 27.9f, 29.9f, 31.9f })
                    Keep(OnGround(works, "CityBuilderUrban/Prefabs/MainPrefabs/MetalRail", x, -7.75f, 0, Floor));
                Keep(OnGround(works, "CityBuilderUrban/Prefabs/MainPrefabs/RoadBlockMidcement1", 24.55f, -6.1f, 90, Floor));
                Keep(OnGround(works, "CityBuilderUrban/Prefabs/MainPrefabs/RoadBlockMidcement2", 24.55f, -4.55f, 90, Floor));
                Keep(OnGround(works, "CityBuilderUrban/Prefabs/MainPrefabs/RoadCone1", 33.6f, -7.6f, 0, Floor));
                Keep(OnGround(works, "CityBuilderUrban/Prefabs/MainPrefabs/RoadCone1", 34.1f, -6.3f, 31, Floor));
                Keep(OnGround(works, "CityBuilderUrban/Prefabs/MainPrefabs/RoadPole", 24.6f, -7.9f, 0, Floor));
                Keep(OnGround(works, "SubwayStation/Art/Prefabs/SM_Toolbox_01", 29.3f, -6.6f, 28, Floor));
                Keep(OnGround(works, "SubwayStation/Art/Prefabs/SM_Plank", 32.2f, -5.9f, 12, Floor));

                // Bins by two north doors.
                var bins = new GameObject("North pavement - bins").transform; bins.SetParent(root, true);
                Keep(OnGround(bins, "CityBuilderUrban/Prefabs/MainPrefabs/TrashCan2", -13.6f, -4.35f, 0, Floor));
                Keep(OnGround(bins, "CityBuilderUrban/Prefabs/MainPrefabs/TrashCan3", 11.6f, -4.35f, 0, Floor));
            }
            finally { foreach (var c in temp) if (c != null) Object.DestroyImmediate(c); }
            Physics.SyncTransforms();

            // Snow on what faces up; static like the rest of the district; small pieces cast no shadow (as trimmed above).
            int capped = 0, unreadable = 0;
            foreach (var p in pieces)
            {
                var r = KitSnow(p, snow, ref unreadable);
                if (r != null) capped++;
                foreach (var t in p.GetComponentsInChildren<Transform>(true))
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
                var b = KitBounds(p);
                if (Mathf.Max(b.size.x, b.size.y, b.size.z) < .9f)
                    foreach (var rr in p.GetComponentsInChildren<Renderer>(true)) rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            int tris = pieces.Sum(p => p.GetComponentsInChildren<MeshFilter>(true).Where(m => m.sharedMesh != null).Sum(m => (int)m.sharedMesh.GetIndexCount(0) / 3));
            log.Append("kit trial: ").Append(pieces.Count).Append(" pieces (").Append(missed).Append(" not placed), ").Append(capped).Append(" snowed (")
               .Append(unreadable).Append(" meshes unreadable), ").Append(tris).Append(" triangles all LODs, ").Append(converted).Append(" materials converted to URP Lit\n");
            matDir = streetMats; meshDir = streetMeshes;
        }

        static Vector3 Along(Vector3 wallPoint, float z) => new Vector3(wallPoint.x, wallPoint.y, z);

        static GameObject Spawn(string rel, Transform parent)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(KitRoot + "/" + rel + ".prefab");
            if (prefab == null) { log.Append("kit trial: missing ").Append(rel).Append('\n'); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.name = Path.GetFileName(rel) + " (kit)";
            return go;
        }

        static Bounds KitBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>(true);
            var b = rs.Length > 0 ? rs[0].bounds : new Bounds(go.transform.position, Vector3.zero);
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        // Against a wall: the piece's thinner horizontal side along the wall's normal (the street-facing side out, unless
        // flipped), its box `gap` off the wall, centred on the wall point, its foot at `bottom`.
        static GameObject OnWall(Transform parent, string rel, Vector3 wallPoint, Vector3 normal, float bottom, bool flip = false, float gap = .04f)
        {
            var go = Spawn(rel, parent);
            if (go == null) return null;
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var b0 = KitBounds(go);
            var n = new Vector3(normal.x, 0, normal.z).normalized;
            var rot = Quaternion.LookRotation(n);
            if (b0.size.x < b0.size.z) rot *= Quaternion.Euler(0, -90, 0);
            if (flip) rot = Quaternion.AngleAxis(180, Vector3.up) * rot;
            go.transform.rotation = rot;
            var b = KitBounds(go);
            float back = float.MaxValue;
            for (int i = 0; i < 8; i++)
            {
                var c = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                back = Mathf.Min(back, Vector3.Dot(c - wallPoint, n));
            }
            var tangent = Vector3.Cross(Vector3.up, n);
            var move = n * (gap - back) + tangent * Vector3.Dot(wallPoint - b.center, tangent) + Vector3.up * (bottom - b.min.y);
            go.transform.position = move;
            return go;
        }

        // On a surface: centred at (x, z), turned `yaw`, its foot on what `floor` gives there.
        static GameObject OnGround(Transform parent, string rel, float x, float z, float yaw, System.Func<float, float, float> floor)
        {
            var go = Spawn(rel, parent);
            if (go == null) return null;
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0, yaw, 0));
            var b = KitBounds(go);
            float y = floor(x, z);
            go.transform.position = new Vector3(x - b.center.x, y - b.min.y - .01f, z - b.center.z);
            return go;
        }

        // A sheet of snow 2 cm over the piece's upward faces (its nearest detail only), in the street's snow material.
        static GameObject KitSnow(GameObject piece, Material snow, ref int unreadable)
        {
            var lodGroup = piece.GetComponentInChildren<LODGroup>(true);
            var near = lodGroup != null && lodGroup.GetLODs().Length > 0 ? new HashSet<Renderer>(lodGroup.GetLODs()[0].renderers.Where(r => r != null)) : null;
            var v = new List<Vector3>(); var t = new List<int>();
            foreach (var mf in piece.GetComponentsInChildren<MeshFilter>(true))
            {
                var r = mf.GetComponent<MeshRenderer>();
                if (r == null || mf.sharedMesh == null || (near != null && lodGroup.GetLODs().Any(l => l.renderers.Contains(r)) && !near.Contains(r))) continue;
                if (r.sharedMaterials.Any(m => m != null && m.renderQueue >= 2450)) continue;   // cut-out grilles, glass
                Vector3[] mv; int[] mt;
                try { mv = mf.sharedMesh.vertices; mt = mf.sharedMesh.triangles; }
                catch { unreadable++; continue; }
                if (mv.Length == 0) { unreadable++; continue; }
                var m = mf.transform.localToWorldMatrix;
                for (int k = 0; k + 2 < mt.Length; k += 3)
                {
                    Vector3 a = m.MultiplyPoint3x4(mv[mt[k]]), b = m.MultiplyPoint3x4(mv[mt[k + 1]]), c = m.MultiplyPoint3x4(mv[mt[k + 2]]);
                    var nrm = Vector3.Cross(b - a, c - a);
                    float len = nrm.magnitude;
                    if (len < 2e-4f || nrm.y < .82f * len) continue;
                    int i0 = v.Count;
                    var lift = Vector3.up * .02f;
                    v.Add(a + lift); v.Add(b + lift); v.Add(c + lift);
                    t.Add(i0); t.Add(i0 + 1); t.Add(i0 + 2);
                }
            }
            if (t.Count == 0) return null;
            var uv = v.Select(p => new Vector2(p.x, p.z)).ToList();
            var go = MeshObj("Snow on " + piece.name, piece.transform, SaveMesh("Kit snow", v, t, uv), snow, Vector3.zero, Quaternion.identity, false);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            go.transform.localScale = new Vector3(1 / Mathf.Max(1e-4f, piece.transform.lossyScale.x), 1 / Mathf.Max(1e-4f, piece.transform.lossyScale.y), 1 / Mathf.Max(1e-4f, piece.transform.lossyScale.z));
            return go;
        }

        // The kit's materials in this project's pipeline: HDRP Lit (shows as the error shader here) and the built-in legacy
        // shaders become URP Lit with their colour, normal, mask (metal, occlusion, smoothness) and emission maps.
        static int KitMaterials(string folder = KitRoot, bool anyNonUrp = false)
        {
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            int n = 0;
            foreach (var path in AssetDatabase.FindAssets("t:Material", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null || m.shader == null) continue;
                bool broken = !m.shader.isSupported || m.shader.name == "Hidden/InternalErrorShader";
                bool legacy = m.shader.name.StartsWith("Legacy Shaders/") || m.shader.name == "Standard";
                // anyNonUrp: a kit made for the built-in pipeline (its own surface shaders compile here but draw nothing right)
                bool foreign = anyNonUrp && !m.shader.name.StartsWith("Universal Render Pipeline/") && !m.shader.name.StartsWith("Shader Graphs/");
                if (!broken && !legacy && !foreign) continue;
                var so = new SerializedObject(m);
                var tex = new Dictionary<string, Texture>(); var col = new Dictionary<string, Color>(); var num = new Dictionary<string, float>();
                foreach (SerializedProperty e in so.FindProperty("m_SavedProperties.m_TexEnvs")) tex[e.FindPropertyRelative("first").stringValue] = e.FindPropertyRelative("second.m_Texture").objectReferenceValue as Texture;
                foreach (SerializedProperty e in so.FindProperty("m_SavedProperties.m_Colors")) col[e.FindPropertyRelative("first").stringValue] = e.FindPropertyRelative("second").colorValue;
                foreach (SerializedProperty e in so.FindProperty("m_SavedProperties.m_Floats")) num[e.FindPropertyRelative("first").stringValue] = e.FindPropertyRelative("second").floatValue;
                Texture T(params string[] names) { foreach (var k in names) if (tex.TryGetValue(k, out var x) && x != null) return x; return null; }
                Color C(Color d, params string[] names) { foreach (var k in names) if (col.TryGetValue(k, out var x)) return x; return d; }
                float F(float d, params string[] names) { foreach (var k in names) if (num.TryGetValue(k, out var x)) return x; return d; }
                var baseMap = T("_BaseColorMap", "_MainTex", "_BaseMap");
                var normal = T("_NormalMap", "_BumpMap");
                var mask = T("_MaskMap");
                var glowMap = T("_EmissiveColorMap", "_EmissionMap");
                var glow = C(Color.black, "_EmissiveColor", "_EmissionColor");
                bool cutout = F(0, "_AlphaCutoffEnable") > .5f, transparent = F(0, "_SurfaceType") > .5f;
                float cut = F(.5f, "_AlphaCutoff", "_Cutoff");
                m.shader = lit;
                m.shaderKeywords = new string[0];
                if (baseMap != null) m.SetTexture("_BaseMap", baseMap);
                m.SetColor("_BaseColor", C(Color.white, "_BaseColor", "_Color"));
                if (normal != null) { m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", F(1, "_NormalScale", "_BumpScale")); m.EnableKeyword("_NORMALMAP"); }
                if (mask != null)
                {
                    m.SetTexture("_MetallicGlossMap", mask); m.EnableKeyword("_METALLICSPECGLOSSMAP"); m.SetFloat("_Smoothness", 1);
                    m.SetTexture("_OcclusionMap", mask); m.EnableKeyword("_OCCLUSIONMAP");
                }
                else { m.SetFloat("_Metallic", F(0, "_Metallic")); m.SetFloat("_Smoothness", Mathf.Clamp01(F(.35f, "_Smoothness", "_Glossiness", "_Shininess"))); }
                if (glowMap != null || glow.maxColorComponent > .01f)
                {
                    if (glowMap != null) m.SetTexture("_EmissionMap", glowMap);
                    m.SetColor("_EmissionColor", glowMap != null && glow.maxColorComponent < .01f ? Color.white : glow);
                    m.EnableKeyword("_EMISSION"); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                }
                if (transparent) Surface(m, Mode.Transparent);
                else if (cutout) { m.SetFloat("_Cutoff", cut); Surface(m, Mode.Cutout); }
                else m.renderQueue = -1;
                EditorUtility.SetDirty(m);
                n++;
            }
            AssetDatabase.SaveAssets();
            return n;
        }
    }
}
