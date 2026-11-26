using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BorderRepair.RepairProps.EditorTools
{
    // Read only: every material and shader under Assets/ThirdParty (not _Generated), by pack, sorted into what draws in URP
    // and what does not: a missing or error shader, a shader with no pass URP runs (Built-in surface / ForwardBase shaders,
    // graphs built for HDRP only), a URP material whose texture slots are all empty while its pack still has textures.
    // Particle prefabs are listed with their materials' state. Writes thirdparty_inventory.txt under EXTERIOR_OUT.
    public static partial class ExteriorDistrictPass
    {
        static readonly string[] UrpModes = { "UniversalForward", "UniversalForwardOnly", "SRPDefaultUnlit", "UniversalGBuffer", "Universal2D" };

        static string ShaderState(Shader s)
        {
            if (s == null) return "MISSING";
            if (s.name == "Hidden/InternalErrorShader") return "ERROR";
            if (ShaderUtil.ShaderHasError(s)) return "COMPILE ERROR";
            bool urp = false, builtin = false;
            for (int i = 0; i < s.passCount; i++)
            {
                var mode = s.FindPassTagValue(i, new ShaderTagId("LightMode")).name; if (mode != null && mode.ToUpperInvariant() == mode && mode.Length > 0) mode = mode == "FORWARDBASE" ? "ForwardBase" : mode == "FORWARDADD" ? "ForwardAdd" : mode == "DEFERRED" ? "Deferred" : mode;
                if (string.IsNullOrEmpty(mode) || UrpModes.Contains(mode)) urp = true;
                if (mode == "ForwardBase" || mode == "ForwardAdd" || mode == "Deferred" || mode == "ForwardOnly" || mode == "GBuffer") builtin = true;
            }
            if (s.name.StartsWith("Universal Render Pipeline/") || s.name.StartsWith("Shader Graphs/") && urp) return "ok";
            return urp ? "ok" : builtin ? "NOT URP (built-in or HDRP passes)" : "NO URP PASS";
        }

        public static void InspectThirdParty()
        {
            var sb = new StringBuilder();
            var guids = AssetDatabase.FindAssets("t:Material", new[] { KitRoot });
            var byPack = new Dictionary<string, List<(string path, Material m, string state)>>();
            foreach (var g in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(g);
                if (path.Contains("/_Generated/")) continue;
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null) continue;
                var pack = path.Substring(KitRoot.Length + 1).Split('/')[0];
                var state = ShaderState(m.shader);
                if (state == "ok" && m.shader.name.StartsWith("Universal Render Pipeline/"))
                {
                    var texProps = m.GetTexturePropertyNames();
                    if (texProps.All(t => m.GetTexture(t) == null)) state = "ok shader, NO TEXTURES";
                }
                if (!byPack.TryGetValue(pack, out var l)) byPack[pack] = l = new List<(string, Material, string)>();
                l.Add((path, m, state));
            }
            foreach (var kv in byPack.OrderBy(k => k.Key))
            {
                sb.Append("\n==== ").Append(kv.Key).Append(": ").Append(kv.Value.Count).Append(" materials; ");
                sb.Append(string.Join(", ", kv.Value.GroupBy(x => x.state).Select(gr => gr.Key + " " + gr.Count()))).Append('\n');
                foreach (var gr in kv.Value.Where(x => x.state != "ok").GroupBy(x => (x.m.shader != null ? x.m.shader.name : "null") + " | " + x.state))
                {
                    sb.Append("  # ").Append(gr.Key).Append(" (").Append(gr.Count()).Append(")\n");
                    foreach (var x in gr.Take(12)) sb.Append("      ").Append(x.path.Substring(KitRoot.Length + 1)).Append('\n');
                    if (gr.Count() > 12) sb.Append("      ... ").Append(gr.Count() - 12).Append(" more\n");
                }
            }
            sb.Append("\n==== shaders and graphs in the packs\n");
            foreach (var g in AssetDatabase.FindAssets("t:Shader", new[] { KitRoot }))
            {
                var path = AssetDatabase.GUIDToAssetPath(g);
                if (path.Contains("/_Generated/")) continue;
                var s = AssetDatabase.LoadAssetAtPath<Shader>(path);
                sb.Append("  ").Append(ShaderState(s)).Append(" | ").Append(s != null ? s.name : "null").Append(" | ").Append(path.Substring(KitRoot.Length + 1)).Append('\n');
                if (s != null && ShaderState(s) != "ok")
                {
                    sb.Append("      passes ").Append(s.passCount).Append(": ");
                    for (int i = 0; i < s.passCount; i++) sb.Append(s.FindPassTagValue(i, new ShaderTagId("LightMode")).name).Append(' ');
                    var msgs = ShaderUtil.GetShaderMessages(s);
                    sb.Append("| messages ").Append(msgs.Length).Append(' ').Append(string.Join(" / ", msgs.Take(3).Select(mm => mm.message))).Append('\n');
                }
            }
            sb.Append("\n==== particle prefabs\n");
            foreach (var g in AssetDatabase.FindAssets("t:Prefab", new[] { KitRoot }))
            {
                var path = AssetDatabase.GUIDToAssetPath(g);
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (go == null) continue;
                var ps = go.GetComponentsInChildren<ParticleSystemRenderer>(true);
                if (ps.Length == 0) continue;
                sb.Append("  ").Append(path.Substring(KitRoot.Length + 1)).Append(": ").Append(ps.Length).Append(" systems; ");
                sb.Append(string.Join(", ", ps.SelectMany(r => r.sharedMaterials).Distinct().Select(m => m == null ? "null material" : m.name + " [" + (m.shader != null ? m.shader.name : "null") + ", " + ShaderState(m.shader) + "]"))).Append('\n');
            }
            Directory.CreateDirectory(OutDir);
            File.WriteAllText(Path.Combine(OutDir, "thirdparty_inventory.txt"), sb.ToString());
            Debug.Log("[Exterior] third party inventory written");
        }
    }
}
