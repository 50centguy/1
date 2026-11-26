using System.Collections.Generic;
using UnityEngine;

namespace BorderRepair.RepairProps
{
    // Geometry and metre offsets from the accepted OpticalToolsLayoutTrial fitting.
    internal sealed class B1BenchOptics : MonoBehaviour
    {
        readonly List<Material> finishes = new List<Material>();

        internal void Fit(Transform bench, Bounds mat, Vector3 front, Transform retired)
        {
            var originalTools = bench.GetComponentsInChildren<RepairBenchProp>();
            var tester = System.Array.Find(originalTools, p => p.name == "BV2_Tool_Meter");
            var loupe = System.Array.Find(originalTools, p => p.name == "BV2_Tool_Loupe");
            if (tester == null || loupe == null) return;
            // Retire the original meshes and their pick volumes together, including the separate FBX probes.
            foreach (var part in bench.GetComponentsInChildren<Transform>())
            {
                if (part.IsChildOf(bench) && (part == tester.transform || part == loupe.transform ||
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
            var green = Finish("LCD marks", new Color(.43f, .91f, .54f), true);
            var ivory = Finish("Loupe task light", new Color(.95f, .81f, .57f), true);

            var instrument = Node(transform, tester.name, new Vector3(-.451f, 0, .207f));
            var dock = instrument.gameObject.AddComponent<RepairBenchProp>();
            dock.Configure(tester.Kind, tester.Label, tester.Tool);
            dock.StationaryMeter = true;
            var face = Node(instrument, "Inclined control panel", Vector3.up * .076f);
            face.localRotation = Quaternion.Euler(-13, 0, 0);
            Box(instrument, "Rubber foot", new Vector3(0, .012f, 0), new Vector3(.196f, .024f, .105f), rubber);
            Box(face, "Case", Vector3.zero, new Vector3(.196f, .135f, .083f), shell, true);
            Box(face, "LCD surround", new Vector3(-.012f, .028f, -.044f), new Vector3(.138f, .056f, .008f), rubber);
            foreach (float x in new[] { -.054f, -.022f, .010f })
                Box(face, "Standby dash", new Vector3(x, .029f, -.049f), new Vector3(.020f, .004f, .001f), green);
            Rod(face, "Range selector", new Vector3(-.038f, -.031f, -.041f), new Vector3(-.038f, -.031f, -.059f), .041f, yellow);

            for (int i = 0; i < 2; i++)
            {
                var jacket = i == 0 ? red : rubber;
                string colour = i == 0 ? "Red" : "Black";
                float x = .081f + i * .014f;
                Box(face, "Probe clip", new Vector3(x, .009f, -.048f), new Vector3(.014f, .018f, .018f), shell, true);
                var probe = Node(face, tester.name + "_Probe" + colour, new Vector3(x, -.018f + i * .010f, -.059f));
                Rod(probe, "Insulated grip", Vector3.zero, Vector3.up * .068f, .010f, jacket);
                Rod(probe, "Contact", Vector3.up * .068f, Vector3.up * .086f, .003f, steel);
                Node(probe, probe.name + "_Tip", Vector3.up * .086f);
                var jack = Node(face, tester.name + "_Jack" + colour, new Vector3(.007f + i * .023f, -.043f, -.049f));
                Rod(jack, "Socket", Vector3.forward * .008f, Vector3.zero, .016f, jacket);
            }

            var support = Node(transform, "Loupe cradle", new Vector3(.198f, 0, -.018f));
            Box(support, "Base", Vector3.up * .010f, new Vector3(.11f, .020f, .081f), shell);
            foreach (float side in new[] { -1f, 1f })
                Rod(support, "Fork", new Vector3(side * .026f, .017f, 0), new Vector3(side * .066f, .104f, 0), .009f, steel);
            var head = Node(support, loupe.name, Vector3.up * .109f);
            var lens = head.gameObject.AddComponent<RepairBenchProp>();
            lens.Configure(loupe.Kind, loupe.Label);
            lens.CradledLoupe = true;
            Arc(head, "Open lens bezel", 0, 360, 48, .060f, .013f, 0, shell);
            Arc(head, "Illuminated arc", 54, 126, 16, .059f, .005f, -.007f, ivory);
            Rod(head, "Pickup handle", new Vector3(.061f, 0, 0), new Vector3(.125f, -.011f, -.010f), .022f, rubber, true);
            var pick = head.gameObject.AddComponent<BoxCollider>();
            pick.size = new Vector3(.128f, .128f, .013f);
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
            foreach (var material in finishes) Destroy(material);
        }
    }
}
