using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace BorderRepair.RepairProps
{
    // Gives each repair item its own surface character on the B1 bench, and each part a material that matches what it is.
    // The authored textures stay; only private runtime copies change (tint, metallic, smoothness), so no asset is touched.
    //   - Receiver: red enamel on steel. Cartridge: dark moulded plastic. Power supply: blue-grey powder-coated steel.
    //     Omamori: teal glazed ceramic.
    //   - Within an item: screws and pins are bare steel, feet and guards rubber, glass and lenses glossy, connectors
    //     nickel, buttons and switches plastic, labels matte paper.
    // The exterior materials carry Smoothness 1 meant to be scaled by their gloss map. The cleanable shell copies
    // Smoothness straight into roughness (1 - 1), which left every shell mirror-smooth and read as the same pale metal.
    [DisallowMultipleComponent]
    public sealed class RepairPropItemFinish : MonoBehaviour
    {
        public static bool Enabled = true;

        struct Finish
        {
            public Color tint; public float metallic, smoothness;
            public Finish(Color tint, float metallic, float smoothness) { this.tint = tint; this.metallic = metallic; this.smoothness = smoothness; }
        }

        static readonly Finish Steel = new Finish(new Color(.80f, .80f, .78f), .9f, .48f);
        static readonly Finish Rubber = new Finish(new Color(.34f, .33f, .32f), 0f, .16f);
        static readonly Finish Glass = new Finish(new Color(.62f, .68f, .70f), 0f, .9f);
        static readonly Finish Nickel = new Finish(new Color(.88f, .86f, .80f), .85f, .62f);
        static readonly Finish Plastic = new Finish(Color.white, 0f, .46f);
        static readonly Finish Paper = new Finish(Color.white, 0f, .12f);

        static readonly (Regex pattern, Finish finish)[] Parts =
        {
            (new Regex("screw|hingepin|_pin|pins_", RegexOptions.IgnoreCase), Steel),
            (new Regex("foot|knob|cornerguard|guard_collar", RegexOptions.IgnoreCase), Rubber),
            (new Regex("glass|lens|_screen|ext_screen|display_p|statuslamp", RegexOptions.IgnoreCase), Glass),
            (new Regex("jack|port|plug|coax", RegexOptions.IgnoreCase), Nickel),
            (new Regex("button|switch|lever|bezel", RegexOptions.IgnoreCase), Plastic),
            (new Regex("label|stripe|rearplate", RegexOptions.IgnoreCase), Paper),
        };

        static Finish Body(RepairPropKind kind)
        {
            switch (kind)
            {
                case RepairPropKind.Receiver: return new Finish(new Color(.70f, .66f, .66f), 0f, .40f);    // deep red enamel
                case RepairPropKind.Cartridge: return new Finish(new Color(.46f, .47f, .50f), 0f, .26f);    // moulded ABS
                case RepairPropKind.Power: return new Finish(new Color(.72f, .80f, .90f), .45f, .30f);      // powder coat
                default: return new Finish(new Color(.82f, 1f, .96f), 0f, .78f);                           // glazed ceramic
            }
        }

        static readonly Regex Skip = new Regex("_FX|Waterline|LightCurtain|ScreenState|Kelp|Label_|Tag_", RegexOptions.IgnoreCase);
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        readonly List<Material> owned = new List<Material>();
        public int Finished { get; private set; }

        public static RepairPropItemFinish Apply(RepairPropFlow flow)
        {
            if (flow == null || flow.Definition == null) return null;
            return Apply(flow.gameObject, flow.Definition.kind);
        }

        public static RepairPropItemFinish Apply(GameObject item, RepairPropKind kind)
        {
            if (!Enabled || item == null) return null;
            var finish = item.GetComponent<RepairPropItemFinish>();
            if (finish != null) return finish;
            finish = item.AddComponent<RepairPropItemFinish>();
            finish.Dress(kind);
            return finish;
        }

        void Dress(RepairPropKind kind)
        {
            var body = Body(kind);
            var copies = new Dictionary<(Material, int), Material>();
            foreach (var renderer in GetComponentsInChildren<Renderer>(true))
            {
                if (!(renderer is MeshRenderer || renderer is SkinnedMeshRenderer) || Skip.IsMatch(renderer.name)) continue;
                int category = -1;
                for (int i = 0; i < Parts.Length && category < 0; i++) if (Parts[i].pattern.IsMatch(renderer.name)) category = i;
                var finish = category < 0 ? body : Parts[category].finish;
                var materials = renderer.sharedMaterials;
                bool changed = false;
                for (int s = 0; s < materials.Length; s++)
                {
                    var m = materials[s];
                    // Interiors keep their authored look; the story's own screw finishes (rust, salt) stay too.
                    if (m == null || m.name.IndexOf("Interior", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        m.name.EndsWith("_Finish", StringComparison.Ordinal)) continue;
                    if (m.shader.name == "BorderRepair/DirtSurface")
                    {
                        // The cleanable shell already runs on a private copy: tune it in place.
                        if (m.HasProperty(BaseColor)) m.SetColor(BaseColor, m.GetColor(BaseColor) * finish.tint);
                        m.SetFloat("_Metallic", finish.metallic);
                        m.SetFloat("_UseMetallicMap", 0f);
                        m.SetFloat("_Roughness", 1f - finish.smoothness);
                        Finished++;
                        continue;
                    }
                    if (m.shader.name != "Universal Render Pipeline/Lit") continue;
                    var key = (m, category);
                    if (!copies.TryGetValue(key, out var copy))
                    {
                        copy = new Material(m) { name = m.name + " (bench finish)", hideFlags = HideFlags.DontSave };
                        copy.DisableKeyword("_METALLICSPECGLOSSMAP");
                        copy.SetColor(BaseColor, m.GetColor(BaseColor) * finish.tint);
                        copy.SetFloat("_Metallic", finish.metallic);
                        copy.SetFloat("_Smoothness", finish.smoothness);
                        copies[key] = copy;
                        owned.Add(copy);
                    }
                    materials[s] = copy;
                    changed = true;
                    Finished++;
                }
                if (changed) renderer.sharedMaterials = materials;
            }
        }

        void OnDestroy()
        {
            foreach (var m in owned) if (m != null) Destroy(m);
            owned.Clear();
        }
    }
}
