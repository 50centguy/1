using System;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.EditorTools
{
    public static partial class ExteriorDistrictPass
    {
        const string B1StairHardware = "B1 - stair guards and mounted hardware";

        static readonly string[] LegacyStairRails =
        {
            "Stair guard upright", "Continuous guard rail", "Lower rail", "Stair handrail",
            "Downhill handrail", "Landing rail", "Stairhead newel", "Upper landing post"
        };

        static void RepairB1StairHardware(Transform holder)
        {
            var root = Group(holder, B1StairHardware);
            var all = holder.GetComponentsInChildren<Renderer>(true);
            var entrance = new Bounds(new Vector3(.04f, 1.43f, -6.52f), new Vector3(4.3f, 3.1f, 6.15f));
            foreach (var r in all.Where(r => entrance.Intersects(r.bounds)))
            {
                if (LegacyStairRails.Contains(r.name) || !r.enabled &&
                    (r.name == "Weathered repair lightbox" || r.name == "Repair shop enamel fascia"))
                {
                    r.enabled = false;
                    foreach (var collider in r.GetComponents<Collider>()) collider.enabled = false;
                }
            }

            var frame = StreetFinish("Street_detail_-_faded_enamel");
            var fixing = StreetFinish("Street_detail_-_brushed_edge");
            BuildB1Handrails(root, frame, fixing);

            // Keep both landings and the last step on the same world-mapped paving.
            MatchB1LandingPaving(holder);

            // Keep the below-grade partition. The paired stair cheeks already define the curb at street level.

            var partition = all.Single(r => r.name == "Stair retaining wall" && entrance.Intersects(r.bounds));
            var partitionBounds = partition.bounds;
            const float belowPavement = 1.340f;
            var wallScale = partition.transform.localScale;
            wallScale.y *= (belowPavement-partitionBounds.min.y)/partitionBounds.size.y;
            partition.transform.localScale = wallScale;
            partition.transform.position += Vector3.up * ((belowPavement + partitionBounds.min.y)*.5f-partitionBounds.center.y);

            var details = Group(root,"Doorway fixings");
            var shopSign = all.Single(r=>r.name=="District signage shop" && entrance.Intersects(r.bounds));
            var sign = new Vector3(1.102f,2.345f,-3.920f);
            Box("Shop sign mount",details,sign,new Vector3(.650f,.317f,.048f),frame);
            shopSign.transform.position += new Vector3(sign.x,sign.y,sign.z-.026f)-shopSign.bounds.center;

            var display = holder.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="Display case beside the door");
            var cabinet = display.GetComponentsInChildren<Renderer>(true)
                .Single(r => r.name == "Case bottom");
            // At the upper end of the left cheek, the old bottom panel sat below the sidewalk surface.
            // Lift the whole cabinet as a unit, including its glass, light, anchor and collision.
            const float caseBase = 1.555f;
            display.position += Vector3.up * (caseBase - cabinet.bounds.min.y);
            var bracket = display.Find("Case bracket");
            if (bracket)
            {
                foreach(var r in bracket.GetComponents<Renderer>()) r.enabled=false;
                foreach(var c in bracket.GetComponents<Collider>()) c.enabled=false;
            }
            foreach(float x in new[]{-1.245f,-.895f})
            {
                Box("Display case wall plate",details,new Vector3(x,caseBase-.077f,-3.916f),new Vector3(.059f,.15f,.038f),frame);
                Box("Display case support arm",details,new Vector3(x,caseBase-.020f,-4.035f),new Vector3(.046f,.04f,.273f),frame);
                Rod("Display case angled bracket",details,new Vector3(x,caseBase-.119f,-3.932f),new Vector3(x,caseBase-.035f,-4.141f),.016f,fixing);
            }
            BatchFrontage(details,"B1DoorwayFixings");

            var cases = all.Single(r=>r.name=="B1 - labeled returnable cases");
            cases.transform.position += Vector3.right * (-1.78f - cases.bounds.max.x);
            var bucket = all.Single(r=>r.name=="Salt bucket" && entrance.Intersects(r.bounds));
            var bucketLid = all.Single(r=>r.name=="Salt bucket lid" && entrance.Intersects(r.bounds));
            var delta = new Vector3(1.75f,1.364f,-4.54f) -
                new Vector3(bucket.bounds.center.x,bucket.bounds.min.y,bucket.bounds.center.z);
            bucket.transform.position += delta;
            bucketLid.transform.position += delta;

            // Berth04Snow uses these parts as the carried shovel's home pose. Keep the live prop beside the wall.
            var shovelHandle = all.Single(r=>r.name=="Snow shovel handle").transform;
            var shovelBlade = all.Single(r=>r.name=="Snow shovel blade").transform;
            var bladeBase = new Vector3(1.43f,1.369f,-4.54f);
            var tip = new Vector3(1.42f,2.54f,-3.955f);
            var shaft = tip-bladeBase;
            var shovelFace = Vector3.Cross(shaft,Vector3.right);
            shovelBlade.SetPositionAndRotation(bladeBase+shaft.normalized*.163f,Quaternion.LookRotation(shovelFace,shaft));
            var gripStart=bladeBase+shaft*.17f;
            shovelHandle.SetPositionAndRotation((gripStart+tip)*.5f,Quaternion.FromToRotation(Vector3.up,tip-gripStart));
            var scale=shovelHandle.localScale;
            scale.y=(tip-gripStart).magnitude*.5f;
            shovelHandle.localScale=scale;

            var snow = holder.gameObject.scene.GetRootGameObjects()
                .SelectMany(g=>g.GetComponentsInChildren<Berth04SnowGround>(true)).FirstOrDefault();
            if (snow)
            {
                var preserved = (snow.bare ?? Array.Empty<Vector4>()).Where(p=>Mathf.Abs(p.y+7.55f)>.02f ||
                    (Mathf.Abs(p.x+1.65f)>.005f && Mathf.Abs(p.x+2.10f)>.034f));
                var caseBounds=cases.bounds;
                var keptClear = new Vector4(caseBounds.center.x,caseBounds.center.z,caseBounds.extents.x+.13f,caseBounds.extents.z+.12f);
                snow.bare=preserved.Union(new[]{keptClear,new Vector4(1.62f,-4.52f,.32f,.36f)}).ToArray();
            }
        }

        static void BuildB1Handrails(Transform root, Material frame, Material fixing)
        {
            BuildSide("West", -1.082f, -.901f, -.920f);
            BuildSide("East", 1.162f, 1.011f, 1.030f);

            void BuildSide(string side, float guardX, float railX, float cheekX)
            {
                var guard = Group(root, side + " sidewalk guard");
                const float topY = 2.365f, midY = 1.83f;
                var bays = new[] { (z:-9.19f, y:1.364f), (z:-8.05f, y:1.439f),
                    (z:-7.12f, y:1.439f), (z:-6.15f, y:1.439f), (z:-4.77f, y:1.364f) };
                foreach (var (z, foot) in bays)
                {
                    Box("Anchored post", guard, new Vector3(guardX, (foot + topY) * .5f, z),
                        new Vector3(.068f, topY - foot, .068f), frame).AddComponent<BoxCollider>();
                    Box("Post foot plate",guard,new Vector3(guardX,foot+.013f,z),
                        new Vector3(.127f,.026f,.145f),frame);
                    foreach (float bolt in new[]{-.052f,.052f})
                        Cyl("Foot plate anchor",guard,new Vector3(guardX,foot+.03f,z+bolt),.012f,.012f,fixing);
                }
                // Infill butts against the posts. A single level cap provides visual continuity from the sidewalk.
                float zFirst = bays[0].z - .047f, zLast = bays[bays.Length-1].z + .047f;
                Box("Continuous guard cap", guard, new Vector3(guardX,topY,(zFirst+zLast)*.5f),
                    new Vector3(.051f,.051f,zLast-zFirst),frame).AddComponent<BoxCollider>();
                for(int i=1;i<bays.Length;i++)
                {
                    float from = bays[i-1].z+.034f, to = bays[i].z-.034f;
                    Box("Guard panel lower member",guard,new Vector3(guardX,midY,(from+to)*.5f),
                        new Vector3(.032f,.036f,to-from),frame).AddComponent<BoxCollider>();
                    for (int j=1;j<=4;j++)
                    {
                        float z = Mathf.Lerp(from,to,j/5f);
                        Box("Slim guard infill",guard,new Vector3(guardX,(midY+topY)*.5f,z),
                            new Vector3(.021f,topY-midY-.025f,.023f),frame);
                    }
                }
                BatchFrontage(guard,"B1Guard"+side);

                // Follow the edge of the stair in one plane, with a level lead-in and a shallow bend into the flight.
                var inside = Group(root, side + " stair handrail");
                const float headZ = -7.88f, footZ = -5.57f, headY = 2.215f, footY = .875f;
                var profile = new[]
                {
                    new Vector3(railX, 2.108f, -8.50f),
                    new Vector3(railX, 2.196f, -8.50f),
                    new Vector3(railX, 2.232f, -8.481f),
                    new Vector3(railX, 2.245f, -8.441f),
                    new Vector3(railX, 2.245f, -8.13f),
                    new Vector3(railX, 2.239f, -8.025f),
                    new Vector3(railX, headY, headZ),
                    new Vector3(railX, footY + .52f * .10f, footZ - .10f),
                    new Vector3(railX, footY, footZ),
                    new Vector3(railX, footY - .010f, -5.478f),
                    new Vector3(railX, footY - .010f, -5.349f),
                };
                const float leadPostZ = -8.30f;
                Box("Handrail lead-in post", inside, new Vector3(railX, (1.439f + 2.245f) * .5f, leadPostZ),
                    new Vector3(.051f, 2.245f - 1.439f, .051f), frame);
                float bedX = cheekX + .028f * Mathf.Sign(guardX - railX);
                Box("Handrail lead-in foot plate", inside, new Vector3(bedX, 1.448f, leadPostZ),
                    new Vector3(.156f, .022f, .118f), frame);
                foreach (var offset in new[] { -.039f, .039f })
                    Cyl("Handrail lead-in anchor", inside, new Vector3(bedX, 1.464f, leadPostZ + offset), .009f, .010f, fixing);

                const float tubeWidth = .051f;
                var weldedTube = SquareRail(profile, tubeWidth);
                var shape = Group(inside, "Welded square tube");
                shape.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                shape.gameObject.AddComponent<MeshFilter>().sharedMesh = weldedTube;
                shape.gameObject.AddComponent<MeshRenderer>().sharedMaterial = frame;
                for (int i = 1; i < profile.Length; i++)
                {
                    var a = profile[i-1];
                    var b = profile[i];
                    var hit = Group(inside, "Handrail collision");
                    hit.SetPositionAndRotation((a+b)*.5f, Quaternion.LookRotation(b-a));
                    hit.gameObject.AddComponent<BoxCollider>().size = new Vector3(tubeWidth, tubeWidth, Vector3.Distance(a,b));
                }
                foreach (float z in new[] {-7.12f,-6.15f})
                {
                    var lowerSlope = profile[7];
                    float y = Mathf.Lerp(headY, lowerSlope.y, Mathf.InverseLerp(headZ, lowerSlope.z, z));
                    var collar = new Vector3(railX,y,z);
                    float mountX = y-.082f > 1.44f ? guardX : cheekX;
                    var seat = collar + new Vector3(0,-.082f,0);
                    var anchor = new Vector3(mountX,seat.y,z);
                    Box("Square bracket stem", inside, (collar+seat)*.5f,
                        new Vector3(.031f, collar.y-seat.y, .031f), frame);
                    Box("Square bracket return", inside, (seat+anchor)*.5f,
                        new Vector3(Mathf.Abs(seat.x-anchor.x), .031f, .031f), frame);
                    if (mountX == cheekX)
                        Box("Masonry anchor plate",inside,anchor,new Vector3(.023f,.087f,.082f),frame);
                }
                var end = profile.Last();
                var bottomAnchor = new Vector3(cheekX, end.y - .055f, end.z);
                var bottomSeat = new Vector3(railX, bottomAnchor.y, end.z);
                Box("Landing bracket stem", inside, (end + bottomSeat) * .5f,
                    new Vector3(.031f, end.y - bottomSeat.y, .031f), frame);
                Box("Landing bracket return", inside, (bottomSeat + bottomAnchor) * .5f,
                    new Vector3(Mathf.Abs(bottomSeat.x - bottomAnchor.x), .031f, .031f), frame);
                Box("Landing bracket wall plate", inside, bottomAnchor,
                    new Vector3(.023f, .066f, .082f), frame);
                BatchFrontage(inside,"B1Handrail"+side);
                Object.DestroyImmediate(weldedTube);
            }
        }

        static void MatchB1LandingPaving(Transform holder)
        {
            var surfaces = holder.GetComponentsInChildren<MeshRenderer>(true);
            var landing = surfaces.Single(r => r.name == "Entrance landing");
            landing.sharedMaterial = surfaces.Single(r => r.name == "Concrete step 1").sharedMaterial;
            // The sheltered landing carries wet slush in the surface shader. Keep it out of
            // the raised snow mesh so the street grid does not connect down the stair walls.
        }

        // Four flat faces with a mitered cross-section at each bend. No stacked elbows or exposed seams.
        static Mesh SquareRail(Vector3[] path, float width)
        {
            var rings = new Vector3[path.Length, 4];
            var previous = (path[1] - path[0]).normalized;
            var up = Mathf.Abs(previous.y) > .99f
                ? Vector3.back * Mathf.Sign(previous.y)
                : Vector3.ProjectOnPlane(Vector3.up, previous).normalized;
            for (int i = 0; i < path.Length; i++)
            {
                var next = i + 1 < path.Length ? (path[i+1] - path[i]).normalized : previous;
                var tangent = (previous+next).normalized;
                var vertical = Quaternion.FromToRotation(previous, tangent) * up;
                var lateral = Vector3.Cross(tangent, vertical);
                var bend = (next-previous).normalized;
                float elongation = 1f / Vector3.Dot(previous, tangent) - 1f;
                for (int c = 0; c < 4; c++)
                {
                    var offset = (lateral * (c == 0 || c == 3 ? -1 : 1)
                        + vertical * (c < 2 ? -1 : 1)) * (width*.5f);
                    rings[i,c] = path[i] + offset + bend * (Vector3.Dot(offset,bend) * elongation);
                }
                up = Quaternion.FromToRotation(previous,next) * up;
                previous = next;
            }

            var vertices = new System.Collections.Generic.List<Vector3>();
            var indices = new System.Collections.Generic.List<int>();
            var uv = new System.Collections.Generic.List<Vector2>();
            void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float metres)
            {
                int first = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
                indices.AddRange(new[]{first, first+2, first+1, first, first+3, first+2});
                uv.Add(Vector2.zero); uv.Add(Vector2.right);
                uv.Add(new Vector2(1, metres)); uv.Add(new Vector2(0, metres));
            }

            for (int i = 1; i < path.Length; i++)
            for (int c = 0; c < 4; c++)
            {
                int next = (c+1)%4;
                Face(rings[i-1,c],rings[i-1,next],rings[i,next],rings[i,c],Vector3.Distance(path[i-1],path[i]));
            }
            int last = path.Length-1;
            Face(rings[0,3],rings[0,2],rings[0,1],rings[0,0],1);
            Face(rings[last,0],rings[last,1],rings[last,2],rings[last,3],1);
            var mesh = new Mesh();
            mesh.SetVertices(vertices);
            mesh.SetTriangles(indices,0);
            mesh.SetUVs(0,uv);
            mesh.RecalculateNormals();
            return mesh;
        }
    }
}

