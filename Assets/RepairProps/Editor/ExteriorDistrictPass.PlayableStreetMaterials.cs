using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BorderRepair.RepairProps.EditorTools
{
    public static partial class ExteriorDistrictPass
    {
        static void DressStreetMaterials(Transform holder)
        {
            var renderers = holder.GetComponentsInChildren<MeshRenderer>();
            var textures = new Dictionary<string, Texture2D>();
            Texture2D Map(string name)
            {
                if (!textures.TryGetValue(name, out var texture))
                {
                    texture = AssetDatabase.LoadAssetAtPath<Texture2D>(PlayableDir + "/Textures/Street_" + name + ".png");
                    if (!texture) throw new InvalidOperationException("Missing street texture: " + name);
                    textures.Add(name, texture);
                }
                return texture;
            }

            var painted = Lit("Street detail - faded enamel", Hex("#59615E"), .36f, .25f, Map("PaintedMetal"));
            var steel = Lit("Street detail - brushed edge", Hex("#89918F"), .37f, .43f, Map("BrushedSteel"));
            var teal = Lit("Street detail - old teal frame", Hex("#536D67"), .34f, .24f, Map("PaintedMetal"));
            var black = Lit("Street detail - rubber and handles", Hex("#363A38"), .3f, 0, Map("Rubber"));
            var wood = Lit("Street detail - counter laminate", Hex("#895548"), .35f, 0, Map("Wood"));
            var versions = new Dictionary<(Material, string), Material>();
            Material Resurface(Material source, string finish)
            {
                if (versions.TryGetValue((source, finish), out var material)) return material;
                var copy = new Material(source);
                copy.SetTexture("_BaseMap", Map(finish));
                copy.SetColor("_BaseColor", Color.Lerp(source.GetColor("_BaseColor"), Color.white, .08f));
                material = Save("Street detail - " + finish + " " + source.name, copy);
                versions.Add((source, finish), material);
                return material;
            }

            var dressing = Group(holder, "Street materials and shop fittings (generated)");
            Material Printed(string name) => Lit("Street print - " + name, Color.white, .32f, 0, Map(name));
            foreach (var r in renderers)
            {
                string name = r.name;
                string group = r.transform.parent.name;
                string finish = name switch
                {
                    "Wheelie bin" or "Wheelie bin lid" or "Bin" or "Bin lid" or "Gas meter cabinet" or "Meter box" or
                    "Wall AC unit" or "Shutter bottom bar" or "Lightbox case" or "Cross box" => "PaintedMetal",
                    "Plastic crate" or "Water crate" => "Crate",
                    "Awning canvas" or "Tarp hem" or "Scooter under a tarp - body" or "Scooter under a tarp - handlebars"
                        or "Load under tarp" or "Tarp over crate" => "Canvas",
                    "Pallet, leaning" or "Counter top" or "Stool seat" => "Wood",
                    "Box, half in the snow" => "Cardboard",
                    "Counter" when group == "Shop across - noodle bar" => "BrushedSteel",
                    "Door mat" when group == "Shop across - convenience store" => "Rubber",
                    _ => null
                };
                if (finish != null && r.sharedMaterial && r.sharedMaterial.HasProperty("_BaseMap"))
                    r.sharedMaterial = Resurface(r.sharedMaterial, finish);

                var b = r.bounds;
                var c = b.center;
                switch (name)
                {
                    case "Wheelie bin" when group == "Clinic side - things against the wall":
                        var body = r.transform;
                        var facing = -body.forward;
                        var face = body.TransformPoint(new Vector3(0, .16f, -.5f));
                        Decal("Waste collection label", dressing, face, facing, .29f, .155f, Printed("WasteLabel"));
                        for (int i = -1; i <= 1; i++)
                        {
                            var rib = body.TransformPoint(new Vector3(i * .22f, -.2f, -.5f)) + facing * .006f;
                            Box("Moulded bin rib", dressing, rib, new Vector3(.035f, .30f, .024f), painted, body.rotation);
                        }
                        break;
                    case "Gas meter cabinet":
                    case "Meter box":
                        var door = new Vector3(c.x, c.y, b.min.z);
                        Box("Recessed service door", dressing, door, new Vector3(b.size.x * .86f, b.size.y * .84f, .026f), painted);
                        Decal("Service cabinet notice", dressing, door + Vector3.up * .10f, Vector3.back, .28f, .174f, Printed("UtilityLabel"), .017f);
                        Box("Service cabinet latch", dressing, door + new Vector3(.12f, -.10f, -.026f), new Vector3(.08f, .035f, .035f), black);
                        break;
                    case "Counter" when group == "Shop across - noodle bar":
                        for (int i = -1; i <= 1; i++)
                            Box("Folded counter panel", dressing, new Vector3(c.x + i * .87f, c.y, b.max.z + .012f),
                                new Vector3(.84f, b.size.y - .16f, .034f), r.sharedMaterial);
                        Box("Counter kick plate", dressing, new Vector3(c.x, b.min.y + .10f, b.max.z + .026f),
                            new Vector3(b.size.x, .16f, .045f), painted);
                        Box("Counter lower trim", dressing, new Vector3(c.x, b.min.y + .19f, b.max.z + .035f),
                            new Vector3(b.size.x, .026f, .025f), steel);
                        Plate("Noodle menu", dressing, new Vector3(b.min.x + .35f, c.y + .15f, b.max.z + .042f),
                            .45f, .35f, wood, Printed("NoodleMenu"));
                        break;
                    case "Store inside":
                        foreach (float x in new[] { b.min.x - .025f, b.max.x + .025f })
                        {
                            Box("Store jamb", dressing, new Vector3(x, c.y, c.z + .03f),
                                new Vector3(.075f, b.size.y, .16f), teal);
                        }
                        Box("Worn shop threshold", dressing, new Vector3(c.x, b.min.y + .025f, c.z + .05f),
                            new Vector3(b.size.x + .14f, .05f, .25f), steel);
                        Plate("Store delivery hours", dressing, new Vector3(b.max.x - .21f, b.min.y + 1.34f, c.z + .12f),
                            .33f, .28f, teal, Printed("ShopNotice"));
                        break;
                    case "Night hatch plate":
                        var at = c + Vector3.forward * .045f;
                        Plate("Pharmacy night hatch", dressing, at, .88f, .57f, teal, Printed("PharmacyNotice"));
                        Box("Prescription drop ledge", dressing, at + new Vector3(0, -.32f, .025f),
                            new Vector3(.87f, .07f, .20f), steel);
                        break;
                }
            }
        }

        static void Plate(string name, Transform root, Vector3 face, float width, float height, Material frame, Material print)
        {
            Box(name + " frame", root, face, new Vector3(width + .035f, height + .035f, .042f), frame);
            Decal(name, root, face, Vector3.forward, width, height, print, .024f);
        }
    }
}

