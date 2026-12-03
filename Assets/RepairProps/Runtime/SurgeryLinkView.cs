using System.Collections.Generic;
using BorderRepair.Controls;
using BorderRepair.UI;
using UnityEngine;
using UnityEngine.UI;

namespace BorderRepair.RepairProps
{
    /// <summary>
    /// What the visor draws while the player links into the operating table: the eyelids and the dark, the six fingers given
    /// up for six arms (<see cref="Hands"/>; kept on its own, so it can be taken out), the frame the table camera opens in.
    /// Drawn from the link clock alone. Coordinates are 1600 x 900 from the top left, as in the preview.
    /// </summary>
    [AddComponentMenu("")]
    internal sealed class SurgeryLinkView : MonoBehaviour
    {
        // Beats of the hands, between the eyes shutting and the table camera opening.
        const float Map = 2.78f, Arm0 = 3.66f, Step = .25f, Dark = SurgeryLinkClock.Dark, Feed = SurgeryLinkClock.Feed, Lock = SurgeryLinkClock.Lock;
        public const float Windows = 7.35f;   // the table's own interface comes up
        public static float ArmAt(int arm) => Arm0 + arm * Step;

        static readonly Color Amber = RepairPropCyberStyle.Amber, Hot = RepairPropCyberStyle.Hot, Green = RepairPropCyberStyle.Ok;

        Canvas canvas;
        RectTransform root;
        LinkInk ink;
        Font font;
        readonly Dictionary<string, Text> texts = new Dictionary<string, Text>();
        readonly HashSet<string> used = new HashSet<string>();
        readonly List<Vector2> pen = new List<Vector2>(), cut = new List<Vector2>();

        // The table is here, not in GameText: those entries are matched as phrases anywhere in a string, and these are short.
        static string Say(string zh, string ja, string en) =>
            GameLocalization.Language == GameLanguage.Japanese ? ja : GameLocalization.Language == GameLanguage.English ? en : zh;

        static string ArmName(int i) => i switch
        {
            0 => Say("扫描臂", "スキャン", "Scanner"), 1 => Say("探针臂", "プローブ", "Probe"), 2 => Say("钻头臂", "ドリル", "Drill"),
            3 => Say("夹爪臂", "グリッパー", "Gripper"), 4 => Say("吸引臂", "吸引", "Suction"), _ => Say("切割臂", "切断", "Cutter"),
        };

        public void Build()
        {
            font = RepairPropCyberStyle.UiFontOr(UIFontProvider.GetCjkFont(Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")));
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 31000;   // the dark covers every other HUD
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600, 900);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = .5f;
            gameObject.AddComponent<HudLensExempt>();   // bent, the dark would not reach the screen's corners
            var group = gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = group.interactable = false;
            root = (RectTransform)transform;
            var go = new GameObject("Ink", typeof(RectTransform), typeof(CanvasRenderer));
            go.transform.SetParent(root, false);
            ink = go.AddComponent<LinkInk>();
            ink.raycastTarget = false;
            var r = ink.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(.5f, .5f);
            r.sizeDelta = new Vector2(1600, 900);
            canvas.enabled = false;
        }

        public void Hide() { if (canvas != null) canvas.enabled = false; }

        /// <param name="t">The beat.</param>
        /// <param name="hands">This link shows the hands.</param>
        public void Draw(float t, bool hands, bool leaving)
        {
            if (!canvas.enabled) canvas.enabled = true;
            ink.Begin();
            used.Clear();
            if (t < Dark || t >= SurgeryLinkClock.Back) Lids(LidsAt(t));
            else if (t < Feed) ink.Rect(-3000, -3000, 3000, 3000, Color.black);
            else Letterbox(t, leaving);
            if (hands && !leaving) Hands(t);
            if (!leaving) { Frame(t); Header(t, hands); }
            else Caption(Say("断开", "切断", "DISCONNECTED"), "out", 800, 518, 28, Amber, Ease(t, 9.14f, 9.22f) * (1 - Ease(t, 9.52f, 9.67f)));
            if (!leaving && hands && t < .8f)
            {
                float k = Ease(t, .14f, .30f) * (1 - Ease(t, .50f, .80f));
                Caption(Say("接入手术台", "手術台に接続", "LINKING TO THE TABLE"), "start", 800, 806, 26, Amber, k);
                Pen(700, 828, 700 + 200 * Ease(t, .14f, .40f), 828);
                ink.Line(pen, Fade(Amber, k), 2);
            }
            ink.End();
            foreach (var pair in texts) if (pair.Value.enabled && !used.Contains(pair.Key)) pair.Value.enabled = false;
        }

        // ------------------------------------------------------------------------------------------------ eyes and dark
        static float LidsAt(float t)
        {
            if (t >= SurgeryLinkClock.Back)
            {
                float b = t - SurgeryLinkClock.Back;
                return Mathf.Max(1 - Ease(b, .02f, .34f), Mathf.Max(0, 1 - Mathf.Abs(b - .46f) / .10f) * .7f);
            }
            float blink = Mathf.Max(0, 1 - Mathf.Abs(t - (SurgeryLinkClock.In + .17f)) / .09f) * .62f;
            return Mathf.Max(blink, Ease(t, SurgeryLinkClock.Drop + .14f, Dark));
        }

        void Lids(float k)
        {
            if (k <= .001f) return;
            float w = root.rect.width, h = root.rect.height, feather = (.10f * (1 - k) + .015f) * h;
            const int n = 24;
            for (int i = 0; i < n; i++)
            {
                float x0 = -1.04f + 2.08f * i / n, x1 = -1.04f + 2.08f * (i + 1) / n;
                float Top(float x) { float c = .11f * (1 - x * x); return (Mathf.Lerp(1.25f, .5f - c * .2f, k) + c * (1 - k) - .5f) * h; }
                float Bottom(float x) { float c = .11f * (1 - x * x); return (Mathf.Lerp(-.25f, .5f - c * .2f, k) - c * (1 - k) - .5f) * h; }
                float a = x0 * w / 2, b = x1 * w / 2;
                ink.Quad(new Vector2(a, Top(x0)), new Vector2(b, Top(x1)), new Vector2(b, h * 1.6f), new Vector2(a, h * 1.6f), Color.black, Color.black);
                ink.Quad(new Vector2(a, Top(x0) - feather), new Vector2(b, Top(x1) - feather), new Vector2(b, Top(x1)), new Vector2(a, Top(x0)), Color.clear, Color.black);
                ink.Quad(new Vector2(a, Bottom(x0)), new Vector2(b, Bottom(x1)), new Vector2(b, -h * 1.6f), new Vector2(a, -h * 1.6f), Color.black, Color.black);
                ink.Quad(new Vector2(a, Bottom(x0) + feather), new Vector2(b, Bottom(x1) + feather), new Vector2(b, Bottom(x1)), new Vector2(a, Bottom(x0)), Color.clear, Color.black);
            }
        }

        // The table camera opens from a line to a window, then to the whole view; leaving, it shuts the same way.
        static Vector2 Opening(float t, bool leaving)
        {
            float a = Out(t, Feed, Feed + .16f), b = Out(t, Feed + .12f, Feed + .50f), c = Ease(t, Lock + .02f, Lock + .42f);
            float w = Mathf.Lerp(Mathf.Lerp(0, .50f, a), 1, c), h = Mathf.Lerp(Mathf.Lerp(.006f, .62f, b), 1, c);
            if (!leaving) return new Vector2(w, h);
            float o = SurgeryLinkClock.Out;
            return new Vector2(Mathf.Lerp(1, 0, Out(t, o + .24f, o + .46f)), Mathf.Lerp(1, .006f, Out(t, o + .06f, o + .30f)));
        }

        void Letterbox(float t, bool leaving)
        {
            var open = Opening(t, leaving);
            if (open.x > .9995f && open.y > .9995f) return;
            float w = root.rect.width * open.x / 2, h = root.rect.height * open.y / 2;
            ink.Rect(-3000, -3000, -w, 3000, Color.black); ink.Rect(w, -3000, 3000, 3000, Color.black);
            ink.Rect(-w, h, w, 3000, Color.black); ink.Rect(-w, -3000, w, -h, Color.black);
        }

        /// <summary>How far the table camera is off level: it hunts, overshoots once, then holds (degrees).</summary>
        public static float Roll(float t)
        {
            if (t < Feed || t > Lock) return 0;
            float d = t - Feed;
            return -17.2f * Mathf.Exp(-d * 2.1f) * Mathf.Cos(d * 5.4f) * (1 - Ease(t, Lock - .18f, Lock));
        }

        void Frame(float t)
        {
            float a = Ease(t, Feed, Feed + .12f) * (1 - Ease(t, Windows - .05f, Windows + .25f));
            if (a <= 0) return;
            var open = Opening(t, false);
            float w = root.rect.width * open.x / 2 + 8, h = root.rect.height * open.y / 2 + 8;
            Brackets(800 - w, 450 - h, w * 2, h * 2, 30, Fade(Amber, a));
            bool locked = t > Lock;
            var c = Fade(locked ? Green : Amber, a * .8f);
            Pen(650, 450, 754, 450); ink.Line(pen, c, 2);
            Pen(846, 450, 950, 450); ink.Line(pen, c, 2);
            float r = Roll(t) * Mathf.Deg2Rad, cos = Mathf.Cos(r), sin = Mathf.Sin(r);
            foreach (int s in new[] { -1, 1 })
            {
                Pen(800 + s * 164 * cos, 450 + s * 164 * sin, 800 + s * 225 * cos, 450 + s * 225 * sin);
                ink.Line(pen, c, 2);
            }
            if (locked) Caption(Say("接入", "接続", "LINKED"), "linked", 800, 450, 30, Green, a * (1 - Ease(t, Lock, Lock + .5f)));
        }

        void Header(float t, bool hands)
        {
            float a = Ease(t, Map + .05f, Map + .30f) * (1 - Ease(t, Windows - .30f, Windows - .02f));
            if (a <= 0) return;
            ink.RectPx(96, 62, 104, 92, Fade(Amber, a));
            Caption(Say("神经链路 // 手术台", "神経リンク // 手術台", "NEURAL LINK // TABLE"), "head", 116, 78, 26, Amber, a, TextAnchor.MiddleLeft);
            Caption("NL-07", "code", 96, 110, 18, Amber, a * .55f, TextAnchor.MiddleLeft);
            int taken = 0;
            for (int i = 0; i < 6; i++) if (t > ArmAt(i) + .12f) taken++;
            bool locked = t > Lock;
            string state = locked ? Say("已同步", "同期済み", "IN SYNC") : t >= Feed - .3f || !hands ? Say("画面校准", "映像補正", "LEVELLING")
                : t < Arm0 - .1f ? Say("握手", "接続確認", "HANDSHAKE") : Say("通道 ", "チャンネル ", "CHANNEL ") + taken + "/6";
            Caption(state, "state", 1504, 78, 26, locked ? Green : Amber, a, TextAnchor.MiddleRight);
            float p = t < Arm0 ? Ease(t, Map, Arm0) * .16f : t < Feed ? .16f + .54f * Mathf.Clamp01((t - Arm0) / (ArmAt(5) + .2f - Arm0)) : .70f + .30f * Ease(t, Feed, Lock);
            ink.RectPx(1204, 102, 1504, 107, Fade(Amber, a * .16f));
            ink.RectPx(1204, 102, 1204 + 300 * p, 107, Fade(locked ? Green : Amber, a * .95f));
        }

        // ------------------------------------------------------------------------------------------------ the hands
        // Bones of the player's own hands, hanging from the wrist, thumbs towards the table; x is mirrored for the right hand.
        static readonly Vector2[][] Fingers =
        {
            new[] { V(22, 16), V(56, 52), V(84, 92), V(98, 120) },
            new[] { V(16, 22), V(34, 98), V(42, 148), V(44, 176), V(44, 198) },
            new[] { V(2, 24), V(4, 104), V(6, 160), V(6, 192), V(6, 216) },
            new[] { V(-12, 22), V(-25, 98), V(-31, 148), V(-33, 178), V(-33, 200) },
            new[] { V(-24, 16), V(-50, 86), V(-64, 124), V(-70, 146), V(-73, 164) },
        };
        static readonly Vector2[] Carpals = { V(-22, 2), V(-8, 4), V(8, 4), V(22, 0), V(-16, 14), V(0, 15), V(15, 12) };
        static readonly float[] BoneWidth = { 12, 10.5f, 9, 7.5f }, ArmAngle = { -148, 180, 148, 32, 0, -32 };
        static readonly int[] FingerOf = { 0, 1, 2, 2, 1, 0 };   // arms 1-3: left thumb, index, middle; 4-6: right middle, index, thumb
        const float HandScale = 1.42f, RingX = 800, RingY = 492, Ring = 158;
        static Vector2 V(float x, float y) => new Vector2(x, y);
        static Vector2 Wrist(bool left) => V(left ? 322 : 1278, 318);
        static Vector2 On(bool left, Vector2 p) => Wrist(left) + new Vector2((left ? 1 : -1) * p.x, p.y) * HandScale;
        static int ArmOf(bool left, int finger) => finger > 2 ? -1 : left ? finger : 5 - finger;

        void Hands(float t)
        {
            float a = Ease(t, Map, Map + .22f) * (1 - Ease(t, Feed - .26f, Feed));
            if (a <= 0) return;
            // One line in, from the socket behind the right ear (off the right edge), across to the spine, down both arms.
            pen.Clear(); pen.Add(V(1600 + 400, 330)); pen.Add(V(1520, 330)); pen.Add(V(1452, 168)); pen.Add(V(800, 168));
            ink.Line(Part(Out(t, Map, Map + .38f)), Fade(Hot, a * Mathf.Lerp(1, .4f, Ease(t, Map + .6f, Map + 1f))), 2.6f);
            float lead = Ease(t, Map + .26f, Map + .62f), bones = Ease(t, Map + .42f, Map + .80f);
            if (lead > 0) ink.Disc(V(800, 168), 5, Fade(Hot, a * lead));
            for (int h = 0; h < 2; h++) Hand(t, a, h == 0, lead, bones);
            Table(t, a, Ease(t, Map + .40f, Map + .85f));
            for (int i = 0; i < 6; i++) Channel(t, a, i, Ease(t, Map + .40f, Map + .85f));
        }

        void Hand(float t, float a, bool left, float lead, float bones)
        {
            var o = Wrist(left);
            Curve(V(800, 168), V(Mathf.Lerp(800, o.x, .75f), 168), V(o.x, 178), V(o.x, 312));
            ink.Line(Part(lead), Fade(Hot, a * Mathf.Lerp(.9f, .35f, Ease(t, Map + .8f, Map + 1.2f))), 2);
            Bone(On(left, V(-18, -92)), On(left, V(-14, -8)), 9, Amber, a * bones * .05f, a * bones * .30f);
            Bone(On(left, V(17, -92)), On(left, V(13, -8)), 9, Amber, a * bones * .05f, a * bones * .30f);
            foreach (var p in Carpals) Circle(On(left, p), 8, Fade(Amber, a * bones * .55f), 1.5f);
            for (int f = 0; f < 5; f++)
            {
                int arm = ArmOf(left, f);
                float taken = arm < 0 ? 0 : Ease(t, ArmAt(arm) - .02f, ArmAt(arm) + .16f);
                float twitch = arm < 0 ? 0 : Mathf.Sin(Mathf.Clamp01((t - ArmAt(arm) + .10f) / .22f) * Mathf.PI) * .10f;
                float k = Ease(t, Map + .42f + f * .05f, Map + .72f + f * .05f);
                var points = Fingers[f];
                Vector2 At(int n) { var p = On(left, points[n]); return n < 2 ? p : Vector2.Lerp(p, On(left, points[1]), twitch * (n - 1)); }
                for (int n = 0; n < points.Length - 1; n++)
                    Bone(At(n), At(n + 1), BoneWidth[n] * (f == 0 ? 1.08f : f == 4 ? .86f : 1), arm < 0 ? Amber : Hot,
                        a * k * (arm < 0 ? .05f : Mathf.Lerp(.30f, 0, taken)), a * k * (arm < 0 ? .42f : Mathf.Lerp(.95f, .20f, taken)));
            }
            int last = left ? 2 : 5;
            float gone = Ease(t, ArmAt(last) + .12f, ArmAt(last) + .24f);
            Caption(left ? Say("左手", "左手", "LEFT HAND") : Say("右手", "右手", "RIGHT HAND"), left ? "left" : "right", o.x, 704, 26, Amber, a * bones * Mathf.Lerp(.95f, .45f, gone));
            Caption(Say("让出", "明け渡し", "GIVEN UP"), left ? "leftgone" : "rightgone", o.x, 742, 26, Hot, a * gone);
        }

        // The gantry's ring from above, its six arms folded along it, and the bed.
        void Table(float t, float a, float k)
        {
            if (k <= 0) return;
            foreach (var (r, alpha, w) in new[] { (Ring, .8f, 2.4f), (Ring - 14, .25f, 1.2f) })
            {
                pen.Clear();
                int n = Mathf.Max(1, Mathf.RoundToInt(72 * k));
                for (int i = 0; i <= n; i++) { float th = -Mathf.PI / 2 + i / 72f * Mathf.PI * 2; pen.Add(V(RingX + Mathf.Cos(th) * r, RingY + Mathf.Sin(th) * r)); }
                ink.Line(pen, Fade(Amber, a * alpha), w);
            }
            pen.Clear();
            foreach (var p in new[] { V(-30, -118), V(30, -118), V(30, -78), V(42, -70), V(42, 128), V(-42, 128), V(-42, -70), V(-30, -78), V(-30, -118) }) pen.Add(p + V(RingX, RingY));
            ink.Line(Part(k), Fade(Amber, a * .28f), 1.6f);
            Pen(RingX - 30, RingY - 78, RingX + 30, RingY - 78); ink.Line(pen, Fade(Amber, a * k * .28f), 1.6f);
            for (int i = 0; i < 6; i++)
            {
                float th = ArmAngle[i] * Mathf.Deg2Rad, m = Mathf.Cos(th) < 0 ? 1 : -1, on = Ease(t, ArmAt(i), ArmAt(i) + .14f);
                float since = t - ArmAt(i) - .06f, flex = since > 0 ? Mathf.Sin(Mathf.Clamp01(since / .55f) * Mathf.PI) : 0;
                var b = V(RingX + Mathf.Cos(th) * Ring, RingY + Mathf.Sin(th) * Ring);
                // folded, the forearm lies back along the upper arm; as its channel is taken it swings out over the bed
                float a1 = th + Mathf.PI + m * Mathf.Lerp(1f, .18f, flex), a2 = a1 - m * Mathf.Lerp(2.5f, .75f, flex);
                var e = b + V(Mathf.Cos(a1), Mathf.Sin(a1)) * 70;
                var q = e + V(Mathf.Cos(a2), Mathf.Sin(a2)) * 62;
                var c = on > .5f ? Hot : Amber;
                float alpha = a * k * Mathf.Lerp(.30f, 1, on);
                Bone(b, e, 9, c, alpha * Mathf.Lerp(.05f, .28f, on), alpha);
                Bone(e, q, 7, c, alpha * Mathf.Lerp(.05f, .28f, on), alpha);
                ink.Disc(b, 8, Fade(Color.black, a * k)); Circle(b, 8, Fade(c, alpha), 2);
                ink.Disc(e, 5, Fade(Color.black, a * k)); Circle(e, 5, Fade(c, alpha), 2);
                ink.Disc(q, 3.5f, Fade(c, alpha));
            }
            Caption(Say("手术台", "手術台", "TABLE"), "table", RingX, 704, 26, Amber, a * k * .95f);
        }

        // A finger's line runs across to its arm; one pulse goes down it as the arm moves.
        void Channel(float t, float a, int i, float k)
        {
            bool left = i < 3;
            var tip = On(left, Fingers[FingerOf[i]][Fingers[FingerOf[i]].Length - 1]);
            float th = ArmAngle[i] * Mathf.Deg2Rad, m = left ? 1 : -1;
            var e = V(RingX + Mathf.Cos(th) * (Ring + 8), RingY + Mathf.Sin(th) * (Ring + 8));
            void Wire() => Curve(tip, tip + V(m * 70, FingerOf[i] > 0 ? 46 : 22), e + V(-m * 120, 0), e);
            float fade = 1 - Ease(t, ArmAt(i) + .22f, ArmAt(i) + .62f), run = Ease(t, ArmAt(i) - .12f, ArmAt(i) + .10f);
            if (run > 0) { Wire(); ink.Line(Part(run), Fade(Hot, a * Mathf.Lerp(.34f, 1, fade)), Mathf.Lerp(1.4f, 3, fade)); }
            float pulse = (t - ArmAt(i) - .06f) / .26f;
            if (pulse > 0 && pulse < 1) { Wire(); var p = Part(pulse); ink.Disc(p[p.Count - 1], 6, Fade(Hot, a)); }
            float on = Ease(t, ArmAt(i), ArmAt(i) + .12f);
            Caption((i + 1) + " " + ArmName(i), "arm" + i, e.x - m * 14, e.y - 20, 22, on > .5f ? Hot : Amber, a * k * Mathf.Lerp(.38f, 1, on), left ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft);
        }

        static readonly Vector2[] BoneShape = { V(.06f, .7f), V(.12f, 1), V(.30f, .52f), V(.72f, .46f), V(.90f, .86f), V(.96f, .6f) };
        void Bone(Vector2 p, Vector2 q, float w, Color c, float fill, float edge)
        {
            if (fill <= .003f && edge <= .003f) return;
            var d = q - p;
            var n = new Vector2(-d.y, d.x).normalized;
            pen.Clear();
            for (int i = 0; i < BoneShape.Length; i++) pen.Add(p + d * BoneShape[i].x + n * (BoneShape[i].y * w));
            for (int i = BoneShape.Length - 1; i >= 0; i--) pen.Add(p + d * BoneShape[i].x - n * (BoneShape[i].y * w));
            if (fill > .003f) ink.Fan((p + q) / 2, pen, Fade(c, fill));
            pen.Add(pen[0]);
            ink.Line(pen, Fade(c, edge), 1.6f);
        }

        void Circle(Vector2 at, float r, Color c, float w)
        {
            pen.Clear();
            for (int i = 0; i <= 18; i++) { float a = i / 18f * Mathf.PI * 2; pen.Add(at + V(Mathf.Cos(a), Mathf.Sin(a)) * r); }
            ink.Line(pen, c, w);
        }

        // ------------------------------------------------------------------------------------------------ drawing
        static Color Fade(Color c, float a) { c.a = Mathf.Clamp01(a); return c; }
        void Pen(float x0, float y0, float x1, float y1) { pen.Clear(); pen.Add(V(x0, y0)); pen.Add(V(x1, y1)); }

        void Curve(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            pen.Clear();
            for (int i = 0; i <= 28; i++) { float t = i / 28f, m = 1 - t; pen.Add(m * m * m * a + 3 * m * m * t * b + 3 * m * t * t * c + t * t * t * d); }
        }

        // The first k of the line under the pen.
        List<Vector2> Part(float k)
        {
            if (k >= 1) return pen;
            cut.Clear();
            if (k <= 0) return cut;
            float length = 0;
            for (int i = 1; i < pen.Count; i++) length += Vector2.Distance(pen[i - 1], pen[i]);
            float left = length * k;
            cut.Add(pen[0]);
            for (int i = 1; i < pen.Count; i++)
            {
                float d = Vector2.Distance(pen[i - 1], pen[i]);
                if (left >= d) { cut.Add(pen[i]); left -= d; continue; }
                cut.Add(Vector2.Lerp(pen[i - 1], pen[i], d > 0 ? left / d : 0));
                break;
            }
            return cut;
        }

        void Brackets(float x, float y, float w, float h, float l, Color c)
        {
            l = Mathf.Min(l, Mathf.Min(w, h) / 2);
            for (int i = 0; i < 4; i++)
            {
                float cx = i % 2 == 0 ? x : x + w, cy = i < 2 ? y : y + h, dx = i % 2 == 0 ? l : -l, dy = i < 2 ? l : -l;
                pen.Clear(); pen.Add(V(cx + dx, cy)); pen.Add(V(cx, cy)); pen.Add(V(cx, cy + dy));
                ink.Line(pen, c, 2.5f);
            }
        }

        void Caption(string words, string key, float x, float y, int size, Color c, float a, TextAnchor align = TextAnchor.MiddleCenter)
        {
            if (a <= .004f) return;
            if (!texts.TryGetValue(key, out var text))
            {
                var go = new GameObject(key, typeof(RectTransform), typeof(CanvasRenderer));
                go.transform.SetParent(root, false);
                text = go.AddComponent<Text>();
                text.font = font; text.raycastTarget = false; text.supportRichText = false;
                text.horizontalOverflow = HorizontalWrapMode.Overflow; text.verticalOverflow = VerticalWrapMode.Overflow;
                var r = text.rectTransform;
                r.anchorMin = r.anchorMax = new Vector2(.5f, .5f);
                r.sizeDelta = new Vector2(10, 10);
                texts.Add(key, text);
            }
            used.Add(key);
            if (!text.enabled) text.enabled = true;
            if (text.text != words) text.text = words;
            text.fontSize = size; text.alignment = align; text.color = Fade(c, a);
            text.rectTransform.pivot = new Vector2(align == TextAnchor.MiddleLeft ? 0 : align == TextAnchor.MiddleRight ? 1 : .5f, .5f);
            text.rectTransform.anchoredPosition = new Vector2(x - 800, 450 - y);
        }

        static float Ease(float t, float a, float b) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, t));
        static float Out(float t, float a, float b) { float k = 1 - Mathf.InverseLerp(a, b, t); return 1 - k * k * k; }
    }

    /// <summary>One mesh of soft-edged lines and flat shapes, filled again every frame.</summary>
    [AddComponentMenu("")]
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class LinkInk : MaskableGraphic
    {
        readonly List<UIVertex> verts = new List<UIVertex>();
        readonly List<int> tris = new List<int>();

        public void Begin() { verts.Clear(); tris.Clear(); }
        public void End() => SetVerticesDirty();

        int Add(Vector2 p, Color c)
        {
            var v = UIVertex.simpleVert;
            v.position = p; v.color = c;
            verts.Add(v);
            return verts.Count - 1;
        }

        static Vector2 Local(Vector2 px) => new Vector2(px.x - 800, 450 - px.y);

        /// <summary>Corners in centred units, y up; the first pair in one colour, the second in the other.</summary>
        public void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color ab, Color cd)
        {
            if (Full(4)) return;
            int i = Add(a, ab); Add(b, ab); Add(c, cd); Add(d, cd);
            tris.Add(i); tris.Add(i + 1); tris.Add(i + 2); tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
        }

        public void Rect(float x0, float y0, float x1, float y1, Color c) => Quad(new Vector2(x0, y0), new Vector2(x1, y0), new Vector2(x1, y1), new Vector2(x0, y1), c, c);
        public void RectPx(float x0, float y0, float x1, float y1, Color c) { var a = Local(new Vector2(x0, y0)); var b = Local(new Vector2(x1, y1)); Rect(a.x, b.y, b.x, a.y, c); }

        public void Fan(Vector2 centre, List<Vector2> rim, Color c)
        {
            if (Full(rim.Count + 1)) return;
            int o = Add(Local(centre), c);
            foreach (var p in rim) Add(Local(p), c);
            for (int i = 0; i < rim.Count; i++) { tris.Add(o); tris.Add(o + 1 + i); tris.Add(o + 1 + (i + 1) % rim.Count); }
        }

        public void Disc(Vector2 at, float r, Color c)
        {
            if (c.a <= .003f || Full(30)) return;
            const int n = 14;
            var clear = c; clear.a = 0;
            int o = Add(Local(at), c);
            for (int i = 0; i < n; i++) { float a = i * 2 * Mathf.PI / n; var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a)); Add(Local(at + d * (r - .4f)), c); Add(Local(at + d * (r + .6f)), clear); }
            for (int i = 0; i < n; i++)
            {
                int p = o + 1 + i * 2, q = o + 1 + (i + 1) % n * 2;
                tris.Add(o); tris.Add(p); tris.Add(q);
                tris.Add(p); tris.Add(p + 1); tris.Add(q + 1); tris.Add(p); tris.Add(q + 1); tris.Add(q);
            }
        }

        /// <summary>A polyline in preview pixels, mitred, with a pixel of feather on both sides.</summary>
        public void Line(List<Vector2> p, Color c, float width)
        {
            if (p.Count < 2 || c.a <= .004f || Full(p.Count * 4)) return;
            var clear = c; clear.a = 0;
            float half = width / 2 - .3f, outer = width / 2 + .7f;
            bool closed = p.Count > 3 && (p[0] - p[p.Count - 1]).sqrMagnitude < .01f;
            int start = verts.Count;
            for (int i = 0; i < p.Count; i++)
            {
                Vector2 before = i > 0 ? p[i] - p[i - 1] : closed ? p[0] - p[p.Count - 2] : p[1] - p[0];
                Vector2 after = i < p.Count - 1 ? p[i + 1] - p[i] : closed ? p[1] - p[0] : p[i] - p[i - 1];
                var n0 = new Vector2(-before.y, before.x).normalized; var n1 = new Vector2(-after.y, after.x).normalized;
                var n = n0 + n1;
                n = n.sqrMagnitude < 1e-4f ? n1 : n.normalized;
                n *= 1 / Mathf.Max(.5f, Vector2.Dot(n, n1));
                Add(Local(p[i] + n * outer), clear); Add(Local(p[i] + n * half), c); Add(Local(p[i] - n * half), c); Add(Local(p[i] - n * outer), clear);
            }
            for (int i = 0; i < p.Count - 1; i++)
                for (int s = 0; s < 3; s++)
                {
                    int a = start + i * 4 + s, b = a + 4;
                    tris.Add(a); tris.Add(a + 1); tris.Add(b + 1); tris.Add(a); tris.Add(b + 1); tris.Add(b);
                }
        }

        bool Full(int more) => verts.Count + more > 64000;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            vh.AddUIVertexStream(verts, tris);
        }
    }
}
