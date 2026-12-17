using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BorderRepair.RepairProps
{
    // Screen-space half of the showcase: step bursts, phase banners, the exploded-view caption and the
    // before/after wipe card. Nothing here takes clicks except the card's own divider and button.
    public sealed partial class RepairPropShowcase
    {
        const float BurstSeconds = .55f, StampSeconds = 1.25f, BannerSeconds = 1.9f, ComboWindow = 6f;
        static Sprite ringSprite, dotSprite, checkSprite;
        static AudioClip dingClip, clickClip, whooshClip, fanfareClip, phaseClip;

        sealed class Fx
        {
            public RectTransform rect;
            public Graphic[] graphics;
            public float born, life;
            public System.Action<Fx, float> tick;
            public Vector2 origin, velocity;
        }

        Canvas hud;
        RectTransform hudRect;
        Font font;
        AudioSource speaker;
        readonly List<Fx> effects = new List<Fx>();
        float lastStepAt = -99f;
        int combo;
        Text explodeLabel;

        // Comparison card
        RectTransform compare, beforeMask, divider;
        RawImage afterImage, beforeImage;
        Text summary;
        float wipe = .5f, compareOpenedAt;
        bool userWiped;

        void BuildHud()
        {
            font = RepairPropCyberStyle.UiFontOr(Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            var host = new GameObject("RepairPropShowcase_Runtime", typeof(RectTransform));
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(host, gameObject.scene);
            hud = host.AddComponent<Canvas>();
            hud.renderMode = RenderMode.ScreenSpaceOverlay;
            hud.sortingOrder = 54;
            var scaler = host.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.matchWidthOrHeight = .5f;
            host.AddComponent<GraphicRaycaster>();
            hudRect = (RectTransform)host.transform;
            speaker = host.AddComponent<AudioSource>();
            speaker.playOnAwake = false;
            speaker.spatialBlend = 0f;
            EnsureArt();
        }

        // ---------- effects ----------

        Vector2 ToLocal(Vector3 world, out bool visible)
        {
            var cam = ViewCamera;
            visible = false;
            if (cam == null) return Vector2.zero;
            var screen = cam.WorldToScreenPoint(world);
            visible = screen.z > 0f;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(hudRect, screen, null, out var local);
            return local;
        }

        void StepBurst(Vector3 world, string label)
        {
            var at = ToLocal(world, out bool visible);
            if (!visible) at = new Vector2(0f, -40f);
            StepBursts++;
            combo = Time.unscaledTime - lastStepAt < ComboWindow ? combo + 1 : 0;
            lastStepAt = Time.unscaledTime;
            Ring(at, 34f, 120f, RepairPropCyberStyle.Ok, BurstSeconds);
            Sparks(at, 8, 150f, RepairPropCyberStyle.Hot, .5f);
            CheckMark(at + new Vector2(0f, 40f));
            Play(dingClip, 1f + Mathf.Min(combo, 8) * .06f, .55f);
        }

        void LandBurst(Vector3 world)
        {
            var at = ToLocal(world, out bool visible);
            if (!visible) return;
            Ring(at, 10f, 54f, RepairPropCyberStyle.Hot, .3f);
        }

        void FinishBurst(Vector3 world)
        {
            var at = ToLocal(world, out bool visible);
            if (!visible) at = Vector2.zero;
            Ring(at, 60f, 420f, RepairPropCyberStyle.Ok, .8f);
            Ring(at, 30f, 260f, RepairPropCyberStyle.Hot, .6f);
            Sparks(at, 18, 320f, RepairPropCyberStyle.Ok, .8f);
            Play(fanfareClip, 1f, .7f);
        }

        void ClearBanners()
        {
            for (int i = effects.Count - 1; i >= 0; i--)
                if (effects[i].rect != null && effects[i].rect.name == "PhaseBanner") { Destroy(effects[i].rect.gameObject); effects.RemoveAt(i); }
        }

        void PhaseBanner(string title, string subtitle)
        {
            PhaseBanners++;
            var bar = SlotWindow("PhaseBanner", "阶段 // PHASE", 64f);
            // A faint amber scan passing once over the window, the same accent the bench panels use.
            var sweep = Node("Sweep", bar);
            sweep.anchorMin = new Vector2(0f, 0f); sweep.anchorMax = new Vector2(0f, 1f);
            sweep.sizeDelta = new Vector2(46f, 0f);
            var sweepImage = sweep.gameObject.AddComponent<Image>();
            sweepImage.sprite = RepairPropCyberStyle.Fill; sweepImage.color = RepairPropCyberStyle.AmberFaint; sweepImage.raycastTarget = false;
            var check = Img("Check", bar, checkSprite, RepairPropCyberStyle.Ok, new Vector2(30f, 30f));
            check.rectTransform.anchorMin = check.rectTransform.anchorMax = new Vector2(0f, .5f);
            check.rectTransform.anchoredPosition = new Vector2(30f, 0f);
            var head = Label(bar, title, 22, RepairPropCyberStyle.Ink, TextAnchor.MiddleLeft);
            head.rectTransform.offsetMin = new Vector2(56f, 26f); head.rectTransform.offsetMax = new Vector2(-12f, -6f);
            var sub = Label(bar, subtitle, 14, RepairPropCyberStyle.Dim, TextAnchor.MiddleLeft);
            sub.rectTransform.offsetMin = new Vector2(57f, 6f); sub.rectTransform.offsetMax = new Vector2(-12f, -38f);
            var group = bar.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            Add(bar, BannerSeconds, (fx, u) =>
            {
                float pop = u < .12f ? OutBack(u / .12f) : 1f;
                fx.rect.localScale = new Vector3(1f, Mathf.Lerp(.2f, 1f, pop), 1f);
                group.alpha = u > .8f ? 1f - (u - .8f) / .2f : 1f;
                sweep.anchoredPosition = new Vector2(Mathf.Lerp(2f, SlotWidth - 48f, Mathf.Clamp01(u / .45f)), 0f);
                sweepImage.enabled = u < .45f;
                check.rectTransform.localScale = Vector3.one * (u < .2f ? Mathf.Lerp(0f, 1.25f, u / .2f) : Mathf.Lerp(1.25f, 1f, Mathf.Clamp01((u - .2f) / .1f)));
            });
            Play(phaseClip, 1f, .6f);
        }

        void FinishBanner() => PhaseBanner("修复完成", "复装与复测全部通过");

        void ExplodeLabel(float t)
        {
            if (explodeLabel == null)
            {
                var window = SlotWindow("ExplodeCaption", "结构 // PARTS", 40f);
                window.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
                explodeLabel = Label(window, "结构总览  ·  " + pieces.Count + " 个部件", 18, RepairPropCyberStyle.Ink, TextAnchor.MiddleCenter);
            }
            var group = explodeLabel.transform.parent.GetComponent<CanvasGroup>();
            group.gameObject.SetActive(true);
            group.alpha = Mathf.Clamp01(t / .25f) * Mathf.Clamp01((ExplodeSeconds + HoldSeconds - t) / .25f);
        }

        void HideExplodeLabel() { if (explodeLabel != null) explodeLabel.transform.parent.gameObject.SetActive(false); }

        // The showcase's own windows share one place: centred under the visor's step header, in the bench panels' style.
        const float SlotWidth = 380f, SlotTop = 128f;

        RectTransform SlotWindow(string name, string caption, float height)
        {
            var window = Node(name, hudRect);
            window.anchorMin = window.anchorMax = new Vector2(.5f, 1f);
            window.pivot = new Vector2(.5f, 1f);
            window.anchoredPosition = new Vector2(0f, -SlotTop);
            window.sizeDelta = new Vector2(SlotWidth, height);
            var back = window.gameObject.AddComponent<Image>();
            RepairPropCyberStyle.Framed(back, RepairPropCyberStyle.FieldDeep, RepairPropCyberStyle.Amber);
            back.raycastTarget = false;
            RepairPropCyberStyle.TitleBar(window, caption, font);
            return window;
        }

        void CheckMark(Vector2 at)
        {
            var check = Img("StepCheck", hudRect, checkSprite, RepairPropCyberStyle.Ok, new Vector2(24f, 24f));
            check.rectTransform.anchoredPosition = at;
            Add(check.rectTransform, StampSeconds * .8f, (fx, u) =>
            {
                float pop = u < .16f ? OutBack(u / .16f) : 1f;
                fx.rect.localScale = Vector3.one * Mathf.Lerp(.3f, 1f, pop);
                fx.rect.anchoredPosition = at + new Vector2(0f, 18f * u);
                var c = RepairPropCyberStyle.Ok; c.a = u > .65f ? 1f - (u - .65f) / .35f : 1f;
                check.color = c;
            });
        }

        void Ring(Vector2 at, float from, float to, Color color, float life)
        {
            var image = Img("Ring", hudRect, ringSprite, color, Vector2.one * from);
            image.rectTransform.anchoredPosition = at;
            Add(image.rectTransform, life, (fx, u) =>
            {
                float e = 1f - (1f - u) * (1f - u);
                fx.rect.sizeDelta = Vector2.one * Mathf.Lerp(from, to, e);
                var c = color; c.a = color.a * (1f - u);
                image.color = c;
            });
        }

        void Sparks(Vector2 at, int count, float speed, Color color, float life)
        {
            for (int i = 0; i < count; i++)
            {
                float angle = (i + Random.value * .6f) / count * Mathf.PI * 2f;
                var dot = Img("Spark", hudRect, dotSprite, color, Vector2.one * Random.Range(5f, 9f));
                dot.rectTransform.anchoredPosition = at;
                var velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed * Random.Range(.6f, 1.1f);
                var fx = Add(dot.rectTransform, life * Random.Range(.7f, 1f), (f, u) =>
                {
                    f.rect.anchoredPosition = f.origin + f.velocity * (u - .45f * u * u) * f.life;
                    var c = color; c.a = 1f - u;
                    dot.color = c;
                });
                fx.origin = at; fx.velocity = velocity;
            }
        }

        void Stamp(Vector2 at, string text, Color color, int size)
        {
            var rect = Node("Stamp", hudRect);
            rect.anchoredPosition = at;
            rect.sizeDelta = new Vector2(360f, 30f);
            var label = Label(rect, text, size, color, TextAnchor.MiddleCenter);
            var check = Img("Check", rect, checkSprite, color, new Vector2(22f, 22f));
            check.rectTransform.anchoredPosition = new Vector2(-label.preferredWidth * .5f - 16f, 0f);
            var shadow = label.gameObject.AddComponent<Outline>();
            shadow.effectColor = new Color(0f, 0f, 0f, .85f);
            shadow.effectDistance = new Vector2(1.5f, -1.5f);
            var group = rect.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            Add(rect, StampSeconds, (fx, u) =>
            {
                float pop = u < .14f ? OutBack(u / .14f) : 1f;
                fx.rect.localScale = Vector3.one * Mathf.Lerp(.4f, 1f, pop);
                fx.rect.anchoredPosition = at + new Vector2(0f, 26f * u);
                group.alpha = u > .7f ? 1f - (u - .7f) / .3f : 1f;
            });
        }

        Fx Add(RectTransform rect, float life, System.Action<Fx, float> tick)
        {
            var fx = new Fx { rect = rect, born = Time.unscaledTime, life = life, tick = tick };
            effects.Add(fx);
            tick(fx, 0f);
            return fx;
        }

        void TickHud()
        {
            for (int i = effects.Count - 1; i >= 0; i--)
            {
                var fx = effects[i];
                if (fx.rect == null) { effects.RemoveAt(i); continue; }
                float u = (Time.unscaledTime - fx.born) / fx.life;
                if (u >= 1f) { Destroy(fx.rect.gameObject); effects.RemoveAt(i); continue; }
                fx.tick(fx, u);
            }
            TickComparison();
        }

        // ---------- before / after card ----------

        void OpenComparison()
        {
            if (compare == null) BuildComparison();
            HideBenchPanels(true);
            beforeImage.texture = before;
            afterImage.texture = after != null ? after : before;
            summary.text = StepsSummary;
            compare.gameObject.SetActive(true);
            compareOpenedAt = Time.unscaledTime;
            nextFit = 0f;
            FitComparison();
            userWiped = false;
            wipe = 1f;
            ApplyWipe();
        }

        public void CloseComparison()
        {
            if (compare != null) compare.gameObject.SetActive(false);
            HideBenchPanels(false);
        }

        // The bench panels step aside while the exploded view and the comparison play. Overlay canvases are sent
        // to an unused display: the panels keep running (and toggling themselves) untouched.
        readonly List<(Canvas canvas, int display)> parkedCanvases = new List<(Canvas, int)>();
        public bool BenchPanelsHidden => parkedCanvases.Count > 0;

        void HideBenchPanels(bool hide)
        {
            if (!hide)
            {
                foreach (var (canvas, display) in parkedCanvases) if (canvas != null) canvas.targetDisplay = display;
                parkedCanvases.Clear();
                return;
            }
            if (parkedCanvases.Count > 0 || bridge == null) return;
            foreach (var owner in new Component[] { bridge.ContextPanel, bridge.ArOverlay, bridge.Gesture })
            {
                if (owner == null) continue;
                foreach (var canvas in owner.GetComponentsInChildren<Canvas>(true))
                    if (canvas.isRootCanvas && canvas.renderMode == RenderMode.ScreenSpaceOverlay)
                    { parkedCanvases.Add((canvas, canvas.targetDisplay)); canvas.targetDisplay = 7; }
            }
        }

        /// <summary>Divider position, 0 = all "after", 1 = all "before".</summary>
        public float Wipe { get => wipe; set { wipe = Mathf.Clamp01(value); userWiped = true; ApplyWipe(); } }

        void TickComparison()
        {
            if (compare == null || !compare.gameObject.activeSelf) return;
            float t = Time.unscaledTime - compareOpenedAt;
            if (Time.unscaledTime >= nextFit) FitComparison();
            compare.localScale = Vector3.one * fitScale * Mathf.Lerp(.92f, 1f, OutBack(Mathf.Clamp01(t / .3f)));
            if (!userWiped)
            {
                // Sweep from the item as it came in to the finished one, then settle on the middle.
                wipe = t < .5f ? 1f : t < 1.7f ? 1f - Mathf.SmoothStep(0f, 1f, (t - .5f) / 1.2f) : Mathf.SmoothStep(0f, .5f, Mathf.Clamp01((t - 1.9f) / .6f));
                ApplyWipe();
            }
            var mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.wasPressedThisFrame && t > .3f) CloseComparison();
        }

        float fitScale = 1f, nextFit;

        // Windows that stay on screen while the card is up (a call, the assistant) are left alone: the card takes the
        // widest free band beside them, shrinking if it has to, instead of sliding under them.
        void FitComparison()
        {
            nextFit = Time.unscaledTime + .5f;
            var canvasRect = hudRect.rect;
            float left = canvasRect.xMin + 16f, right = canvasRect.xMax - 16f;
            var corners = new Vector3[4];
            foreach (var drag in FindObjectsByType<HudWindowDrag>(FindObjectsSortMode.None))
            {
                var window = drag.window;
                if (window == null || !window.gameObject.activeInHierarchy) continue;
                var canvas = window.GetComponentInParent<Canvas>();
                if (canvas == null || !canvas.enabled || canvas.rootCanvas.targetDisplay != 0) continue;
                var group = window.GetComponentInParent<CanvasGroup>();
                if (group != null && group.alpha < .05f) continue;
                window.GetWorldCorners(corners);
                // Overlay windows' corners are screen pixels: bring them into this canvas (centred, like the card).
                RectTransformUtility.ScreenPointToLocalPointInRectangle(hudRect, corners[0], null, out var lo);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(hudRect, corners[2], null, out var hi);
                float x0 = lo.x, x1 = hi.x;
                if (x1 < 0f) left = Mathf.Max(left, x1 + 12f);
                else if (x0 > 0f) right = Mathf.Min(right, x0 - 12f);
            }
            float width = compare.sizeDelta.x;
            fitScale = Mathf.Clamp((right - left) / width, .62f, 1f);
            compare.anchoredPosition = new Vector2((left + right) * .5f, 10f);
        }

        void ApplyWipe()
        {
            if (beforeMask == null) return;
            float width = ((RectTransform)beforeMask.parent).rect.width;
            beforeMask.sizeDelta = new Vector2(width * wipe, beforeMask.sizeDelta.y);
            divider.anchoredPosition = new Vector2(width * wipe, 0f);
        }

        void BuildComparison()
        {
            const float w = 768f, h = 432f;
            compare = Node("BeforeAfterCard", hudRect);
            compare.anchorMin = compare.anchorMax = new Vector2(.5f, .5f);
            compare.sizeDelta = new Vector2(w + 28f, h + 108f);
            compare.anchoredPosition = new Vector2(0f, 10f);
            RepairPropCyberStyle.Framed(compare.gameObject.AddComponent<Image>(), RepairPropCyberStyle.FieldDeep, RepairPropCyberStyle.Amber);
            RepairPropCyberStyle.TitleBar(compare, "对比 // BEFORE-AFTER", font);

            var frame = Node("Frame", compare);
            frame.anchorMin = frame.anchorMax = new Vector2(.5f, 1f);
            frame.pivot = new Vector2(.5f, 1f);
            frame.sizeDelta = new Vector2(w, h);
            frame.anchoredPosition = new Vector2(0f, -34f);
            afterImage = Raw("After", frame, w, h);
            Stretch(afterImage.rectTransform);

            beforeMask = Node("BeforeMask", frame);
            beforeMask.anchorMin = new Vector2(0f, 0f); beforeMask.anchorMax = new Vector2(0f, 1f);
            beforeMask.pivot = new Vector2(0f, .5f);
            beforeMask.sizeDelta = new Vector2(w * .5f, 0f);
            beforeMask.gameObject.AddComponent<RectMask2D>();
            beforeImage = Raw("Before", beforeMask, w, h);
            var br = beforeImage.rectTransform;
            br.anchorMin = br.anchorMax = new Vector2(0f, .5f); br.pivot = new Vector2(0f, .5f);
            br.sizeDelta = new Vector2(w, h); br.anchoredPosition = Vector2.zero;

            divider = Node("Divider", frame);
            divider.anchorMin = new Vector2(0f, 0f); divider.anchorMax = new Vector2(0f, 1f);
            divider.pivot = new Vector2(.5f, .5f);
            divider.sizeDelta = new Vector2(3f, 0f);
            var line = divider.gameObject.AddComponent<Image>();
            line.sprite = RepairPropCyberStyle.Fill; line.color = RepairPropCyberStyle.Hot; line.raycastTarget = false;
            var knob = Img("Knob", divider, ringSprite, RepairPropCyberStyle.Hot, new Vector2(34f, 34f));
            knob.rectTransform.anchorMin = knob.rectTransform.anchorMax = new Vector2(.5f, .5f);
            var arrows = Label(knob.rectTransform, "‹ ›", 16, RepairPropCyberStyle.Hot, TextAnchor.MiddleCenter);
            Stretch(arrows.rectTransform);

            var tagBefore = Tag(frame, "修前", new Vector2(0f, 1f), new Vector2(12f, -12f), RepairPropCyberStyle.Dim);
            var tagAfter = Tag(frame, "修后", new Vector2(1f, 1f), new Vector2(-12f, -12f), RepairPropCyberStyle.Amber);
            tagBefore.transform.SetAsLastSibling(); tagAfter.transform.SetAsLastSibling();

            // The whole picture is the drag surface.
            var drag = Node("Drag", frame);
            Stretch(drag);
            var catcher = drag.gameObject.AddComponent<Image>();
            catcher.color = RepairPropCyberStyle.Clear;
            drag.gameObject.AddComponent<WipeDrag>().Configure(this, frame);

            summary = Label(compare, "", 15, RepairPropCyberStyle.Dim, TextAnchor.MiddleLeft);
            var sr = summary.rectTransform;
            sr.anchorMin = new Vector2(0f, 0f); sr.anchorMax = new Vector2(1f, 0f); sr.pivot = new Vector2(.5f, 0f);
            sr.offsetMin = new Vector2(18f, 14f); sr.offsetMax = new Vector2(-220f, 50f);

            var button = Node("Continue", compare);
            button.anchorMin = button.anchorMax = new Vector2(1f, 0f);
            button.pivot = new Vector2(1f, 0f);
            button.sizeDelta = new Vector2(190f, 36f);
            button.anchoredPosition = new Vector2(-14f, 14f);
            var buttonImage = button.gameObject.AddComponent<Image>();
            RepairPropCyberStyle.Framed(buttonImage, RepairPropCyberStyle.Amber, RepairPropCyberStyle.Hot);
            var b = button.gameObject.AddComponent<Button>();
            b.targetGraphic = buttonImage;
            b.onClick.AddListener(CloseComparison);
            var caption = Label(button, "继续交付（右键）", 16, new Color(.06f, .04f, .02f, 1f), TextAnchor.MiddleCenter);
            Stretch(caption.rectTransform);
            compare.gameObject.SetActive(false);
        }

        sealed class WipeDrag : MonoBehaviour, IPointerDownHandler, IDragHandler
        {
            RepairPropShowcase owner;
            RectTransform area;
            public void Configure(RepairPropShowcase o, RectTransform a) { owner = o; area = a; }
            public void OnPointerDown(PointerEventData e) => Set(e);
            public void OnDrag(PointerEventData e) => Set(e);
            void Set(PointerEventData e)
            {
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(area, e.position, e.pressEventCamera, out var local)) return;
                owner.Wipe = (local.x - area.rect.xMin) / area.rect.width;
            }
        }

        Text Tag(RectTransform parent, string text, Vector2 corner, Vector2 offset, Color color)
        {
            var rect = Node("Tag", parent);
            rect.anchorMin = rect.anchorMax = corner;
            rect.pivot = corner;
            rect.sizeDelta = new Vector2(64f, 28f);
            rect.anchoredPosition = offset;
            var back = rect.gameObject.AddComponent<Image>();
            RepairPropCyberStyle.Framed(back, new Color(0f, 0f, 0f, .72f), color).raycastTarget = false;
            var label = Label(rect, text, 17, RepairPropCyberStyle.Ink, TextAnchor.MiddleCenter);
            Stretch(label.rectTransform);
            return label;
        }

        // ---------- ui helpers ----------

        static RectTransform Node(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        static void Stretch(RectTransform r) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; }

        static Image Img(string name, Transform parent, Sprite sprite, Color color, Vector2 size)
        {
            var image = Node(name, parent).gameObject.AddComponent<Image>();
            image.sprite = sprite; image.color = color; image.raycastTarget = false;
            image.rectTransform.sizeDelta = size;
            return image;
        }

        static RawImage Raw(string name, Transform parent, float w, float h)
        {
            var image = Node(name, parent).gameObject.AddComponent<RawImage>();
            image.raycastTarget = false;
            image.rectTransform.sizeDelta = new Vector2(w, h);
            return image;
        }

        Text Label(Transform parent, string value, int size, Color color, TextAnchor anchor)
        {
            var text = Node("Label", parent).gameObject.AddComponent<global::BorderRepair.LocalizedText>();
            text.font = font; text.fontSize = size; text.color = color; text.alignment = anchor;
            text.text = value; text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow; text.verticalOverflow = VerticalWrapMode.Overflow;
            Stretch(text.rectTransform);
            return text;
        }

        // ---------- art and sound, made once ----------

        static void EnsureArt()
        {
            if (ringSprite == null) ringSprite = MakeSprite(96, (x, y) =>
            {
                float r = Mathf.Sqrt(x * x + y * y);
                return Mathf.Clamp01(1f - Mathf.Abs(r - .82f) / .09f);
            });
            if (dotSprite == null) dotSprite = MakeSprite(32, (x, y) => Mathf.Clamp01(1f - Mathf.Sqrt(x * x + y * y)) * 1.4f);
            if (checkSprite == null) checkSprite = MakeSprite(64, (x, y) =>
            {
                // Two strokes: (-.62,.02)->(-.18,-.45) and (-.18,-.45)->(.66,.52), in -1..1 with y up.
                float d = Mathf.Min(Segment(x, y, -.62f, .02f, -.18f, -.45f), Segment(x, y, -.18f, -.45f, .66f, .52f));
                return Mathf.Clamp01(1f - (d - .1f) / .06f);
            });
            if (dingClip != null) return;
            const int rate = 44100;
            dingClip = Clip("showcase_ding", .42f, rate, (t, i) => Env(t, .004f, 7f) * (.6f * Sine(1318.5f, t) + .3f * Sine(1975.5f, t) + .1f * Sine(2637f, t)));
            clickClip = Clip("showcase_click", .07f, rate, (t, i) => Env(t, .001f, 70f) * (.6f * Sine(2300f, t) + .4f * (Hash(i) * 2f - 1f)));
            phaseClip = Clip("showcase_phase", .7f, rate, (t, i) =>
                Env(t, .005f, 5f) * .5f * Sine(987.8f, t) + (t > .11f ? Env(t - .11f, .005f, 4.5f) * .5f * Sine(1318.5f, t) : 0f));
            whooshClip = Clip("showcase_whoosh", .5f, rate, (t, i) =>
            {
                float shape = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / .5f));
                return shape * shape * .55f * (Hash(i) * 2f - 1f) * (.4f + .6f * Mathf.Sin(t * 60f));
            });
            float[] notes = { 1046.5f, 1318.5f, 1568f, 2093f };
            fanfareClip = Clip("showcase_fanfare", 1.3f, rate, (t, i) =>
            {
                float v = 0f;
                for (int n = 0; n < notes.Length; n++)
                {
                    float start = n * .085f;
                    if (t >= start) v += Env(t - start, .004f, n == notes.Length - 1 ? 2.6f : 6f) * (Sine(notes[n], t) + .3f * Sine(notes[n] * 2f, t));
                }
                return v * .32f;
            });
        }

        static float Segment(float px, float py, float ax, float ay, float bx, float by)
        {
            float vx = bx - ax, vy = by - ay, wx = px - ax, wy = py - ay;
            float k = Mathf.Clamp01((wx * vx + wy * vy) / (vx * vx + vy * vy));
            float dx = px - (ax + vx * k), dy = py - (ay + vy * k);
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        static Sprite MakeSprite(int size, System.Func<float, float, float> alpha)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + .5f) / size * 2f - 1f, v = (y + .5f) / size * 2f - 1f;
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha(u, v)) * 255f));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(.5f, .5f), 100f);
        }

        static float Sine(float f, float t) => Mathf.Sin(2f * Mathf.PI * f * t);
        static float Env(float t, float attack, float decay) => t < 0f ? 0f : Mathf.Clamp01(t / attack) * Mathf.Exp(-t * decay);
        static float Hash(int i) { uint x = (uint)i * 747796405u + 2891336453u; x = ((x >> (int)((x >> 28) + 4u)) ^ x) * 277803737u; return ((x >> 22) ^ x) / 4294967295f; }

        static AudioClip Clip(string name, float seconds, int rate, System.Func<float, int, float> wave)
        {
            var data = new float[Mathf.CeilToInt(seconds * rate)];
            for (int i = 0; i < data.Length; i++) data[i] = Mathf.Clamp(wave((float)i / rate, i), -1f, 1f);
            var clip = AudioClip.Create(name, data.Length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        void Play(AudioClip clip, float pitch, float volume)
        {
            if (speaker == null || clip == null) return;
            speaker.pitch = pitch;
            speaker.PlayOneShot(clip, volume);
        }

        void PlayClick(int landed) => Play(clickClip, .9f + landed * .05f, .8f);
        void PlayWhoosh() => Play(whooshClip, 1f, .6f);
    }
}
