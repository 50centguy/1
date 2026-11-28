using System;
using System.IO;
using System.Linq;
using UnityEditor;

namespace BorderRepair.RepairProps.Editor
{
    // Batch entry point for recording the external art a tagged version needs at runtime.
    public static class B1ReleaseDependencies
    {
        public static void Export()
        {
            var output = Environment.GetEnvironmentVariable("B1_DEPENDENCY_LIST");
            if (string.IsNullOrWhiteSpace(output))
                throw new ArgumentException("Set B1_DEPENDENCY_LIST to the output file path.");

            var resources = AssetDatabase.GetAllAssetPaths().Where(path =>
                path.StartsWith("Assets/", StringComparison.Ordinal) &&
                path.Contains("/Resources/") && !AssetDatabase.IsValidFolder(path));
            var roots = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path)
                .Concat(new[] { Berth04Playable.EntryScene, Berth04Playable.DistrictScene, Berth04Playable.PlayableClinicScene })
                .Concat(resources).Distinct().ToArray();
            var dependencies = AssetDatabase.GetDependencies(roots, true)
                .Where(path => path.StartsWith("Assets/ThirdParty/", StringComparison.Ordinal))
                .OrderBy(path => path, StringComparer.Ordinal);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
            File.WriteAllLines(output, dependencies);
        }
    }
}
