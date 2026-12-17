using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace BorderRepair.RepairTraces.Editor
{
    /// <summary>
    /// 命令行验证用：导入 Shader Graph、检查着色器错误、生成测试场景，结果写到 Validation 文件夹。
    /// Unity.exe -batchmode -projectPath ... -executeMethod BorderRepair.RepairTraces.Editor.RepairTracesValidation.BuildAndCheck
    /// </summary>
    public static class RepairTracesValidation
    {
        const string ReportPath = "D:/uetounity/Validation/RepairTraces/editor_report.txt";

        public static void BuildAndCheck()
        {
            var sb = new StringBuilder();
            int failures = 0;
            AssetDatabase.ImportAsset("Assets/RepairTraces", ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceSynchronousImport);

            foreach (var path in new[] { "Assets/RepairTraces/Shaders/RepairTraces_Surface.shadergraph", "Assets/RepairTraces/Shaders/RepairTracesWipeBrush.shader" })
            {
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
                if (shader == null) { sb.AppendLine("FAIL no shader at " + path); failures++; continue; }
                bool err = ShaderUtil.ShaderHasError(shader);
                sb.AppendLine($"shader {shader.name}  hasError={err}  passes={shader.passCount}  properties={shader.GetPropertyCount()}");
                foreach (var m in ShaderUtil.GetShaderMessages(shader))
                    sb.AppendLine($"   {m.severity}: {m.message} ({m.file}:{m.line})");
                if (err) failures++;
                if (path.EndsWith(".shadergraph"))
                    foreach (var p in new[] { "_BaseMap", "_TraceMask", "_WipeMask", "_TraceStrength", "_ScanOnly", "_TraceAmbient", "_RustAmount", "_DissolveSoftness", "_EdgeWidth", "_ParallaxDepth", "_RevealColor", "_EdgeColor", "_AgeMask", "_UseAge", "_EdgeWearAmount", "_DirtAmount", "_AgeRust", "_GrimeAmount", "_Handedness", "_DirtColor", "_GrimeColor" })
                        if (shader.FindPropertyIndex(p) < 0) { sb.AppendLine("FAIL missing property " + p); failures++; }
            }

            if (failures == 0)
            {
                RepairTracesTestSceneBuilder.Build();
                var mask = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/RepairTraces/Generated/RT_TestPanel_Mask.png");
                sb.AppendLine($"mask {(mask != null ? mask.width + "x" + mask.height + " readable=" + mask.isReadable + " format=" + mask.format : "MISSING")}");
                if (mask == null || !mask.isReadable) failures++;
                var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/RepairTraces/Generated/RT_TestPanel.mat");
                sb.AppendLine($"material shader={(mat != null ? mat.shader.name : "MISSING")}");
                bool scene = File.Exists("Assets/RepairTraces/Scenes/RepairTraces_Test.unity");
                sb.AppendLine("scene saved=" + scene);
                if (!scene) failures++;
            }

            if (failures == 0)
            {
                // 修理台 + 接收器：故障配方每次按代码重置（还没人手改过）
                var t0 = EditorApplication.timeSinceStartup;
                string bench = RepairTracesBenchBuilder.Build(resetRecipe: true);
                sb.AppendLine(bench);
                sb.AppendLine($"bench build {EditorApplication.timeSinceStartup - t0:0.0}s");
                if (!bench.StartsWith("bench scene ok")) failures++;
            }

            sb.AppendLine(failures == 0 ? "RESULT PASS" : "RESULT FAIL " + failures);
            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
            File.WriteAllText(ReportPath, sb.ToString(), new UTF8Encoding(false));
            Debug.Log("[RepairTraces] validation\n" + sb);
            if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
        }
    }
}
