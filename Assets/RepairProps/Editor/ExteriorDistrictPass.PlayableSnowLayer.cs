using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace BorderRepair.RepairProps.EditorTools
{
    // The street's snow as geometry (Berth04Snow's layer, Berth04SnowLayer.cs): what it lies on is listed here, every
    // ground surface the Surface shader snows at street level (pavements and steps, road and quay, the packed-snow relief;
    // not roofs or decks above it) as its mesh and where it stands, since at run time the district is static-batched and
    // the meshes cannot be read back through their renderers. The layer's material is the pavement's snow with the layer
    // variant on and the three kinds' cover and wet ground, so the layer shades as the ground under it would.
    public static partial class ExteriorDistrictPass
    {
        const float SnowLayerDepth = .09f, SnowGroundTop = 1.9f;

        static void SnowGround(Transform holder)
        {
            var go = new GameObject("Snow ground (generated) - what the street's snow layer lies on");
            go.transform.SetParent(holder, true);
            var list = go.AddComponent<Berth04SnowGround>();
            var meshes = new List<Mesh>(); var toWorld = new List<Matrix4x4>(); var kinds = new List<int>();
            var byKind = new Dictionary<int, Material>();
            var replaced = new List<Renderer>();
            var area = new Bounds(); bool any = false;
            foreach (var r in holder.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                var m = r.sharedMaterial;
                if (m == null || m.shader == null || m.shader.name != "BorderRepair/Exterior/Surface" || !m.HasProperty("_Kind")) continue;
                int k = Mathf.RoundToInt(m.GetFloat("_Kind"));
                if (k != 1 && k != 2 && k != 4) continue;
                var b = r.bounds;
                if (b.max.y > SnowGroundTop) continue;
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                meshes.Add(mf.sharedMesh); toWorld.Add(r.transform.localToWorldMatrix); kinds.Add(k);
                if (k == 4) replaced.Add(r);
                if (!byKind.ContainsKey(k)) byKind[k] = m;
                if (!any) { area = b; any = true; } else area.Encapsulate(b);
            }
            list.meshes = meshes.ToArray(); list.toWorld = toWorld.ToArray(); list.kinds = kinds.ToArray();
            list.replaced = replaced.ToArray();
            // What the snow is kept off: covers and drains (warm from below, round), their meltwater, the shop's door mat
            // and the stair nose (swept).
            var bare = new List<Vector4>();
            foreach (var r in holder.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                bool round = r.name.StartsWith("Manhole cover") || r.name.StartsWith("Drain grate") || r.name.StartsWith("Meltwater");
                if (!round && r.name != "Door mat" && !r.name.StartsWith("Hazard paint - stairhead nose")) continue;
                var b = r.bounds;
                if (b.max.y > SnowGroundTop || !area.Intersects(b)) continue;
                bare.Add(new Vector4(b.center.x, b.center.z, (round ? -1 : 1) * (b.extents.x + .04f), b.extents.z + .04f));
            }
            list.bare = bare.ToArray();
            list.area = Rect.MinMaxRect(area.min.x, area.min.z, area.max.x, area.max.z);
            if (!byKind.TryGetValue(1, out var pave)) { log.Append("snow ground: no pavement material, no layer\n"); return; }
            Material Of(int k) => byKind.TryGetValue(k, out var m) ? m : pave;
            var layer = new Material(pave) { name = "Snow layer" };
            layer.EnableKeyword("_SNOW_LAYER");
            layer.SetVector("_LayerCover", new Vector4(Of(1).GetFloat("_Cover"), Of(2).GetFloat("_Cover"), Of(4).GetFloat("_Cover"), SnowLayerDepth));
            layer.SetColor("_LayerGround1", Of(1).GetColor("_GroundColor"));
            layer.SetColor("_LayerGround2", Of(2).GetColor("_GroundColor"));
            layer.SetColor("_LayerGround4", Of(4).GetColor("_GroundColor"));
            layer.SetFloat("_LayerStep", 1);
            // Before the ground it covers, so the ground's own (dearer) shading is not drawn underneath first.
            layer.renderQueue = (int)RenderQueue.Geometry - 10;
            list.layer = Save("Snow layer", layer);
            list.layer.name = "Snow layer";
            log.Append("snow ground: ").Append(meshes.Count).Append(" surfaces (").Append(replaced.Count).Append(" relief), ").Append(bare.Count).Append(" kept clear, over x ").Append(area.min.x.ToString("F1")).Append("..").Append(area.max.x.ToString("F1"))
               .Append(", z ").Append(area.min.z.ToString("F1")).Append("..").Append(area.max.z.ToString("F1")).Append('\n');
        }

        // The snow ground of the playable district (Surface kinds 1, 2, 4): material, mesh, upward faces.
        public static void InspectSnowGround()
        {
            EditorSceneManager.OpenScene(PlayableDistrict, OpenSceneMode.Single);
            var sb = new System.Text.StringBuilder();
            var mats = new HashSet<Material>();
            float total = 0; int totalTris = 0;
            foreach (var root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var m = r.sharedMaterial;
                    if (m == null || m.shader == null || m.shader.name != "BorderRepair/Exterior/Surface" || !m.HasProperty("_Kind")) continue;
                    float k = m.GetFloat("_Kind");
                    if (!(k > .5f && k < 2.5f || k > 3.5f && k < 4.5f)) continue;
                    var mf = r.GetComponent<MeshFilter>();
                    var mesh = mf != null ? mf.sharedMesh : null;
                    mats.Add(m);
                    sb.Append(HierPath(r.transform)).Append(" | ").Append(m.name).Append(" k").Append(k)
                      .Append(" | ").Append(r.bounds.min.ToString("F2")).Append(r.bounds.max.ToString("F2"))
                      .Append(r.gameObject.activeInHierarchy ? "" : " INACTIVE").Append(r.enabled ? "" : " DISABLED")
                      .Append(" static ").Append(GameObjectUtility.GetStaticEditorFlags(r.gameObject));
                    if (mesh == null) { sb.Append(" no mesh\n"); continue; }
                    var v = mesh.vertices; var tri = mesh.triangles; var col = mesh.colors32;
                    var l2w = r.transform.localToWorldMatrix;
                    float area = 0; int up = 0;
                    for (int i = 0; i < tri.Length; i += 3)
                    {
                        Vector3 a = l2w.MultiplyPoint3x4(v[tri[i]]), b = l2w.MultiplyPoint3x4(v[tri[i + 1]]), c = l2w.MultiplyPoint3x4(v[tri[i + 2]]);
                        var n = Vector3.Cross(b - a, c - a);
                        float ar = n.magnitude * .5f;
                        if (ar < 1e-6f) continue;
                        if (Mathf.Abs(n.y) / (2 * ar) > .7f) { up++; area += ar; }
                    }
                    total += area; totalTris += up;
                    sb.Append(" | mesh ").Append(mesh.name).Append(" @").Append(AssetDatabase.GetAssetPath(mesh)).Append(" readable ").Append(mesh.isReadable)
                      .Append(" v").Append(v.Length).Append(" t").Append(tri.Length / 3).Append(" colors ").Append(col.Length)
                      .Append(" up ").Append(up).Append(" area ").Append(area.ToString("F1")).Append('\n');
                }
            sb.Append("total upward area ").Append(total.ToString("F1")).Append(" tris ").Append(totalTris).Append('\n');
            foreach (var m in mats)
            {
                sb.Append("mat ").Append(m.name).Append(" @").Append(AssetDatabase.GetAssetPath(m)).Append(" k").Append(m.GetFloat("_Kind"));
                foreach (var p in new[] { "_Cover", "_SnowScale", "_SnowDetail", "_ThinScale", "_GroundScale", "_Smoothness", "_Specular", "_WetSmoothness", "_Scale" })
                    sb.Append(' ').Append(p).Append('=').Append(m.GetFloat(p).ToString("F3"));
                foreach (var p in new[] { "_SnowColor", "_GroundColor", "_BaseColor" }) sb.Append(' ').Append(p).Append('=').Append(m.GetColor(p));
                foreach (var p in new[] { "_SnowMap", "_SnowNormal", "_ThinMap", "_GroundMap", "_GroundNormal", "_BaseMap" })
                    sb.Append(' ').Append(p).Append('=').Append(m.GetTexture(p) != null ? m.GetTexture(p).name : "-");
                sb.Append('\n');
            }
            sb.Append("static batching (standalone): ").Append(PlayerSettingsStaticBatching()).Append('\n');
            sb.Append("flat things lying on the ground:\n");
            foreach (var root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    var b = r.bounds;
                    if (b.size.y > .12f || b.min.y < 1.0f || b.max.y > 1.5f || Mathf.Max(b.size.x, b.size.z) > 3f || Mathf.Max(b.size.x, b.size.z) < .15f) continue;
                    if (b.center.x < -51 || b.center.x > 49 || b.center.z < -33 || b.center.z > 6) continue;
                    var m = r.sharedMaterial;
                    sb.Append("  ").Append(HierPath(r.transform)).Append(" | ").Append(m != null ? m.name + " / " + m.shader.name : "-")
                      .Append(" | ").Append(b.min.ToString("F2")).Append(b.max.ToString("F2")).Append(r.gameObject.activeInHierarchy && r.enabled ? "" : " (off)").Append('\n');
                }
            Directory.CreateDirectory(OutDir);
            File.WriteAllText(Path.Combine(OutDir, "snow_ground.txt"), sb.ToString());
            Debug.Log("[Exterior] snow ground listed");
        }

        static string PlayerSettingsStaticBatching()
        {
            var m = typeof(PlayerSettings).GetMethod("GetBatchingForPlatform", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            if (m == null) return "?";
            var args = new object[] { BuildTarget.StandaloneWindows64, 0, 0 };
            m.Invoke(null, args);
            return "static " + args[1] + " dynamic " + args[2];
        }
    }
}
