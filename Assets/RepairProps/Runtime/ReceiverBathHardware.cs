using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BorderRepair.RepairProps
{
    public sealed partial class RepairPropBenchPresentation
    {
        const float TankBase = .009f, TankLip = .037f, WaterLine = .033f;
        const float BasketLow = .014f, BasketHigh = .041f, Sheet = .00065f;
        const float BasketFront = .014f, BasketBack = .024f;
        readonly List<Object> bathAssets = new List<Object>();
        Transform basket, water;
        Transform[] drySeats, wetSeats;
        Material steel, rubber, glass, electrolyte, indicator;
        Vector3 basketDatum;

        Material BathFinish(string name, Color color, float metal, float gloss, bool transparent = false)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name, hideFlags = HideFlags.DontSave };
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Metallic", metal);
            m.SetFloat("_Smoothness", gloss);
            if (transparent)
            {
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetFloat("_Surface", 1);
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.SetShaderPassEnabled("ShadowCaster", false);
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            bathAssets.Add(m);
            return m;
        }

        static Transform BathNode(string name, Transform parent, Vector3 at)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = at;
            return t;
        }

        Transform Primitive(string name, PrimitiveType shape, Transform parent, Vector3 at, Vector3 size, Material material)
        {
            var t = GameObject.CreatePrimitive(shape).transform;
            t.name = name;
            t.SetParent(parent, false);
            t.localPosition = at;
            t.localScale = size;
            var c = t.GetComponent<Collider>();
            if (name == "Floor") t.gameObject.layer = 2;
            else { c.enabled = false; Destroy(c); }
            t.GetComponent<Renderer>().sharedMaterial = material;
            return t;
        }

        Transform BathMesh(string name, Transform parent, Vector3 at, Mesh mesh, Material material)
        {
            var t = BathNode(name, parent, at);
            t.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = t.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            if (material == glass || material == electrolyte) renderer.shadowCastingMode = ShadowCastingMode.Off;
            return t;
        }

        Transform Rod(string name, Transform parent, Vector3 a, Vector3 b, float radius, Material material)
        {
            var rod = Primitive(name, PrimitiveType.Cylinder, parent, (a + b) * .5f,
                new Vector3(radius * 2, (b - a).magnitude * .5f, radius * 2), material);
            rod.localRotation = Quaternion.FromToRotation(Vector3.up, b - a);
            return rod;
        }

        void BuildBathHardware()
        {
            screwTray = BathNode("RX_ScrewTray", parkingRoot.transform, Vector3.zero);
            steel = BathFinish("Satin stainless", new Color(.75f, .72f, .67f), .58f, .49f);
            var rim = BathFinish("Polished rolled edges", new Color(.89f, .88f, .83f), .7f, .73f);
            rubber = BathFinish("Grip rubber", new Color(.075f, .072f, .066f), .02f, .22f);
            glass = BathFinish("Clear tank walls", new Color(.85f, .93f, .92f, .21f), .03f, .86f, true);
            electrolyte = BathFinish("Bath water", new Color(.57f, .84f, .82f, .30f), .03f, .80f, true);
            electrolyte.renderQueue = glass.renderQueue - 1;
            indicator = BathFinish("Amber cycle lens", new Color(.34f, .19f, .055f), .08f, .48f);
            indicator.EnableKeyword("_EMISSION");
            var bubblesFinish = BathFinish("Air in water", new Color(.91f, .97f, .96f, .78f), .08f, .85f, true);
            bubblesFinish.renderQueue = glass.renderQueue + 1;

            int rows = Mathf.CeilToInt(trayScrews.Count / (float)TrayColumns);
            float deckX = rows * trayPitch.x + .004f, deckZ = TrayColumns * trayPitch.y + .004f;
            float tankX = deckX + .012f, tankZ = deckZ + .012f;
            // Local +X faces the operator at the default bench pose. The dry well bank sits on the +Z side.
            var tank = BathNode("Tank", screwTray, Vector3.back * (deckZ + .003f) * .5f);
            var deck = Vector3.forward * (tankZ + .003f) * .5f;
            var floor = Primitive("Floor", PrimitiveType.Cube, screwTray, deck + Vector3.up * (TrayBase * .5f),
                new Vector3(deckX, TrayBase, deckZ), steel);
            var dryInsert = rows==3 && TrayColumns==2 ? Resources.Load<GameObject>("WorkbenchV4/bath-dry") : null;
            if (dryInsert != null)
            {
                var insert = Instantiate(dryInsert,screwTray,false).transform;
                insert.name = "V4 bath-dry";
                insert.localPosition = deck;
                insert.localScale = new Vector3(trayPitch.x,1,trayPitch.y);
                floor.GetComponent<Renderer>().forceRenderingOff=true;
            }
            else
            {
                BathMesh("Dry well rim", screwTray, deck + Vector3.up * TrayBase, RoundedSection(deckX, deckZ, .003f, .004f, .0013f), rim);
                for (int row = 1; row < rows; row++)
                    Primitive("Well divider", PrimitiveType.Cube, screwTray, deck + new Vector3((row - rows * .5f) * trayPitch.x, TrayBase + .0015f, 0),
                        new Vector3(.0013f, .003f, deckZ - .003f), steel);
                Primitive("Centre divider", PrimitiveType.Cube, screwTray, deck + Vector3.up * (TrayBase + .0015f),
                    new Vector3(deckX - .003f, .003f, .0013f), steel);
            }

            var casing = BathNode("CaseMount", tank, Vector3.zero);
            // Optional mesh-only plinth, +Y up and +X operator-facing. Tank, basket, controls and picking stay separate.
            var imported = Resources.Load<Mesh>("B1/ReceiverBathCasing");
            var wetArt = Resources.Load<GameObject>("WorkbenchV4/bath");
            if (wetArt != null)
            {
                var shell = Instantiate(wetArt,casing,false).transform;
                shell.name = "V4 bath";
                shell.localScale = new Vector3(tankX,TankBase,tankZ);
            }
            else if (imported != null && imported.bounds.size.x > 0 && imported.bounds.size.y > 0 && imported.bounds.size.z > 0)
            {
                var shell = BathMesh("Casing", casing, Vector3.zero, imported, steel);
                shell.localScale = Divide(new Vector3(tankX, TankBase, tankZ), imported.bounds.size);
                shell.localPosition = Vector3.up * TankBase * .5f - Vector3.Scale(imported.bounds.center, shell.localScale);
            }
            else BathMesh("Formed steel plinth", casing, Vector3.zero, RoundedSection(tankX, tankZ, TankBase, .006f), steel);

            BathMesh("Tank bottom", tank, Vector3.up * TankBase, RoundedSection(tankX, tankZ, .0015f, .005f), rim);
            BathMesh("Open glass walls", tank, Vector3.up * (TankBase + .0015f),
                RoundedSection(tankX, tankZ, TankLip - TankBase - .0015f, .005f, .0014f), glass);
            BathMesh("Upper tank band", tank, Vector3.up * (TankLip - .002f),
                RoundedSection(tankX + .001f, tankZ + .001f, .003f, .0055f, .0023f), rim);
            water = BathMesh("Water", tank, Vector3.up * (TankBase + .0016f),
                RoundedSection(tankX - .003f, tankZ - .003f, WaterLine - TankBase - .0016f, .004f), electrolyte);
            float face = tankX * .5f;
            cycleLamp = Primitive("CycleLamp", PrimitiveType.Cube, tank, new Vector3(face + .0006f, .005f, -.016f),
                new Vector3(.0015f, .004f, .007f), indicator).GetComponent<Renderer>();
            var dial = new Vector3(face, .0055f, .004f);
            Rod("Knurled dial", tank, dial, dial + Vector3.right * .0038f, .0053f, rim);
            Primitive("Dial index", PrimitiveType.Cube, tank, dial + new Vector3(.004f, .0026f, 0), new Vector3(.0005f,.0035f,.00075f), rubber);

            float bx = tankX - .009f, bz = tankZ - .009f;
            foreach (int side in new[] { -1, 1 })
                Primitive("Basket support", PrimitiveType.Cube, tank, new Vector3(side * bx * .41f,
                    (BasketLow + TankBase + .0015f) * .5f, 0),
                    new Vector3(.002f, BasketLow - TankBase - .0015f, bz * .82f), rim);
            basketDatum = Vector3.up * BasketLow;
            basket = BathNode("Basket", tank, basketDatum);
            BathMesh("Pierced sheet", basket, Vector3.zero, PerforatedBasket(bx, bz, BasketBack), steel);
            BathMesh("Basket rolled lip", basket, Vector3.up * ((BasketFront + BasketBack) * .5f - .0005f),
                RoundedSection(bx + .001f, bz + .001f, .0016f, .0023f, .0015f, (BasketFront - BasketBack) / bx), rim);
            var handle = BathNode("Bail", basket, new Vector3(-bx * .38f, .021f, 0));
            float span = bz * .5f;
            foreach (int side in new[] { -1, 1 })
            {
                var hinge = Vector3.forward * (side * span);
                Rod("Pivot", handle, hinge, hinge + Vector3.forward * (side * .0015f), .0025f, rim);
                Rod("Bail upright", handle, hinge, hinge + new Vector3(-.004f, .018f, 0), .00145f, rim);
            }
            var cross = new Vector3(-.004f, .018f, 0);
            Rod("Crossbar", handle, cross - Vector3.forward * span, cross + Vector3.forward * span, .0015f, rim);
            Rod("Grip", handle, cross - Vector3.forward * span * .68f, cross + Vector3.forward * span * .68f, .0032f, rubber);

            var dry = BathNode("DrySeats", screwTray, deck + Vector3.up * TrayBase);
            var wet = BathNode("FastenerSlots", basket, Vector3.up * Sheet);
            drySeats = new Transform[trayScrews.Count];
            wetSeats = new Transform[trayScrews.Count];
            for (int i = 0; i < trayScrews.Count; i++)
            {
                var offset = new Vector3((i / TrayColumns - (rows - 1) * .5f) * trayPitch.x, 0,
                    (i % TrayColumns - (TrayColumns - 1) * .5f) * trayPitch.y);
                drySeats[i] = BathNode(trayScrews[i].node.objectName, dry, offset);
                wetSeats[i] = BathNode(trayScrews[i].node.objectName, wet, offset);
            }
            trayShell = screwTray.GetComponentsInChildren<Renderer>();
            bathBubbles = BathNode("PulseBubbles", tank, Vector3.zero);
            for (int i = 0; i < trayScrews.Count * 3; i++)
                bubbles.Add(Primitive("Bubble", PrimitiveType.Sphere, bathBubbles, Vector3.zero, Vector3.one * .002f, bubblesFinish));
            bathBubbles.gameObject.SetActive(false);
        }

        // Real cutouts on both skins and the inside of each hole. One mesh/draw for the five punched sheets.
        Mesh PerforatedBasket(float width, float depth, float height)
        {
            var mesh = new BathQuads();
            mesh.Pierce(new Vector3(0, Sheet, 0), Vector3.right, Vector3.back, width, depth);
            // Lower the operator-facing edge so the front row remains visible through the clear tank.
            var sides = new BathQuads();
            sides.Pierce(new Vector3(0, height * .5f, depth * .5f), Vector3.right, Vector3.up, width, height);
            sides.Pierce(new Vector3(0, height * .5f, -depth * .5f), Vector3.left, Vector3.up, width, height);
            mesh.AddRakedSides(sides, width, height);
            mesh.Pierce(new Vector3(width * .5f, BasketFront * .5f, 0), Vector3.back, Vector3.up, depth, BasketFront);
            mesh.Pierce(new Vector3(-width * .5f, height * .5f, 0), Vector3.forward, Vector3.up, depth, height);
            return OwnMesh(mesh, "Perforated basket");
        }

        // An annular section has an empty centre throughout, including its top and bottom bands.
        Mesh RoundedSection(float width, float depth, float height, float radius, float wall = 0, float slope = 0)
        {
            const int cornerSteps = 4, count = (cornerSteps + 1) * 4;
            var mesh = new BathQuads();
            Vector3 Point(int i, float inset)
            {
                int corner = i / (cornerSteps + 1);
                float a = (corner + (i % (cornerSteps + 1)) / (float)cornerSteps) * Mathf.PI * .5f;
                float x = (corner == 0 || corner == 3 ? 1 : -1) * (width * .5f - radius);
                float z = (corner < 2 ? -1 : 1) * (depth * .5f - radius);
                x += (radius - inset) * Mathf.Cos(a);
                return new Vector3(x, x * slope, z - (radius - inset) * Mathf.Sin(a));
            }
            var up = Vector3.up * height;
            for (int i = 0; i < count; i++)
            {
                int next = (i + 1) % count;
                var a = Point(i, 0); var b = Point(next, 0);
                mesh.Quad(b + up, a + up, a, b);
                if (wall > 0)
                {
                    var c = Point(i, wall); var d = Point(next, wall);
                    mesh.Quad(c + up, a + up, b + up, d + up);
                    mesh.Quad(d, b, a, c);
                    mesh.Quad(c + up, d + up, d, c);
                }
                else
                {
                    mesh.Tri(up, a + up, b + up);
                    mesh.Tri(Vector3.zero, b, a);
                }
            }
            return OwnMesh(mesh, "Rounded steelwork");
        }

        Mesh OwnMesh(BathQuads geometry, string name)
        {
            var mesh = geometry.Build(name);
            bathAssets.Add(mesh);
            return mesh;
        }

        sealed class BathQuads
        {
            readonly List<Vector3> vertices = new List<Vector3>();
            readonly List<int> indices = new List<int>();
            public void Tri(Vector3 a, Vector3 b, Vector3 c)
            {
                int i = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c);
                indices.Add(i); indices.Add(i + 1); indices.Add(i + 2);
            }
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int i = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
                indices.Add(i); indices.Add(i+1); indices.Add(i+2);
                indices.Add(i); indices.Add(i+2); indices.Add(i+3);
            }
            public void Pierce(Vector3 center, Vector3 u, Vector3 v, float width, float height)
            {
                int nx = Mathf.Max(1, Mathf.RoundToInt(width / .006f));
                int ny = Mathf.Max(1, Mathf.RoundToInt(height / .006f));
                float dx = width / nx, dy = height / ny;
                float radius = .29f * Mathf.Min(dx, dy);
                var down = -Vector3.Cross(u, v) * Sheet;
                var inner = new Vector3[8];
                var outer = new Vector3[8];
                for (int i = 0; i < 8; i++)
                {
                    float a = i * Mathf.PI / 4;
                    float x = Mathf.Cos(a), y = Mathf.Sin(a);
                    inner[i] = radius * (u * x + v * y);
                    float edge = Mathf.Max(Mathf.Abs(x), Mathf.Abs(y));
                    outer[i] = (u * (x * dx) + v * (y * dy)) * (.5f / edge);
                }
                for (int y = 0; y < ny; y++)
                for (int x = 0; x < nx; x++)
                {
                    var cell = center + u * ((x + .5f) * dx - width * .5f) + v * ((y + .5f) * dy - height * .5f);
                    for (int i = 0; i < 8; i++)
                    {
                        int j = (i + 1) % 8;
                        var a = cell + inner[i]; var b = cell + outer[i];
                        var c = cell + outer[j]; var d = cell + inner[j];
                        Quad(a,b,c,d); Quad(d+down,c+down,b+down,a+down); Quad(a,d,d+down,a+down);
                        if (((i == 0 || i == 7) && x == nx - 1) || ((i == 1 || i == 2) && y == ny - 1)
                            || ((i == 3 || i == 4) && x == 0) || ((i == 5 || i == 6) && y == 0))
                            Quad(c,b,b+down,c+down);
                    }
                }
            }
            public void AddRakedSides(BathQuads sides, float width, float height)
            {
                int offset = vertices.Count;
                foreach (var vertex in sides.vertices)
                {
                    float t = Mathf.Clamp01(vertex.x / width + .5f);
                    vertices.Add(new Vector3(vertex.x, vertex.y * Mathf.Lerp(height, BasketFront, t) / height, vertex.z));
                }
                foreach (int index in sides.indices) indices.Add(offset + index);
            }

            public Mesh Build(string name)
            {
                var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave,
                    indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(vertices); mesh.SetTriangles(indices, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
