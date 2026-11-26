using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.EditorTools
{
    public static partial class ExteriorDistrictPass
    {
        static bool WindowPart(string name) => name == "Recessed sash frame" || name == "Clouded glazing"
            || name == "Vertical sash" || name == "Transom" || name == "Snow on projecting sill" || name == "Curtain edge";

        // Run after the playable palette pass. Physical reveals, varied panes and a projecting sill
        // remain visible when the street is too dark to read the wall texture.
        static void FinishStreetFacades(Transform holder)
        {
            var all = holder.GetComponentsInChildren<MeshRenderer>();
            var tiers = all.Where(r => r.name == "Upper floors" && r.transform.parent.name.StartsWith("Upper floors - ")).ToArray();
            var frame = all.First(r => r.name == "Recessed sash frame").sharedMaterial;
            DressResidentialWindows(all, tiers, frame);
            AddStreetSupports(all, frame);
            DressStreetServices(holder);
        }

        const float FirstWindowY = 5.10f;
        const float FloorPitch = 2.40f;

        // Read the built street-floor frames before moving any of their component meshes.
        // A fresh district build and a refresh of an already dressed district use the same bay axes.
        static void DressResidentialWindows(MeshRenderer[] all, MeshRenderer[] tiers, Material frame)
        {
            Texture PaneMask(string finish) => AssetDatabase.LoadAssetAtPath<Texture2D>(
                PlayableDir + "/Textures/Apartment_" + finish + ".png");
            var glass = PaneMask("Glass");
            var cloth = PaneMask("Curtain");
            var room = PaneMask("Room");
            var unlitPane = Lit("Residential glass - unlit", Hex("#4D5863"), .62f, .16f, glass);
            var dimPane = Lit("Residential glass - curtain drawn", Hex("#62584C"), .49f, .06f, cloth,
                emission: new Color(.120f, .086f, .057f), emissionTex: cloth);
            var warmPane = Lit("Residential glass - lamp inside", Hex("#66584A"), .48f, .06f, room,
                emission: new Color(.178f, .122f, .077f), emissionTex: room);
            var snow = all.First(r => r.name == "Snow on the parapet").sharedMaterial;
            var mats = new[] {frame, unlitPane, dimPane, warmPane, snow};
            var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");

            foreach (var tier in tiers)
            {
                var b = tier.bounds;
                var lower = all.Where(r => r.bounds.center.x > b.min.x && r.bounds.center.x < b.max.x
                    && Mathf.Abs(r.bounds.center.z - StreetLine) < .5f && r.bounds.center.y < b.min.y
                    && r.bounds.center.y > 3f).ToArray();
                var frames = lower.Where(r => r.name == "Recessed sash frame").Select(r => r.bounds).ToArray();
                if (frames.Length == 0) throw new InvalidOperationException("Missing residential bays under " + tier.transform.parent.name);
                var rows = frames.GroupBy(f => Mathf.RoundToInt(f.center.y * 100)).OrderBy(g => g.Key).ToArray();
                var axes = rows[0].OrderBy(f => f.center.x).ToArray();
                int Pane(int col, int row, int side)
                {
                    // Stable occupancy per apartment. Keep the brightest apartments away from the entrance sign.
                    uint hash = (uint)(193 * (col + 1) + 911 * (row + 1) + 67 * side + Mathf.RoundToInt(b.max.x * 100) + 50000);
                    hash ^= hash >> 16;
                    hash *= 0x45d9f3bu;
                    hash ^= hash >> 16;
                    int pick = (int)(hash % 12);
                    return pick < 7 ? 1 : pick < 10 || (row == 0 && Mathf.Abs(axes[col % axes.Length].center.x) < 6f) ? 2 : 3;
                }

                foreach (var part in lower)
                {
                    var c = part.bounds.center;
                    if (part.name == "Neighbour cornice")
                    {
                        part.transform.position += Vector3.up * (FirstWindowY + FloorPitch / 2 - c.y);
                        continue;
                    }
                    if (!WindowPart(part.name) && part.name != "Icicles - sill") continue;
                    var nearest = frames.OrderBy(f => (new Vector2(f.center.x - c.x, f.center.y - c.y)).sqrMagnitude).First();
                    int row = Array.FindIndex(rows, r => r.Key == Mathf.RoundToInt(nearest.center.y * 100));
                    int col = Array.FindIndex(axes, f => Mathf.Abs(f.center.x - nearest.center.x) < .035f);
                    if (col < 0) throw new InvalidOperationException("Inconsistent lower window bays on " + tier.name);
                    part.transform.position += Vector3.up * (FirstWindowY + FloorPitch * row - nearest.center.y);
                    if (part.name == "Clouded glazing") part.sharedMaterial = mats[Pane(col, row, 0)];
                }

                var groups = mats.Select(m => new List<CombineInstance>()).ToArray();
                void Face(int side)
                {
                    var along = side == 0 ? Vector3.right : Vector3.forward;
                    var outward = side == 0 ? Vector3.back : side == 1 ? Vector3.left : Vector3.right;
                    int count = side == 0 ? axes.Length : Mathf.RoundToInt(b.size.z / 2.65f);
                    for (int row = rows.Length; FirstWindowY + row * FloorPitch + .85f < b.max.y; row++)
                    for (int col = 0; col < count; col++)
                    {
                        float y = FirstWindowY + row * FloorPitch;
                        bool belowSetback = y < b.min.y;
                        if (side != 0 && belowSetback) continue;
                        var c = side == 0 ? new Vector3(axes[col].center.x, y, belowSetback ? StreetLine : b.min.z)
                            : new Vector3(side == 1 ? b.min.x : b.max.x, y, b.min.z + b.size.z * (col + .5f) / count);
                        if (side != 0 && tiers.Any(other => other != tier && other.bounds.Contains(c + outward * .22f - Vector3.up * .85f))) continue;
                        void Part(int slot, float x, float dy, float depth, float width, float height, float thickness)
                        {
                            var p = c + along * x + Vector3.up * dy + outward * depth;
                            groups[slot].Add(new CombineInstance {mesh = cube, transform = Matrix4x4.TRS(
                                p - b.center, Quaternion.LookRotation(outward), new Vector3(width, height, thickness))});
                        }
                        float width = (side == 0 ? axes[col] : axes[0]).size.x;
                        Part(0, 0, 0, .035f, width, 1.45f, .14f);
                        Part(Pane(col, row, side), 0, 0, .113f, width - .18f, 1.28f, .035f);
                        Part(0, 0, 0, .14f, .055f, 1.28f, .045f);
                        Part(0, 0, .27f, .14f, width - .18f, .055f, .045f);
                        Part(0, 0, -.72f, .11f, width + .08f, .10f, .29f);
                        Part(4, 0, -.655f, .125f, width + .04f, .035f, .24f);
                    }
                }
                Face(0);
                Face(1);
                Face(2);

                // One renderer per frontage. Preserve mesh GUIDs when rebuilding the playable district.
                var batches = new List<CombineInstance>();
                var materials = new List<Material>();
                for (int i = 0; i < groups.Length; i++)
                {
                    if (groups[i].Count == 0) continue;
                    var part = new Mesh();
                    part.CombineMeshes(groups[i].ToArray());
                    batches.Add(new CombineInstance {mesh = part});
                    materials.Add(mats[i]);
                }
                string name = tier.transform.parent.name;
                var mesh = new Mesh {name = name + " - windows"};
                mesh.CombineMeshes(batches.ToArray(), false, false);
                foreach (var batch in batches) Object.DestroyImmediate(batch.mesh);
                string path = PlayableDir + "/" + mesh.name + ".asset";
                var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (saved == null) { AssetDatabase.CreateAsset(mesh, path); saved = mesh; }
                else { EditorUtility.CopySerialized(mesh, saved); EditorUtility.SetDirty(saved); Object.DestroyImmediate(mesh); }
                var windows = tier.transform.parent.Find("Apartment windows") ?? Group(tier.transform.parent, "Apartment windows");
                windows.position = b.center;
                var filter = windows.GetComponent<MeshFilter>();
                if (filter == null) filter = windows.gameObject.AddComponent<MeshFilter>();
                filter.sharedMesh = saved;
                var renderer = windows.GetComponent<MeshRenderer>();
                if (renderer == null) renderer = windows.gameObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = materials.ToArray();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        static void DressStreetServices(Transform holder)
        {
            var all = holder.GetComponentsInChildren<MeshRenderer>(true);
            var panes = all.Where(r => r.name == "Recessed sash frame" && r.gameObject.activeInHierarchy
                && Mathf.Abs(r.bounds.center.z - StreetLine) < .25f && Mathf.Abs(r.bounds.center.y - FirstWindowY) < .05f)
                .Select(r => r.bounds.center.x).OrderBy(x => x).ToArray();
            float Pier(float x) => panes.Zip(panes.Skip(1), (a,b) => (a+b)*.5f).OrderBy(mid => Mathf.Abs(mid-x)).First();
            foreach (var unit in all.Where(r => r.name == "Wall AC unit"))
            {
                float x = unit.bounds.center.x;
                float dx = Pier(x) - x;
                var parts = all.Where(r => r.transform.parent == unit.transform.parent && Mathf.Abs(r.bounds.center.x-x) < .5f
                    && (r.name.StartsWith("Wall AC") || r.name == "Bracket wall plate" || r.name == "Snow on the AC" || r.name == "Condensate drip pipe")).ToArray();
                foreach (var part in parts) part.transform.position += Vector3.right * dx;
            }

            // The three rising pipes feed the street-side condenser. Move the assembly onto the nearest masonry pier.
            var bundle = all.Where(r => r.name == "Brickwork service pipe" && Mathf.Abs(r.bounds.center.z-StreetLine)<.35f).ToArray();
            if (bundle.Length > 0)
            {
                float x = bundle.Average(r=>r.bounds.center.x);
                var unit = all.FirstOrDefault(r => r.name == "Unit" && Mathf.Abs(r.bounds.center.x-x)<.4f && Mathf.Abs(r.bounds.center.z-StreetLine)<.55f);
                float dx = Pier(x) - x;
                foreach (var pipe in bundle) pipe.transform.position += Vector3.right * dx;
                if (unit != null) unit.transform.parent.position += Vector3.right * dx;
            }

            // A passing beam is readable in the snow without bleaching the storefront or the window row.
            var beam = Volume("Street - patrol beam in snowfall", new Color(.75f,.84f,.9f), .24f);
            foreach (var r in all.Where(r => r.name == "Searchlight beam")) r.sharedMaterial = beam;
            foreach (var spot in holder.GetComponentsInChildren<Light>(true).Where(l=>l.name=="Searchlight" && l.type==LightType.Spot))
                spot.intensity = 92f;
        }

        static void AddStreetSupports(MeshRenderer[] all, Material frame)
        {
            foreach (var r in all)
            {
                var b = r.bounds;
                var g = r.transform.parent;
                var c = b.center;
                if (r.name == "Roof water tank" && g.name.StartsWith("Block - "))
                {
                    var roof = g.Find("Mass").GetComponent<Renderer>().bounds.max.y;
                    float gap = b.min.y - roof;
                    if (gap > .01f)
                        Cyl("Tank concrete plinth", g, new Vector3(c.x, roof + gap / 2, c.z), b.extents.x * .83f, gap + .02f, frame);
                }
                else if (r.name == "Saddle" && g.name == "Cargo trike - snowed in")
                    Rod("Seat post", g, c + Vector3.down * .29f, c, .035f, frame);
                else if (r.name == "Cylinder cage rail")
                    foreach (float x in new[] {b.min.x + .025f, b.max.x - .025f})
                        Rod("Cylinder rack upright", g, new Vector3(x,c.y-.80f,c.z), new Vector3(x,c.y,c.z), .022f, frame);
                else if (r.name == "Wall AC bracket")
                    Box("Bracket wall plate", g, new Vector3(c.x,c.y+.075f,b.max.z+.025f), new Vector3(.09f,.24f,.10f), frame);
                else if (r.name == "Batten housing")
                    foreach (float offset in new[] {-.46f,.46f})
                        Box("Canopy light spacer", g, new Vector3(c.x+offset,b.max.y+.075f,c.z), new Vector3(.045f,.17f,.07f), frame);
                else if (r.name == "Paper lantern" && g.name.Contains("noodle bar"))
                    Rod("Lantern suspension", g, new Vector3(c.x,b.max.y,c.z), new Vector3(c.x,b.max.y+.18f,c.z-.045f), .009f, frame);
            }
        }
    }
}

