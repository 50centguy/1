using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BorderRepair.RepairProps
{
    [DisallowMultipleComponent]
    public sealed class NightShiftProps : MonoBehaviour
    {
        public Transform Deck { get; private set; }
        public Transform Cup { get; private set; }
        public Transform Coaster { get; private set; }

        // Authoring dimensions are in millimetres. All public roots have unit scale.
        const float Metre = .001f;
        static readonly Quaternion Front = Quaternion.Euler(90, 0, 0); // lathe axis faces +Z
        static readonly Quaternion Top = Quaternion.Euler(-90, 0, 0);  // panel face points up
        static readonly Vector2[] InnerWall =
        {
            new Vector2(28, 5), new Vector2(30.6f, 6.4f), new Vector2(32, 10),
            new Vector2(36.5f, 78), new Vector2(36.6f, 82)
        };

        readonly List<Object> owned = new List<Object>();
        readonly Transform[] reels = new Transform[2];
        Transform playKey, water, grip;
        Material lamp, liquid;
        bool playing, gripped;
        float fill = .72f;

        public void Build()
        {
            if (Deck != null) return;
            Deck = Child(transform, "Portable cassette deck");
            Cup = Child(transform, "Enamel mug");
            Coaster = Child(transform, "Cork coaster");
            SolidBox(Deck, new Vector3(0, 52.5f, 0), new Vector3(180, 105, 70));
            SolidBox(Cup, new Vector3(15, 42.5f, 0), new Vector3(110, 85, 80));

            MakeDeck();
            MakeCup();
            MakeCoaster();
            MakeGrip();
            SetPlaying(playing);
            SetWater(fill);
            SetGripped(gripped);
        }

        public void SetPlaying(bool value)
        {
            playing = value;
            if (lamp == null) return;
            Color lens = value ? new Color32(248, 184, 87, 255) : new Color32(111, 76, 43, 255);
            lamp.SetColor("_BaseColor", lens);
            lamp.SetColor("_EmissionColor", value ? lens.linear * 1.5f : Color.black);
            playKey.localPosition = Vector3.down * (value ? .0025f : 0);
        }

        public void SetWater(float fraction)
        {
            fill = float.IsNaN(fraction) ? 0 : Mathf.Clamp01(fraction);
            if (water == null) return;
            water.gameObject.SetActive(fill > 0);
            float level = Mathf.Lerp(InnerWall[0].y + .2f, 80, fill);
            int i = 1;
            while (level > InnerWall[i].y) i++;
            Vector2 low = InnerWall[i - 1], high = InnerWall[i];
            float radius = Mathf.Lerp(low.x, high.x, Mathf.InverseLerp(low.y, high.y, level));
            water.localPosition = Vector3.up * (level * Metre);
            water.localScale = new Vector3(radius, 1, radius);
        }

        // Water as poured; tea darkens it as it steeps (B1Vessel).
        public void SetLiquidColour(Color colour)
        {
            if (liquid == null) return;
            liquid.SetColor("_BaseColor", colour);
        }

        public void SetGripped(bool value)
        {
            gripped = value;
            if (grip != null) grip.gameObject.SetActive(value);
        }

        void Update()
        {
            if (!playing || reels[0] == null || reels[1] == null) return;
            float step = Time.deltaTime * 145;
            reels[0].Rotate(Vector3.forward, step, Space.Self);
            reels[1].Rotate(Vector3.forward, step * .79f, Space.Self);
        }

        void MakeDeck()
        {
            Material shell = Finish("Graphite ABS", 0x424649, .10f, .38f);
            Material shadow = Finish("Black moulding", 0x202326, .03f, .28f);
            Material trim = Finish("Satin gunmetal", 0x64696A, .48f, .46f);
            Material ink = Finish("Bone silkscreen", 0xE0D8BC, .02f, .37f);
            Material oxide = Finish("Wound oxide tape", 0x56392C, .18f, .54f);
            Material label = Finish("Faded ochre label", 0xB08650, .02f, .32f);
            var b = new Geometry();

            // Two moulded halves with the parting line continuing around the back.
            b.Slab(shadow, V(0, 50, -12), 177, 92, 8, 9, 1);
            b.Slab(shell, V(0, 50, -24), 179, 93, 20, 9, 2.4f);
            b.Slab(shell, V(0, 50, 10), 180, 94, 41, 9.5f, 2.6f);
            foreach (int x in new[] { -67, 67 })
                foreach (int z in new[] { -21, 19 })
                    b.Slab(shadow, V(x, 2.1f, z), 23, 12, 4.2f, 4, .8f, Top);
            b.Slab(shadow, V(14, 45, -34.2f), 107, 52, .6f, 3, .2f);
            b.Slab(shell, V(14, 45, -34.52f), 104, 49, .4f, 2.4f, .15f);
            for (int i = 0; i < 3; i++)
                b.Slab(trim, V(14, 57 + i * 2, -34.8f), 18, .8f, .4f, .3f, .12f);

            // A front-loading door with a paper cassette label, exposed winding and clear lens.
            b.Slab(shadow, V(29, 51, 30.2f), 110, 72, 3.2f, 5, 1);
            b.Slab(trim, V(29, 51, 31.6f), 106, 68, 1.8f, 4, .65f);
            b.Slab(shadow, V(29, 51, 32.4f), 99, 56, 1, 3, .4f);
            b.Bezel(trim, V(29, 51, 32.4f), 101, 59, 4, 2.3f, 2.6f);
            b.Slab(shell, V(29, 51, 32.9f), 91, 49, .65f, 3.5f, .22f);
            b.Slab(ink, V(29, 68, 33.25f), 80, 7, .32f, 1.1f, .1f);
            b.Slab(label, V(29, 64.8f, 33.46f), 80, 1.6f, .15f, .5f, .05f);
            // Two ruled strokes on the writable strip and a side marker.
            b.Slab(trim, V(31, 67.6f, 33.46f), 45, .55f, .12f, .2f, .04f);
            b.Slab(shadow, V(65, 68.2f, 33.46f), 5, 3.1f, .12f, .4f, .04f);
            b.Slab(shadow, V(29, 51, 33.26f), 76, 25.3f, .46f, 8, .2f);
            b.Slab(oxide, V(29, 40.3f, 33.54f), 40, .9f, .18f, .4f, .08f);

            for (int i = 0; i < 2; i++)
            {
                float x = i == 0 ? 49 : 9;
                float r = i == 0 ? 9.2f : 11.7f;
                b.Lathe(oxide, V(x, 51, 33.5f), Front, 40, P(0, 0), P(r, 0), P(r, .3f), P(r - .4f, .5f), P(0, .5f));
                b.Lathe(shadow, V(x, 51, 34), Front, 32, P(0, 0), P(7, 0), P(7, .12f), P(0, .12f));
                reels[i] = Child(Deck, i == 0 ? "Supply hub" : "Take-up hub");
                reels[i].localPosition = V(x, 51, 34.12f) * Metre;
                var hub = new Geometry();
                hub.Lathe(ink, Vector3.zero, Front, 32, P(6.7f, 0), P(6.7f, .3f), P(6.3f, .45f), P(4.9f, .45f), P(4.8f, 0));
                hub.Lathe(trim, Vector3.zero, Front, 20, P(2.7f, 0), P(2.7f, .3f), P(1.2f, .3f), P(1.2f, 0));
                for (int spoke = 0; spoke < 3; spoke++)
                {
                    Quaternion turn = Quaternion.AngleAxis(spoke * 120 + i * 32, Vector3.forward);
                    hub.Slab(ink, turn * V(0, 4, .13f), 1.8f, 3.7f, .28f, .45f, .1f, turn);
                }
                Render(reels[i], hub);
            }

            // Slotted grille over a recessed speaker. The round cone changes the depth behind the bars.
            b.Slab(shadow, V(-55, 53, 30.5f), 51, 63, 2, 4.5f, .8f);
            b.Lathe(shell, V(-55, 54, 31.5f), Front, 40, P(0, .1f), P(8, .1f), P(10, .45f),
                P(19, .12f), P(20.5f, .65f), P(22, .35f), P(22.5f, 0));
            for (int i = -7; i <= 7; i++)
            {
                float width = 46 - Mathf.Max(0, Mathf.Abs(i) - 5) * 2;
                b.Slab(shell, V(-55, 54 + i * 3.65f, 32.25f), width, 1.85f, 1.6f, .9f, .42f);
            }
            b.Slab(shadow, V(-43, 16, 30.7f), 13, 5.6f, 1.5f, 2.2f, .6f);
            lamp = Finish("Amber play lens", 0x6F4C2B, .06f, .77f);
            lamp.EnableKeyword("_EMISSION");
            b.Slab(lamp, V(-43, 16, 31.6f), 9, 2.9f, 1.2f, 1.3f, .5f);
            foreach (int x in new[] { -81, 81 })
                foreach (int y in new[] { 12, 88 })
                {
                    b.Lathe(trim, V(x, y, 30.4f), Front, 12, P(2, 0), P(1.8f, .45f), P(0, .45f));
                    b.Slab(shadow, V(x, y, 30.88f), 2.2f, .55f, .14f, .2f, .05f, Quaternion.Euler(0, 0, 30));
                }

            // Mechanical keys on the top shoulder; their glyphs follow the moving key.
            b.Slab(shadow, V(16, 96.7f, 6), 115, 23, 3, 3, .9f, Top);
            Vector3 dial = V(-64, 97, 5);
            b.Lathe(shadow, dial, Quaternion.identity, 36, P(10, -.4f), P(10, .8f), P(9, 1.4f),
                P(8.5f, 1.4f), P(8.5f, 5.3f), P(7.5f, 6.2f), P(0, 6.2f));
            for (int i = 0; i < 20; i++)
            {
                Quaternion turn = Quaternion.AngleAxis(i * 18, Vector3.up);
                b.Slab(trim, dial + turn * V(0, 3.4f, 8.36f), .85f, 3.4f, .48f, .27f, .13f, turn);
            }
            b.Slab(ink, dial + V(0, 6.22f, 4.2f), 1.4f, 4.6f, .16f, .45f, .05f, Top);
            playKey = Child(Deck, "Latching play key");
            var movingKey = new Geometry();
            for (int key = 0; key < 5; key++)
            {
                float x = 60 - key * 22;
                var keys = key == 2 ? movingKey : b;
                keys.Slab(key == 2 ? trim : shell, V(x, 100.95f, 6), 19.5f, 18, 8, 2.5f, 1.3f, Top);
                Vector3 mark = V(x, 104.95f, 6);
                if (key == 2) Chevron(keys, ink, mark, -1);
                else if (key < 2)
                {
                    int dir = key == 0 ? 1 : -1;
                    Chevron(keys, ink, mark + Vector3.right * 2, dir);
                    Chevron(keys, ink, mark - Vector3.right * 2, dir);
                }
                else if (key == 3) keys.Slab(ink, mark, 5, 5, .08f, .4f, .03f, Top);
                else for (int bar = -1; bar <= 1; bar += 2)
                    keys.Slab(ink, mark + Vector3.right * (bar * 1.7f), 1.8f, 5, .08f, .45f, .03f, Top);
            }
            Render(playKey, movingKey);
            Render(Deck, b);

            Material acrylic = Finish("Clear cassette window", 0xC3D0D1, .03f, .86f, .10f);
            var lens = new Geometry();
            // Only the front optical surface is visible inside the bezel.
            lens.Panel(acrylic, V(29, 51, 34.86f), 97, 55, 2);
            Render(Child(Deck, "Cassette window"), lens, false);
        }

        static void Chevron(Geometry g, Material ink, Vector3 mark, int direction)
        {
            Vector3 a = mark + V(-direction * 2, .05f, -2.7f);
            Vector3 b = mark + V(-direction * 2, .05f, 2.7f);
            Vector3 c = mark + V(direction * 2, .05f, 0);
            if (direction > 0) g.Triangle(ink, a, b, c);
            else g.Triangle(ink, b, a, c);
        }

        void MakeCup()
        {
            Material enamel = Finish("Warm ivory enamel", 0xE7DEBF, .05f, .68f);
            Material rim = Finish("Ink blue rolled rim", 0x2E3C42, .28f, .68f);
            var b = new Geometry();
            var section = new List<Vector2>
            {
                P(0, 1.3f), P(27, 1.3f), P(28.5f, 0), P(31, 0), P(32.1f, 1.1f),
                P(33.4f, 5), P(34.4f, 11), P(38.7f, 77), P(38.8f, 81.5f)
            };
            for (int i = InnerWall.Length - 1; i >= 0; i--) section.Add(InnerWall[i]);
            section.Add(P(0, 5));
            b.Lathe(enamel, Vector3.zero, Quaternion.identity, 64, section.ToArray());
            b.Lathe(rim, Vector3.zero, Quaternion.identity, 64, P(38.6f, 80), P(39.5f, 80.5f),
                P(40, 81.8f), P(39.9f, 83.3f), P(39, 84.55f), P(37.6f, 85), P(36.4f, 84.6f),
                P(35.7f, 83.5f), P(35.7f, 82.4f), P(36.65f, 80.9f));
            // A flattened enamel strap with flared welded ends. The clear opening takes two fingers.
            b.Sweep(enamel, Vector3.forward, .61f,
                K(35.2f, 68, 0, 6.8f), K(42, 70, 0, 5.8f), K(54, 71, 0, 5.5f),
                K(63, 65, 0, 5.5f), K(66, 52, 0, 5.5f), K(63, 37, 0, 5.5f),
                K(54, 26, 0, 5.5f), K(44, 22.5f, 0, 5.7f), K(33, 24, 0, 6.8f));
            Render(Cup, b);

            water = Child(Cup, "Water surface");
            var surface = new Geometry();
            // Unit radius for SetWater; the raised meniscus meets the tapered inner wall.
            liquid = Finish("Water", 0x9CBABA, .02f, .94f, .46f);
            surface.Lathe(liquid, Vector3.zero,
                Quaternion.identity, 64, P(1.009f, .60f), P(.985f, .23f), P(.945f, .03f), P(0, 0));
            Render(water, surface, false);
        }

        void MakeCoaster()
        {
            Material cork = Finish("Pressed cork", 0xC1A179, 0, .17f);
            const int size = 128;
            var grain = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = "Cork granules", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear,
                hideFlags = HideFlags.DontSave
            };
            owned.Add(grain);
            var pixels = new Color32[size * size];
            var random = new System.Random(7301);
            // Periodic seed cells keep the cut granules continuous across the UV seam.
            const int cells = 16;
            var seeds = new Vector2[cells, cells];
            var shades = new float[cells, cells];
            for (int x = 0; x < cells; x++)
                for (int y = 0; y < cells; y++)
                {
                    seeds[x, y] = P(.15f + (float)random.NextDouble() * .7f, .15f + (float)random.NextDouble() * .7f);
                    shades[x, y] = Mathf.Lerp(.58f, 1, (float)random.NextDouble());
                }
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = P(x * cells / (float)size, y * cells / (float)size);
                    float nearest = float.MaxValue, second = float.MaxValue, shade = 1;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int col = Mathf.FloorToInt(p.x) + dx, row = Mathf.FloorToInt(p.y) + dy;
                            int u = (col + cells) % cells, v = (row + cells) % cells;
                            float dist = (P(col, row) + seeds[u, v] - p).sqrMagnitude;
                            if (dist < nearest) { second = nearest; nearest = dist; shade = shades[u, v]; }
                            else second = Mathf.Min(second, dist);
                        }
                    float tone = shade + .09f * (float)random.NextDouble() - .07f * Mathf.Clamp01(1 - (second - nearest) * 11);
                    pixels[y * size + x] = new Color(tone, tone * .93f, tone * .82f);
                }
            grain.SetPixels32(pixels);
            grain.Apply(true, true);
            cork.SetTexture("_BaseMap", grain);
            var b = new Geometry();
            b.Lathe(cork, Vector3.zero, Quaternion.identity, 64, P(0, 0), P(46, 0), P(47.5f, 1),
                P(47.5f, 4.2f), P(46.5f, 5.2f), P(42, 5.2f), P(41.3f, 4.75f), P(40.6f, 5), P(0, 5));
            Render(Coaster, b);
        }

        void MakeGrip()
        {
            grip = Child(Cup, "Gloved right hand");
            Material leather = Finish("Worn charcoal glove", 0x514D46, .03f, .34f);
            Material knit = Finish("Ribbed wrist gasket", 0x333838, 0, .22f);
            Material cloth = Finish("Faded work jacket", 0x495558, 0, .20f);
            var b = new Geometry();
            b.Sweep(cloth, Vector3.up, .81f, K(119, -6, -66, 23), K(113, 0, -55, 23),
                K(102, 9, -40, 19), K(95, 14, -33, 18));
            b.Sweep(knit, Vector3.up, .78f, K(99, 12, -37, 19), K(95, 15, -32, 19),
                K(90, 19, -26, 17.5f), K(87, 22, -23, 17));
            b.Sweep(leather, Vector3.up, .57f, K(92, 18, -28, 16), K(84, 25, -19, 18),
                K(78, 35, -10, 23), K(74, 43, 0, 23), K(72, 45, 7, 17), K(69, 46, 11, 11));
            // The fingertips return through the handle towards the palm; the pinky supports the lower bend.
            for (int i = 0; i < 4; i++)
            {
                float y = 58 - i * 10.5f, r = 5.4f - i * .33f;
                float bend = i == 3 ? 5 : 0;
                b.Sweep(leather, Vector3.up, .94f, K(74, y - 3, 1, r * 1.2f), K(70, y, 9, r * 1.12f),
                    K(63, y + 1, 13, r), K(56 - bend, y, 10, r), K(54 - bend, y - 1, 3, r * .94f),
                    K(55 - bend, y - 2, -3, r * .85f), K(58 - bend, y - 2, -5, r * .46f));
            }
            b.Sweep(leather, Vector3.up, .91f, K(83, 44, -14, 9), K(77, 55, -10, 8),
                K(69, 64, -6, 7), K(62, 70, -2, 6.5f), K(54, 74, 1, 5.9f), K(49, 73, 2, 3));
            Render(grip, b);
        }

        static Transform Child(Transform parent, string label)
        {
            var child = new GameObject(label) { layer = parent.gameObject.layer };
            child.transform.SetParent(parent, false);
            return child.transform;
        }

        static void SolidBox(Transform root, Vector3 centre, Vector3 size)
        {
            var box = root.gameObject.AddComponent<BoxCollider>();
            box.center = centre * Metre;
            box.size = size * Metre;
        }

        Material Finish(string label, int rgb, float metallic, float gloss, float alpha = 1)
        {
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = label, hideFlags = HideFlags.DontSave };
            owned.Add(mat);
            mat.SetColor("_BaseColor", new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, (byte)Mathf.RoundToInt(alpha * 255)));
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", gloss);
            if (alpha < 1)
            {
                mat.SetFloat("_Surface", 1);
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite", 0);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.renderQueue = (int)RenderQueue.Transparent;
            }
            return mat;
        }

        void Render(Transform root, Geometry geometry, bool castShadows = true)
        {
            var mesh = new Mesh { name = root.name, hideFlags = HideFlags.DontSave };
            owned.Add(mesh);
            geometry.Write(mesh);
            root.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = root.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = geometry.Materials.ToArray();
            if (!castShadows) renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        void OnDestroy()
        {
            // The controller may have reparented a held mug or removed this component alone.
            if (Deck != null) Release(Deck.gameObject);
            if (Cup != null) Release(Cup.gameObject);
            if (Coaster != null) Release(Coaster.gameObject);
            foreach (Object asset in owned) if (asset != null) Release(asset);
            owned.Clear();
        }

        static void Release(Object item)
        {
            if (Application.isPlaying) Destroy(item);
            else DestroyImmediate(item);
        }

        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
        static Vector2 P(float radius, float height) => new Vector2(radius, height);
        static Vector4 K(float x, float y, float z, float radius) => new Vector4(x, y, z, radius);

        // One submesh per finish. Small details share a renderer with their rigid body. Also used by B1HandProps.
        internal sealed class Geometry
        {
            public readonly List<Material> Materials = new List<Material>();
            readonly List<List<int>> groups = new List<List<int>>();
            readonly List<Vector3> vertices = new List<Vector3>(), normals = new List<Vector3>();
            readonly List<Vector2> uvs = new List<Vector2>();

            List<int> Group(Material mat)
            {
                int index = Materials.IndexOf(mat);
                if (index >= 0) return groups[index];
                Materials.Add(mat);
                var faces = new List<int>();
                groups.Add(faces);
                return faces;
            }

            int Vertex(Vector3 pos, Vector3 normal)
            {
                int index = vertices.Count;
                vertices.Add(pos * Metre);
                normals.Add(normal);
                uvs.Add(new Vector2(pos.x, pos.z + pos.y * .65f) / 34);
                return index;
            }

            static void Face(List<int> t, int a, int b, int c) { t.Add(a); t.Add(b); t.Add(c); }

            public void Triangle(Material mat, Vector3 a, Vector3 b, Vector3 c)
            {
                Vector3 n = Vector3.Cross(b - a, c - a).normalized;
                Face(Group(mat), Vertex(a, n), Vertex(b, n), Vertex(c, n));
            }

            // Rounded rectangle in XY, with separately shaded flat faces and bevels.
            const int CornerSteps = 5;
            const int Perimeter = 4 * (CornerSteps + 1);

            static Vector3 Corner(int i, float width, float height, float radius, out Vector3 outward)
            {
                int quadrant = i / (CornerSteps + 1);
                float angle = (quadrant + (i % (CornerSteps + 1)) / (float)CornerSteps) * Mathf.PI * .5f;
                outward = V(Mathf.Cos(angle), Mathf.Sin(angle), 0);
                float x = width * .5f - radius, y = height * .5f - radius;
                return V(quadrant == 0 || quadrant == 3 ? x : -x, quadrant < 2 ? y : -y, 0) + outward * radius;
            }

            public void Panel(Material mat, Vector3 centre, float w, float h, float radius)
            {
                Cap(Group(mat), centre, Quaternion.identity, w, h, radius, 1);
            }

            public void Bezel(Material mat, Vector3 centre, float w, float h, float r, float border, float rise)
            {
                List<int> faces = Group(mat);
                int previous = -1;
                foreach (Vector2 profile in new[] { P(0, 0), P(.45f, rise), P(border - .4f, rise), P(border, 0) })
                {
                    int start = vertices.Count;
                    for (int i = 0; i < Perimeter; i++)
                    {
                        float inset = profile.x;
                        Vector3 p = Corner(i, w - 2 * inset, h - 2 * inset, r - inset, out Vector3 n);
                        n *= inset < border * .5f ? 1 : -1;
                        Vertex(centre + p + Vector3.forward * profile.y, (n + Vector3.forward * profile.y).normalized);
                    }
                    if (previous >= 0) Join(faces, previous, start, Perimeter);
                    previous = start;
                }
            }

            void Cap(List<int> t, Vector3 centre, Quaternion rotation, float w, float h, float r, int sign)
            {
                Vector3 normal = rotation * Vector3.forward * sign;
                int mid = Vertex(centre, normal), start = vertices.Count;
                for (int i = 0; i < Perimeter; i++)
                    Vertex(centre + rotation * Corner(i, w, h, r, out _), normal);
                for (int i = 0; i < Perimeter; i++)
                {
                    int next = (i + 1) % Perimeter;
                    Face(t, mid, start + (sign > 0 ? i : next), start + (sign > 0 ? next : i));
                }
            }

            public void Slab(Material mat, Vector3 centre, float w, float h, float d, float radius, float bevel, Quaternion? orientation = null)
            {
                List<int> t = Group(mat);
                Quaternion rot = orientation ?? Quaternion.identity;
                // Leave a short straight section even on narrow pill-shaped features.
                radius = Mathf.Min(radius, Mathf.Min(w, h) * .495f);
                bevel = Mathf.Min(bevel, Mathf.Min(radius, d * .5f) * .95f);
                int start = vertices.Count;
                for (int ring = 0; ring < 4; ring++)
                {
                    float sign = ring < 2 ? -1 : 1;
                    bool end = ring == 0 || ring == 3;
                    float inset = end ? bevel : 0;
                    float z = sign * (d * .5f - (end ? 0 : bevel));
                    for (int i = 0; i < Perimeter; i++)
                    {
                        Vector3 p = Corner(i, w - 2 * inset, h - 2 * inset, radius - inset, out Vector3 n);
                        n = (n + Vector3.forward * (sign * (end ? 1.6f : .28f))).normalized;
                        Vertex(centre + rot * (p + Vector3.forward * z), rot * n);
                    }
                    if (ring > 0) Join(t, start + (ring - 1) * Perimeter, start + ring * Perimeter, Perimeter);
                }
                for (int sign = -1; sign <= 1; sign += 2)
                    Cap(t, centre + rot * Vector3.forward * (sign * d * .5f), rot, w - 2 * bevel, h - 2 * bevel, radius - bevel, sign);
            }

            static void Join(List<int> t, int a, int b, int count)
            {
                for (int i = 0; i < count; i++)
                {
                    int next = (i + 1) % count;
                    Face(t, a + i, a + next, b + next);
                    Face(t, a + i, b + next, b + i);
                }
            }

            // The profile runs from the underside up the outside and back down the inside.
            public void Lathe(Material mat, Vector3 centre, Quaternion rot, int sides, params Vector2[] profile)
            {
                List<int> t = Group(mat);
                int last = -1;
                for (int ring = 0; ring < profile.Length; ring++)
                {
                    Vector2 p = profile[ring];
                    Vector2 before = (p - profile[Mathf.Max(0, ring - 1)]).normalized;
                    Vector2 after = (profile[Mathf.Min(ring + 1, profile.Length - 1)] - p).normalized;
                    Vector2 tangent = (before + after).normalized;
                    bool pole = p.x == 0;
                    int start = vertices.Count;
                    for (int i = 0; i < (pole ? 1 : sides); i++)
                    {
                        // Clockwise viewed along +Y so Join winds towards the exterior.
                        float a = -2 * Mathf.PI * i / sides;
                        Vector3 radial = V(Mathf.Cos(a), 0, Mathf.Sin(a));
                        Vector3 n = pole ? Vector3.down * Mathf.Sign(tangent.x) : radial * tangent.y - Vector3.up * tangent.x;
                        Vertex(centre + rot * (radial * p.x + Vector3.up * p.y), rot * n);
                    }
                    if (ring > 0)
                    {
                        if (profile[ring - 1].x == 0)
                            for (int i = 0; i < sides; i++) Face(t, last, start + (i + 1) % sides, start + i);
                        else if (pole)
                            for (int i = 0; i < sides; i++) Face(t, last + i, last + (i + 1) % sides, start);
                        else Join(t, last, start, sides);
                    }
                    last = start;
                }
            }

            // Catmull-Rom centreline with elliptical sections for bent enamel and stitched leather.
            public void Sweep(Material mat, Vector3 reference, float aspect, params Vector4[] knots)
            {
                const int steps = 4, sides = 14;
                List<int> t = Group(mat);
                int count = (knots.Length - 1) * steps;
                int previous = -1;
                for (int sample = 0; sample <= count; sample++)
                {
                    int i = Mathf.Min(sample / steps, knots.Length - 2);
                    float u = sample / (float)steps - i;
                    Vector4 a = knots[Mathf.Max(0, i - 1)], b = knots[i], c = knots[i + 1], d = knots[Mathf.Min(i + 2, knots.Length - 1)];
                    Vector4 linear = c - a, square = 2 * a - 5 * b + 4 * c - d, cube = -a + 3 * b - 3 * c + d;
                    Vector4 knot = b + .5f * u * (linear + u * (square + u * cube));
                    Vector3 axis = ((Vector3)(linear + u * (2 * square + 3 * u * cube))).normalized;
                    Vector3 side = Vector3.Cross(axis, reference).normalized, wide = Vector3.Cross(side, axis);
                    int start = vertices.Count;
                    for (int j = 0; j < sides; j++)
                    {
                        float angle = 2 * Mathf.PI * j / sides;
                        Vector3 x = wide * Mathf.Cos(angle), y = side * Mathf.Sin(angle);
                        Vertex((Vector3)knot + (x + y * aspect) * knot.w, (x + y / aspect).normalized);
                    }
                    if (previous >= 0) Join(t, previous, start, sides);
                    if (sample == 0 || sample == count)
                    {
                        int mid = Vertex(knot, sample == 0 ? -axis : axis);
                        for (int j = 0; j < sides; j++)
                        {
                            int next = (j + 1) % sides;
                            Face(t, mid, start + (sample == 0 ? next : j), start + (sample == 0 ? j : next));
                        }
                    }
                    previous = start;
                }
            }

            public void Write(Mesh mesh)
            {
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetUVs(0, uvs);
                mesh.subMeshCount = groups.Count;
                for (int i = 0; i < groups.Count; i++) mesh.SetTriangles(groups[i], i, false);
                mesh.RecalculateBounds();
            }
        }
    }
}
