using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.EditorTools
{
    public static partial class ExteriorDistrictPass
    {
        const string HarborStreetFinishRoot = "Harbor street - night shift details";

        static void FinishHarborStreet(Transform holder)
        {
            var root = Group(holder, HarborStreetFinishRoot);
            var lights = holder.GetComponentsInChildren<Light>(true);
            var renderers = holder.GetComponentsInChildren<Renderer>(true);
            var sky = holder.gameObject.scene.GetRootGameObjects()
                .SelectMany(g => g.GetComponentsInChildren<DistrictAtmosphere>(true)).FirstOrDefault();
            var cold = Hex("#A3C6E1");
            var clinicTint = Hex("#FFD1A0");

            bool Shop(Transform t) => HasParent(t, "Shop across - ") || HasParent(t, "Shop down the road - ");
            foreach (var light in lights)
            {
                if (Shop(light.transform))
                {
                    light.color = cold;
                    light.intensity = light.name == "Noodle bar spill light" ? 1.6f : 1.45f;
                    light.range = 3.5f;
                }
                else if (light.name == "Reflected window light")
                    light.color = cold;
                else if (light.name == "Cold overcast sky light" || light.name.Contains("Aged sodium"))
                    light.color = Color.Lerp(cold, Color.white, .32f);
                else if (light.name.Contains("court") && light.transform.position.y > 1.4f && light.transform.position.y < 4.3f)
                    light.color = cold;
            }
            foreach (var motion in holder.GetComponentsInChildren<DistrictMotion>(true))
            foreach (var lamp in motion.lamps)
            {
                if (!lamp.light || lamp.light.transform.position.y < 1.35f) continue;
                if (HasParent(lamp.light.transform, "09 Interior pass")) continue;
                lamp.colour = cold;
                for (int i = 0; i < lamp.glowBase.Length; i++)
                {
                    var glow = lamp.glowBase[i];
                    if (glow.maxColorComponent < .02f) continue;
                    var coolGlow = cold * glow.maxColorComponent;
                    coolGlow.a = glow.a;
                    lamp.glowBase[i] = coolGlow;
                }
            }
            if (sky)
            {
                sky.fogColour = Hex("#354B5E");
                sky.fogDensity = .033f;
            }

            // Preserve the texture and other consumers of each material. Only tint this frontage's copies.
            var copies = new Dictionary<(Material, string), Material>();
            Material Tint(Material source, string use, float brightness, Color tint, bool card = false)
            {
                if (copies.TryGetValue((source, use), out var existing)) return existing;
                // Already a tinted copy (its name as set here, or as the file name it has once saved and reloaded).
                if (source.name.StartsWith("Harbor lighting - ", StringComparison.Ordinal) || source.name.StartsWith("Harbor_lighting_-_", StringComparison.Ordinal)) return source;
                var pathName = Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(source));
                while (pathName.StartsWith("Harbor_lighting_-_", StringComparison.Ordinal))
                {
                    int cut = pathName.IndexOf("_-_", "Harbor_lighting_-_".Length, StringComparison.Ordinal);
                    if (cut < 0) break;
                    pathName = pathName.Substring(cut + 3);
                }
                var copy = new Material(source);
                if (copy.HasProperty("_EmissionColor"))
                {
                    var old = source.GetColor("_EmissionColor");
                    copy.SetColor("_EmissionColor", tint * (old.maxColorComponent * brightness));
                }
                if (card && copy.HasProperty("_BaseColor"))
                {
                    var original = source.GetColor("_BaseColor");
                    copy.SetColor("_BaseColor", new Color(original.r*.68f, original.g*.93f, original.b*1.12f, original.a));
                }
                string name = "Harbor lighting - " + use + " - " + pathName;
                copy.name = name;
                var saved = Save(name, copy);
                copies.Add((source,use),saved);
                return saved;
            }
            foreach (var renderer in renderers)
            {
                var materials = renderer.sharedMaterials;
                bool shop = Shop(renderer.transform) || (renderer.name == "Warm glass behind sash" && renderer.bounds.center.z < -12f);
                bool clinic = HasParent(renderer.transform, "Covered stair - roof and lit sign");
                var center = renderer.bounds.center;
                bool house = center.y >= 4.15f && center.x > -25 && center.x < 27 && center.z > -21 && center.z < -2.65f
                    && (renderer.name == "Apartment windows" || renderer.name == "Clouded glazing" || renderer.name == "End block glazing");
                bool porch = renderer.name == "Entry lamp under lintel";
                bool changed = false;
                for (int i=0; i<materials.Length; i++)
                {
                    var material = materials[i];
                    if (!material || !material.HasProperty("_EmissionColor") || material.GetColor("_EmissionColor").maxColorComponent < .03f) continue;
                    if (shop)
                        materials[i] = Tint(material,"shop",renderer.name == "Paper lantern" ? .26f : .50f,Hex("#718FA8"),true);
                    else if (house)
                        materials[i] = Tint(material,"residential glass",.42f,Hex("#8DAFC8"),true);
                    else if (porch)
                        materials[i] = Tint(material,"door tube",.66f,cold);
                    else if (clinic && renderer.name == "Batten tube")
                        materials[i] = Tint(material,"clinic tube",1.06f,clinicTint);
                    else continue;
                    changed = true;
                }
                if (changed) renderer.sharedMaterials = materials;
            }

            void Spot(string name, Vector3 position, Vector3 target, Color color, float intensity, float range, float angle)
            {
                var light = AddLight(root,name,position,LightType.Spot,color,intensity,range,false);
                light.transform.rotation = Quaternion.LookRotation(target-position);
                light.spotAngle = angle;
                light.innerSpotAngle = angle * .66f;
            }
            LightHarborClinicApproach(holder, root);
            Spot("Residents' porch utility spill",new Vector3(-12.59f,3.65f,-4.12f),new Vector3(-12.61f,1.43f,-4.46f),cold,6.8f,3.6f,92f);

            var iron = StreetFinish("Street_detail_-_faded_enamel");
            var teal = StreetFinish("Street_detail_-_old_teal_frame");
            var steel = StreetFinish("Street_detail_-_brushed_edge");
            var rubber = StreetFinish("Street_detail_-_rubber_and_handles");
            var wood = StreetFinish("Street_detail_-_counter_laminate");
            var paper = Printed("ShiftNotice");
            var hours = Printed("NoodleHours");
            var pickup = Printed("PickupLabel");
            var wornMat = Printed("WornMat", .27f);
            var white = Lit("Harbor - dish stoneware",Hex("#BBC6C4"),.34f);
            var grit = Lit("Harbor - damp grit",Hex("#79837A"),.14f);
            var lid = Lit("Harbor - bucket faded ochre",Hex("#7B7351"),.32f,.23f);

            Material Printed(string key, float smoothness = .17f)
            {
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(PlayableDir + "/Textures/Harbor_" + key + ".png");
                if (!texture) throw new InvalidOperationException("Missing Harbor_" + key);
                return Lit("Harbor print - " + key,Color.white,smoothness,0,texture);
            }

            var doorstep = Group(root, "Residents - shift notices and snow tools");
            var door = renderers.First(r => r.name == "Housing service door" && Mathf.Abs(r.bounds.min.z-StreetLine)<.4f).bounds;
            var porchFace = new Vector3(door.center.x - .98f,2.63f,StreetLine - .067f);
            Box("Painted notice board",doorstep,porchFace,new Vector3(.53f,.52f,.052f),wood);
            Decal("Port night shift roster",doorstep,porchFace,Vector3.back,.34f,.43f,paper,.030f);
            Box("Lower notice clip",doorstep,porchFace+new Vector3(0,-.20f,-.036f),new Vector3(.37f,.026f,.024f),steel);
            var lever = new Vector3(door.max.x-.18f,2.33f,door.min.z-.019f);
            Box("Handle backing plate",doorstep,lever,new Vector3(.094f,.19f,.028f),iron);
            Box("Polished door lever",doorstep,lever+new Vector3(-.062f,.01f,-.058f),
                new Vector3(.156f,.026f,.072f),steel);
            var mat = new Vector3(door.center.x,1.376f,-4.39f);
            Box("Residents' mat backing",doorstep,mat-Vector3.up*.015f,new Vector3(1.05f,.024f,.66f),rubber);
            Decal("Boot wear on residents' mat",doorstep,mat,Vector3.up,1.02f,.635f,wornMat,.0f,Vector3.back);
            var shovelFoot = new Vector3(door.center.x-.90f,1.36f,-4.55f);
            var shovelTip = shovelFoot+new Vector3(-.10f,1.14f,.44f);
            Rod("Wooden shovel shaft",doorstep,shovelFoot+Vector3.up*.18f,shovelTip,.017f,wood);
            Box("Steel scoop with scraped edge",doorstep,shovelFoot+new Vector3(0,.13f,.025f),
                new Vector3(.25f,.255f,.034f),steel,Quaternion.Euler(18,0,7));
            Box("Shovel grip",doorstep,shovelTip,new Vector3(.10f,.05f,.062f),rubber);
            var bucket = new Vector3(door.center.x-.89f,1.35f,-4.94f);
            Cyl("Grit bucket",doorstep,bucket+Vector3.up*.118f,.135f,.236f,lid);
            Cyl("Sand and salt",doorstep,bucket+Vector3.up*.242f,.115f,.019f,grit);
            BatchFrontage(doorstep,"HarborResidentDoor");

            var collected = Group(root,"B1 - labeled returnable cases");
            // Tuck the cases along the outside of the west stair cheek, away from the centre of the stairhead.
            Case(new Vector3(-1.65f,1.35f,-7.82f),.60f,.39f);
            Case(new Vector3(-1.61f,1.35f,-7.24f),.52f,.31f);
            void Case(Vector3 at, float width, float height)
            {
                Box("Returnable case",collected,at+Vector3.up*height*.5f,new Vector3(width,height,.47f),iron).AddComponent<BoxCollider>();
                Box("Case lid and lip",collected,at+Vector3.up*(height-.018f),new Vector3(width+.025f,.068f,.495f),teal);
                Decal("B1 collection number",collected,at+new Vector3(0,height*.55f,-.237f),Vector3.back,.30f,.113f,pickup,.002f);
                Decal("B1 side collection number",collected,at+new Vector3(-width*.5f,height*.55f,0),Vector3.left,.26f,.097f,pickup,.003f);
                for(int side=-1;side<=1;side+=2)
                    Box("Case latch",collected,at+new Vector3(side*width*.33f,height-.077f,-.249f),new Vector3(.041f,.088f,.036f),steel);
            }
            BatchFrontage(collected,"HarborPickupCases");

            var noodle = Group(root,"Noodle bar - last order and cleared bowls");
            var counter = renderers.First(r=>r.name == "Counter top" && HasParent(r.transform,"Shop across - noodle bar")).bounds;
            var end = new Vector3(counter.max.x - .24f,counter.max.y,counter.max.z-.11f);
            for(int i=0;i<5;i++)
            {
                Cyl("Washed bowl stack",noodle,end+Vector3.up*(.021f+i*.036f),.103f,.036f,white);
                Cyl("Bowl rim",noodle,end+Vector3.up*(.033f+i*.036f),.112f,.014f,white);
            }
            Box("Drip tray",noodle,end+new Vector3(-.42f,.018f,-.01f),new Vector3(.39f,.035f,.26f),steel);
            for(int i=0;i<3;i++)
                Rod("Chopsticks on tray",noodle,end+new Vector3(-.52f+.027f*i,.05f,-.11f),end+new Vector3(-.49f+.027f*i,.05f,.079f),.007f,wood);
            var menu = new Vector3(counter.max.x-.26f,counter.center.y-.177f,counter.max.z+.035f);
            Plate("Closing hours notice",noodle,menu,.31f,.39f,teal,hours);
            var storeMat = renderers.First(r=>r.name=="Door mat" && HasParent(r.transform,"Shop across - convenience store")).bounds;
            Decal("Wet boot prints at the store",noodle,storeMat.center+Vector3.up*storeMat.extents.y,Vector3.up,
                storeMat.size.x-.026f,storeMat.size.z-.02f,wornMat,.004f,Vector3.forward);
            BatchFrontage(noodle,"HarborShopDetails");

            foreach(var renderer in root.GetComponentsInChildren<MeshRenderer>())
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            var snowGround = holder.gameObject.scene.GetRootGameObjects()
                .SelectMany(g=>g.GetComponentsInChildren<Berth04SnowGround>(true)).FirstOrDefault();
            if (snowGround)
            {
                // The doorstep and the pickup cases are shoveled strips in the same runtime snow layer.
                var clear = new[]
                {
                    new Vector4(mat.x,mat.z,.56f,.36f),
                    new Vector4(-1.65f,-7.55f,.49f,.70f)
                };
                snowGround.bare = (snowGround.bare ?? Array.Empty<Vector4>()).Union(clear).ToArray();
            }
        }

        static void LightHarborClinicApproach(Transform holder, Transform harbor)
        {
            var warmWhite = Hex("#FFD5A6");
            var warmStair = Hex("#FFC58E");
            var lighting = Group(harbor, "B1 - canopy and stair lighting");
            var canopy = holder.GetComponentsInChildren<Light>(true)
                .Where(light => HasParent(light.transform, "Covered stair - roof and lit sign")).ToArray();

            foreach (var light in canopy)
            {
                switch (light.name)
                {
                    case "Lightbox glow light":
                        light.color = warmWhite;
                        light.intensity = .62f;
                        light.range = 2.35f;
                        break;
                    case "Canopy batten, upper light":
                        // Aim the upper fixture down the first treads. A wide penumbra leaves the street end in blue ambient.
                        Aim(light, new Vector3(.18f, .84f, -6.85f), warmStair, 13f, 3.75f, 86f, 39f);
                        break;
                    case "Canopy batten light":
                        Aim(light, new Vector3(.11f, .53f, -4.80f), warmWhite, 18.2f, 4.25f, 91f, 50f);
                        break;
                }
            }

            // The tread spill and gate light overlap halfway down. Weak upward bounce brings out the dark metal lining.
            Fill("B1 stair wall and tread fill", new Vector3(.58f, 1.83f, -6.49f),
                new Vector3(-.18f, .61f, -6.22f), warmStair, 10.8f, 2.68f, 104f, 36f);
            Fill("B1 landing wash", new Vector3(.49f, 1.69f, -4.44f),
                new Vector3(-.31f, .10f, -4.85f), warmStair, 10.5f, 2.72f, 106f, 45f);
            Fill("B1 canopy underside bounce", new Vector3(-.30f, 2.23f, -6.10f),
                new Vector3(.02f, 3.58f, -6.20f), warmWhite, 6.4f, 2.20f, 116f, 63f);
            Fill("B1 entrance threshold feather", new Vector3(-.62f, 2.99f, -7.93f),
                new Vector3(-.26f, 1.39f, -7.88f), warmStair, 4.4f, 2.85f, 96f, 24f);

            foreach (var light in holder.GetComponentsInChildren<Light>(true))
            {
                switch (light.name)
                {
                    case "Window glow on the snow light":
                        light.color = warmWhite;
                        break;
                    case "Caged bulb light":
                        light.color = warmWhite;
                        light.intensity = 2.55f;
                        light.range = 3.35f;
                        break;
                    case "Street spill through the gate light":
                        light.color = warmWhite;
                        light.intensity = 2.05f;
                        break;
                }
            }

            void Fill(string name, Vector3 position, Vector3 target, Color color, float intensity, float range, float outer, float inner)
            {
                var light = AddLight(lighting, name, position, LightType.Spot, color, intensity, range, false);
                Aim(light, target, color, intensity, range, outer, inner);
            }

            static void Aim(Light light, Vector3 target, Color color, float intensity, float range, float outer, float inner)
            {
                light.transform.rotation = Quaternion.LookRotation(target - light.transform.position);
                light.color = color;
                light.intensity = intensity;
                light.range = range;
                light.spotAngle = outer;
                light.innerSpotAngle = inner;
            }
        }
    }
}


