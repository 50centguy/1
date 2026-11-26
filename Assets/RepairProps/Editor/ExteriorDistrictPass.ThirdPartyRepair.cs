using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.EditorTools
{
    // The third-party packs' materials put back the way their packages had them, where the import into URP lost it. The spec
    // (THIRDPARTY_REPAIR_SPEC, built by a script from the packages' own .mat files) gives each material's original shader,
    // textures, floats, colours and keywords. Three repairs:
    //  - the Cyberpunk Lab kit: its materials were on shader graphs the import left out (now in Art/Shaders with their
    //    original guids); each goes back on its graph with its textures and values;
    //  - particle materials (smoke, fire, dust, rain, welding): the import put them on URP Lit, which draws them as lit
    //    opaque cards; they go on URP's particle shaders with their texture, tint and blend (additive, alpha, multiply);
    //  - Standard materials that lost a texture, a cutout or a transparency in the conversion get it back on URP Lit.
    // Every material is copied to THIRDPARTY_BACKUP before it changes. Anything else is left as it is.
    public static partial class ExteriorDistrictPass
    {
        class SpecMat { public string path, kind, shader; public int queue; public Dictionary<string, (string guid, Vector4 st)> tex = new(); public Dictionary<string, float> fl = new(); public Dictionary<string, Color> co = new(); public string[] kw = new string[0]; }

        static List<SpecMat> ReadSpec(string file)
        {
            var list = new List<SpecMat>(); SpecMat cur = null; var ci = CultureInfo.InvariantCulture;
            foreach (var line in File.ReadAllLines(file))
            {
                if (line.Length < 2) continue;
                var body = line.Substring(2); var p = body.Split('|');
                switch (line[0])
                {
                    case 'M': cur = new SpecMat { path = p[0], kind = p[1], shader = p[2], queue = int.Parse(p[3], ci) }; list.Add(cur); break;
                    case 'T': cur.tex[p[0]] = (p[1], new Vector4(float.Parse(p[2], ci), float.Parse(p[3], ci), float.Parse(p[4], ci), float.Parse(p[5], ci))); break;
                    case 'F': cur.fl[p[0]] = float.Parse(p[1], ci); break;
                    case 'C': cur.co[p[0]] = new Color(float.Parse(p[1], ci), float.Parse(p[2], ci), float.Parse(p[3], ci), float.Parse(p[4], ci)); break;
                    case 'K': cur.kw = body.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); break;
                }
            }
            return list;
        }

        static Dictionary<long, string> BuiltinShaderNames()
        {
            var d = new Dictionary<long, string>();
            foreach (var path in new[] { "Resources/unity_builtin_extra", "Library/unity default resources" })
                foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
                    if (o is Shader s && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(s, out string _, out long id)) d[id] = s.name;
            return d;
        }

        // What URP's own material inspector does when a shader or its surface options change: the blend states, the render
        // queue and the keywords put in line with the properties (its ShaderGUI's ValidateMaterial). Graphs get the base pass.
        static void UrpKeywords(Material m)
        {
            string gui = m.shader.name switch
            {
                "Universal Render Pipeline/Lit" => "LitShader",
                "Universal Render Pipeline/Particles/Unlit" => "ParticlesUnlitShader",
                "Universal Render Pipeline/Particles/Lit" => "ParticlesLitShader",
                "Universal Render Pipeline/Particles/Simple Lit" => "ParticlesSimpleLitShader",
                "Universal Render Pipeline/Unlit" => "UnlitShader",
                _ => null
            };
            var asm = AppDomain.CurrentDomain.GetAssemblies();
            if (gui != null)
            {
                var t = asm.Select(a => a.GetType("UnityEditor.Rendering.Universal.ShaderGUI." + gui)).FirstOrDefault(x => x != null);
                if (t != null && Activator.CreateInstance(t, true) is ShaderGUI g) { g.ValidateMaterial(m); return; }
            }
            var b = asm.Select(a => a.GetType("UnityEditor.Rendering.Universal.ShaderGUI.BaseShaderGUI")).FirstOrDefault(x => x != null);
            b?.GetMethods().FirstOrDefault(x => x.Name == "SetMaterialKeywords" && x.GetParameters().Length == 3)?.Invoke(null, new object[] { m, null, null });
        }

        static Texture SpecTex((string guid, Vector4 st) t) => AssetDatabase.LoadAssetAtPath<Texture>(AssetDatabase.GUIDToAssetPath(t.guid));

        public static void RepairThirdParty()
        {
            var log = new StringBuilder();
            var specFile = Environment.GetEnvironmentVariable("THIRDPARTY_REPAIR_SPEC");
            var backup = Environment.GetEnvironmentVariable("THIRDPARTY_BACKUP");
            if (string.IsNullOrEmpty(specFile) || !File.Exists(specFile) || string.IsNullOrEmpty(backup)) { Debug.LogError("[Exterior] repair: no spec or no backup folder"); return; }
            AssetDatabase.Refresh();
            var names = BuiltinShaderNames();
            int graphs = 0, particles = 0, standards = 0, untouched = 0;
            foreach (var s in ReadSpec(specFile))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(s.path);
                if (m == null) { log.Append("missing ").Append(s.path).Append('\n'); continue; }
                string original = s.kind == "graph" ? AssetDatabase.GUIDToAssetPath(s.shader) : names.TryGetValue(long.Parse(s.shader), out var n) ? n : "builtin " + s.shader;
                string what = null;
                void Backup()
                {
                    var dst = Path.Combine(backup, s.path);
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    if (!File.Exists(dst)) File.Copy(s.path, dst);
                }

                if (s.kind == "graph")
                {
                    var g = AssetDatabase.LoadAssetAtPath<Shader>(original);
                    if (g == null) { log.Append("no graph ").Append(original).Append(" for ").Append(s.path).Append('\n'); continue; }
                    Backup();
                    m.shader = g;
                    foreach (var kv in s.tex) if (m.HasProperty(kv.Key)) { m.SetTexture(kv.Key, SpecTex(kv.Value)); m.SetTextureScale(kv.Key, new Vector2(kv.Value.st.x, kv.Value.st.y)); m.SetTextureOffset(kv.Key, new Vector2(kv.Value.st.z, kv.Value.st.w)); }
                    foreach (var kv in s.fl) if (m.HasProperty(kv.Key)) m.SetFloat(kv.Key, kv.Value);
                    foreach (var kv in s.co) if (m.HasProperty(kv.Key)) m.SetColor(kv.Key, kv.Value);
                    UrpKeywords(m);
                    what = "back on " + g.name; graphs++;
                }
                else if (original.Contains("Particles"))
                {
                    Backup();
                    bool lit = original.Contains("Standard Surface");
                    var urp = Shader.Find(lit ? "Universal Render Pipeline/Particles/Lit" : "Universal Render Pipeline/Particles/Unlit");
                    s.tex.TryGetValue("_MainTex", out var main);
                    m.shader = urp;
                    if (main.guid != null) { m.SetTexture("_BaseMap", SpecTex(main)); m.SetTextureScale("_BaseMap", new Vector2(main.st.x, main.st.y)); m.SetTextureOffset("_BaseMap", new Vector2(main.st.z, main.st.w)); }
                    if (lit && s.tex.TryGetValue("_BumpMap", out var bump)) { m.SetTexture("_BumpMap", SpecTex(bump)); }
                    // legacy particle shaders double their tint; the standard particle shaders use _Color as it is
                    var tint = s.co.TryGetValue("_TintColor", out var tc) ? tc * 2f : s.co.TryGetValue("_Color", out var cc) ? cc : Color.white;
                    tint.a = Mathf.Clamp01(tint.a);
                    m.SetColor("_BaseColor", tint);
                    int mode = s.fl.TryGetValue("_Mode", out var md) ? (int)md : -1;
                    float blend = original.Contains("Additive") || mode == 4 ? 2 : original.Contains("Multiply") || mode == 6 ? 3 : original.Contains("Premultiply") || mode == 3 ? 1 : 0;
                    m.SetFloat("_Surface", mode == 0 ? 0 : 1);
                    m.SetFloat("_Blend", blend);
                    if (mode == 1) { m.SetFloat("_AlphaClip", 1); m.SetFloat("_Cutoff", s.fl.TryGetValue("_Cutoff", out var co) ? co : .5f); }
                    m.SetFloat("_ColorMode", 0);
                    UrpKeywords(m);
                    what = "particle " + original + " -> " + urp.name + (blend == 2 ? " additive" : blend == 3 ? " multiply" : blend == 1 ? " premultiplied" : " alpha"); particles++;
                }
                else if (original.StartsWith("Standard") || original.StartsWith("Legacy Shaders/"))
                {
                    if (!m.shader.name.StartsWith("Universal Render Pipeline/Lit")) { untouched++; continue; }
                    var fixes = new List<string>();
                    void Tex(string from, string to, string keyword = null)
                    {
                        if (!s.tex.TryGetValue(from, out var t) || !m.HasProperty(to) || m.GetTexture(to) != null) return;
                        var x = SpecTex(t); if (x == null) return;
                        if (fixes.Count == 0) Backup();
                        m.SetTexture(to, x); m.SetTextureScale(to, new Vector2(t.st.x, t.st.y)); m.SetTextureOffset(to, new Vector2(t.st.z, t.st.w));
                        if (keyword != null) m.EnableKeyword(keyword);
                        fixes.Add(to);
                    }
                    Tex("_MainTex", "_BaseMap"); Tex("_BumpMap", "_BumpMap", "_NORMALMAP"); Tex("_MetallicGlossMap", "_MetallicGlossMap", "_METALLICSPECGLOSSMAP");
                    Tex("_SpecGlossMap", "_SpecGlossMap", "_METALLICSPECGLOSSMAP"); Tex("_OcclusionMap", "_OcclusionMap", "_OCCLUSIONMAP"); Tex("_EmissionMap", "_EmissionMap");
                    int mode = s.fl.TryGetValue("_Mode", out var md) ? (int)md : 0;
                    bool cutout = mode == 1 || original.Contains("Cutout") || s.kw.Contains("_ALPHATEST_ON");
                    bool fade = mode >= 2 || original.Contains("Transparent/") && !original.Contains("Cutout");
                    if (cutout && m.GetFloat("_AlphaClip") < .5f)
                    {
                        if (fixes.Count == 0) Backup();
                        m.SetFloat("_AlphaClip", 1); m.SetFloat("_Cutoff", s.fl.TryGetValue("_Cutoff", out var c) ? c : .5f); fixes.Add("cutout");
                    }
                    else if (fade && m.GetFloat("_Surface") < .5f)
                    {
                        if (fixes.Count == 0) Backup();
                        m.SetFloat("_Surface", 1); m.SetFloat("_Blend", mode == 3 ? 1 : 0); fixes.Add("transparent");
                    }
                    if (fixes.Count == 0) { untouched++; continue; }
                    if (fixes.Contains("_EmissionMap")) { m.EnableKeyword("_EMISSION"); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; if (s.co.TryGetValue("_EmissionColor", out var ec)) m.SetColor("_EmissionColor", ec); }
                    UrpKeywords(m);
                    what = original + ": " + string.Join(", ", fixes); standards++;
                }
                else { untouched++; continue; }
                EditorUtility.SetDirty(m);
                log.Append(s.path.Substring("Assets/ThirdParty/".Length)).Append(": ").Append(what).Append('\n');
            }
            // everything repaired (now or by an earlier run: it has a backup) validated again, so its blend and keywords agree
            foreach (var s in ReadSpec(specFile))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(s.path);
                if (m == null || !File.Exists(Path.Combine(backup, s.path))) continue;
                UrpKeywords(m); EditorUtility.SetDirty(m);
            }
            AssetDatabase.SaveAssets();
            log.Append("repaired: ").Append(graphs).Append(" back on their graphs, ").Append(particles).Append(" particle materials, ").Append(standards).Append(" Standard materials; ").Append(untouched).Append(" already right\n");
            Directory.CreateDirectory(OutDir);
            File.WriteAllText(Path.Combine(OutDir, "thirdparty_repair.txt"), log.ToString());
            Debug.Log("[Exterior] third party repaired\n" + log);
        }
    }
}
