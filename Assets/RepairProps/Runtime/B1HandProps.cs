using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Geometry = BorderRepair.RepairProps.NightShiftProps.Geometry;

namespace BorderRepair.RepairProps
{
    // Meshes, materials and the material's textures made at runtime belong to the object that made them.
    public sealed class B1OwnedAssets : MonoBehaviour
    {
        public readonly List<Object> Items = new List<Object>();

        void OnDestroy()
        {
            foreach (var o in Items) if (o != null) Destroy(o);
            Items.Clear();
        }
    }

    // Procedural stand-ins for what the hand picks up and uses in the B1 (B1Hand), drawn in millimetres with
    // NightShiftProps' geometry like the bedside deck and mug: an old cream electric kettle on its base, a tea tin, paper
    // cups from the water dispenser, a cigarette and a cheap lighter, and the worn work glove holding each of them.
    // Each can be swapped for a modelled asset later; the behaviour only needs the named parts.
    internal static class B1HandProps
    {
        static readonly Quaternion Front = Quaternion.Euler(90, 0, 0); // lathe axis along +Z
        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
        static Vector2 P(float radius, float height) => new Vector2(radius, height);
        static Vector4 K(float x, float y, float z, float radius) => new Vector4(x, y, z, radius);

        public static B1OwnedAssets Owner(GameObject go)
        {
            var own = go.GetComponent<B1OwnedAssets>();
            return own != null ? own : go.AddComponent<B1OwnedAssets>();
        }

        public static Material Finish(B1OwnedAssets own, string label, int rgb, float metallic, float gloss, float alpha = 1, Color? emission = null)
        {
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = label, hideFlags = HideFlags.DontSave };
            own.Items.Add(mat);
            mat.SetColor("_BaseColor", new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, (byte)Mathf.RoundToInt(alpha * 255)));
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", gloss);
            if (alpha < 1) Transparent(mat);
            if (emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            return mat;
        }

        static void Transparent(Material mat)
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

        public static Transform Child(Transform parent, string label)
        {
            var child = new GameObject(label) { layer = parent.gameObject.layer };
            child.transform.SetParent(parent, false);
            return child.transform;
        }

        public static MeshRenderer Render(Transform root, Geometry geometry, B1OwnedAssets own, bool shadows = true)
        {
            var mesh = new Mesh { name = root.name, hideFlags = HideFlags.DontSave };
            own.Items.Add(mesh);
            geometry.Write(mesh);
            root.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = root.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = geometry.Materials.ToArray();
            if (!shadows) renderer.shadowCastingMode = ShadowCastingMode.Off;
            return renderer;
        }

        public static BoxCollider Solid(Transform root, Vector3 centreMm, Vector3 sizeMm)
        {
            var box = root.gameObject.AddComponent<BoxCollider>();
            box.center = centreMm * .001f;
            box.size = sizeMm * .001f;
            return box;
        }

        // ---------------------------------------------------------------- the kettle and its base

        public sealed class KettleParts
        {
            public Transform Body, Base, Gauge, Grip, Switch;
            public Material Lamp;
            public Vector3 SpoutTip;      // local to the body, metres
            public float BaseTop;         // metres above the base's origin
        }

        // The body's origin is the middle of its foot, the spout along +Z and the handle along -Z. The base stands on its
        // own origin with the rocker switch round its right front.
        public static KettleParts Kettle(Transform body, Transform stand)
        {
            var parts = new KettleParts { Body = body, Base = stand, SpoutTip = V(0, 172, 106) * .001f, BaseTop = .022f };
            var own = Owner(body.gameObject);
            Material shell = Finish(own, "Aged cream kettle shell", 0xD6C9A6, .02f, .46f);
            Material steel = Finish(own, "Brushed steel lid", 0x8C9194, .72f, .52f);
            Material knob = Finish(own, "Black knob", 0x26282A, .05f, .4f);
            Material smoke = Finish(own, "Smoked level window", 0x34454A, .05f, .86f, .62f);

            var b = new Geometry();
            b.Lathe(shell, Vector3.zero, Quaternion.identity, 56, P(0, 0), P(60, 0), P(64, 2), P(66.5f, 7), P(67, 22),
                P(65, 150), P(61.5f, 182), P(57.5f, 190), P(55, 191.5f), P(0, 191.5f));
            b.Lathe(steel, V(0, 190, 0), Quaternion.identity, 48, P(0, 0), P(56, 0), P(57, 3), P(52.5f, 9), P(31, 13), P(0, 14));
            b.Slab(knob, V(0, 207, -4), 32, 8, 12, 4, 1.6f);
            b.Sweep(shell, Vector3.right, .66f, K(0, 176, -50, 10), K(0, 190, -74, 11), K(0, 183, -104, 12), K(0, 152, -118, 13),
                K(0, 100, -120, 13), K(0, 58, -112, 12), K(0, 36, -88, 11), K(0, 30, -61, 10));
            b.Sweep(shell, Vector3.right, .86f, K(0, 118, 58, 16), K(0, 140, 77, 13), K(0, 160, 93, 10), K(0, 171, 103, 7.6f));
            b.Lathe(knob, V(0, 171.5f, 103.5f), Quaternion.Euler(60, 0, 0), 20, P(0, 0), P(6.6f, 0), P(6.6f, .6f), P(0, .6f));
            b.Slab(smoke, V(66.2f, 100, 18), 18, 118, 3, 6, 1, Quaternion.Euler(0, 90, 0));
            Render(body, b, own);
            // round for the body, so the base's switch beside it can be aimed at; a box for the handle
            var round = body.gameObject.AddComponent<CapsuleCollider>();
            round.center = V(0, 103, 0) * .001f; round.radius = .067f; round.height = .206f; round.direction = 1;
            Solid(body, V(0, 112, -92), V(28, 168, 62));

            // The water behind the window, from the foot up to the brim as the kettle fills.
            parts.Gauge = Child(body, "Water gauge");
            parts.Gauge.localPosition = V(65.6f, 44, 18) * .001f;
            parts.Gauge.localRotation = Quaternion.Euler(0, 90, 0);
            var g = new Geometry();
            g.Slab(Finish(own, "Water behind the window", 0x7FA3AE, .0f, .9f), V(0, .5f, 0), 11, 1, 1.2f, .45f, .1f);
            Render(parts.Gauge, g, own, false);

            parts.Grip = Child(body, "Gloved right hand");
            var hand = new Geometry();
            Glove(own, out var leather, out var knit, out var cloth);
            // fingers through the gap between handle and body, the palm round the outside, the thumb along the top
            for (int i = 0; i < 4; i++)
            {
                float y = 136 - i * 17, r = 7.1f - i * .45f;
                hand.Sweep(leather, Vector3.up, .92f, K(6, y, -140, r * 1.1f), K(18, y + 1, -129, r * 1.05f), K(21, y, -116, r),
                    K(13, y - 1, -102, r * .97f), K(0, y - 2, -97, r * .92f), K(-10, y - 3, -102, r * .8f));
            }
            hand.Sweep(leather, Vector3.right, 2.1f, K(6, 66, -146, 10), K(8, 100, -146, 12), K(8, 140, -144, 11));
            hand.Sweep(leather, Vector3.up, .92f, K(14, 150, -146, 9), K(10, 170, -136, 8.4f), K(4, 184, -122, 7.8f), K(0, 190, -104, 7), K(-1, 191, -92, 6.4f));
            hand.Sweep(knit, Vector3.up, .8f, K(8, 72, -148, 19), K(14, 50, -158, 20));
            hand.Sweep(cloth, Vector3.up, .8f, K(14, 52, -158, 23), K(30, 0, -178, 26), K(52, -80, -210, 30));
            Render(parts.Grip, hand, own);
            parts.Grip.gameObject.SetActive(false);

            var sown = Owner(stand.gameObject);
            Material plinth = Finish(sown, "Black base moulding", 0x232527, .04f, .36f);
            Material rocker = Finish(sown, "Rocker switch", 0x34373A, .04f, .42f);
            parts.Lamp = Finish(sown, "Amber heating lamp", 0x6E4A2A, .05f, .78f, 1, Color.black);
            var s = new Geometry();
            s.Lathe(plinth, Vector3.zero, Quaternion.identity, 48, P(0, 0), P(80, 0), P(84, 3), P(84, 16), P(80, 20), P(66, 22), P(0, 22));
            // the rocker on the base's front, a little to the right of the handle (the base's +Z is the room)
            var turn = Quaternion.Euler(0, -40, 0);
            s.Slab(rocker, turn * V(0, 11, 84), 20, 11, 8, 3, 1.2f, turn);
            s.Slab(parts.Lamp, turn * V(0, 11, 84) + turn * V(18, 0, -1.4f), 7, 4, 3, 1.4f, .5f, turn);
            Render(stand, s, sown);
            Solid(stand, V(0, 9, 0), V(150, 18, 150));
            parts.Switch = Child(stand, "Kettle switch");
            parts.Switch.localPosition = turn * V(0, 11, 84) * .001f;
            parts.Switch.localRotation = turn;
            Solid(parts.Switch, V(6, 6, 4), V(46, 30, 34));
            return parts;
        }

        // ---------------------------------------------------------------- the tea tin

        public static void TeaTin(Transform root)
        {
            var own = Owner(root.gameObject);
            Material tin = Finish(own, "Lacquered green tin", 0x2F4A3A, .55f, .5f);
            Material lid = Finish(own, "Worn brass lid", 0x8E7744, .7f, .45f);
            Material label = Finish(own, "Faded paper label", 0xC9B98E, .0f, .25f);
            Material ink = Finish(own, "Brush ink", 0x3A2A22, .0f, .3f);
            var b = new Geometry();
            b.Lathe(tin, Vector3.zero, Quaternion.identity, 48, P(0, 0), P(35, 0), P(36, 1.5f), P(36, 96), P(35, 98), P(0, 98));
            b.Lathe(label, Vector3.zero, Quaternion.identity, 48, P(36.3f, 30), P(36.3f, 74));
            b.Lathe(lid, V(0, 95, 0), Quaternion.identity, 48, P(0, 0), P(37.2f, 0), P(37.7f, 2), P(37.7f, 15), P(36.6f, 17), P(0, 17));
            // two brushed characters' worth of ink on the label, facing the room
            b.Slab(ink, V(0, 61, 36.6f), 9, 14, .3f, 1.5f, .1f);
            b.Slab(ink, V(0, 43, 36.6f), 10, 12, .3f, 1.5f, .1f);
            Render(root, b, own);
            Solid(root, V(0, 57, 0), V(76, 114, 76));
        }

        // ---------------------------------------------------------------- paper cups

        public sealed class CupParts { public Transform Liquid, Grip; public Material LiquidMat; }
        public const float PaperCupRim = .0885f;

        public static CupParts PaperCup(Transform root)
        {
            var own = Owner(root.gameObject);
            var parts = new CupParts();
            Material paper = Finish(own, "Paper cup", 0xEDEAE0, .0f, .22f);
            Material band = Finish(own, "Printed band", 0x5D7A80, .0f, .3f);
            var b = new Geometry();
            b.Lathe(paper, Vector3.zero, Quaternion.identity, 40, P(0, 1.5f), P(24.5f, 1.5f), P(25.5f, 0), P(26.6f, 0), P(35.2f, 85),
                P(36.6f, 86.5f), P(37, 88), P(36, 89.3f), P(34.8f, 88.3f), P(34.6f, 86.5f), P(26, 4), P(0, 4));
            b.Lathe(band, Vector3.zero, Quaternion.identity, 40, P(30.9f, 40), P(32.6f, 52));
            Render(root, b, own);
            Solid(root, V(0, 45, 0), V(74, 90, 74));

            parts.Liquid = Child(root, "Water surface");
            parts.LiquidMat = Finish(own, "Water in the cup", 0x9CBABA, .02f, .94f, .5f);
            var w = new Geometry();
            w.Lathe(parts.LiquidMat, Vector3.zero, Quaternion.identity, 40, P(1.01f, .5f), P(.97f, .15f), P(0, 0));
            Render(parts.Liquid, w, own, false);

            parts.Grip = Child(root, "Gloved right hand");
            Glove(own, out var leather, out var knit, out var cloth);
            var hand = new Geometry();
            const float R = 33;
            // the palm against the right of the cup, the fingers round its far side, the thumb round the near side
            hand.Sweep(leather, Vector3.right, 2.3f, K(R + 13, 14, -6, 9), K(R + 14, 42, -4, 10.5f), K(R + 13, 70, -3, 9.5f));
            for (int i = 0; i < 4; i++)
            {
                float y = 72 - i * 15.5f, r = 6.3f - i * .35f, rr = R + 1.2f + (y < 40 ? -2.5f : 0) + r;
                var knots = new List<Vector4>();
                foreach (float a in new[] { -12f, 22, 56, 90, 116 - i * 6 })
                {
                    float rad = a * Mathf.Deg2Rad;
                    knots.Add(K(Mathf.Cos(rad) * rr, y, Mathf.Sin(rad) * rr, r * (a > 100 ? .82f : 1)));
                }
                hand.Sweep(leather, Vector3.up, .92f, knots.ToArray());
            }
            {
                float rr = R + 7.5f;
                hand.Sweep(leather, Vector3.up, .9f, K(Mathf.Cos(-.3f) * rr, 58, Mathf.Sin(-.3f) * rr, 8),
                    K(Mathf.Cos(-.9f) * rr, 63, Mathf.Sin(-.9f) * rr, 7.4f), K(Mathf.Cos(-1.45f) * rr, 66, Mathf.Sin(-1.45f) * rr, 6.6f),
                    K(Mathf.Cos(-1.85f) * rr, 66, Mathf.Sin(-1.85f) * rr, 5.6f));
            }
            hand.Sweep(knit, Vector3.up, .8f, K(R + 15, 10, -8, 18), K(R + 26, -14, -26, 19));
            hand.Sweep(cloth, Vector3.up, .8f, K(R + 26, -14, -26, 22), K(R + 44, -66, -66, 26), K(R + 58, -130, -108, 30));
            Render(parts.Grip, hand, own);
            parts.Grip.gameObject.SetActive(false);
            return parts;
        }

        // A crushed paper cup (when it is tossed).
        public static void Crush(Transform root)
        {
            var filter = root.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) return;
            var mesh = Object.Instantiate(filter.sharedMesh);
            mesh.hideFlags = HideFlags.DontSave;
            Owner(root.gameObject).Items.Add(mesh);
            var v = mesh.vertices;
            var rng = new System.Random(v.Length);
            for (int i = 0; i < v.Length; i++)
            {
                var p = v[i];
                float squeeze = .45f + .25f * Mathf.Sin(p.y * 90 + Mathf.Atan2(p.z, p.x) * 3);
                v[i] = new Vector3(p.x * squeeze, p.y * .55f, p.z * squeeze * 1.15f) + new Vector3((float)rng.NextDouble() - .5f, (float)rng.NextDouble() - .5f, (float)rng.NextDouble() - .5f) * .004f;
            }
            mesh.vertices = v;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            filter.sharedMesh = mesh;
        }

        // ---------------------------------------------------------------- the cigarette and the lighter

        public sealed class CigaretteParts { public Transform Paper, Ash, Ember, Grip, Tip; public Material EmberMat; }
        public const float FilterLength = .024f, PaperLength = .060f;

        // Filter end at the origin, burning end along +Z.
        public static CigaretteParts Cigarette(Transform root)
        {
            var own = Owner(root.gameObject);
            var parts = new CigaretteParts();
            Material filter = Finish(own, "Cork filter paper", 0xC79458, .0f, .3f);
            Material gold = Finish(own, "Gilt ring", 0xB3934F, .6f, .5f);
            Material paper = Finish(own, "Cigarette paper", 0xF1EEE6, .0f, .2f);
            Material ash = Finish(own, "Ash", 0x8B8986, .0f, .05f);
            parts.EmberMat = Finish(own, "Ember", 0x3A1A10, .0f, .2f, 1, Color.black);
            var b = new Geometry();
            b.Lathe(filter, Vector3.zero, Front, 18, P(0, 0), P(3.7f, 0), P(3.9f, .5f), P(3.9f, 24), P(0, 24));
            b.Lathe(gold, Vector3.zero, Front, 18, P(3.96f, 22.4f), P(3.96f, 24));
            Render(root, b, own);

            parts.Paper = Child(root, "Paper");
            parts.Paper.localPosition = V(0, 0, 24) * .001f;
            var p = new Geometry();
            p.Lathe(paper, Vector3.zero, Front, 18, P(0, 0), P(3.85f, 0), P(3.85f, 60), P(0, 60));
            Render(parts.Paper, p, own);

            parts.Ember = Child(root, "Ember");
            var e = new Geometry();
            e.Lathe(parts.EmberMat, Vector3.zero, Front, 16, P(0, -.6f), P(3.9f, -.6f), P(3.8f, .9f), P(2.4f, 1.6f), P(0, 1.8f));
            Render(parts.Ember, e, own, false);

            parts.Ash = Child(root, "Ash");
            var a = new Geometry();
            a.Lathe(ash, Vector3.zero, Front, 14, P(0, 0), P(3.75f, 0), P(3.6f, .85f), P(2.6f, 1), P(0, 1));
            Render(parts.Ash, a, own, false);
            parts.Tip = Child(root, "Tip");

            parts.Grip = Child(root, "Gloved right hand");
            Glove(own, out var leather, out var knit, out var cloth);
            var hand = new Geometry();
            // index and middle fingers either side of the filter end, ring and little finger folded, the back of the hand to the eye
            hand.Sweep(leather, Vector3.forward, 2.6f, K(9, -120, 13, 11), K(9, -92, 15, 12), K(9, -58, 15, 11));
            hand.Sweep(leather, Vector3.forward, .95f, K(-9, -46, 15, 8), K(-9, -21, 16, 7.4f), K(-8, 2, 17, 6.7f), K(-7, 17, 19, 6.2f), K(-6, 25, 22, 5.6f));
            hand.Sweep(leather, Vector3.forward, .95f, K(6, -48, 15, 8.2f), K(6, -21, 16, 7.6f), K(5, 3, 17, 7), K(4, 21, 19, 6.4f), K(3, 29, 22, 5.8f));
            hand.Sweep(leather, Vector3.forward, .95f, K(19, -48, 15, 7.6f), K(21, -31, 22, 7), K(20, -25, 34, 6.4f), K(18, -35, 40, 5.8f));
            hand.Sweep(leather, Vector3.forward, .95f, K(30, -52, 15, 6.8f), K(32, -40, 21, 6.2f), K(31, -34, 30, 5.6f), K(29, -41, 34, 5));
            hand.Sweep(leather, Vector3.forward, .95f, K(-19, -97, 20, 10), K(-29, -74, 26, 9), K(-27, -54, 32, 8), K(-19, -42, 36, 7));
            hand.Sweep(knit, Vector3.forward, 1, K(9, -116, 13, 23), K(9, -142, 12, 24));
            hand.Sweep(cloth, Vector3.forward, 1, K(9, -142, 12, 27), K(11, -200, 4, 30), K(13, -270, -8, 33));
            Render(parts.Grip, hand, own);
            return parts;
        }

        public sealed class LighterParts { public Transform Flame; public Light Light; }

        // Body upright from the origin, the wheel on top; the left hand round it, the thumb on the wheel.
        public static LighterParts Lighter(Transform root)
        {
            var own = Owner(root.gameObject);
            var parts = new LighterParts();
            Material body = Finish(own, "Cheap lighter, dull red", 0x8E3326, .05f, .55f);
            Material hood = Finish(own, "Lighter hood", 0x9A9EA2, .8f, .5f);
            Material dark = Finish(own, "Flint wheel", 0x3B3D3F, .7f, .35f);
            var b = new Geometry();
            b.Slab(body, V(0, 38, 0), 25, 76, 12, 4.5f, 1.6f);
            b.Slab(hood, V(0, 82, 0), 23, 12, 12, 2, .8f);
            b.Lathe(dark, V(-3, 90, 0), Quaternion.Euler(0, 0, 90), 14, P(0, -4.5f), P(4.2f, -4.5f), P(4.2f, 4.5f), P(0, 4.5f));
            b.Slab(dark, V(6, 88.5f, 0), 9, 4, 9, 1.5f, .5f);
            Glove(own, out var leather, out var knit, out var cloth);
            for (int i = 0; i < 4; i++)
            {
                float y = 62 - i * 16, r = 6.5f - i * .4f;
                b.Sweep(leather, Vector3.up, .92f, K(-17, y, 9, r), K(-6, y, 14.5f, r * .98f), K(6, y, 14.5f, r * .95f), K(15, y, 9, r * .9f), K(17, y, 1, r * .8f));
            }
            b.Sweep(leather, Vector3.right, 2.2f, K(-22, 2, 0, 9), K(-23, 30, 0, 10), K(-22, 58, 0, 9));
            b.Sweep(leather, Vector3.up, .92f, K(-22, 56, -8, 8), K(-16, 74, -6, 7.4f), K(-8, 88, -3, 6.8f), K(-2, 95, -1, 6.2f));
            b.Sweep(knit, Vector3.up, .8f, K(-22, 2, -2, 19), K(-25, -24, -10, 20));
            b.Sweep(cloth, Vector3.up, .8f, K(-25, -24, -10, 23), K(-32, -100, -32, 28), K(-40, -170, -60, 31));
            Render(root, b, own);

            parts.Flame = Child(root, "Flame");
            parts.Flame.localPosition = V(4, 92, 0) * .001f;
            var flame = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Lighter flame", hideFlags = HideFlags.DontSave };
            own.Items.Add(flame);
            flame.SetColor("_BaseColor", new Color(1f, .72f, .32f, .8f));
            Transparent(flame);
            flame.SetFloat("_DstBlend", (float)BlendMode.One);
            var f = new Geometry();
            f.Lathe(flame, Vector3.zero, Quaternion.identity, 16, P(0, 0), P(3.2f, 3), P(3.4f, 8), P(2.2f, 16), P(0, 25));
            Render(parts.Flame, f, own, false);
            var lightGo = new GameObject("Flame light");
            lightGo.transform.SetParent(parts.Flame, false);
            lightGo.transform.localPosition = V(0, 12, 0) * .001f;
            parts.Light = lightGo.AddComponent<Light>();
            parts.Light.type = LightType.Point;
            parts.Light.color = new Color(1f, .66f, .36f);
            parts.Light.range = 1.1f;
            parts.Light.intensity = .9f;
            parts.Light.shadows = LightShadows.None;
            parts.Flame.gameObject.SetActive(false);
            return parts;
        }

        static void Glove(B1OwnedAssets own, out Material leather, out Material knit, out Material cloth)
        {
            // the same worn glove and jacket as the bedside mug's grip (NightShiftProps)
            leather = Finish(own, "Worn charcoal glove", 0x514D46, .03f, .34f);
            knit = Finish(own, "Ribbed wrist gasket", 0x333838, 0, .22f);
            cloth = Finish(own, "Faded work jacket", 0x495558, 0, .20f);
        }

        // ---------------------------------------------------------------- water, steam and smoke

        // A thin column of water between two points (the dispenser's tap or the kettle's spout and the cup).
        public static Transform Stream(Transform parent)
        {
            var go = new GameObject("Pouring water");
            go.transform.SetParent(parent, false);
            var own = Owner(go);
            var g = new Geometry();
            var mat = Finish(own, "Pouring water", 0xBFD6D8, .0f, .95f, .55f);
            g.Lathe(mat, Vector3.zero, Quaternion.identity, 10, P(1, 0), P(1, 1));
            Render(go.transform, g, own, false);
            go.SetActive(false);
            return go.transform;
        }

        public static void Span(Transform stream, Vector3 from, Vector3 to, float thickness)
        {
            var d = to - from;
            if (d.sqrMagnitude < 1e-6f) { stream.gameObject.SetActive(false); return; }
            stream.gameObject.SetActive(true);
            stream.SetPositionAndRotation(from, Quaternion.FromToRotation(Vector3.up, d.normalized));
            // the geometry is in millimetres: radius 1 and height 1 come out as 1 mm
            stream.localScale = new Vector3(thickness * 1000, d.magnitude * 1000, thickness * 1000);
        }

        static Material smokeMat;

        // The street's steam material when the district is loaded (its puff texture), else a soft round dot of our own.
        public static Material SmokeMaterial()
        {
            if (smokeMat != null) return smokeMat;
            for (int s = 0; s < SceneManager.sceneCount && smokeMat == null; s++)
            {
                var scene = SceneManager.GetSceneAt(s);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var r in root.GetComponentsInChildren<ParticleSystemRenderer>(true))
                        if (r.name.StartsWith("Steam - ") && r.sharedMaterial != null) { smokeMat = r.sharedMaterial; break; }
                    if (smokeMat != null) break;
                }
            }
            if (smokeMat != null) return smokeMat;
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Soft puff", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + .5f) / size * 2 - 1, dy = (y + .5f) / size * 2 - 1;
                    float a = Mathf.Clamp01(1 - Mathf.Sqrt(dx * dx + dy * dy));
                    px[y * size + x] = new Color(1, 1, 1, a * a * (3 - 2 * a));
                }
            tex.SetPixels32(px);
            tex.Apply();
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Universal Render Pipeline/Unlit");
            smokeMat = new Material(shader) { name = "Hand smoke", hideFlags = HideFlags.DontSave };
            smokeMat.SetTexture("_BaseMap", tex);
            smokeMat.SetColor("_BaseColor", Color.white);
            Transparent(smokeMat);
            return smokeMat;
        }

        // Rising wisps (steam off a cup or the kettle's spout, the smoke off a cigarette's tip); the owner sets the rate.
        public static ParticleSystem Wisps(Transform parent, string name, Color colour, float size, float rise, float life)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.playOnAwake = false; main.duration = 4;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * .7f, life);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0, rise * .2f);
            main.startSize = new ParticleSystem.MinMaxCurve(size * .6f, size);
            main.startRotation = new ParticleSystem.MinMaxCurve(0, 6.28f);
            main.startColor = colour;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 80;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            var em = ps.emission; em.rateOverTime = 0;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 8; shape.radius = size * .15f;
            var col = ps.colorOverLifetime; col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .18f), new GradientAlphaKey(.45f, .6f), new GradientAlphaKey(0, 1) });
            col.color = grad;
            var sol = ps.sizeOverLifetime; sol.enabled = true; sol.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, .5f, 1, 3.2f));
            // up in the world whichever way the cup or the cigarette is turned
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0); vel.y = new ParticleSystem.MinMaxCurve(rise); vel.z = new ParticleSystem.MinMaxCurve(0);
            var noise = ps.noise; noise.enabled = true; noise.strength = rise * .5f; noise.frequency = .9f; noise.scrollSpeed = .4f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = SmokeMaterial(); r.renderMode = ParticleSystemRenderMode.Billboard; r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false; r.sortingFudge = -2;
            ps.Play();
            return ps;
        }

        // Breath and smoke let out of the mouth, and ash knocked off: emitted in puffs by B1Hand.
        public static ParticleSystem Puffs(Transform parent, string name, float gravity, float drag)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.playOnAwake = false; main.duration = 4;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 160;
            main.gravityModifier = gravity;
            var em = ps.emission; em.rateOverTime = 0;
            var shape = ps.shape; shape.enabled = false;
            var col = ps.colorOverLifetime; col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .1f), new GradientAlphaKey(.5f, .5f), new GradientAlphaKey(0, 1) });
            col.color = grad;
            var sol = ps.sizeOverLifetime; sol.enabled = true; sol.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, .35f, 1, 2.6f));
            if (drag > 0)
            {
                var lim = ps.limitVelocityOverLifetime;
                lim.enabled = true; lim.limit = 100; lim.dampen = 0; lim.drag = drag;
                lim.multiplyDragByParticleSize = false; lim.multiplyDragByParticleVelocity = true;
            }
            var noise = ps.noise; noise.enabled = true; noise.strength = .06f; noise.frequency = .7f; noise.scrollSpeed = .3f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = SmokeMaterial(); r.renderMode = ParticleSystemRenderMode.Billboard; r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false; r.minParticleSize = 0; r.maxParticleSize = .6f;
            ps.Play();
            return ps;
        }
    }
}
