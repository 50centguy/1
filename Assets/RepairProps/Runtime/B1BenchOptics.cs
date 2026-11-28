using System.Collections.Generic;
using UnityEngine;

namespace BorderRepair.RepairProps
{
    // Geometry and metre offsets from the accepted OpticalToolsLayoutTrial fitting.
    internal sealed partial class B1BenchOptics : MonoBehaviour
    {
        readonly List<Material> finishes = new List<Material>();

        internal void Fit(Transform bench, Bounds mat, Vector3 front, Transform retired)
        {
            var originalTools = bench.GetComponentsInChildren<RepairBenchProp>();
            var tester = System.Array.Find(originalTools, p => p.name == "BV2_Tool_Meter");
            var loupe = System.Array.Find(originalTools, p => p.name == "BV2_Tool_Loupe");
            // Retire the original meshes and their pick volumes together, including the separate FBX probes.
            foreach (var part in bench.GetComponentsInChildren<Transform>())
            {
                if (part.IsChildOf(bench) && (part.name == "BV2_Tool_Meter" || part.name == "BV2_Tool_Loupe" ||
                    part.name.StartsWith("BV2_Tool_Meter_", System.StringComparison.Ordinal)))
                {
                    part.gameObject.SetActive(false);
                    part.SetParent(retired, true);
                }
            }

            transform.SetPositionAndRotation(new Vector3(mat.center.x, mat.max.y, mat.center.z),
                Quaternion.LookRotation(-front, Vector3.up));
            var shell = Finish("Graphite", new Color(.18f, .23f, .24f));
            var steel = Finish("Brushed metal", new Color(.54f, .57f, .55f));
            var rubber = Finish("Rubber", new Color(.07f, .09f, .10f));
            var red = Finish("Red probe", new Color(.70f, .16f, .085f));
            var yellow = Finish("Selector", new Color(.92f, .57f, .13f));
            var ivory = Finish("Loupe task light", new Color(.95f, .81f, .57f), true);

            var instrument = Node(transform, "BV2_Tool_Meter", new Vector3(-.451f, 0, .207f));
            var dock = instrument.gameObject.AddComponent<RepairBenchProp>();
            dock.Configure(RepairBenchPropKind.Tool, tester != null ? tester.Label : "检测仪", BorderRepair.Data.RepairActionType.ServiceModule);
            dock.StationaryMeter = true;
            var body = FitExport(instrument, "meter", new Vector3(.196f, .185f, .105f), out var bodyBounds);
            var face = Node(instrument, "Control panel", new Vector3(0, .079f, 0));
            if (body == null)
            {
                face.localRotation = Quaternion.Euler(13, 0, 0);
                Box(instrument, "Rubber foot", new Vector3(0, .012f, 0), new Vector3(.196f, .024f, .105f), rubber);
                Box(face, "Case", Vector3.zero, new Vector3(.196f, .135f, .083f), steel, true);
                Rod(face, "Selector", new Vector3(-.04f, -.029f, -.043f), new Vector3(-.04f, -.029f, -.056f), .044f, rubber);
                Box(face, "Index", new Vector3(-.04f, -.020f, -.057f), new Vector3(.003f, .014f, .002f), yellow);
                foreach (float x in new[] { -.056f, .056f })
                    Rod(instrument, "Handle bracket", new Vector3(x, .142f, .016f), new Vector3(x, .170f, .014f), .009f, steel);
                Rod(instrument, "Carry handle", new Vector3(-.057f, .170f, .014f), new Vector3(.057f, .170f, .014f), .016f, rubber);
            }
            else
            {
                var pickBody = instrument.gameObject.AddComponent<BoxCollider>();
                pickBody.center = bodyBounds.center;
                pickBody.size = bodyBounds.size;
                face.localPosition = new Vector3(0, bodyBounds.min.y + bodyBounds.size.y * .46f, bodyBounds.min.z + .042f);
            }
            var lcd = Mount(face, body, "LCD", new Vector3(-.020f, .030f, -.045f));
            var edge = FindMarker(body, "LCDEdge");
            BuildReadout(lcd, edge != null ? 2f * Vector3.Distance(edge.position, lcd.position) :
                body == null ? .124f : bodyBounds.size.x * .6f);

            for (int i = 0; i < 2; i++)
            {
                var jacket = i == 0 ? red : rubber;
                string colour = i == 0 ? "Red" : "Black";
                float x = body == null ? .067f + i * .018f : bodyBounds.size.x * (.32f + i * .10f);
                var rest = Mount(face, body, "Probe" + colour + "Rest", new Vector3(x, -.030f, -.054f));
                if (body == null) Box(rest, "Probe clip", new Vector3(0, .022f, .007f), new Vector3(.014f, .014f, .009f), shell);
                var probe = Node(rest, instrument.name + "_Probe" + colour, Vector3.zero);
                Rod(probe, "Insulated grip", Vector3.zero, Vector3.up * .068f, .010f, jacket);
                Rod(probe, "Finger guard", Vector3.up * .048f, Vector3.up * .053f, .017f, jacket);
                Rod(probe, "Contact", Vector3.up * .068f, Vector3.up * .086f, .003f, steel);
                Node(probe, probe.name + "_Tip", Vector3.up * .086f);
                var socket = Mount(face, body, "Jack" + colour, new Vector3(.004f + i * .023f, -.043f, -.049f));
                var jack = Node(socket, instrument.name + "_Jack" + colour, Vector3.zero);
                Rod(jack, "Socket", Vector3.forward * .008f, Vector3.zero, .016f, jacket);
            }

            var support = Node(transform, "Loupe cradle", new Vector3(.198f, 0, -.018f));
            Box(support, "Rubber sole", Vector3.up * .002f, new Vector3(.104f, .004f, .076f), rubber);
            Box(support, "Cast base", Vector3.up * .013f, new Vector3(.11f, .020f, .081f), steel);
            var head = Node(support, "BV2_Tool_Loupe", Vector3.up * .109f);
            var lens = head.gameObject.AddComponent<RepairBenchProp>();
            lens.Configure(RepairBenchPropKind.Tool, loupe != null ? loupe.Label : "放大镜");
            lens.CradledLoupe = true;
            var bezel = FitExport(head, "loupe", new Vector3(.205f, .132f, .035f), out var bezelBounds);
            float radius = .060f;
            if (bezel == null)
            {
                Arc(head, "Open lens bezel", 0, 360, 48, radius, .013f, 0, shell);
                Arc(head, "Illuminated arc", 54, 126, 16, .059f, .005f, -.007f, ivory);
                Rod(head, "Pickup handle", new Vector3(.061f, 0, 0), new Vector3(.125f, -.011f, -.010f), .022f, rubber, true);
                bezelBounds = new Bounds(new Vector3(.035f, 0, 0), new Vector3(.202f, .133f, .035f));
            }
            else
            {
                var center = FindMarker(bezel, "LensCenter");
                var optic = center != null ? head.InverseTransformPoint(center.position) :
                    new Vector3(bezelBounds.min.x + bezelBounds.extents.y, bezelBounds.center.y, bezelBounds.center.z);
                bezel.localPosition -= optic;
                bezelBounds.center -= optic;
                radius = bezelBounds.extents.y * .88f;
            }
            var aperture = FindMarker(bezel, "LensRadius");
            float glassRadius = aperture != null ? head.InverseTransformPoint(aperture.position).magnitude : radius * .93f;
            BuildLens(head, glassRadius);
            foreach (float side in new[] { -1f, 1f })
            {
                float cheek = side * (radius + .006f);
                Rod(support, "Cradle fork", new Vector3(side * .026f, .022f, .006f), new Vector3(cheek, .107f, .006f), .009f, steel);
                Rod(support, "Pivot pad", new Vector3(cheek, .109f, .006f), new Vector3(side * radius, .109f, .006f), .015f, rubber);
            }
            lens.SetLensEnvelope(bezelBounds, mat.max.y);
            var pick = head.gameObject.AddComponent<BoxCollider>();
            pick.center = bezelBounds.center;
            pick.size = bezelBounds.size;
            Debug.Log($"[B1 optics] meter={(body != null ? "WorkbenchV4/meter" : "procedural")} " +
                $"loupe={(bezel != null ? "WorkbenchV4/loupe" : "procedural")} headBounds={bezelBounds} " +
                $"opticalCenter={head.position:F4} matY={mat.max.y:F4}", this);
        }

        Material Finish(string label, Color color, bool luminous = false)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = label, color = color };
            m.SetFloat("_Smoothness", .34f);
            if (luminous)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", color * 1.6f);
            }
            finishes.Add(m);
            return m;
        }

        static Transform Node(Transform parent, string label, Vector3 position)
        {
            var t = new GameObject(label).transform;
            t.SetParent(parent, false);
            t.localPosition = position;
            return t;
        }

        static Transform Shape(Transform parent, string label, PrimitiveType type, Vector3 position, Vector3 size, Material material, bool pick)
        {
            var t = GameObject.CreatePrimitive(type).transform;
            t.name = label;
            t.SetParent(parent, false);
            t.localPosition = position;
            t.localScale = size;
            t.GetComponent<Renderer>().sharedMaterial = material;
            t.GetComponent<Collider>().enabled = pick;
            return t;
        }

        static void Box(Transform parent, string label, Vector3 position, Vector3 size, Material material, bool pick = false)
            => Shape(parent, label, PrimitiveType.Cube, position, size, material, pick);

        static void Rod(Transform parent, string label, Vector3 a, Vector3 b, float diameter, Material material, bool pick = false)
        {
            var delta = b - a;
            var t = Shape(parent, label, PrimitiveType.Cylinder, (a + b) * .5f,
                new Vector3(diameter, delta.magnitude * .5f, diameter), material, pick);
            t.localRotation = Quaternion.FromToRotation(Vector3.up, delta);
        }

        static void Arc(Transform head, string label, float from, float to, int segments, float radius, float width, float z, Material material)
        {
            var line = Node(head, label, Vector3.zero).gameObject.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.sharedMaterial = material;
            line.widthMultiplier = width;
            line.numCapVertices = 3;
            line.numCornerVertices = 4;
            line.positionCount = segments + 1;
            for (int i = 0; i <= segments; i++)
            {
                float angle = Mathf.Lerp(from, to, (float)i / segments) * Mathf.Deg2Rad;
                line.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, z));
            }
        }

        void OnDestroy()
        {
            if (observed != null) observed.Changed -= ReadCommitted;
            if (!Application.isPlaying) return;
            foreach (var material in finishes) Destroy(material);
        }
    }
}
