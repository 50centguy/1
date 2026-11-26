using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using BorderRepair.RepairProps.EditorTools;

public static class StreetRebuildAudit
{
    static readonly string[] Groups = { "Japan kit -", "Dark City skyline -", "Lane detail -", "B1 kit -" };

    static string[] Inventory(string dest)
    {
        var scene = EditorSceneManager.OpenScene(ExteriorDistrictPass.PlayableDistrict);
        var all = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).ToList();
        var lines = new List<string>();
        var totals = new List<string>();
        foreach (var name in Groups)
        {
            var root = all.Single(t => t.name.StartsWith(name, StringComparison.Ordinal));
            var children = root.GetComponentsInChildren<Transform>(true);
            var meshes = root.GetComponentsInChildren<MeshFilter>(true);
            var renderers = root.GetComponentsInChildren<MeshRenderer>(true);
            if (meshes.Length == 0 || renderers.Length == 0) throw new Exception("Empty group " + name);
            foreach (var mf in meshes)
            {
                var path = AnimationUtility.CalculateTransformPath(mf.transform, root);
                var mesh = mf.sharedMesh;
                if (!mesh) throw new Exception("Missing mesh " + name + "/" + path);
                lines.Add(name + "/" + path + " mesh=" + AssetDatabase.GetAssetPath(mesh) + "#" + mesh.name);
            }
            foreach (var mr in renderers)
            {
                var path = AnimationUtility.CalculateTransformPath(mr.transform, root);
                lines.Add(name + "/" + path + " materials=" + string.Join("|", mr.sharedMaterials.Select(m => m ? AssetDatabase.GetAssetPath(m) + "#" + m.name : "<empty>")));
            }
            foreach (var child in children)
            {
                if (PrefabUtility.GetPrefabInstanceStatus(child.gameObject) == PrefabInstanceStatus.MissingAsset) throw new Exception("Missing prefab " + child.name);
                if (PrefabUtility.IsAnyPrefabInstanceRoot(child.gameObject))
                    lines.Add(name + "/" + AnimationUtility.CalculateTransformPath(child,root) + " prefab=" + PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(child.gameObject));
            }
            totals.Add(name + " roots=1 transforms=" + children.Length + " meshes=" + meshes.Length + " renderers=" + renderers.Length);
        }
        lines.Sort(StringComparer.Ordinal);
        File.WriteAllLines(Path.Combine(dest,"inventory.txt"),lines);
        File.WriteAllLines(Path.Combine(dest,"counts.txt"),totals);
        return lines.Concat(totals).ToArray();
    }
    public static void Run()
    {
        var output = Environment.GetEnvironmentVariable("EXTERIOR_OUT");
        string[] first = null;
        for (int pass=1; pass<=2; pass++)
        {
            var dest = Directory.CreateDirectory(Path.Combine(output,"build-" + pass)).FullName;
            Environment.SetEnvironmentVariable("EXTERIOR_OUT", dest);
            ExteriorDistrictPass.BuildPlayable();
            var current = Inventory(dest);
            if (pass == 2 && !current.SequenceEqual(first)) throw new Exception("Different inventories on second full rebuild; see build-1 / build-2.");
            first = current;
        }
        File.WriteAllText(Path.Combine(output,"rebuild-complete.txt"),"Two full builds verified. Sorted object paths, mesh/material/prefab references and counts match.");
    }
}

