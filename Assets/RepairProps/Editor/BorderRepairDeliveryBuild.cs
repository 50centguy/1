using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

internal static class BorderRepairDeliveryBuild
{
    public static void Run()
    {
        const string menu = "Assets/BorderRepair/Scenes/UnifiedClinic/UnifiedClinic_Menu.unity";
        string[] required =
        {
            menu,
            "Assets/RepairProps/Scenes/Berth04_Playable.unity",
            "Assets/RepairProps/Scenes/Berth04_Playable_Clinic.unity",
            "Assets/RepairProps/Scenes/B1_InteriorArt.unity",
            "Assets/RepairProps/Scenes/Berth04_Playable_District.unity"
        };
        string output = Environment.GetEnvironmentVariable("BRS_DELIVERY_EXE");
        string receipt = Environment.GetEnvironmentVariable("BRS_DELIVERY_BUILD_REPORT");
        try
        {
            string[] existing = EditorBuildSettings.scenes.Where(scene => scene.enabled)
                .Select(scene => scene.path).ToArray();
            foreach (string scene in required)
                if (!existing.Contains(scene) || !File.Exists(scene))
                    throw new InvalidOperationException("Required release scene is absent or disabled: " + scene);
            string[] scenes = new[] { menu }.Concat(existing.Where(scene => scene != menu)).ToArray();
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            File.WriteAllLines(receipt, new[] { "Unity " + Application.unityVersion, "StandaloneWindows64", "BuildOptions.None" }.Concat(scenes));
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = output,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            });
            BuildSummary summary = report.summary;
            File.AppendAllLines(receipt, new[]
            {
                "Result " + summary.result,
                "Errors " + summary.totalErrors,
                "Warnings " + summary.totalWarnings,
                "Bytes " + summary.totalSize,
                "Time " + summary.totalTime,
                "Path " + summary.outputPath
            });
            if (summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("Windows demo build failed: " + summary.result);
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            EditorApplication.Exit(1);
        }
    }
}
