using BorderRepair.Core;
using UnityEngine;
using UnityEngine.UI;

namespace BorderRepair.RepairProps
{
    // The signal receiver's own face on the bench: a small amber LCD over the screen window that lights when the set has
    // power, and three buttons under it that press in. The screen shows what the set itself would show, from the flow's
    // state: the channel, signal strength and lock (or the fault's symptom), the call time the customer keeps, battery
    // and running time. It shows symptoms only; finding the cause stays with the meter. The screen never changes the
    // flow. By the icons moulded on them: A (a bar) raises or folds the top strip (the flow's own strip command, so its
    // rules and feedback hold; the strip swings over a moment and the hologram lights once it is up), B (a ring) scan
    // and relock, C (three bars) next page.
    [AddComponentMenu("")]
    public sealed partial class ReceiverFace : MonoBehaviour
    {
        public const int Pages = 3;
        const int W = 240, H = 66, Bars = 14;
        static readonly string[] ButtonNames = { "RX_Button_A", "RX_Button_B", "RX_Button_C" };
        static readonly Color Amber = new Color(1f, .7f, .28f), AmberDim = new Color(.55f, .36f, .14f), Glass = new Color(.045f, .03f, .015f);
        static AudioClip clickClip, beepClip;

        RepairPropStationBridge owner;
        RepairPropFlow flow;
        Canvas canvas;
        Image back, signalBar, screenRule;
        Text topLeft, topRight, main, status;
        readonly Image[] bars = new Image[Bars];
        readonly Transform[] buttons = new Transform[3];
        readonly Vector3[] buttonRest = new Vector3[3];
        readonly float[] pressedAt = { -9, -9, -9 };
        AudioSource speaker;
        Transform hinge; PropNode hingeNode; float stripShown;
        float poweredSince = -1, scanUntil = -1, nextText;
        int reboots;
        string shownTop, shownRight, shownMain, shownStatus;
        // Shared readout labels are built once. Both displays reuse the current uptime text.
        static readonly string[] Db = new string[60];
        static readonly string[] ScanDots = new string[8];
        int displayedSecond = -1;
        string clockText;
        string UptimeText()
        {
            int second = Mathf.Clamp(Mathf.FloorToInt(Up), 0, 3599);
            if (second != displayedSecond)
            {
                displayedSecond = second;
                clockText = (second / 60).ToString("00") + ":" + (second % 60).ToString("00");
            }
            return clockText;
        }
        string rebootLine, runLine; int rebootShown = -1;

        public int Page { get; private set; }
        public float StripAngle => stripShown;
        public bool Lit => canvas != null && canvas.enabled;
        public bool Scanning => Time.unscaledTime < scanUntil;
        public string ScreenText => Lit ? topLeft.text + " | " + topRight.text + " | " + main.text + " | " + status.text : "";
        public int Presses { get; private set; }

        public void Initialize(RepairPropStationBridge bridge)
        {
            owner = bridge;
            flow = bridge.Flow;
            ShowsOriginalRecord = bridge.BenchPresentation?.ReceiverRestorationBench == true;
            for (int i = 0; i < 3; i++)
            {
                buttons[i] = Find(transform, ButtonNames[i]);
                if (buttons[i] != null) buttonRest[i] = buttons[i].localPosition;
            }
            Build();
            hingeNode = flow.Definition.FindNode("RX_TopStrip_Hinge");
            hinge = hingeNode != null ? flow.GetObject(hingeNode.objectName) : null;
            stripShown = flow.GetState("strip") * (hingeNode != null ? hingeNode.rotationDegrees : 0);
            speaker = gameObject.AddComponent<AudioSource>();
            speaker.playOnAwake = false; speaker.spatialBlend = 0f; speaker.volume = .5f;
            if (Db[0] == null)
            {
                for (int i = 0; i < Db.Length; i++) Db[i] = "-" + (30 + i) + " dB";
                for (int i = 0; i < ScanDots.Length; i++) ScanDots[i] = new string('|', 2 * i + 2);
            }
            if (clickClip == null)
            {
                clickClip = Synth("rx_click", .035f, t => Mathf.Exp(-t * 700f) * Mathf.Sin(t * 2f * Mathf.PI * 2900f) * .7f);
                beepClip = Synth("rx_beep", .07f, t => Mathf.Clamp01(t * 300f) * Mathf.Clamp01((.07f - t) * 80f) * Mathf.Sign(Mathf.Sin(t * 2f * Mathf.PI * 2400f)) * .22f);
            }
            BuildHolo();
            Refresh(true);
        }

        static Transform Find(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform c in root) { var f = Find(c, name); if (f != null) return f; }
            return null;
        }

        static AudioClip Synth(string name, float seconds, System.Func<float, float> wave)
        {
            const int rate = 44100;
            var data = new float[Mathf.CeilToInt(seconds * rate)];
            for (int i = 0; i < data.Length; i++) data[i] = Mathf.Clamp(wave(i / (float)rate), -1f, 1f);
            var clip = AudioClip.Create(name, data.Length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        // The LCD sits on the screen window, just in front of the test display's picture (which it covers).
        void Build()
        {
            var window = Find(transform, "RX_ScreenState_Noise") ?? Find(transform, "RX_ScreenState_Locked");
            var filter = window != null ? window.GetComponent<MeshFilter>() : null;
            if (filter == null || filter.sharedMesh == null) return;
            var bounds = filter.sharedMesh.bounds;
            var host = new GameObject("RX_Face_LCD", typeof(RectTransform));
            host.layer = window.gameObject.layer;
            var rect = (RectTransform)host.transform;
            rect.SetParent(window.parent, false);
            rect.localPosition = window.localPosition + window.localRotation * Vector3.Scale(window.localScale, bounds.center + new Vector3(0, 0, .0004f));
            rect.localRotation = window.localRotation * Quaternion.Euler(0, 180, 0);
            float sx = bounds.size.x * window.localScale.x / W, sy = bounds.size.y * window.localScale.y / H;
            rect.localScale = new Vector3(sx, sy, sx);
            rect.sizeDelta = new Vector2(W, H);
            canvas = host.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var font = RepairPropCyberStyle.UiFontOr(Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            back = Box(rect, "Glass", 0, 0, W, H, Glass);
            topLeft = Label(rect, font, 12, 6, 2, 150, 14, TextAnchor.UpperLeft);
            topRight = Label(rect, font, 12, W - 96, 2, 90, 14, TextAnchor.UpperRight);
            main = Label(rect, font, 24, 96, 18, W - 102, 28, TextAnchor.MiddleRight);
            status = Label(rect, font, 12, 6, H - 16, W - 12, 14, TextAnchor.LowerLeft);
            recordSchedule = Label(rect, font, 16, 7, 19, 82, 25, TextAnchor.MiddleLeft);
            recordSchedule.name = "Original schedule label";
            recordSchedule.text = ReceiverIntake.ScheduleLabel;
            recordSchedule.enabled = false;
            screenRule = Box(rect, "Rule", 6, 16, W - 12, 1, AmberDim);
            for (int i = 0; i < Bars; i++) bars[i] = Box(rect, "Bar" + i, 8 + i * 6, 20, 4, 24, Amber);
            signalBar = Box(rect, "Level", 8, 46, 0, 3, Amber);
        }

        static Image Box(RectTransform parent, string name, float x, float y, float w, float h, Color c)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.layer = parent.gameObject.layer;
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h);
            var img = go.GetComponent<Image>();
            img.color = c; img.raycastTarget = false;
            return img;
        }

        static Text Label(RectTransform parent, Font font, int size, float x, float y, float w, float h, TextAnchor anchor)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(global::BorderRepair.LocalizedText));
            go.layer = parent.gameObject.layer;
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h);
            var t = go.GetComponent<Text>();
            t.font = font; t.fontSize = size; t.alignment = anchor; t.color = Amber; t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        // ------------------------------------------------------------------ input
        /// <summary>A left click at <paramref name="screen"/>: true when it landed on one of the three buttons.</summary>
        public bool Click(Vector2 screen)
        {
            var cam = owner != null && owner.Station != null && owner.Station.Inspector != null ? owner.Station.Inspector.ViewCamera : null;
            if (cam == null) return false;
            Physics.SyncTransforms();
            RaycastHit nearest = default;
            foreach (var hit in Physics.RaycastAll(cam.ScreenPointToRay(screen), 10, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (!(hit.collider is CharacterController) && (nearest.collider == null || hit.distance < nearest.distance))
                    nearest = hit;
            if (nearest.collider == null) return false;
            for (int i = 0; i < 3; i++)
                if (buttons[i] != null && (nearest.transform == buttons[i] || nearest.transform.IsChildOf(buttons[i]))) { Press(i); return true; }
            return false;
        }

        /// <summary>Press button A (0, top strip), B (1, scan) or C (2, next page), as a click on it does.</summary>
        public void Press(int index)
        {
            if (index < 0 || index > 2) return;
            Presses++;
            pressedAt[index] = Time.unscaledTime;
            Play(clickClip, 1f + index * .04f, .8f);
            // The strip is a latch on its own spring: it works with the power off too.
            if (index == 0) { ToggleStrip(); return; }
            if (!Powered)
            {
                if (owner != null && owner.Station != null && owner.Station.View != null)
                    owner.Station.View.ShowFeedback("没通电，按键没有反应。", FeedbackKind.Info);
                return;
            }
            if (Booting) return;
            switch (index)
            {
                case 1: Page = 0; scanUntil = Time.unscaledTime + 1.6f; break;
                case 2: Page = (Page + 1) % Pages; break;
            }
            Play(beepClip, index == 1 ? 1.25f : 1f, .7f);
            Refresh(true);
            holoNextText = 0;
        }

        void ToggleStrip()
        {
            if (hingeNode == null) return;
            string id = flow.GetState("strip") == 1 ? "strip.fold" : "strip.deploy";
            var command = flow.Definition.FindCommand(id);
            if (command != null) flow.TryExecute(id, hingeNode.objectName, command.tool);
        }

        // The strip swings to where the flow has it instead of jumping there (after the flow, which sets it at once).
        void LateUpdate()
        {
            if (hinge == null || flow == null) return;
            float target = flow.GetState("strip") * hingeNode.rotationDegrees;
            stripShown = Mathf.MoveTowards(stripShown, target, Time.unscaledDeltaTime * 260f);
            hinge.localRotation = flow.InstalledLocalRotation(hingeNode.objectName) * Quaternion.AngleAxis(stripShown, hingeNode.rotationAxis);
        }

        void Play(AudioClip clip, float pitch, float volume)
        {
            if (clip == null || speaker == null) return;
            speaker.pitch = pitch; speaker.PlayOneShot(clip, volume);
        }

        // ------------------------------------------------------------------ what the set shows
        bool Powered => flow != null && flow.GetState("power") == 1 && flow.GetState("fixture") == 1;
        string Fault => flow == null || flow.FaultFixed ? null : flow.ActiveFault != null ? flow.ActiveFault.id : "board";
        float Up => poweredSince < 0 ? 0 : Time.unscaledTime - poweredSince;
        bool Booting => Up < 1.1f;
        // The loose battery lead: the set runs for a few seconds, the screen flashes, it starts again.
        const float RebootPeriod = 6.5f;

        void Update()
        {
            if (canvas == null) return;
            bool powered = Powered;
            if (powered && poweredSince < 0) { poweredSince = Time.unscaledTime; Page = 0; }
            if (!powered) { poweredSince = -1; reboots = 0; }
            if (powered && Fault == "lead" && Up > RebootPeriod) { poweredSince = Time.unscaledTime; reboots++; Page = 0; scanUntil = -1; }
            for (int i = 0; i < 3; i++)
            {
                if (buttons[i] == null) continue;
                float k = Mathf.Clamp01((Time.unscaledTime - pressedAt[i]) / .14f);
                float depth = k < .35f ? k / .35f : 1f - (k - .35f) / .65f;
                buttons[i].localPosition = buttonRest[i] + Vector3.back * (.0016f * depth);
            }
            Refresh(false);
            UpdateHolo();
        }

        void Refresh(bool force)
        {
            if (canvas == null) return;
            bool recordLayout = OriginalRecordVisible;
            topLeft.fontSize = recordLayout ? 17 : 12;
            status.fontSize = recordLayout ? 16 : 12;
            screenRule.enabled = !recordLayout;
            recordSchedule.enabled = recordLayout;
            if (counterMinute >= 0)
            {
                canvas.enabled = true;
                ShowBars(false);
                Set("CH 07-B", "守候", ReceiverIntake.FormatMinute(counterMinute), receivesLiveSignal ? "接收" : "待机");
                Ink(Amber);
                return;
            }
            bool powered = Powered;
            bool flashOff = powered && Fault == "lead" && Up > RebootPeriod - .35f;
            canvas.enabled = powered && !flashOff;
            if (!canvas.enabled) return;
            float now = Time.unscaledTime;
            if (!force && now < nextText) { Animate(now); return; }
            nextText = now + .125f;
            var ink = Amber;
            back.color = Glass;
            if (Booting)
            {
                UpdateRebootLines();
                Set("BRS-RX7", "启动", "自检…", rebootLine);
                ShowBars(false); Ink(ink); return;
            }
            ShowBars(Page == 0);
            switch (Page)
            {
                case 0: SignalPage(now); break;
                case 1:
                    if (ShowsOriginalRecord) DrawOriginalRecord();
                    else Set("约定呼叫", "2/3", ReceiverIntake.CallTime, "原时段已保留");
                    break;
                default:
                    UpdateRebootLines();
                    Set("电池  71%", "3/3", UptimeText(), runLine);
                    break;
            }
            Ink(ink);
            Animate(now);
        }

        void SignalPage(float now)
        {
            if (Scanning) { Set("CH 07-B", "扫描", "SCAN", ScanDots[Mathf.FloorToInt((scanUntil - now) * 5) % 8]); return; }
            switch (Fault)
            {
                case "board": Set("CH 07-B", "1/3", "--- dB", "无信号  未锁定"); break;
                case "coax":
                    bool lost = Mathf.Repeat(now, 4.2f) > 3.0f;
                    Set("CH 07-B", "1/3", Db[38 + Mathf.FloorToInt(Mathf.PerlinNoise(now * .7f, .3f) * 5)], lost ? "失锁  重新搜索…" : "信号弱  已锁定");
                    break;
                default: Set("CH 07-B", "1/3", Db[10 + Mathf.FloorToInt(Mathf.PerlinNoise(now * .5f, .7f) * 2)], "已锁定  接收稳定"); break;
            }
        }

        // The bars: a small spectrum around the channel, the level line under it. Every frame, no text work.
        void Animate(float now)
        {
            if (!bars[0].enabled) return;
            string fault = Fault;
            bool scanning = Scanning;
            float level;
            if (scanning) level = .25f + .7f * Mathf.Abs(Mathf.Sin(now * 9f));
            else if (fault == "board") level = 0f;
            else if (fault == "coax") level = Mathf.Repeat(now, 4.2f) > 3.0f ? .08f : .32f;
            else level = .9f;
            for (int i = 0; i < Bars; i++)
            {
                float centre = 1f - Mathf.Abs(i - (Bars - 1) * .5f) / (Bars * .5f);
                float noise = Mathf.PerlinNoise(i * .9f, now * (fault == "board" ? 7f : 2.5f));
                float h = fault == "board" && !scanning ? .1f + noise * .35f : .08f + level * centre * centre * (.75f + noise * .25f) + noise * .08f;
                if (scanning) h = Mathf.Clamp01(.1f + noise * Mathf.Abs(Mathf.Sin(now * 6f + i)));
                var r = bars[i].rectTransform;
                float px = Mathf.Round(Mathf.Clamp01(h) * 24f);
                r.sizeDelta = new Vector2(4, Mathf.Max(1, px));
                r.anchoredPosition = new Vector2(r.anchoredPosition.x, -(20 + 24 - px));
            }
            signalBar.rectTransform.sizeDelta = new Vector2(Mathf.Round(80 * (scanning ? 0 : level)), 3);
        }

        void UpdateRebootLines()
        {
            if (rebootShown == reboots) return;
            rebootShown = reboots;
            rebootLine = reboots > 0 ? "重新启动 ×" + reboots : "保留原频段 07-B";
            runLine = reboots > 0 ? "本次运行  重启 ×" + reboots : "本次运行";
        }

        void ShowBars(bool on)
        {
            for (int i = 0; i < Bars; i++) bars[i].enabled = on;
            signalBar.enabled = on;
        }

        void Ink(Color c)
        {
            topLeft.color = topRight.color = main.color = status.color = c;
            for (int i = 0; i < Bars; i++) bars[i].color = c;
            signalBar.color = c;
        }

        void Set(string a, string b, string c, string d)
        {
            if (a != shownTop) topLeft.text = shownTop = a;
            if (b != shownRight) topRight.text = shownRight = b;
            if (c != shownMain) main.text = shownMain = c;
            if (d != shownStatus) status.text = shownStatus = d;
        }

        void OnDestroy()
        {
            for (int i = 0; i < 3; i++) if (buttons[i] != null) buttons[i].localPosition = buttonRest[i];
            if (hinge != null && flow != null)
                hinge.localRotation = flow.InstalledLocalRotation(hingeNode.objectName) * Quaternion.AngleAxis(flow.GetState("strip") * hingeNode.rotationDegrees, hingeNode.rotationAxis);
            if (canvas != null) Destroy(canvas.gameObject);
            DestroyHolo();
            if (counterSignal != null) Destroy(counterSignal);
        }
    }
}
