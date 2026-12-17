using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace BorderRepair.RepairTraces.Editor
{
    /// <summary>只读探查：导出接收器每个零件的位置、尺寸、材质和 UV 范围（给摆印章用）。不改任何资源。</summary>
    public static class RepairTracesProbe
    {
        /// <summary>只读：打开修理台测试场景，从接收器背后往里打射线，列出每个点上一层层都是什么零件。</summary>
        public static void ProbeLayers()
        {
            var sb = new StringBuilder();
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/RepairTraces/Scenes/RepairTraces_Bench_Receiver.unity");
            Physics.SyncTransforms();
            Transform root = null;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)) if (t.name.StartsWith("Receiver ")) root = t;
            var pts = new[] { new Vector2(-0.030f, 0.104f), new Vector2(0.012f, 0.150f), new Vector2(0.030f, 0.152f), new Vector2(0.024f, 0.122f),
                              new Vector2(0.0f, 0.132f), new Vector2(-0.022f, 0.158f), new Vector2(0.012f, 0.074f), new Vector2(0.0f, 0.125f), new Vector2(0.02f, 0.14f) };
            foreach (var p in pts)
            {
                Vector3 from = root.TransformPoint(new Vector3(p.x, p.y, -0.06f));
                Vector3 dir = root.TransformDirection(Vector3.forward);
                var hits = Physics.RaycastAll(from, dir, 0.12f);
                System.Array.Sort(hits, (x, y) => x.distance.CompareTo(y.distance));
                sb.Append($"({p.x:0.000},{p.y:0.000}): ");
                foreach (var h in hits)
                {
                    var lp = root.InverseTransformPoint(h.point);
                    sb.Append($"{h.collider.name}@z{lp.z:0.0000} ");
                }
                sb.AppendLine();
            }
            // 后盖内侧：只对后盖的碰撞体，从里往外打（看到的是朝 +Z 的内表面）
            Collider coverCol = null;
            foreach (var c in root.GetComponentsInChildren<Collider>(true)) if (c.name == "RX_RearCover") coverCol = c;
            for (float yy = 0.06f; yy <= 0.175f; yy += 0.01f)
            {
                sb.Append($"cover inner y{yy:0.000}: ");
                for (float xx = -0.05f; xx <= 0.051f; xx += 0.01f)
                {
                    var ray = new Ray(root.TransformPoint(new Vector3(xx, yy, 0.0f)), root.TransformDirection(Vector3.back));
                    sb.Append(coverCol != null && coverCol.Raycast(ray, out var h, 0.05f) ? $"{root.InverseTransformPoint(h.point).z:0.0000} " : "  --   ");
                }
                sb.AppendLine();
            }
            // 主板上凸起的元件：0.5mm 网格打射线，高于板面的点连成块，输出每块的范围
            int nx = 180, ny = 180; float x0 = -0.045f, y0 = 0.095f, step = 0.0005f;
            var high = new float[nx * ny];
            for (int j = 0; j < ny; j++)
            for (int i = 0; i < nx; i++)
            {
                Vector3 from = root.TransformPoint(new Vector3(x0 + i * step, y0 + j * step, -0.0123f));
                if (Physics.Raycast(from, root.TransformDirection(Vector3.forward), out var h, 0.01f) && h.collider.name == "RX_Mainboard")
                    high[j * nx + i] = -root.InverseTransformPoint(h.point).z;
            }
            var seen = new bool[nx * ny];
            for (int k = 0; k < high.Length; k++)
            {
                if (seen[k] || high[k] < 0.0070f) continue;
                var stack = new System.Collections.Generic.Stack<int>(); stack.Push(k); seen[k] = true;
                int minI = 9999, maxI = -1, minJ = 9999, maxJ = -1, cnt = 0; float top = 0;
                while (stack.Count > 0)
                {
                    int c = stack.Pop(); int ci = c % nx, cj = c / nx; cnt++; top = Mathf.Max(top, high[c]);
                    minI = Mathf.Min(minI, ci); maxI = Mathf.Max(maxI, ci); minJ = Mathf.Min(minJ, cj); maxJ = Mathf.Max(maxJ, cj);
                    foreach (int d in new[] { c - 1, c + 1, c - nx, c + nx })
                        if (d >= 0 && d < high.Length && !seen[d] && high[d] >= 0.0070f && Mathf.Abs(d % nx - ci) <= 1) { seen[d] = true; stack.Push(d); }
                }
                if (cnt < 12) continue;
                sb.AppendLine($"component x[{x0 + minI * step:0.0000},{x0 + maxI * step:0.0000}] y[{y0 + minJ * step:0.0000},{y0 + maxJ * step:0.0000}] top z=-{top:0.0000} cells {cnt}");
            }
            File.WriteAllText("D:/uetounity/Validation/RepairTraces/layers_probe.txt", sb.ToString(), new UTF8Encoding(false));
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        public static void DumpReceiver()
        {
            var sb = new StringBuilder();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/RepairProps/Prefabs/Receiver.prefab");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            sb.AppendLine($"root scale {go.transform.localScale}");
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mf = r.GetComponent<MeshFilter>();
                var mesh = mf ? mf.sharedMesh : null;
                var b = r.bounds;
                string mats = string.Join("+", System.Array.ConvertAll(r.sharedMaterials, m => m ? m.name : "null"));
                string uv = "";
                if (mesh != null)
                {
                    var copy = Object.Instantiate(mesh);
                    var uvs = copy.uv;
                    if (uvs.Length > 0)
                    {
                        Vector2 lo = uvs[0], hi = uvs[0];
                        foreach (var u in uvs) { lo = Vector2.Min(lo, u); hi = Vector2.Max(hi, u); }
                        uv = $"uv[{lo.x:0.000},{lo.y:0.000}..{hi.x:0.000},{hi.y:0.000}] v{uvs.Length} sub{copy.subMeshCount} readableCopy={copy.isReadable}";
                    }
                    Object.DestroyImmediate(copy);
                }
                sb.AppendLine($"{Path(r.transform, go.transform)} | active={r.gameObject.activeInHierarchy} | c({b.center.x:0.000},{b.center.y:0.000},{b.center.z:0.000}) s({b.size.x:0.000},{b.size.y:0.000},{b.size.z:0.000}) | {mats} | {uv}");
            }
            var bench = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/RepairProps/Bench/Resources/RepairBenchV2.prefab");
            var bg = (GameObject)PrefabUtility.InstantiatePrefab(bench);
            foreach (var n in new[] { "BV2_Mat", "BV2_Top", "Ref_BenchTopOrigin", "BV2_TopLip", "BV2_Lamp_Bulb" })
            {
                var t = Find(bg.transform, n);
                if (t == null) { sb.AppendLine("bench " + n + " missing"); continue; }
                var r = t.GetComponent<Renderer>();
                sb.AppendLine($"bench {n} pos {t.position} rot {t.eulerAngles} {(r ? "bounds " + r.bounds.center + " size " + r.bounds.size : "")}");
            }
            Object.DestroyImmediate(go);
            Object.DestroyImmediate(bg);
            File.WriteAllText("D:/uetounity/Validation/RepairTraces/receiver_probe.txt", sb.ToString(), new UTF8Encoding(false));
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        static Transform Find(Transform t, string n)
        {
            if (t.name == n) return t;
            foreach (Transform c in t) { var f = Find(c, n); if (f) return f; }
            return null;
        }

        static string Path(Transform t, Transform root) => t == root ? t.name : Path(t.parent, root) + "/" + t.name;
    }
}
