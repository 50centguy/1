using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BorderRepair.RepairTraces
{
    /// <summary>
    /// 发现线索的整段动画（一次只播一条，后面的排队）：
    ///   1. 3D 位置上：四个角从大往里收拢、一圈波纹扩散、现场亮一下暖光
    ///   2. 一条引线从标记拉到右边，线索卡"先是一条线、再撑开"，标题打字
    ///   3. 卡片里：线索名、故事线索、和物主陈述的关系（印证 / 矛盾 / 补充）
    ///   4. 卡片收起来变成一个发光的小方块，沿弧线飞进左边档案对应的那一行，那一行解码出名字
    /// 标记会留在物件上（变暗变小），跟着零件走（后盖翻面也跟着），被挡住时变淡。
    /// </summary>
    public partial class TraceHud
    {
        class Marker
        {
            public int id;
            public TraceSurface surface;
            public Vector3 local;              // 在零件上的本地位置（零件动，标记跟着动）
            public RectTransform rt;
            public readonly RectTransform[] corners = new RectTransform[4];
            public Text tag;
            public CanvasGroup group;
            public float gap = 60f, settle;
            public float occluded;
            public float nextOcclusion;
        }

        readonly List<Marker> markers = new List<Marker>();
        readonly Queue<(TraceSurface s, TraceInfo info)> pending = new Queue<(TraceSurface, TraceInfo)>();
        readonly HashSet<int> queued = new HashSet<int>();
        int discoveredCount;
        /// <summary>还有没播完的发现动画（测试用）</summary>
        public bool DiscoveryBusy => pending.Count > 0 || playing;
        bool playing;

        void OnDiscovered(TraceSurface s, TraceInfo info)
        {
            if (queued.Add(info.id)) pending.Enqueue((s, info));
        }

        IEnumerator DiscoveryLoop()
        {
            while (true)
            {
                // 同一时间只放一个"大"东西：记忆对话框或报告开着时，线索卡排队等着
                while (pending.Count == 0 || !booted || memDialog != null || reportOpen) yield return null;
                var (s, info) = pending.Dequeue();
                playing = true;
                yield return PlayDiscovery(s, info);
                playing = false;
            }
        }

        TraceFaultSpec Spec(int id)
        {
            foreach (var f in faults) if (f.id == id) return f;
            return new TraceFaultSpec { id = id, code = "#" + id, label = "痕迹", category = FaultCategory.Story, relation = StatementRelation.None };
        }

        IEnumerator PlayDiscovery(TraceSurface s, TraceInfo info)
        {
            var f = Spec(info.id);
            discoveredCount++;
            rowById.TryGetValue(info.id, out var row);
            Marker m = null;
            if (s != null && s.TraceCenter(info.id, out var world, out var normal))
            {
                m = SpawnMarker(info.id, s, world, f.code);
                FlashLight(world + normal * 0.01f);
            }
            EdgePulse(HudKit.Hot, .5f);
            yield return Wait(.3f);

            // ---------- 线索卡 ----------
            const float W = 380f, H = 178f;
            var card = HudKit.Box(overlayLayer, "ClueCard " + f.code, HudKit.FieldDeep, HudKit.Amber).rectTransform
                .Place(new Vector2(1f, .5f), new Vector2(1f, .5f), new Vector2(-16f, 60f), new Vector2(W, H));
            HudKit.Img(card, "Lines", HudKit.Scanlines, HudKit.A(HudKit.Amber, .05f), Image.Type.Tiled).rectTransform.Stretch(1f);
            var chip = HudKit.Img(card, "Chip", HudKit.Fill, HudKit.Amber).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, -10), new Vector2(60, 18));
            HudKit.Txt(chip, "T", "新线索", 12, HudKit.Black, TextAnchor.MiddleCenter).rectTransform.Stretch();
            HudKit.Txt(card, "Cat", $"{f.code} · {CategoryName(f.category)}", 12, HudKit.Amber).rectTransform
                .Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(78, -10), new Vector2(200, 18));
            HudKit.Txt(card, "Index", $"#{discoveredCount:00}", 12, HudKit.Dim, TextAnchor.MiddleRight).rectTransform
                .Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-10, -10), new Vector2(60, 18));
            var label = HudKit.Txt(card, "Label", f.label, 24, HudKit.Hot);
            label.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, -32), new Vector2(W - 20, 30));
            var clue = HudKit.Txt(card, "Clue", f.clue, 12, HudKit.Ink, TextAnchor.UpperLeft, wrap: true);
            clue.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, -66), new Vector2(W - 20, 70));
            Text quote = null;
            if (f.relation != StatementRelation.None)
            {
                var (relText, relColor) = Relation(f.relation);
                var rel = HudKit.Img(card, "Rel", HudKit.Fill, relColor).rectTransform.Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(10, 28), new Vector2(40, 16));
                HudKit.Txt(rel, "T", relText, 12, HudKit.Black, TextAnchor.MiddleCenter).rectTransform.Stretch();
                string q = string.IsNullOrEmpty(f.statementQuote) ? (f.relation == StatementRelation.Adds ? "陈述里没有提到这件事" : "")
                                                                   : "对照陈述「" + f.statementQuote + "」";
                quote = HudKit.Txt(card, "Quote", q, 12, f.relation == StatementRelation.Contradicts ? HudKit.Bad : HudKit.Dim);
                quote.rectTransform.Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(56, 28), new Vector2(W - 66, 16));
            }
            string method = info.foundBy == TraceFoundBy.Wipe ? "擦拭" : info.foundBy == TraceFoundBy.UvScan ? "紫外灯" : "扫描灯";
            float secs = info.foundAt - (experiment != null ? experiment.ConditionStartedAt : 0f);
            HudKit.Txt(card, "Foot", $"{method} · 第 {Mathf.Max(0f, secs):0.0} 秒", 12, HudKit.Dim, TextAnchor.MiddleRight).rectTransform
                .Place(new Vector2(1, 0), new Vector2(1, 0), new Vector2(-10, 8), new Vector2(200, 16));

            // 可读性：只有标题打字；正文整段淡入（读的人不用等打字机）
            var labelType = label.gameObject.AddComponent<HudType>();
            labelType.retypeOnChange = false;
            labelType.charsPerSecond = 28f;
            labelType.Play(1000f);
            var bodies = new List<CanvasGroup>();
            foreach (var t in new[] { clue, quote })
            {
                if (t == null) continue;
                var g = t.gameObject.AddComponent<CanvasGroup>();
                g.alpha = 0f;
                bodies.Add(g);
            }
            // 底边一条细线 = 还剩多少停留时间；右上角写后面还有几条在排队
            var timer = HudKit.Img(card, "Timer", HudKit.Fill, HudKit.AmberDim).rectTransform
                .Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(1, 1), new Vector2(W - 2, 2));
            var queueTag = HudKit.Txt(card, "Queue", "", 12, HudKit.Hot, TextAnchor.MiddleRight);
            queueTag.rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-48, -10), new Vector2(110, 18));

            // ---------- 引线 ----------
            var line = HudKit.Img(overlayLayer, "Leader", HudKit.Fill, HudKit.A(HudKit.Hot, .85f));
            line.rectTransform.pivot = new Vector2(0f, .5f);
            line.rectTransform.anchorMin = line.rectTransform.anchorMax = new Vector2(.5f, .5f);
            var lineDot = HudKit.Img(overlayLayer, "LeaderDot", HudKit.Fill, HudKit.Hot).rectTransform;
            lineDot.anchorMin = lineDot.anchorMax = new Vector2(.5f, .5f);
            lineDot.sizeDelta = new Vector2(5, 5);
            float grow = 0f;
            bool lineAlive = true;
            HudTween.Run(line, .28f, t => grow = t, HudKit.OutCubic);
            live.Add(() =>
            {
                if (!lineAlive || line == null || card == null) { if (line != null) Destroy(line.gameObject); if (lineDot != null) Destroy(lineDot.gameObject); return false; }
                bool vis = m != null && m.rt.gameObject.activeSelf;
                line.enabled = vis; lineDot.gameObject.SetActive(vis);
                if (!vis) return true;
                Vector3 a = overlayLayer.InverseTransformPoint(m.rt.position);
                var cardLeft = card.TransformPoint(new Vector3(card.rect.xMin, card.rect.center.y, 0f));
                Vector3 b = overlayLayer.InverseTransformPoint(cardLeft);
                Vector2 d = b - a;
                line.rectTransform.localPosition = a;
                line.rectTransform.sizeDelta = new Vector2(d.magnitude * grow, 1.5f);
                line.rectTransform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
                lineDot.localPosition = a + (Vector3)(d * grow);
                return true;
            });

            yield return Wait(.15f);
            bool open = false;
            OpenBox(card, 0f, () => open = true);
            while (!open) yield return null;
            labelType.Play(0f);
            for (float e = 0f; !labelType.Done && e < 2f; e += Time.unscaledDeltaTime) yield return null;
            for (int i = 0; i < bodies.Count; i++)
            {
                var g = bodies[i];
                HudTween.Run(g, .35f, t => g.alpha = t, HudKit.OutCubic, i * .2f);
            }
            // 停留时间按字数算（每字 secondsPerChar 秒，最少 minCardSeconds 秒），排队时也不缩短。
            // 鼠标放在卡上就暂停计时，想读多久读多久。
            int chars = clue.text.Length + (quote != null ? quote.text.Length : 0);
            float hold = Mathf.Max(minCardSeconds, chars * secondsPerChar), left = hold;
            var timerImg = timer.GetComponent<Image>();
            while (left > 0f)
            {
                bool hover = PointerOver(card);
                if (!hover) left -= Time.unscaledDeltaTime;
                timer.sizeDelta = new Vector2((W - 2f) * Mathf.Clamp01(left / hold), 2f);
                timerImg.color = hover ? HudKit.Hot : HudKit.AmberDim;
                queueTag.text = hover ? "停住了" : pending.Count > 0 ? $"后面还有 {pending.Count} 条" : "";
                yield return null;
            }

            // ---------- 收起来，变成数据包飞进档案 ----------
            Vector3 from = overlayLayer.InverseTransformPoint(card.TransformPoint(new Vector3(card.rect.xMin + 20f, card.rect.center.y, 0f)));
            bool closed = false;
            CloseBox(card, true, () => closed = true);
            lineAlive = false;
            while (!closed) yield return null;
            if (row != null && row.visible && archive != null)
            {
                Vector3 to = overlayLayer.InverseTransformPoint(row.chip.rectTransform.position);
                yield return FlyPacket(from, to);
            }
            RevealRow(row);
            if (m != null) SettleMarker(m);
        }

        static (string, Color) Relation(StatementRelation r)
        {
            switch (r)
            {
                case StatementRelation.Supports: return ("印证", HudKit.Ok);
                case StatementRelation.Contradicts: return ("矛盾", HudKit.Bad);
                default: return ("补充", HudKit.Amber);
            }
        }

        /// <summary>发光的小方块沿弧线飞过去（带一个光晕），落地时消失。</summary>
        IEnumerator FlyPacket(Vector3 from, Vector3 to)
        {
            var packet = HudKit.Img(overlayLayer, "Packet", HudKit.Fill, HudKit.Hot).rectTransform;
            packet.anchorMin = packet.anchorMax = new Vector2(.5f, .5f);
            packet.sizeDelta = new Vector2(10, 10);
            var halo = HudKit.Img(packet, "Halo", HudKit.Glow, HudKit.A(HudKit.Amber, .7f), Image.Type.Simple).rectTransform;
            halo.sizeDelta = new Vector2(48, 48);
            Vector3 ctrl = (from + to) * .5f + new Vector3(0f, 160f, 0f);
            float d = .55f;
            for (float e = 0f; e < d; e += Time.unscaledDeltaTime)
            {
                float t = HudKit.InOutCubic(e / d);
                Vector3 p = (1 - t) * (1 - t) * from + 2 * (1 - t) * t * ctrl + t * t * to;
                packet.localPosition = p;
                packet.localRotation = Quaternion.Euler(0, 0, t * 360f);
                packet.localScale = Vector3.one * Mathf.Lerp(1.2f, .6f, t);
                // 拖尾：每隔几帧留一个慢慢消失的小点
                if (Time.frameCount % 2 == 0) Trail(p);
                yield return null;
            }
            Destroy(packet.gameObject);
        }

        void Trail(Vector3 p)
        {
            var dotImg = HudKit.Img(overlayLayer, "Trail", HudKit.Fill, HudKit.A(HudKit.Amber, .6f));
            var rt = dotImg.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(.5f, .5f);
            rt.sizeDelta = new Vector2(4, 4);
            rt.localPosition = p;
            HudTween.Run(dotImg, .35f, t => { dotImg.color = HudKit.A(HudKit.Amber, .6f * (1f - t)); rt.localScale = Vector3.one * (1f - t); }, HudKit.Linear, 0f,
                () => { if (dotImg != null) Destroy(dotImg.gameObject); });
        }

        /// <summary>在物件上亮一下暖光（现场"被照出来"的感觉）。</summary>
        void FlashLight(Vector3 at)
        {
            var go = new GameObject("Discovery Flash");
            go.transform.position = at;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1f, .78f, .45f);
            l.range = .07f;
            l.intensity = 0f;
            l.shadows = LightShadows.None;
            HudTween.Run(l, .7f, t => l.intensity = Mathf.Sin(t * Mathf.PI) * .35f, HudKit.Linear, 0f, () => { if (go != null) Destroy(go); });
        }

        Marker SpawnMarker(int id, TraceSurface s, Vector3 world, string code)
        {
            var m = new Marker { id = id, surface = s, local = s.transform.InverseTransformPoint(world) };
            m.rt = HudKit.Rect(worldLayer, "Marker " + code).Place(new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, Vector2.zero);
            m.group = m.rt.gameObject.AddComponent<CanvasGroup>();
            float[] rot = { 0f, -90f, 180f, 90f };
            for (int i = 0; i < 4; i++)
            {
                var c = HudKit.Img(m.rt, "C" + i, HudKit.Corner, HudKit.Hot, Image.Type.Simple).rectTransform;
                c.pivot = new Vector2(0f, 1f);
                c.sizeDelta = new Vector2(10, 10);
                c.localRotation = Quaternion.Euler(0, 0, rot[i]);
                m.corners[i] = c;
            }
            m.tag = HudKit.Txt(m.rt, "Tag", code, 12, HudKit.Hot);
            m.tag.rectTransform.Place(new Vector2(.5f, .5f), new Vector2(0f, 0f), new Vector2(14, 10), new Vector2(60, 16));
            // 波纹
            var ping = HudKit.Img(m.rt, "Ping", HudKit.Ring, HudKit.Hot, Image.Type.Simple);
            ping.rectTransform.sizeDelta = new Vector2(16, 16);
            HudTween.Run(ping, .75f, t => { ping.rectTransform.sizeDelta = Vector2.one * Mathf.Lerp(16f, 150f, t); ping.color = HudKit.A(HudKit.Hot, 1f - t); },
                HudKit.OutCubic, 0f, () => { if (ping != null) Destroy(ping.gameObject); });
            // 四个角从大往里收
            HudTween.Run(m, .4f, t => { m.gap = Mathf.Lerp(70f, 11f, t); m.rt.localRotation = Quaternion.Euler(0, 0, Mathf.Lerp(45f, 0f, t)); }, HudKit.OutBack);
            markers.Add(m);
            live.Add(() => UpdateMarker(m));
            return m;
        }

        void SettleMarker(Marker m)
        {
            HudTween.Run(m, .5f, t => { m.gap = Mathf.Lerp(11f, 7f, t); m.settle = t; });
        }

        bool UpdateMarker(Marker m)
        {
            if (m.rt == null) return false;
            if (m.surface == null || cam == null) { m.rt.gameObject.SetActive(false); return true; }
            Vector3 world = m.surface.transform.TransformPoint(m.local);
            Vector3 sp = cam.WorldToScreenPoint(world);
            bool vis = sp.z > 0f && m.surface.gameObject.activeInHierarchy;
            m.rt.gameObject.SetActive(vis);
            if (!vis) return true;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(worldLayer, sp, cam, out var local);
            m.rt.localPosition = local;
            Vector2[] pos = { new Vector2(-m.gap, m.gap), new Vector2(m.gap, m.gap), new Vector2(m.gap, -m.gap), new Vector2(-m.gap, -m.gap) };
            for (int i = 0; i < 4; i++) m.corners[i].localPosition = pos[i];
            // 被别的东西挡住（比如后盖装回去了）：变淡
            if (Time.unscaledTime > m.nextOcclusion)
            {
                m.nextOcclusion = Time.unscaledTime + .2f;
                Vector3 to = world - cam.transform.position;
                bool blocked = Physics.Raycast(cam.transform.position, to.normalized, out var hit, to.magnitude - .003f) &&
                               hit.collider.gameObject != m.surface.gameObject;
                m.occluded = blocked ? 1f : 0f;
            }
            float target = Mathf.Lerp(1f, .45f, m.settle) * (m.occluded > .5f ? .15f : 1f);
            m.group.alpha = Mathf.MoveTowards(m.group.alpha, target, Time.unscaledDeltaTime * 3f);
            m.tag.color = m.settle > .5f ? HudKit.Amber : HudKit.Hot;
            return true;
        }
    }
}
