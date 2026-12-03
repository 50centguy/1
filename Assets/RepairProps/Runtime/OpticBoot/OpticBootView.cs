using System.Collections.Generic;
using System.Text;
using BorderRepair.UI;
using UnityEngine;
using UnityEngine.UI;

namespace BorderRepair.RepairProps
{
    /// <summary>
    /// The artificial eye's cold start, drawn over everything. Every frame is a function of the boot clock
    /// (<see cref="Evaluate"/>), so it can be paused, held or captured at any time. The beats follow VisorColdStart.wav:
    /// four steps in the snow, two knocks (3.0 / 3.5 s), the chime (4.1 s). Then the self-test while code runs down both
    /// sides, a nerve link that times out and takes the screen with it, a retry that holds, and the iris opening on the
    /// street. Layout after the reference library: Destiny diagnostic (windows open from a line, one after another),
    /// Arasaka terminal (brackets, rules), CP2077 transmission (dragged rows, solid alarm bars). Amber only, red for the fault.
    /// </summary>
    [AddComponentMenu("")]
    public sealed class OpticBootView : MonoBehaviour
    {
        public const float Chime = 4.10f, Fault = 6.10f, Dark = 6.72f, Retry = 6.92f, Locked = 7.36f, Reveal = 7.60f,
            Clear = 9.70f, Aftershock = 11.4f, End = 11.8f;
        public static readonly float[] LineTimes = { 4.50f, 4.84f, 5.20f, 5.56f, 5.86f };
        static readonly float[] Steps = { .08f, .78f, 1.48f, 2.18f };
        static readonly float[] Knocks = { 3.02f, 3.50f };
        const int LogRows = 6, DumpRows = 11, CodeRows = 11, Cells = 64, Bars = 46;

        struct Line
        {
            public float at, done;
            public string code, label, value;
            public bool warn;
        }

        sealed class Window
        {
            public RectTransform rect;
            public float at;
        }

        Material veil;
        RawImage quad;
        CanvasGroup hud;
        RectTransform hudRect;
        Text subtitle, clock, state, percent, dump, dumpHead, codeBody, codeHead, restored;
        Image titleChip, codeBar, restoredPlate;
        readonly List<Window> windows = new();
        readonly List<(Line line, Text left, Text right, Image mark)> log = new();
        readonly List<Text> readouts = new();
        readonly List<RectTransform> trace = new();
        readonly List<Image> traceImages = new(), cells = new();
        readonly List<(RectTransform rect, Text text, float at, Vector2 home)> alarms = new();
        readonly List<OpticGlitchText> glitched = new();
        readonly HashSet<OpticGlitchText> readable = new();   // the alarms: broken, but they have to be read
        readonly List<Image> tinted = new();
        readonly StringBuilder builder = new();
        Font font;
        bool hudShown;

        /// <summary>0..1: how broken the screen is right now. The text and the veil share it.</summary>
        public float Glitch { get; private set; }
        public float WorldAmount { get; private set; }
        public float WorldMosaic { get; private set; } = 1;
        public float WorldMono { get; private set; }
        public float WorldCode { get; private set; }
        public float WorldGain { get; private set; } = 1;
        public float Aperture { get; private set; }
        public bool VeilShown => quad != null && quad.enabled;

        static readonly int ClockId = Shader.PropertyToID("_Clock"), OpenId = Shader.PropertyToID("_Open"), DialId = Shader.PropertyToID("_Dial"),
            DialFadeId = Shader.PropertyToID("_DialFade"), ProgressId = Shader.PropertyToID("_Progress"), GlitchId = Shader.PropertyToID("_Glitch"),
            StaticId = Shader.PropertyToID("_Static"), LineId = Shader.PropertyToID("_Line"), FaultId = Shader.PropertyToID("_Fault"),
            StreamId = Shader.PropertyToID("_Stream"), FloodId = Shader.PropertyToID("_Flood");

        // The table is here, not in GameText: those entries are matched as phrases anywhere in a string, and these are short.
        static string Say(string zh, string ja, string en) =>
            GameLocalization.Language == GameLanguage.Japanese ? ja : GameLocalization.Language == GameLanguage.English ? en : zh;

        static string SubtitleText => Say("义眼冷启动", "義眼 冷間起動", "COLD START");
        static string RestoredText => Say("视觉链路恢复", "視覚リンク復旧", "VISION RESTORED");

        // The firmware running past on the right: what the self-test on the left is doing.
        static readonly string[] Code =
        {
            "boot.cold(optic[1])", "  bus = pwr.attach(0x2F)", "  while (bus.volt < 3.30)", "    wait(bus.settle)", "  pwr.ok = bus.hold()",
            "ccd.map(0..4095)", "  for row in ccd.rows", "    if (row.dead > 2)", "      mask(row.id)", "  ccd.gain(auto, 62)",
            "iris.motor.enable()", "  t = iris.temp()", "  if (t < -10C)", "    iris.trim += cold[t]", "  iris.sweep(f1.4, f8.0)",
            "afc.seek(near, far)", "  do { afc.step(hunt) }", "  until (afc.peak >= .92)", "  afc.lock()",
            "nerve.open(port 04)", "  nerve.send(SYN)", "  ack = nerve.read(80ms)", "  if (!ack) retry(1)", "  log(NRV, ack)",
            "frame.sync(59.94)", "  frame.push(lum)", "  frame.push(chr)", "view.release()",
        };

        public void Build()
        {
            font = RepairPropCyberStyle.UiFontOr(UIFontProvider.GetCjkFont(Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")));
            var shader = Resources.Load<Shader>("BorderRepairCyber/OpticBootVeil");
            var root = (RectTransform)transform;
            quad = New<RawImage>("Veil", root);
            Stretch(quad.rectTransform, 0);
            quad.raycastTarget = false;
            if (shader != null && shader.isSupported)
            {
                veil = new Material(shader) { name = "Optic boot veil", hideFlags = HideFlags.HideAndDontSave };
                quad.material = veil;
            }
            else quad.color = Color.black;

            hudRect = (RectTransform)new GameObject("HUD", typeof(RectTransform)).transform;
            hudRect.SetParent(root, false);
            Stretch(hudRect, 0);
            hud = hudRect.gameObject.AddComponent<CanvasGroup>();
            hud.blocksRaycasts = hud.interactable = false;
            hud.alpha = 0;

            var brackets = Picture("Brackets", hudRect, RepairPropCyberStyle.Bracket, RepairPropCyberStyle.Amber);
            brackets.type = Image.Type.Sliced; brackets.pixelsPerUnitMultiplier = .5f;
            Stretch(brackets.rectTransform, 30);
            tinted.Add(brackets);

            // header: solid chip, what is happening, the boot clock
            titleChip = Picture("Title chip", hudRect, RepairPropCyberStyle.Fill, RepairPropCyberStyle.Amber);
            Put(titleChip.rectTransform, new Vector2(0, 1), new Vector2(64, -54), new Vector2(140, 30));
            var chip = Label(titleChip.transform, 24, Color.black, new Vector2(.5f, .5f), Vector2.zero, new Vector2(140, 30), TextAnchor.MiddleCenter);
            chip.text = "OPTIC/01";
            subtitle = Label(hudRect, 24, RepairPropCyberStyle.Hot, new Vector2(0, 1), new Vector2(220, -54), new Vector2(360, 30), TextAnchor.MiddleLeft);
            clock = Label(hudRect, 24, RepairPropCyberStyle.Amber, new Vector2(1, 1), new Vector2(-64, -54), new Vector2(300, 30), TextAnchor.MiddleRight);
            var rule = Picture("Rule", hudRect, RepairPropCyberStyle.Line, RepairPropCyberStyle.AmberDim);
            rule.rectTransform.anchorMin = new Vector2(0, 1); rule.rectTransform.anchorMax = Vector2.one;
            rule.rectTransform.offsetMin = new Vector2(64, -93); rule.rectTransform.offsetMax = new Vector2(-64, -92);
            var hatch = Picture("Hatch", hudRect, RepairPropCyberStyle.Hatch, RepairPropCyberStyle.AmberDim);
            hatch.type = Image.Type.Tiled;
            Put(hatch.rectTransform, new Vector2(.5f, 1), new Vector2(0, -74), new Vector2(184, 8));

            BuildLog(Open(Say("自检 // SELF TEST", "自己診断 // SELF TEST", "SELF TEST"), new Vector2(0, 1), new Vector2(64, -134), new Vector2(316, 222), 4.34f));
            BuildSignal(Open(Say("信号 // SIGNAL", "信号 // SIGNAL", "SIGNAL"), new Vector2(1, 1), new Vector2(-64, -134), new Vector2(316, 222), 4.52f));
            var dumpWindow = Open(Say("转储 // DUMP", "ダンプ // DUMP", "DUMP"), new Vector2(0, 1), new Vector2(64, -396), new Vector2(316, 208), 4.70f);
            dump = Body(dumpWindow, RepairPropCyberStyle.AmberDim);
            dumpHead = Body(dumpWindow, RepairPropCyberStyle.Hot);
            var codeWindow = Open(Say("固件 // FIRMWARE", "ファームウェア // FIRMWARE", "FIRMWARE"), new Vector2(1, 1), new Vector2(-64, -396), new Vector2(316, 208), 4.86f);
            codeBar = Picture("Line", codeWindow, RepairPropCyberStyle.Fill, RepairPropCyberStyle.AmberFaint);
            Put(codeBar.rectTransform, new Vector2(0, 1), new Vector2(6, -6 - (CodeRows - 1) * 18), new Vector2(304, 18));
            codeBody = Body(codeWindow, RepairPropCyberStyle.AmberDim);
            codeHead = Body(codeWindow, RepairPropCyberStyle.Hot);

            // footer: segmented bar over a ruler
            state = Label(hudRect, 12, RepairPropCyberStyle.Ink, new Vector2(.5f, 0), new Vector2(-156, 82), new Vector2(200, 16), TextAnchor.MiddleLeft);
            percent = Label(hudRect, 12, RepairPropCyberStyle.Amber, new Vector2(.5f, 0), new Vector2(156, 82), new Vector2(200, 16), TextAnchor.MiddleRight);
            for (int i = 0; i < Cells; i++)
            {
                var cell = Picture("Cell", hudRect, RepairPropCyberStyle.Line, RepairPropCyberStyle.AmberFaint);
                Put(cell.rectTransform, new Vector2(.5f, 0), new Vector2(-252 + i * 8, 64), new Vector2(6, 12));
                cells.Add(cell);
            }
            for (int i = 0; i <= 16; i++)
            {
                var tick = Picture("Tick", hudRect, RepairPropCyberStyle.Line, RepairPropCyberStyle.AmberDim);
                Put(tick.rectTransform, new Vector2(.5f, 0), new Vector2(-256 + i * 32, i % 4 == 0 ? 48 : 52), new Vector2(1, i % 4 == 0 ? 12 : 8));
            }

            restoredPlate = Picture("Restored", root, RepairPropCyberStyle.Fill, RepairPropCyberStyle.FieldDeep);
            Put(restoredPlate.rectTransform, new Vector2(.5f, 0), new Vector2(0, 124), new Vector2(300, 40));
            restored = Label(restoredPlate.transform, 24, RepairPropCyberStyle.Hot, new Vector2(.5f, .5f), Vector2.zero, new Vector2(300, 40), TextAnchor.MiddleCenter);
            BuildAlarms(root);
            // Rasterise every glyph before the clock starts: the big alarm characters cost a frame otherwise.
            foreach (var text in GetComponentsInChildren<Text>(true))
                if (text.font != null && text.font.dynamic && !string.IsNullOrEmpty(text.text)) text.font.RequestCharactersInTexture(text.text, text.fontSize);
            font.RequestCharactersInTexture(SubtitleText + RestoredText + "NO SIGNAL_" + Junk, 24);
            font.RequestCharactersInTexture(string.Concat(Code) + Junk + "0123456789ABCDEF.()_:-%/", 12);
            foreach (var (item, _, _, _) in log) font.RequestCharactersInTexture(item.code + item.label + item.value, 12);
            Evaluate(0);
        }

        RectTransform Open(string caption, Vector2 anchor, Vector2 at, Vector2 size, float when)
        {
            var image = Picture("Window", hudRect, RepairPropCyberStyle.Fill, RepairPropCyberStyle.FieldDeep);
            Put(image.rectTransform, anchor, at, size);
            RepairPropCyberStyle.Framed(image, new Color(.012f, .009f, .006f, .90f), RepairPropCyberStyle.Amber);
            var bar = RepairPropCyberStyle.TitleBar(image.rectTransform, caption, font);
            if (bar.transform.Find("Chip") is { } chip) tinted.Add(chip.GetComponent<Image>());
            windows.Add(new Window { rect = image.rectTransform, at = when });
            return image.rectTransform;
        }

        void BuildLog(RectTransform window)
        {
            AddLine(window, 0, LineTimes[0], 4.78f, "PWR", Say("供电总线", "電源バス", "Power bus"), Say("正常", "正常", "OK"), false);
            AddLine(window, 1, LineTimes[1], 5.14f, "CCD", Say("视网膜阵列", "網膜アレイ", "Retina array"), Say("坏点3 已屏蔽", "欠損3 遮蔽", "3 masked"), true);
            AddLine(window, 2, LineTimes[2], 5.50f, "IRS", Say("虹膜电机", "虹彩モーター", "Iris motor"), Say("低温 已补偿", "低温 補正", "Cold, trimmed"), true);
            AddLine(window, 3, LineTimes[3], 5.80f, "AFC", Say("对焦", "焦点", "Focus"), Say("正常", "正常", "OK"), false);
            AddLine(window, 4, LineTimes[4], Fault, "NRV", Say("视神经握手", "視神経リンク", "Nerve link"), Say("超时", "応答なし", "Timed out"), true);
            AddLine(window, 5, Retry, Locked, "NRV", Say("重新握手 2/2", "再接続 2/2", "Retry 2/2"), Say("已连接", "接続", "Linked"), false);
        }

        void AddLine(RectTransform window, int row, float at, float done, string code, string label, string value, bool warn)
        {
            float y = -16 - row * 34;
            var mark = Picture("Mark", window, RepairPropCyberStyle.Line, RepairPropCyberStyle.Amber);
            Put(mark.rectTransform, new Vector2(0, 1), new Vector2(12, y - 5), new Vector2(6, 6));
            var left = Label(window, 12, RepairPropCyberStyle.Ink, new Vector2(0, 1), new Vector2(26, y), new Vector2(200, 16), TextAnchor.MiddleLeft);
            var right = Label(window, 12, RepairPropCyberStyle.Amber, new Vector2(1, 1), new Vector2(-12, y), new Vector2(160, 16), TextAnchor.MiddleRight);
            var line = Picture("Rule", window, RepairPropCyberStyle.Line, RepairPropCyberStyle.AmberFaint);
            Put(line.rectTransform, new Vector2(0, 1), new Vector2(12, y - 24), new Vector2(292, 1));
            log.Add((new Line { at = at, done = done, code = code, label = label, value = value, warn = warn }, left, right, mark));
        }

        void BuildSignal(RectTransform window)
        {
            var field = Picture("Dots", window, RepairPropCyberStyle.Dots, RepairPropCyberStyle.AmberFaint);
            field.type = Image.Type.Tiled;
            Put(field.rectTransform, new Vector2(0, 1), new Vector2(12, -14), new Vector2(292, 84));
            for (int i = 0; i < Bars; i++)
            {
                var bar = Picture("Trace", window, RepairPropCyberStyle.Line, RepairPropCyberStyle.Amber);
                var r = bar.rectTransform;
                Put(r, new Vector2(0, 1), new Vector2(16 + i * 6.2f, -56), new Vector2(3, 2));
                r.pivot = new Vector2(0, .5f);
                trace.Add(r); traceImages.Add(bar);
            }
            string[] names = { "IRIS", "GAIN", "SYNC", "TEMP", "LINK" };
            for (int i = 0; i < names.Length; i++)
            {
                float y = -112 - i * 21;
                var name = Label(window, 12, RepairPropCyberStyle.Dim, new Vector2(0, 1), new Vector2(12, y), new Vector2(80, 16), TextAnchor.MiddleLeft);
                name.text = names[i];
                readouts.Add(Label(window, 12, RepairPropCyberStyle.Amber, new Vector2(1, 1), new Vector2(-12, y), new Vector2(200, 16), TextAnchor.MiddleRight));
            }
        }

        // Error windows piling up when the link drops (after the TVA terminal's warning box).
        void BuildAlarms(RectTransform root)
        {
            (string title, string body, Vector2 at)[] boxes =
            {
                (Say("警告", "警告", "WARNING"), Say("视神经握手超时", "視神経リンク応答なし", "NERVE LINK TIMED OUT"), new Vector2(-214, 150)),
                ("NRV-04", Say("同步丢失", "同期喪失", "SYNC LOST"), new Vector2(236, 196)),
                ("IRS-11", Say("虹膜失步", "虹彩脱調", "IRIS OUT OF STEP"), new Vector2(-268, -128)),
                ("CCD-02", Say("帧缓冲溢出", "フレーム溢れ", "FRAME OVERRUN"), new Vector2(252, -156)),
                (Say("义眼离线", "義眼オフライン", "OPTIC OFFLINE"), Say("正在复位", "リセット中", "RESETTING"), new Vector2(0, 6)),
            };
            for (int i = 0; i < boxes.Length; i++)
            {
                bool main = i == boxes.Length - 1;
                var image = Picture("Alarm", root, RepairPropCyberStyle.Fill, Color.black);
                var size = main ? new Vector2(460, 120) : new Vector2(300, 84);
                Put(image.rectTransform, new Vector2(.5f, .5f), boxes[i].at, size);
                image.rectTransform.pivot = new Vector2(.5f, .5f);
                RepairPropCyberStyle.Framed(image, new Color(.030f, .005f, .004f, .97f), RepairPropCyberStyle.Bad);
                var hatch = Picture("Hatch", image.transform, RepairPropCyberStyle.Hatch, RepairPropCyberStyle.BadDim);
                hatch.type = Image.Type.Tiled;
                hatch.rectTransform.anchorMin = new Vector2(0, 1); hatch.rectTransform.anchorMax = Vector2.one;
                hatch.rectTransform.offsetMin = new Vector2(6, -14); hatch.rectTransform.offsetMax = new Vector2(-6, -6);
                var bar = Picture("Bar", image.transform, RepairPropCyberStyle.Fill, RepairPropCyberStyle.Bad);
                bar.rectTransform.anchorMin = new Vector2(0, 1); bar.rectTransform.anchorMax = Vector2.one;
                float barHeight = main ? 44 : 24;
                bar.rectTransform.offsetMin = new Vector2(12, -20 - barHeight); bar.rectTransform.offsetMax = new Vector2(-12, -20);
                var head = Label(bar.transform, main ? 36 : 12, Color.black, new Vector2(.5f, .5f), Vector2.zero, new Vector2(size.x - 24, barHeight), TextAnchor.MiddleCenter);
                head.text = main ? boxes[i].title : "! " + boxes[i].title + " !";
                var text = Label(image.transform, main ? 24 : 12, RepairPropCyberStyle.Bad, new Vector2(.5f, 0), new Vector2(0, main ? 14 : 14), new Vector2(size.x, main ? 30 : 16), TextAnchor.MiddleCenter);
                text.text = boxes[i].body;
                readable.Add(head.GetComponent<OpticGlitchText>()); readable.Add(text.GetComponent<OpticGlitchText>());
                alarms.Add((image.rectTransform, text, Fault + .04f + i * .05f, boxes[i].at));
                image.gameObject.SetActive(false);
            }
        }

        Text Body(RectTransform window, Color color)
        {
            var text = Label(window, 12, color, new Vector2(0, 1), new Vector2(12, -8), new Vector2(296, 200), TextAnchor.UpperLeft);
            text.lineSpacing = 1.5f;   // 18 units a row: the highlight bar counts on it
            return text;
        }

        Text Label(Transform parent, int size, Color color, Vector2 anchor, Vector2 at, Vector2 box, TextAnchor align)
        {
            var text = New<Text>("Text", parent);
            text.font = font; text.fontSize = size; text.color = color; text.alignment = align;
            text.raycastTarget = false; text.supportRichText = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow; text.verticalOverflow = VerticalWrapMode.Overflow;
            Put(text.rectTransform, anchor, at, box);
            glitched.Add(text.gameObject.AddComponent<OpticGlitchText>());
            return text;
        }

        static Image Picture(string name, Transform parent, Sprite sprite, Color color)
        {
            var image = New<Image>(name, parent);
            image.sprite = sprite; image.color = color; image.raycastTarget = false;
            return image;
        }

        static void Put(RectTransform r, Vector2 anchor, Vector2 at, Vector2 size)
        {
            r.anchorMin = r.anchorMax = r.pivot = anchor; r.anchoredPosition = at; r.sizeDelta = size;
        }

        static T New<T>(string name, Transform parent) where T : Component
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go.AddComponent<T>();
        }

        static void Stretch(RectTransform r, float inset)
        {
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
            r.offsetMin = new Vector2(inset, inset); r.offsetMax = new Vector2(-inset, -inset);
        }

        // A hit that decays: 0 before `at`, 1 at it, gone after `length`.
        static float Hit(float t, float at, float length)
        {
            if (t < at || t > at + length) return 0;
            float u = 1 - (t - at) / length;
            return u * u;
        }

        static float Ramp(float t, float from, float to) => Mathf.Clamp01((t - from) / (to - from));

        static float GlitchAt(float t)
        {
            float g = .9f * Hit(t, Knocks[0], .30f) + Hit(t, Knocks[1], .46f) + .75f * Hit(t, Chime, .34f);
            foreach (float at in LineTimes) g = Mathf.Max(g, .16f * Hit(t, at, .16f));
            g = Mathf.Max(g, .50f * Hit(t, 5.74f, .20f));   // the link frays before it goes
            if (t >= Fault && t < Dark) g = Mathf.Max(g, .62f + .38f * HudMotion.Noise(Mathf.Floor(t * 22)));
            g = Mathf.Max(g, .55f * Hit(t, Retry, .26f));
            g = Mathf.Max(g, .60f * Hit(t, Locked, .22f));
            g = Mathf.Max(g, .95f * Hit(t, Reveal, 1.1f));
            return Mathf.Clamp01(g);
        }

        // The iris motor is cold: it cracks open, sticks, slips back, then runs.
        static float ApertureAt(float t)
        {
            if (t < Reveal) return 0;
            float u = t - Reveal;
            if (u < .14f) return Mathf.Lerp(0, .19f, HudMotion.EaseOut(u / .14f));
            if (u < .34f) return .19f;
            if (u < .42f) return Mathf.Lerp(.19f, .13f, (u - .34f) / .08f);
            if (u < .56f) return .13f;
            return Mathf.Lerp(.13f, 1.35f, Mathf.Pow(Mathf.Clamp01((u - .56f) / .62f), 1.6f));
        }

        public void Evaluate(float t)
        {
            Glitch = GlitchAt(t);
            Aperture = ApertureAt(t);
            bool live = t >= Chime + .12f && t < Dark || t >= Retry;
            bool fault = t >= Fault && t < Retry;
            float dialDrawn = t < Dark ? Ramp(t, Chime + .16f, Chime + .72f) : 1;
            float fade = !live ? 0 : 1 - Ramp(t, Reveal + .62f, Reveal + 1.0f);
            // the knocks show part of a dial for an instant
            float ghost = Mathf.Max(Hit(t, Knocks[1] + .03f, .24f) * .8f, Hit(t, Knocks[0] + .03f, .14f) * .4f);
            if (ghost > 0) { fade = Mathf.Max(fade, ghost); dialDrawn = .57f; }
            float progress = t < Fault ? Ramp(t, Chime + .3f, Fault + .25f) * .86f
                : t < Retry ? .80f : Mathf.Lerp(.80f, 1f, Ramp(t, Retry, Locked));

            float noise = 0;
            foreach (float s in Steps) noise = Mathf.Max(noise, .22f * Hit(t, s, .34f));
            foreach (float k in Knocks) noise = Mathf.Max(noise, .85f * Hit(t, k, .40f));
            noise = Mathf.Max(noise, .5f * Hit(t, Chime, .3f));
            if (t >= Fault && t < Dark) noise = .85f;
            noise = Mathf.Max(noise, .6f * Hit(t, Dark, .2f));
            noise = Mathf.Max(noise, .30f * Hit(t, Reveal, .8f));

            float line = 0;
            if (t >= Knocks[1] && t < Knocks[1] + .24f) line = .55f * Ramp(t, Knocks[1], Knocks[1] + .12f);
            if (t >= Chime && t < Chime + .42f) line = Ramp(t, Chime, Chime + .42f);
            if (t >= Dark && t < Dark + .16f) line = .72f + .28f * Ramp(t, Dark, Dark + .16f);   // the picture folds into a thread
            line = Mathf.Min(line, .999f);

            float stream = !live ? 0 : Ramp(t, Chime + .5f, Chime + 1.5f) * (1 - Ramp(t, Reveal + .5f, Reveal + .9f));
            if (t >= Locked) stream = Mathf.Max(stream, 1f);
            // just before it fails the code starts to run away, then it is all there is
            float flood = t < Fault ? .35f * Hit(t, 5.74f, .22f) : t < Dark ? Mathf.Lerp(.25f, 1f, Ramp(t, Fault, Fault + .40f)) : 0;
            flood = Mathf.Max(flood, .55f * Hit(t, Reveal - .10f, .55f));

            if (veil != null)
            {
                veil.SetFloat(ClockId, t); veil.SetFloat(OpenId, Aperture);
                veil.SetFloat(DialId, dialDrawn); veil.SetFloat(DialFadeId, fade); veil.SetFloat(ProgressId, progress);
                veil.SetFloat(GlitchId, Glitch); veil.SetFloat(StaticId, noise); veil.SetFloat(LineId, line); veil.SetFloat(FaultId, fault ? 1 : 0);
                veil.SetFloat(StreamId, stream); veil.SetFloat(FloodId, flood);
            }
            quad.enabled = veil != null ? t < Reveal + 1.30f : t < Reveal;

            // what the eye sees through the opening
            float w = 0;
            if (t >= Reveal)
            {
                w = 1 - Ramp(t, Reveal + .35f, Clear);
                w *= w;
                w = Mathf.Max(w, .42f * Hit(t, Reveal + 1.35f, .26f));
                w = Mathf.Max(w, .30f * Hit(t, Aftershock, .22f));
            }
            WorldAmount = w;
            WorldMosaic = t < Reveal ? 1 : Mathf.Pow(2, Mathf.Floor(3 * (1 - Ramp(t, Reveal + .9f, Reveal + 1.65f)) + .001f));
            WorldMono = t < Reveal ? 0 : 1 - Ramp(t, Reveal + 1.25f, Reveal + 2.0f);
            WorldCode = t < Reveal ? 0 : 1 - Ramp(t, Reveal + 1.05f, Reveal + 1.70f);
            WorldGain = t < Reveal ? 1 : 1 + .25f * Hit(t, Reveal + .56f, .7f);

            EvaluateHud(t, live, fault, progress);
        }

        void EvaluateHud(float t, bool live, bool fault, float progress)
        {
            bool show = live && t < Reveal + .34f;
            if (show != hudShown) { hudShown = show; hud.alpha = show ? 1 : 0; }
            float slot = Mathf.Floor(t * 22);
            if (show)
            {
                // the whole HUD slips with the raster now and then
                float slip = HudMotion.Noise(slot + 61) < Glitch * .5f ? Mathf.Round((HudMotion.Noise(slot + 17) - .5f) * 60 * Glitch) : 0;
                hudRect.anchoredPosition = new Vector2(slip, 0);
                var accent = fault ? RepairPropCyberStyle.Bad : RepairPropCyberStyle.Amber;
                foreach (var window in windows)
                {
                    float u = Ramp(t, window.at, window.at + .18f);
                    window.rect.gameObject.SetActive(u > 0);
                    window.rect.localScale = new Vector3(u < .4f ? u / .4f : 1, u < .4f ? .02f : Mathf.Lerp(.02f, 1, HudMotion.EaseOut((u - .4f) / .6f)), 1);
                    // the failing link knocks windows out one by one
                    if (fault && HudMotion.Noise(slot * .9f + window.at * 13) < .26f) window.rect.gameObject.SetActive(false);
                    RepairPropCyberStyle.SetFrame(window.rect, accent);
                }
                titleChip.color = accent;
                foreach (var image in tinted) image.color = accent;
                subtitle.text = Corrupt(Typed(SubtitleText, t, Chime + .30f, 22), Glitch * .4f, slot, 2);
                subtitle.color = fault ? RepairPropCyberStyle.Bad : RepairPropCyberStyle.Hot;
                clock.text = "T+" + t.ToString("00.00", System.Globalization.CultureInfo.InvariantCulture);
                clock.color = accent;
                EvaluateLog(t, slot);
                EvaluateSignal(t, slot, fault);
                EvaluateCode(t, slot, fault);

                int full = Mathf.RoundToInt(progress * Cells);
                for (int i = 0; i < Cells; i++)
                {
                    bool on = i < full;
                    if (fault && HudMotion.Noise(i * 3.3f + slot) < .35f) on = !on;
                    cells[i].color = on ? (i == full - 1 ? RepairPropCyberStyle.Hot : accent) : RepairPropCyberStyle.AmberFaint;
                }
                state.text = t < Fault ? Say("自检", "自己診断", "SELF TEST") : fault ? Say("链路中断", "リンク切断", "LINK LOST")
                    : t < Locked ? Say("重新握手", "再接続", "RETRY") : Say("已锁定", "ロック", "LOCKED");
                state.color = fault ? RepairPropCyberStyle.Bad : RepairPropCyberStyle.Ink;
                percent.text = fault ? "ERR" : ((int)(progress * 100)).ToString("000") + "%";
                percent.color = accent;
            }

            for (int i = 0; i < alarms.Count; i++)
            {
                var (rect, _, at, home) = alarms[i];
                bool on = t >= at && t < Dark;
                if (rect.gameObject.activeSelf != on) rect.gameObject.SetActive(on);
                if (!on) continue;
                // they slip about; they do not strobe
                float jump = HudMotion.Noise(slot * .5f + i * 9) < .35f ? 1 : 0;
                rect.anchoredPosition = home + jump * new Vector2(Mathf.Round((HudMotion.Noise(slot + i) - .5f) * 40), Mathf.Round((HudMotion.Noise(slot + 40 + i) - .5f) * 14));
                float u = Ramp(t, at, at + .07f);
                rect.localScale = new Vector3(Mathf.Lerp(1.15f, 1, u), Mathf.Lerp(.1f, 1, u), 1);
            }

            bool dead = t >= Knocks[1] + .10f && t < Knocks[1] + .44f;
            bool back = t >= Reveal + .34f && t < Reveal + 2.1f;
            restored.enabled = dead || back;
            restoredPlate.enabled = back;
            if (restored.enabled)
            {
                restored.text = dead ? Corrupt("NO SIGNAL", .25f, slot, 91) : Corrupt(Typed(RestoredText, t, Reveal + .34f, 24), Glitch * .5f, slot, 93);
                var c = dead ? RepairPropCyberStyle.AmberDim : RepairPropCyberStyle.Hot;
                if (back) c.a = 1 - Ramp(t, Reveal + 1.6f, Reveal + 2.1f);
                restored.color = c;
                var plate = RepairPropCyberStyle.FieldDeep;
                plate.a *= c.a;
                restoredPlate.color = plate;
            }
            foreach (var g in glitched) g.Set(readable.Contains(g) ? Glitch * (g.Small ? .10f : .30f) : Glitch, slot);
        }

        void EvaluateLog(float t, float slot)
        {
            int seed = 3;
            foreach (var (item, left, right, mark) in log)
            {
                seed += 5;
                bool on = t >= item.at;
                left.enabled = right.enabled = mark.enabled = on;
                if (!on) continue;
                bool done = t >= item.done, lost = item.done == Fault && done;
                left.text = Corrupt(Typed(item.code + "  " + item.label, t, item.at, 70), Glitch * .35f, slot, seed);
                right.text = done ? Corrupt(item.value, Glitch * .35f, slot, seed + 1) : new string('.', 1 + (int)Mathf.Repeat(t * 14, 4));
                var color = lost ? RepairPropCyberStyle.Bad : !done ? RepairPropCyberStyle.AmberDim : item.warn ? RepairPropCyberStyle.Warn : RepairPropCyberStyle.Hot;
                right.color = color; mark.color = color;
                left.color = done ? RepairPropCyberStyle.Ink : RepairPropCyberStyle.Hot;
            }
        }

        void EvaluateSignal(float t, float slot, bool fault)
        {
            float loose = t >= Locked ? 0 : 1;
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            for (int i = 0; i < readouts.Count; i++)
            {
                float n = HudMotion.Noise(slot * .37f + i * 17.3f);
                string value = i switch
                {
                    0 => "f/" + (1.4f + loose * n * 2.2f).ToString("0.0", culture),
                    1 => ((int)(62 + loose * (n - .5f) * 60)).ToString("000"),
                    2 => (59.94f + loose * (n - .5f) * 9f).ToString("00.00", culture) + " Hz",
                    3 => "-11 C",
                    _ => t < LineTimes[4] ? "--" : fault ? "NO ACK" : t < Locked ? "SYN " + (int)Mathf.Repeat(t * 40, 99) : "ACK",
                };
                readouts[i].text = fault && i < 3 && n > .4f ? "----" : value;
                readouts[i].color = fault ? RepairPropCyberStyle.Bad : RepairPropCyberStyle.Amber;
            }
            for (int i = 0; i < trace.Count; i++)
            {
                float x = i / (float)trace.Count, h;
                if (fault) h = HudMotion.Noise(i * 3.1f + slot) > .80f ? 6 + 70 * HudMotion.Noise(i + slot * 1.3f) : 2;
                else if (t >= Locked) h = 4 + 60 * Mathf.Abs(Mathf.Sin(x * 12.5f - t * 9f)) * Mathf.Sin(x * Mathf.PI);
                else h = 2 + 70 * Mathf.Abs(Mathf.Sin(x * 9f - t * 7f)) * (.25f + .75f * HudMotion.Noise(i * 1.7f + slot * .7f)) * Ramp(t, Chime + .5f, Chime + 1.5f);
                trace[i].sizeDelta = new Vector2(3, Mathf.Round(h * .5f) * 2);
                traceImages[i].color = fault ? RepairPropCyberStyle.Bad : RepairPropCyberStyle.Amber;
            }
        }

        // Two streams: memory on the left, the firmware that reads it on the right. They run faster as the boot goes on and
        // away altogether in the fault.
        void EvaluateCode(float t, float slot, bool fault)
        {
            float s = Mathf.Max(0, t - (Chime + .7f));
            float run = fault ? 40 + (t - Fault) * 90 : t < Fault ? s * 9 + s * s * 4 : 200 + (t - Retry) * 34;
            int top = (int)run;
            builder.Clear();
            for (int r = 0; r < DumpRows - 1; r++) { DumpRow(top + r); builder.Append('\n'); }
            dump.text = builder.ToString();
            builder.Clear();
            builder.Append('\n', DumpRows - 1);
            DumpRow(top + DumpRows - 1);
            dumpHead.text = builder.ToString();
            dump.color = fault ? RepairPropCyberStyle.BadDim : RepairPropCyberStyle.AmberDim;
            dumpHead.color = fault ? RepairPropCyberStyle.Bad : RepairPropCyberStyle.Hot;

            int line = fault ? Mathf.FloorToInt(run * .6f) : t < Fault ? Mathf.FloorToInt(Ramp(t, Chime + .7f, Fault) * 22) : 22 + Mathf.FloorToInt(Ramp(t, Retry, Locked) * 5);
            builder.Clear();
            for (int r = 0; r < CodeRows - 1; r++)
            {
                int index = line - (CodeRows - 1) + r;
                if (index >= 0) builder.Append(CodeLine(index, fault));
                builder.Append('\n');
            }
            codeBody.text = fault ? Corrupt(builder.ToString(), .12f, slot, 41) : builder.ToString();
            codeBody.color = fault ? RepairPropCyberStyle.BadDim : RepairPropCyberStyle.AmberDim;
            codeHead.text = new string('\n', CodeRows - 1) + CodeLine(line, fault) + (Mathf.Repeat(t * 4, 1) < .5f ? "_" : "");
            codeHead.color = fault ? RepairPropCyberStyle.Bad : RepairPropCyberStyle.Hot;
            codeBar.color = fault ? RepairPropCyberStyle.BadDim : RepairPropCyberStyle.AmberFaint;
        }

        static string CodeLine(int index, bool fault)
        {
            int n = Code.Length;
            string number = (100 + index).ToString("0000") + " ";
            if (fault && index % 3 == 0) return number + "  fault(NRV, 0x" + ((index * 7919) & 0xFFFF).ToString("X4") + ")";
            return number + Code[((index % n) + n) % n];
        }

        void DumpRow(int row)
        {
            builder.Append(((row * 12 + 0x3F00) & 0xFFFF).ToString("X4")).Append("  ");
            for (int i = 0; i < 12; i++)
            {
                int value = (int)(HudMotion.Noise(row * 1.731f + i * 7.19f) * 256);
                if (HudMotion.Noise(row * .31f + i * .77f) < .22f) builder.Append("00 ");
                else builder.Append(value.ToString("X2")).Append(' ');
            }
        }

        static string Typed(string value, float t, float at, float rate)
        {
            int n = Mathf.Clamp((int)((t - at) * rate), 0, value.Length);
            return n >= value.Length ? value : value.Substring(0, n) + "_";
        }

        const string Junk = "#/\\=+%<>[]01X-_";
        readonly StringBuilder junked = new();

        string Corrupt(string value, float amount, float slot, int seed)
        {
            if (amount < .03f) return value;
            junked.Clear();
            for (int i = 0; i < value.Length; i++)
            {
                float n = HudMotion.Noise(i * 7.13f + slot * 1.91f + seed * 3.7f);
                char c = value[i];
                junked.Append(n < amount && c != ' ' && c != '\n' ? Junk[(int)(HudMotion.Noise(n * 77 + slot) * Junk.Length) % Junk.Length] : c);
            }
            return junked.ToString();
        }

        void OnDestroy() { if (veil != null) DestroyImmediate(veil); }
    }

    /// <summary>Breaks a Text the way the veil breaks the dial: each glyph is cut in rows, rows are thrown sideways, and a
    /// red and a hot ghost part from it. Nothing is added while the glitch is 0.</summary>
    [AddComponentMenu("")]
    public sealed class OpticGlitchText : BaseMeshEffect
    {
        const int Rows = 4;
        float amount, slot;
        public bool Small => graphic is Text text && text.fontSize < 20;
        readonly List<UIVertex> source = new();
        readonly List<UIVertex> built = new();

        public void Set(float value, float at)
        {
            if (value < .04f) value = 0;
            if (amount == value && (value == 0 || slot == at)) return;
            amount = value; slot = at;
            if (graphic != null) graphic.SetVerticesDirty();
        }

        float Throw(float y)
        {
            float row = Mathf.Floor(y / 6f);
            float gate = HudMotion.Noise(row * 1.37f + slot * 2.11f);
            float wide = HudMotion.Noise(Mathf.Floor(y / 46f) * 3.3f + slot * .77f);
            float x = 0;
            if (gate < amount * .42f) x += (HudMotion.Noise(row * 5.1f + slot) - .5f) * 46f;
            if (wide < amount * .40f) x += (HudMotion.Noise(Mathf.Floor(y / 46f) * .7f + slot * 4.4f) - .5f) * 70f;
            return Mathf.Round(x * amount * .5f) * 2f;
        }

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || amount <= 0 || vh.currentVertCount == 0) return;
            vh.GetUIVertexStream(source);
            built.Clear();
            float split = 1f + 4f * amount;
            float baseY = transform.position.y / Mathf.Max(.01f, transform.lossyScale.y);
            // a long text (the code streams) is only thrown about: three passes over it would be too many quads
            int passes = source.Count > 6 * 60 ? 1 : 3;
            for (int pass = 3 - passes; pass < 3; pass++)
            {
                for (int q = 0; q + 5 < source.Count; q += 6)
                {
                    // stream order of a quad: TL TR BR, BR BL TL
                    UIVertex tl = source[q], tr = source[q + 1], br = source[q + 2], bl = source[q + 4];
                    if (tl.position.x == tr.position.x) continue;
                    if (HudMotion.Noise(q * .73f + slot * 1.3f) < amount * .10f) continue;   // a lost glyph
                    int rows = passes == 1 ? 2 : Rows;
                    for (int r = 0; r < rows; r++)
                    {
                        float a = r / (float)rows, b = (r + 1) / (float)rows;
                        float dx = Throw(baseY + Mathf.Lerp(tl.position.y, bl.position.y, (a + b) * .5f));
                        if (pass == 0) dx -= split; else if (pass == 1) dx += split;
                        Add(tl, bl, a, dx, pass); Add(tr, br, a, dx, pass); Add(tr, br, b, dx, pass);
                        Add(tr, br, b, dx, pass); Add(tl, bl, b, dx, pass); Add(tl, bl, a, dx, pass);
                    }
                }
            }
            vh.Clear();
            vh.AddUIVertexTriangleStream(built);
        }

        void Add(UIVertex top, UIVertex bottom, float k, float dx, int pass)
        {
            var v = top;
            v.position = Vector3.Lerp(top.position, bottom.position, k);
            v.position.x += dx;
            v.uv0 = Vector4.Lerp(top.uv0, bottom.uv0, k);
            if (pass < 2)
            {
                Color c = pass == 0 ? new Color(.85f, .13f, .05f) : new Color(1f, .82f, .50f);
                c.a = top.color.a / 255f * .5f * Mathf.Clamp01(amount * 2f);
                v.color = c;
            }
            built.Add(v);
        }
    }
}
