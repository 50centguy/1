using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BorderRepair.RepairProps
{
    /// <summary>The link lead: an old, taped plug on a cable from the bedside coupler, built in code and only there while it
    /// is in the player's hand. Local +Y is the way the pins point, the label is on -Z (towards the eyes); the body is about 8 cm long.</summary>
    internal sealed class SurgeryLinkPlug : System.IDisposable
    {
        const int Segments = 26, Sides = 8;
        readonly GameObject root;
        readonly List<Object> made = new List<Object>();
        readonly Material ring;
        readonly Light glow;
        readonly Mesh cable;
        readonly Vector3[] cableVerts = new Vector3[(Segments + 1) * Sides], cableNormals = new Vector3[(Segments + 1) * Sides];
        static readonly Color Amber = new Color(1f, .50f, .10f);

        public Vector3 Tail => root.transform.TransformPoint(new Vector3(0, -.058f, 0));

        public SurgeryLinkPlug(UnityEngine.SceneManagement.Scene scene)
        {
            root = new GameObject("Neural link plug (runtime only)");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            Material Mat(Color color, float metal, float smooth)
            {
                var m = new Material(lit) { hideFlags = HideFlags.HideAndDontSave };
                m.SetColor("_BaseColor", color); m.SetFloat("_Metallic", metal); m.SetFloat("_Smoothness", smooth);
                // A little of its own colour back, so it reads in the dark beside the lamp's cone.
                m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", color * .10f);
                made.Add(m);
                return m;
            }
            var body = Mat(new Color(.135f, .140f, .132f), .1f, .34f);
            var worn = Mat(new Color(.30f, .29f, .27f), .55f, .42f);
            var steel = Mat(new Color(.42f, .41f, .38f), .75f, .5f);
            var brass = Mat(new Color(.72f, .55f, .25f), .8f, .55f);
            var tape = Mat(new Color(.34f, .26f, .12f), 0, .15f);
            var rubber = Mat(new Color(.050f, .052f, .054f), 0, .28f);
            var paper = Mat(new Color(.56f, .53f, .43f), 0, .1f);
            var print = Mat(new Color(.06f, .06f, .055f), 0, .1f);
            ring = Mat(new Color(.22f, .12f, .03f), 0, .4f);

            Part("Body", body, m => Box(m, new Vector3(0, -.002f, 0), new Vector3(.022f, .036f, .015f), .005f));
            Part("Edges", worn, m => { Box(m, new Vector3(0, .031f, 0), new Vector3(.0205f, .0035f, .0135f), .0025f); Box(m, new Vector3(0, -.036f, 0), new Vector3(.0205f, .003f, .0135f), .002f); });
            Part("Grips", rubber, m => { for (int i = 0; i < 5; i++) for (int s = -1; s <= 1; s += 2) Box(m, new Vector3(s * .0221f, -.022f + i * .0062f, 0), new Vector3(.0012f, .0018f, .0105f), .0006f); });
            Part("Label", paper, m => Box(m, new Vector3(.0005f, .001f, -.0151f), new Vector3(.0112f, .0132f, .0005f), .0002f));
            Part("Print", print, m =>
            {
                for (int i = 0; i < 6; i++) Box(m, new Vector3(-.0063f + i * .0026f, .0100f, -.0157f), new Vector3(i % 3 == 1 ? .0005f : .0009f, .0020f, .0002f), .0001f);
                float[] widths = { .0075f, .0090f, .0052f, .0084f, .0040f };
                for (int i = 0; i < widths.Length; i++) Box(m, new Vector3(-.0092f + widths[i], .0052f - i * .0034f, -.0157f), new Vector3(widths[i], .0006f, .0002f), .0001f);
            });
            Part("Tape", tape, m => Box(m, new Vector3(0, -.0295f, 0), new Vector3(.0228f, .0060f, .0157f), .005f));
            Part("Collar", steel, m => Tube(m, .034f, .048f, .0138f, 0, 18));
            Part("Ring", ring, m => Tube(m, .0460f, .0500f, .0154f, 0, 18));
            Part("Sleeve", steel, m => Tube(m, .0500f, .0735f, .0102f, .0086f, 18));
            Part("Pins", brass, m =>
            {
                for (int i = 0; i < 6; i++) { float a = i * Mathf.PI / 3; Tube(m, .050f, .0765f, .0012f, 0, 6, Mathf.Cos(a) * .005f, Mathf.Sin(a) * .005f); }
                Tube(m, .050f, .0785f, .0016f, 0, 6);
            });
            Part("Strain relief", rubber, m => { for (int i = 0; i < 6; i++) Tube(m, -.0420f - i * .0030f, -.0398f - i * .0030f, .0112f - i * .0008f, 0, 12); Tube(m, -.060f, -.036f, .0070f, 0, 12); });

            cable = new Mesh { name = "Link cable", hideFlags = HideFlags.HideAndDontSave };
            cable.MarkDynamic();
            made.Add(cable);
            var triangles = new List<int>();
            for (int i = 0; i < Segments; i++)
                for (int s = 0; s < Sides; s++)
                {
                    int a = i * Sides + s, b = i * Sides + (s + 1) % Sides;
                    triangles.Add(a); triangles.Add(a + Sides); triangles.Add(b);
                    triangles.Add(b); triangles.Add(a + Sides); triangles.Add(b + Sides);
                }
            cable.vertices = cableVerts; cable.normals = cableNormals; cable.SetTriangles(triangles, 0);
            var lead = new GameObject("Lead");
            lead.transform.SetParent(root.transform, false);
            lead.AddComponent<MeshFilter>().sharedMesh = cable;
            Set(lead.AddComponent<MeshRenderer>(), rubber);

            glow = new GameObject("Plug light").AddComponent<Light>();
            glow.transform.SetParent(root.transform, false);
            glow.type = LightType.Point; glow.range = .55f; glow.shadows = LightShadows.None; glow.color = new Color(1f, .95f, .86f);
            root.SetActive(false);
        }

        public void Hide() { if (root != null && root.activeSelf) root.SetActive(false); }

        /// <param name="eye">Where the player's eyes are; the fill light stays up and to the left of the plug, as from the lamp.</param>
        public void Show(Vector3 at, Quaternion turn, Transform eye, Vector3 from, float led)
        {
            if (!root.activeSelf) root.SetActive(true);
            root.transform.SetPositionAndRotation(at, turn);
            glow.transform.position = at + eye.up * .15f - eye.right * .12f - eye.forward * .08f;
            glow.intensity = .06f;
            ring.SetColor("_EmissionColor", Amber * (.15f + 2.1f * led));
            Cable(Tail, -(turn * Vector3.up), from);
        }

        // Out of the tail along the plug, sagging, to the coupler.
        void Cable(Vector3 start, Vector3 along, Vector3 end)
        {
            float far = Vector3.Distance(start, end);
            Vector3 b = start + along * Mathf.Clamp(far * .35f, .10f, .40f), c = end + Vector3.up * Mathf.Clamp(far * .20f, .05f, .22f);
            b += Vector3.down * Mathf.Min(.10f, far * .2f);
            var inverse = root.transform.worldToLocalMatrix;
            Vector3 side = Vector3.zero;
            for (int i = 0; i <= Segments; i++)
            {
                float t = i / (float)Segments, m = 1 - t;
                var p = m * m * m * start + 3 * m * m * t * b + 3 * m * t * t * c + t * t * t * end;
                var tangent = (3 * m * m * (b - start) + 6 * m * t * (c - b) + 3 * t * t * (end - c)).normalized;
                if (tangent.sqrMagnitude < .5f) tangent = Vector3.down;
                if (i == 0) side = Vector3.Cross(tangent, Mathf.Abs(tangent.y) > .9f ? Vector3.right : Vector3.up).normalized;
                side = Vector3.ProjectOnPlane(side, tangent).normalized;
                var other = Vector3.Cross(tangent, side);
                for (int s = 0; s < Sides; s++)
                {
                    float a = s * 2 * Mathf.PI / Sides;
                    var n = side * Mathf.Cos(a) + other * Mathf.Sin(a);
                    cableVerts[i * Sides + s] = inverse.MultiplyPoint3x4(p + n * .0048f);
                    cableNormals[i * Sides + s] = inverse.MultiplyVector(n);
                }
            }
            cable.vertices = cableVerts; cable.normals = cableNormals;
            cable.RecalculateBounds();
        }

        void Part(string name, Material material, System.Action<Build> make)
        {
            var build = new Build();
            make(build);
            var mesh = new Mesh { name = "Link " + name, hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(build.verts); mesh.SetTriangles(build.tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            made.Add(mesh);
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            Set(go.AddComponent<MeshRenderer>(), material);
        }

        static void Set(MeshRenderer renderer, Material material)
        {
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
        }

        sealed class Build
        {
            public readonly List<Vector3> verts = new List<Vector3>();
            public readonly List<int> tris = new List<int>();

            /// <summary>A flat face with its own vertices (hard edges), wound to face along the given normal.</summary>
            public void Face(Vector3 outward, params Vector3[] p)
            {
                int at = verts.Count;
                verts.AddRange(p);
                bool flip = Vector3.Dot(Vector3.Cross(p[1] - p[0], p[2] - p[0]), outward) < 0;
                for (int i = 1; i < p.Length - 1; i++)
                {
                    tris.Add(at); tris.Add(at + (flip ? i + 1 : i)); tris.Add(at + (flip ? i : i + 1));
                }
            }
        }

        // A box with its edges cut off (c): six faces, twelve edges, eight corners.
        static void Box(Build m, Vector3 at, Vector3 half, float c)
        {
            c = Mathf.Min(c, Mathf.Min(half.x, Mathf.Min(half.y, half.z)) * .9f);
            Vector3 P(int axis, int sx, int sy, int sz)
            {
                // the corner's point lying on the face of this axis
                var v = new Vector3(sx * (half.x - (axis == 0 ? 0 : c)), sy * (half.y - (axis == 1 ? 0 : c)), sz * (half.z - (axis == 2 ? 0 : c)));
                return at + v;
            }
            for (int s = -1; s <= 1; s += 2)
            {
                m.Face(new Vector3(s, 0, 0), P(0, s, -1, -1), P(0, s, 1, -1), P(0, s, 1, 1), P(0, s, -1, 1));
                m.Face(new Vector3(0, s, 0), P(1, -1, s, -1), P(1, 1, s, -1), P(1, 1, s, 1), P(1, -1, s, 1));
                m.Face(new Vector3(0, 0, s), P(2, -1, -1, s), P(2, 1, -1, s), P(2, 1, 1, s), P(2, -1, 1, s));
                for (int r = -1; r <= 1; r += 2)
                {
                    m.Face(new Vector3(s, r, 0), P(0, s, r, -1), P(0, s, r, 1), P(1, s, r, 1), P(1, s, r, -1));
                    m.Face(new Vector3(s, 0, r), P(0, s, -1, r), P(0, s, 1, r), P(2, s, 1, r), P(2, s, -1, r));
                    m.Face(new Vector3(0, s, r), P(1, -1, s, r), P(1, 1, s, r), P(2, 1, s, r), P(2, -1, s, r));
                    for (int q = -1; q <= 1; q += 2) m.Face(new Vector3(s, r, q), P(0, s, r, q), P(1, s, r, q), P(2, s, r, q));
                }
            }
        }

        // A cylinder along Y from y0 to y1; inner > 0 leaves its top open, as a shell.
        static void Tube(Build m, float y0, float y1, float radius, float inner, int sides, float x = 0, float z = 0)
        {
            Vector3 P(float r, int i, float y) { float a = i * 2 * Mathf.PI / sides; return new Vector3(x + Mathf.Cos(a) * r, y, z + Mathf.Sin(a) * r); }
            var top = new Vector3[sides]; var bottom = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float a = (i + .5f) * 2 * Mathf.PI / sides;
                var outward = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                m.Face(outward, P(radius, i, y0), P(radius, i + 1, y0), P(radius, i + 1, y1), P(radius, i, y1));
                top[i] = P(radius, i, y1); bottom[i] = P(radius, i, y0);
                if (inner > 0)
                {
                    m.Face(Vector3.up, P(inner, i, y1), P(inner, i + 1, y1), P(radius, i + 1, y1), P(radius, i, y1));
                    m.Face(-outward, P(inner, i, y0), P(inner, i + 1, y0), P(inner, i + 1, y1), P(inner, i, y1));
                }
            }
            m.Face(Vector3.down, bottom);
            if (inner <= 0) m.Face(Vector3.up, top);
        }

        public void Dispose()
        {
            foreach (var o in made) if (o != null) Object.Destroy(o);
            if (root != null) Object.Destroy(root);
        }
    }
}
