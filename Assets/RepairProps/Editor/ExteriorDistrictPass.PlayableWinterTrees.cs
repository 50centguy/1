using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.EditorTools
{
    public static partial class ExteriorDistrictPass
    {
        const string WinterTreesRoot = "Dormant street trees";
        const string WinterPavementRoot = "Winter street - tree pits and service apron";

        static void WinterStreetTrees(Transform holder)
        {
            var planting = Group(holder, WinterTreesRoot);
            var streetscape = Group(holder, WinterPavementRoot);
            var grain = AssetDatabase.LoadAssetAtPath<Texture2D>(PlayableDir + "/Textures/Street_Wood.png");
            var bark = Lit("Winter tree - weathered bark", Hex("#66594D"), .16f, 0, grain);
            var snow = Lit("Winter tree - banked powder", Hex("#BFCBCD"), .22f);
            var stone = StreetFinish("Street_wall_-_cornice__dark_concrete");
            var iron = StreetFinish("Street_detail_-_old_teal_frame");
            var metal = StreetFinish("Street_detail_-_faded_enamel");
            var soil = Lit("Winter street - frozen soil", Hex("#49443C"), .14f, 0, grain);
            Plant("West", new Vector3(-8.65f, 1.35f, -6.68f), 744, .91f, 50f, true);
            Plant("East", new Vector3(11.75f, 1.35f, -7.20f), 132, .91f, 64f, false);

            var service = Group(streetscape, "Wall-side parcel stack");
            Crate(new Vector3(-9.55f, 1.35f, -4.16f), .66f, .42f);
            Crate(new Vector3(-8.77f, 1.35f, -4.21f), .53f, .35f);
            Crate(new Vector3(-9.52f, 1.77f, -4.14f), .51f, .31f);
            BatchFrontage(service, "WinterParcelStack");

            var paving = holder.GetComponentsInChildren<Renderer>(true)
                .Where(r => r.sharedMaterial && r.sharedMaterial.shader.name == "BorderRepair/Exterior/Surface"
                    && r.sharedMaterial.GetFloat("_Kind") == 1 && r.bounds.min.z < -4f && r.bounds.max.y < 1.9f).ToArray();
            foreach (var group in paving.GroupBy(r => r.sharedMaterial))
            {
                var source = group.Key;
                var material = source;
                if (source.GetFloat("_PortPaving") < .5f)
                {
                    material = new Material(source);
                    material.SetFloat("_PortPaving", 1);
                    material = Save("Port paving - " + source.name, material);
                }
                foreach (var r in group) r.sharedMaterial = material;
            }
            // The painted legacy paths double up with the packed-snow path now drawn by the pavement.
            foreach (var path in holder.GetComponentsInChildren<MeshRenderer>(true)
                .Where(r => r.name == "Trampled path - B1 to berth 04" || r.name == "Trampled path - court branch"))
                path.enabled = false;
            var ground = holder.gameObject.scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<Berth04SnowGround>(true)).FirstOrDefault();
            if (ground && ground.layer)
            {
                ground.layer.SetFloat("_PortPaving", 1);
                EditorUtility.SetDirty(ground.layer);
            }

            void Crate(Vector3 foot, float width, float height)
            {
                Box("Parcel case", service, foot + Vector3.up * height * .5f,
                    new Vector3(width, height, .56f), metal).AddComponent<BoxCollider>();
                Box("Folded parcel lid", service, foot + Vector3.up * (height - .026f),
                    new Vector3(width + .035f, .064f, .59f), iron);
                Box("Handle recess", service, foot + new Vector3(0, height * .65f, -.291f),
                    new Vector3(width * .30f, .068f, .039f), stone);
            }

            void Plant(string end, Vector3 foot, int seed, float scale, float yaw, bool wide)
            {
                var tree = Group(planting, end + " pavement tree");
                tree.SetPositionAndRotation(foot, Quaternion.Euler(0, yaw, 0));
                tree.localScale = Vector3.one * scale;
                var mesh = new BareCrown(seed, wide).Build();
                mesh.name = "WinterTree_" + end;
                string path = PlayableDir + "/" + mesh.name + ".asset";
                var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (saved == null) { AssetDatabase.CreateAsset(mesh, path); saved = mesh; }
                else { EditorUtility.CopySerialized(mesh, saved); EditorUtility.SetDirty(saved); Object.DestroyImmediate(mesh); }
                tree.gameObject.AddComponent<MeshFilter>().sharedMesh = saved;
                tree.gameObject.AddComponent<MeshRenderer>().sharedMaterials = new[] { bark, snow };
                var trunk = tree.gameObject.AddComponent<CapsuleCollider>();
                trunk.center = new Vector3(-.085f, 1.12f, .025f);
                trunk.radius = .23f;
                trunk.height = 2.24f;

                // Low granite surround and two old rail hoops sit inside the tree's existing footprint.
                var pit = Group(streetscape, end + " street tree pit");
                Box("Frozen planting bed", pit, foot + Vector3.up * .065f, new Vector3(1.52f,.15f,1.23f),soil);
                foreach (float sign in new[]{-1f,1f})
                {
                    Box("Granite bed edge",pit,foot+new Vector3(sign*.756f,.105f,0),new Vector3(.10f,.20f,1.24f),stone);
                    Box("Granite bed edge",pit,foot+new Vector3(0,.107f,sign*.604f),new Vector3(1.54f,.20f,.10f),stone);
                    float x = sign * .51f;
                    var a = foot + new Vector3(x-.15f,.17f,-.57f);
                    var b = a + Vector3.up*.34f;
                    var c = b + Vector3.right*.30f;
                    var e = c - Vector3.up*.34f;
                    Rod("Tree rail",pit,a,b,.027f,iron);
                    Rod("Tree rail",pit,b,c,.027f,iron);
                    Rod("Tree rail",pit,c,e,.027f,iron);
                }
                var footprint = Group(pit, "Tree bed and rail footprint");
                footprint.position = foot + new Vector3(0,.25f,-.03f);
                footprint.gameObject.AddComponent<BoxCollider>().size = new Vector3(1.59f,.50f,1.27f);
                // Small ploughed banks along the border, with the tree emerging from the soil.
                for (int i = 0; i < 4; i++)
                    Sphere("Snow bank at roots", pit, foot + new Vector3(-.48f + i*.31f,.145f,-.33f + .08f*Mathf.Sin(i*2)), .17f, snow)
                        .transform.localScale = new Vector3(.42f,.15f+i*.015f,.41f);
                BatchFrontage(pit,"WinterTreePit"+end);
            }
        }

        sealed class BareCrown
        {
            readonly System.Random random;
            readonly bool wide;
            readonly List<Vector3> vertices = new();
            readonly List<Vector2> uv = new();
            readonly List<int> wood = new();
            readonly List<int> powder = new();

            public BareCrown(int seed, bool wide)
            {
                random = new System.Random(seed);
                this.wide = wide;
            }

            float Range(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());
            static Vector3 Bearing(float degrees) => Quaternion.Euler(0,degrees,0)*Vector3.forward;

            public Mesh Build()
            {
                // Slight lean at ground level, a countercurve above the first branch and an off-centre leader.
                var stem = new[] { new Vector3(0,-.12f,0),new Vector3(-.05f,.47f,.025f),
                    new Vector3(-.23f,1.32f,.08f),new Vector3(-.22f,2.04f,.13f),new Vector3(.02f,2.79f,.125f),
                    new Vector3(.24f,3.37f,.02f),new Vector3(.38f,3.91f,-.11f),new Vector3(.49f,4.40f,-.19f) };
                var trunk = new Limb(stem, new[]{.27f,.19f,.154f,.132f,.108f,.077f,.052f,.008f});
                Tube(trunk, 32, 12);
                float angle = wide ? 95 : 12;
                var heights = new[]{.49f,.55f,.63f,.71f,.78f,.86f,.95f};
                var lengths = wide ? new[]{1.75f,1.5f,1.92f,1.24f,1.56f,.92f,1.10f}
                    : new[]{1.36f,1.67f,1.34f,1.65f,1.15f,1.32f,.95f};
                for (int i=0; i<heights.Length; i++)
                {
                    angle += Range(105,151);
                    Grow(trunk.At(heights[i]),angle,Range(12,37),lengths[i],.112f-i*.0107f,3);
                }

                var mesh = new Mesh();
                mesh.SetVertices(vertices);
                mesh.SetUVs(0, uv);
                mesh.subMeshCount = 2;
                mesh.SetTriangles(wood, 0);
                mesh.SetTriangles(powder, 1);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }

            void Grow(Vector3 origin, float heading, float rise, float length, float radius, int depth)
            {
                var bearing = Bearing(heading);
                var side = Vector3.Cross(Vector3.up,bearing);
                float bow = length * Range(-.36f,.36f);
                float roll = length * Range(-.17f,.16f);
                float lift = Mathf.Tan(Mathf.Clamp(rise,5,62)*Mathf.Deg2Rad);
                var points = new[] { origin,
                    origin + bearing*(length*.23f) + side*bow*.55f + Vector3.up*(length*lift*.34f+roll),
                    origin + bearing*(length*.55f) + side*bow + Vector3.up*(length*lift*.52f+roll*.32f),
                    origin + bearing*(length*.79f) + side*bow*.62f + Vector3.up*(length*lift*.72f-roll*.60f),
                    origin + bearing*length + side*bow*.19f + Vector3.up*(length*lift-roll*.34f) };
                float tip = depth > 0 ? radius*.30f : .0017f;
                var limb = new Limb(points,new[]{radius,radius*.87f,radius*.69f,radius*.49f,tip});
                int rings = depth >= 2 ? 15 : depth == 1 ? 9 : 5;
                Tube(limb, rings, depth >= 2 ? 9 : 5);
                if (depth == 0) return;

                float fork = Range(.43f,.67f);
                if (depth >= 2 || radius > .023f && Range(0,1) < .45f)
                {
                    Drift(limb,fork,Range(.13f,.24f));
                    if (depth == 3) Drift(limb,Range(.19f,.29f),Range(.09f,.13f));
                }

                float sideSign = Range(0,1)<.5f ? -1 : 1;
                Grow(limb.At(.88f),heading+Range(-23,23),rise+Range(5,22),length*Range(.51f,.73f),radius*.37f,depth-1);
                Grow(limb.At(fork),heading+sideSign*Range(34,71),rise+Range(-8,26),length*Range(.43f,.71f),radius*.62f,depth-1);
                if (depth>=2 && Range(0,1)<.7f)
                    Grow(limb.At(Range(.31f,.51f)),heading-sideSign*Range(38,82),rise+Range(10,31),length*Range(.32f,.48f),radius*.37f,depth-1);
            }

            sealed class Limb
            {
                readonly Vector3[] points;
                readonly float[] radii;
                public Limb(Vector3[] points, float[] radii) { this.points=points; this.radii=radii; }

                public Vector3 At(float t)
                {
                    float p = Mathf.Clamp01(t) * (points.Length-1);
                    int i = Mathf.Min((int)p,points.Length-2);
                    float u = p-i;
                    var a = points[Mathf.Max(0,i-1)];
                    var b = points[i];
                    var c = points[i+1];
                    var d = points[Mathf.Min(i+2,points.Length-1)];
                    return b + .5f*u*((c-a)+u*((2*a-5*b+4*c-d)+u*(-a+3*b-3*c+d)));
                }

                public float Radius(float t)
                {
                    float p = Mathf.Clamp01(t)*(points.Length-1);
                    int i = Mathf.Min((int)p,points.Length-2);
                    return Mathf.Lerp(radii[i],radii[i+1],p-i);
                }

                public Vector3 Axis(float t) => (At(t+.003f)-At(t-.003f)).normalized;
            }

            void Tube(Limb limb, int rings, int sides)
            {
                int first = vertices.Count;
                var axis = limb.Axis(0);
                var normal = Vector3.ProjectOnPlane(Mathf.Abs(axis.y)<.94f ? Vector3.up : Vector3.forward,axis).normalized;
                float distance = 0;
                for (int ring=0; ring<=rings; ring++)
                {
                    float t = ring/(float)rings;
                    var at = limb.At(t);
                    if (ring>0) distance += Vector3.Distance(at,limb.At((ring-1)/(float)rings));
                    var next = limb.Axis(t);
                    normal = Quaternion.FromToRotation(axis,next)*normal;
                    axis = next;
                    var cross = Vector3.Cross(axis,normal);
                    for (int i=0; i<sides; i++)
                    {
                        float a = i * Mathf.PI * 2/sides;
                        float bark = 1+.07f*Mathf.Cos(3*a+t*5)+.025f*Mathf.Sin(5*a+t*9);
                        vertices.Add(at+(normal*Mathf.Cos(a)+cross*Mathf.Sin(a))*(limb.Radius(t)*bark));
                        uv.Add(new Vector2(i/(float)sides,distance*.9f));
                        if (ring==0) continue;
                        int v = first+(ring-1)*sides+i, n = first+(ring-1)*sides+(i+1)%sides;
                        Quad(wood,v,n,n+sides,v+sides);
                    }
                }
                int tip = first+rings*sides;
                for (int i=1; i<sides-1; i++) { wood.Add(tip); wood.Add(tip+i); wood.Add(tip+i+1); }
            }

            void Drift(Limb limb, float peak, float halfLength)
            {
                if (limb.Axis(peak).y > .83f) return;
                int first = vertices.Count;
                float width = Range(1.05f,1.56f), asymmetry = Range(-.2f,.2f), phase = Range(0,6);
                const int rings = 13, sides = 12;
                for (int ring=0; ring<=rings; ring++)
                {
                    float x = 2f * ring/rings - 1;
                    float t = peak + x * halfLength * (1+asymmetry*x);
                    var axis = limb.Axis(t);
                    var up = Vector3.ProjectOnPlane(Vector3.up,axis).normalized;
                    var cross = Vector3.Cross(axis,up);
                    var at = limb.At(t);
                    float radius = limb.Radius(t);
                    float mound = Mathf.Pow(Mathf.Max(0, 1-x*x), .62f);
                    for (int side=0; side<=sides; side++)
                    {
                        float u = 2f*side/sides-1;
                        float angle = u*(.20f+width*mound) + .17f*Mathf.Sin(x*3+phase);
                        float shoulder = Mathf.Pow(Mathf.Max(0,1-u*u),.68f);
                        float lobes = .91f+.15f*Mathf.Cos(x*8+u*4+phase);
                        float snowDepth = radius * (mound*shoulder*lobes*1.13f-.12f);
                        vertices.Add(at+(up*Mathf.Cos(angle)+cross*Mathf.Sin(angle))*(radius+snowDepth));
                        uv.Add(new Vector2(u,x));
                        if (ring==0 || side==0) continue;
                        int v = first+(ring-1)*(sides+1)+side-1;
                        Quad(powder,v,v+1,v+sides+2,v+sides+1);
                    }
                }
            }

            static void Quad(List<int> faces, int a, int b, int c, int d)
            {
                faces.Add(a); faces.Add(b); faces.Add(c);
                faces.Add(a); faces.Add(c); faces.Add(d);
            }
        }
    }
}

