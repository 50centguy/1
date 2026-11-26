using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BorderRepair.RepairProps.EditorTools
{
    // Upper floors from City Builder modules cut into cells (a window column by a storey) and laid out again to any bay's
    // width and height, so a street of 7.2 m bays can take the kit's 21.2 m buildings.
    public static partial class ExteriorDistrictPass
    {
        // Read only: the parts of each upper-floor module and its -z face (renderers, window panes, their columns and
        // storeys), to cut it into cells.
        public static void AnalyzeModuleFaces()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sb = new StringBuilder();
            foreach (var style in new[] { "BuildEX_2x2", "BuildEX2_2x2", "BuildEX2_2x2Alt", "BuildEX5_2x2", "BuildEX5alt_2x2", "BuildEX6_2X2", "BuildEX7_2x2", "BuildEX8alt_2x2 (95)", "BuildEXAlt_2x2", "Build5_2x2", "Build4_2X2" })
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(KitRoot + "/CityBuilderUrban/Prefabs/MainPrefabs/" + style + ".prefab");
                if (prefab == null) { sb.Append(style).Append(": missing\n"); continue; }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var rs = Lod0(go);
                var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                sb.Append("== ").Append(style).Append("  bounds ").Append(b.min.ToString("F2")).Append("..").Append(b.max.ToString("F2")).Append('\n');
                foreach (var r in rs)
                {
                    var mf = r.GetComponent<MeshFilter>();
                    sb.Append("   ").Append(r.name).Append("  ").Append(r.bounds.min.ToString("F2")).Append("..").Append(r.bounds.max.ToString("F2"))
                      .Append("  mesh ").Append(mf && mf.sharedMesh ? mf.sharedMesh.name + " v" + mf.sharedMesh.vertexCount + " sub" + mf.sharedMesh.subMeshCount + (mf.sharedMesh.isReadable ? "" : " UNREADABLE") : "-")
                      .Append("  scale ").Append(r.transform.lossyScale.ToString("F2")).Append("  ").Append(string.Join(",", r.sharedMaterials.Select(m => m ? m.name : "null"))).Append('\n');
                }
                var panes = new List<Bounds>();
                foreach (var r in rs)
                {
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    var mesh = mf.sharedMesh;
                    var M = r.transform.localToWorldMatrix;
                    var vs = mesh.vertices;
                    for (int s = 0; s < mesh.subMeshCount; s++)
                    {
                        var mat = s < r.sharedMaterials.Length ? r.sharedMaterials[s] : null;
                        bool window = mat != null && (mat.shader.name.Contains("InteriorMapping") || mat.name.ToLower().Contains("window"));
                        if (!window) continue;
                        var tri = mesh.GetTriangles(s);
                        var parent = Enumerable.Range(0, tri.Length / 3).ToArray();
                        int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
                        var byPos = new Dictionary<Vector3Int, int>();
                        for (int k = 0; k < tri.Length; k++)
                        {
                            var p = M.MultiplyPoint3x4(vs[tri[k]]);
                            var key = new Vector3Int(Mathf.RoundToInt(p.x * 200), Mathf.RoundToInt(p.y * 200), Mathf.RoundToInt(p.z * 200));
                            if (byPos.TryGetValue(key, out var other)) parent[Find(k / 3)] = Find(other); else byPos[key] = k / 3;
                        }
                        var groups = new Dictionary<int, Bounds>();
                        for (int t = 0; t < tri.Length / 3; t++)
                        {
                            var bb = new Bounds(M.MultiplyPoint3x4(vs[tri[t * 3]]), Vector3.zero);
                            bb.Encapsulate(M.MultiplyPoint3x4(vs[tri[t * 3 + 1]])); bb.Encapsulate(M.MultiplyPoint3x4(vs[tri[t * 3 + 2]]));
                            int g = Find(t);
                            if (groups.TryGetValue(g, out var gb)) { gb.Encapsulate(bb); groups[g] = gb; } else groups[g] = bb;
                        }
                        panes.AddRange(groups.Values.Where(g => g.center.z < b.min.z + 1.5f && g.size.z < .5f));
                    }
                }
                sb.Append("   -z panes: ").Append(panes.Count);
                if (panes.Count > 0)
                {
                    sb.Append("  sizes ").Append(string.Join(" ", panes.Select(p => p.size.x.ToString("F2") + "x" + p.size.y.ToString("F2")).GroupBy(x => x).Select(g => g.Count() + "*" + g.Key)));
                    sb.Append("\n   columns x: ").Append(string.Join(" ", panes.OrderBy(p => p.min.x).Select(p => p.min.x.ToString("F2") + "/" + p.max.x.ToString("F2")).Distinct()));
                    sb.Append("\n   rows y: ").Append(string.Join(" ", panes.OrderBy(p => p.min.y).Select(p => p.min.y.ToString("F2") + "/" + p.max.y.ToString("F2")).Distinct()));
                    sb.Append("\n   pane z: ").Append(string.Join(" ", panes.Select(p => p.center.z.ToString("F2")).Distinct()));
                }
                sb.Append('\n');
                Object.DestroyImmediate(go);
            }
            Directory.CreateDirectory(OutDir);
            File.WriteAllText(Path.Combine(OutDir, "module_faces.txt"), sb.ToString());
            Debug.Log("[Exterior] module faces analysed");
        }

        // Read only: the parts of the named renderers above a height (PROBE_NAME, PROBE_Y), as connected pieces with their
        // bounds and which way they face, to see what a combined mesh holds there.
        public static void ProbeMeshAbove()
        {
            string name = System.Environment.GetEnvironmentVariable("PROBE_NAME") ?? "Street frontage";
            float above = float.Parse(System.Environment.GetEnvironmentVariable("PROBE_Y") ?? "5.25", System.Globalization.CultureInfo.InvariantCulture);
            var scene = EditorSceneManager.OpenScene(PlayableDistrict, OpenSceneMode.Single);
            var sb = new StringBuilder();
            foreach (var r in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MeshRenderer>(true)).Where(r => r.name == name))
            {
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var mesh = mf.sharedMesh; var M = r.transform.localToWorldMatrix; var vs = mesh.vertices;
                sb.Append("== ").Append(r.transform.parent ? r.transform.parent.name + " / " : "").Append(r.name).Append("  ").Append(r.bounds.min.ToString("F2")).Append("..").Append(r.bounds.max.ToString("F2")).Append('\n');
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    var tri = mesh.GetTriangles(s);
                    var keep = new List<int>();
                    for (int k = 0; k < tri.Length; k += 3)
                        if (Mathf.Max(M.MultiplyPoint3x4(vs[tri[k]]).y, M.MultiplyPoint3x4(vs[tri[k + 1]]).y, M.MultiplyPoint3x4(vs[tri[k + 2]]).y) > above) keep.Add(k);
                    var parent = Enumerable.Range(0, keep.Count).ToArray();
                    int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
                    var byPos = new Dictionary<Vector3Int, int>();
                    for (int q = 0; q < keep.Count; q++)
                        for (int e = 0; e < 3; e++)
                        {
                            var p = M.MultiplyPoint3x4(vs[tri[keep[q] + e]]);
                            var key = new Vector3Int(Mathf.RoundToInt(p.x * 100), Mathf.RoundToInt(p.y * 100), Mathf.RoundToInt(p.z * 100));
                            if (byPos.TryGetValue(key, out var o)) parent[Find(q)] = Find(o); else byPos[key] = q;
                        }
                    var groups = new Dictionary<int, (Bounds b, Vector3 n, int c)>();
                    for (int q = 0; q < keep.Count; q++)
                    {
                        Vector3 a = M.MultiplyPoint3x4(vs[tri[keep[q]]]), b = M.MultiplyPoint3x4(vs[tri[keep[q] + 1]]), c = M.MultiplyPoint3x4(vs[tri[keep[q] + 2]]);
                        var bb = new Bounds(a, Vector3.zero); bb.Encapsulate(b); bb.Encapsulate(c);
                        var n = Vector3.Cross(b - a, c - a);
                        int g = Find(q);
                        if (groups.TryGetValue(g, out var gb)) { gb.b.Encapsulate(bb); groups[g] = (gb.b, gb.n + n, gb.c + 1); } else groups[g] = (bb, n, 1);
                    }
                    var mat = s < r.sharedMaterials.Length && r.sharedMaterials[s] ? r.sharedMaterials[s].name : "?";
                    sb.Append("  sub ").Append(s).Append(' ').Append(mat).Append(": ").Append(keep.Count).Append(" tris above, ").Append(groups.Count).Append(" pieces\n");
                    foreach (var g in groups.Values.OrderBy(g => g.b.min.x).Take(60))
                        sb.Append("    ").Append(g.b.min.ToString("F2")).Append("..").Append(g.b.max.ToString("F2")).Append("  tris ").Append(g.c).Append("  area-normal ").Append(g.n.normalized.ToString("F2")).Append('\n');
                }
            }
            Directory.CreateDirectory(OutDir);
            File.WriteAllText(Path.Combine(OutDir, "probe.txt"), sb.ToString());
            Debug.Log("[Exterior] probe written");
        }
    }
}
