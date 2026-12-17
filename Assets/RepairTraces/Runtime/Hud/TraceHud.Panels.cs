using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BorderRepair.RepairTraces
{
    /// <summary>
    /// 需要玩家做决定 / 看总结的界面：
    ///   残留记忆对话框（C4）：乱码数据流 → 读取（解码出文字 → 校验进度条 → "已篡改"红章）或 删除（文字碎掉消失）
    ///   金继式替换卡（B1）：留痕修 / 隐形修 开关，滑块会动，接缝在物件上同时淡入淡出
    ///   拆后盖进度：4 颗螺丝 4 格，滑丝那颗变红
    ///   故障开关面板（T）：从右边滑进来，每个故障一个开关 + 实验条件按钮
    ///   结案报告（Tab）：分类进度条、拼出来的故事、和陈述的对照、漏掉的线索、修复选择
    /// 所有按钮都只是调用原来的公开方法（ChooseMemory / SetSeamVisible / SetFault / Apply），和按键效果一样，也一样写进 CSV。
    /// </summary>
    public partial class TraceHud
    {
        // ---------------- 小开关（滑块） ----------------

        class Switch
        {
            public RectTransform rt, knob;
            public Image track, knobImg;
            public Text text;
            public bool on;
            public string onLabel, offLabel;
            public float width;
        }

        Switch BuildSwitch(Transform parent, Vector2 pos, float width, string onLabel, string offLabel, System.Action onClick)
        {
            var s = new Switch { onLabel = onLabel, offLabel = offLabel, width = width };
            s.track = HudKit.Box(parent, "Switch", HudKit.FieldDeep, HudKit.AmberDim);
            s.rt = s.track.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), pos, new Vector2(width, 20));
            s.knobImg = HudKit.Img(s.rt, "Knob", HudKit.Fill, HudKit.Amber);
            s.knob = s.knobImg.rectTransform.Place(new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(2, 0), new Vector2(width * .5f - 2, 16));
            s.text = HudKit.Txt(s.knob, "T", offLabel, 12, HudKit.Black, TextAnchor.MiddleCenter);
            s.text.rectTransform.Stretch();
            var b = s.rt.gameObject.AddComponent<HudButton>();
            s.track.raycastTarget = true;
            b.glow = s.track.transform.Find("Frame").GetComponent<Image>();
            b.idle = HudKit.AmberDim; b.hover = HudKit.Hot;
            b.onClick = onClick;
            return s;
        }

        void SetSwitch(Switch s, bool on, Color onColor, bool animate = true)
        {
            if (s == null || s.knob == null) return;
            s.on = on;
            float from = s.knob.anchoredPosition.x, to = on ? s.width * .5f : 2f;
            var knob = s.knob; var img = s.knobImg; var text = s.text;
            Color c0 = img.color, c1 = on ? onColor : HudKit.Dim;
            text.text = on ? s.onLabel : s.offLabel;
            if (!animate) { knob.anchoredPosition = new Vector2(to, 0); img.color = c1; return; }
            HudTween.Run(knob, .3f, t =>
            {
                knob.anchoredPosition = new Vector2(Mathf.LerpUnclamped(from, to, t), 0);
                img.color = Color.Lerp(c0, c1, t);
                // 滑动的时候稍微拉长一点，像有弹性
                knob.localScale = new Vector3(1f + .25f * Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI), 1f, 1f);
            }, HudKit.OutBack);
        }

        bool OverClickable(Vector2 screen)
        {
            if (togglePanel != null && RectTransformUtility.RectangleContainsScreenPoint(togglePanel, screen, cam)) return true;
            if (swapCard != null && RectTransformUtility.RectangleContainsScreenPoint(swapCard, screen, cam)) return true;
            if (memDialog != null && RectTransformUtility.RectangleContainsScreenPoint(memDialog, screen, cam)) return true;
            return false;
        }

        // ---------------- 残留记忆 ----------------

        RectTransform memDialog;
        bool memOpen, memResultShown, memResultPlaying;
        Text memStream, memStatus;
        RectTransform memButtons;
        float memNextLine;
        readonly List<string> memLines = new List<string>();

        void UpdateMemory()
        {
            if (session == null || session.MemoryFault == null) return;
            var f = session.MemoryFault;
            // 线索卡都播完了才弹对话框（同一时间只放一个大东西）
            bool cardDone = (!rowById.TryGetValue(f.id, out var r) || r.revealed) && !playing && pending.Count == 0;
            if (memDialog == null && session.MemoryPrompt && cardDone && !memResultShown) OpenMemory(f);
            if (memDialog == null && session.MemoryRead != null && !memResultShown && cardDone) OpenMemory(f);
            if (memDialog == null) return;

            // 还没选：数据流一直往上滚（像在看一段乱码内存）
            if (!memResultPlaying && Time.unscaledTime > memNextLine && memStream != null)
            {
                memNextLine = Time.unscaledTime + .07f;
                var sb = new StringBuilder();
                sb.Append($"<color=#{ColorUtility.ToHtmlStringRGB(HudKit.Dim)}>{Random.Range(0, 0xFFFF):X4}</color>  ");
                for (int i = 0; i < 12; i++) sb.Append(Random.Range(0, 256).ToString("X2")).Append(i == 5 ? "  " : " ");
                memLines.Add(sb.ToString());
                if (memLines.Count > 7) memLines.RemoveAt(0);
                memStream.text = string.Join("\n", memLines);
            }
            if (session.MemoryRead != null && !memResultPlaying) StartCoroutine(MemoryResult(f, session.MemoryRead.Value));
        }

        void OpenMemory(TraceFaultSpec f)
        {
            memOpen = true;
            // 放在右边（线索卡的位置），不挡画面中间的物件
            const float W = 420f, H = 270f;
            memDialog = HudKit.Box(overlayLayer, "Memory 残留记忆", HudKit.FieldDeep, HudKit.Hot).rectTransform
                .Place(new Vector2(1f, .5f), new Vector2(1f, .5f), new Vector2(-16, 40), new Vector2(W, H));
            memDialog.GetComponent<Image>().raycastTarget = true;
            HudKit.Img(memDialog, "Lines", HudKit.Scanlines, HudKit.A(HudKit.Amber, .06f), Image.Type.Tiled).rectTransform.Stretch(1f);
            var chip = HudKit.Img(memDialog, "Chip", HudKit.Fill, HudKit.Hot).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, -10), new Vector2(84, 18));
            HudKit.Txt(chip, "T", $"{f.code} 残留记忆", 12, HudKit.Black, TextAnchor.MiddleCenter).rectTransform.Stretch();
            var warn = HudKit.Txt(memDialog, "Warn", "存储芯片里还有没清除的数据", 12, HudKit.Hot);
            warn.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(104, -10), new Vector2(300, 18));
            warn.gameObject.AddComponent<HudBlink>().period = 1.1f;
            var streamBg = HudKit.Img(memDialog, "StreamBg", HudKit.Fill, HudKit.A(HudKit.Black, .5f));
            streamBg.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, -36), new Vector2(W - 20, 132));
            memStream = HudKit.Txt(streamBg.transform, "Stream", "", 12, HudKit.Amber, TextAnchor.LowerLeft, wrap: true);
            memStream.rectTransform.Stretch(8f);
            memStatus = HudKit.Txt(memDialog, "Status", "读取会看到内容；删除就再也没法核对它是真是假。", 12, HudKit.Ink);
            memStatus.rectTransform.Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(10, 62), new Vector2(W - 20, 18));
            memStatus.gameObject.AddComponent<HudType>();
            memButtons = HudKit.Rect(memDialog, "Buttons").Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(10, 12), new Vector2(W - 20, 34));
            MemButton("Y", "读取记忆", new Vector2(0, 0), HudKit.Ok, () => session.ChooseMemory(true));
            MemButton("N", "删除记忆", new Vector2((W - 20) * .5f + 5f, 0), HudKit.Amber, () => session.ChooseMemory(false));
            memLines.Clear();
            OpenBox(memDialog);
            EdgePulse(HudKit.Hot, .6f);
        }

        void MemButton(string key, string label, Vector2 pos, Color color, System.Action click)
        {
            const float W = 400f;
            var bg = HudKit.Box(memButtons, "Btn " + key, HudKit.Field, HudKit.A(color, .7f));
            bg.raycastTarget = true;
            bg.rectTransform.Place(new Vector2(0, 0), new Vector2(0, 0), pos, new Vector2(W * .5f - 5f, 34));
            var k = HudKit.Img(bg.transform, "Key", HudKit.Fill, color).rectTransform.Place(new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(4, 0), new Vector2(26, 26));
            HudKit.Txt(k, "T", key, 12, HudKit.Black, TextAnchor.MiddleCenter).rectTransform.Stretch();
            HudKit.Txt(bg.transform, "L", label, 12, HudKit.Ink, TextAnchor.MiddleCenter).rectTransform.Stretch();
            var b = bg.gameObject.AddComponent<HudButton>();
            b.glow = bg.transform.Find("Frame").GetComponent<Image>();
            b.idle = HudKit.A(color, .7f); b.hover = HudKit.Hot;
            b.onClick = click;
        }

        IEnumerator MemoryResult(TraceFaultSpec f, bool read)
        {
            memResultPlaying = true;
            memOpen = false;
            if (memButtons != null) { var mb = memButtons; HudTween.Run(mb, .2f, t => mb.localScale = new Vector3(1f, 1f - t, 1f), HudKit.InCubic, 0f, () => { if (mb != null) mb.gameObject.SetActive(false); }); }
            if (memDialog == null) yield break;
            if (read)
            {
                memStatus.text = "解码中……";
                memStream.alignment = TextAnchor.UpperLeft;
                memStream.color = HudKit.Ink;
                memStream.fontSize = 12;
                var sc = memStream.gameObject.AddComponent<HudScramble>();
                sc.Play(f.memoryText, 1.4f);
                yield return Wait(1.5f);
                if (memDialog == null) yield break;
                // 校验进度条
                memStatus.text = "核对时间戳和机器日志";
                var barBg = HudKit.Img(memDialog, "VerifyBg", HudKit.Fill, HudKit.AmberFaint).rectTransform
                    .Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(10, 44), new Vector2(400, 4));
                var bar = HudKit.Img(barBg, "Bar", HudKit.Fill, HudKit.Amber).rectTransform.Place(new Vector2(0, .5f), new Vector2(0, .5f), Vector2.zero, new Vector2(0, 4));
                // 进度条走得不匀速：中间卡一下（像在比对）
                for (float e = 0f; e < 1.3f; e += Time.unscaledDeltaTime)
                {
                    float t = e / 1.3f;
                    float p = t < .45f ? HudKit.OutCubic(t / .45f) * .6f : t < .7f ? .6f + (t - .45f) * .1f : .625f + HudKit.InOutCubic((t - .7f) / .3f) * .375f;
                    if (bar != null) bar.sizeDelta = new Vector2(400f * p, 4f);
                    yield return null;
                }
                if (memDialog == null) yield break;
                bool fake = f.memoryIsFake;
                bar.GetComponent<Image>().color = fake ? HudKit.Bad : HudKit.Ok;
                memStatus.text = fake ? "时间戳和机器记录对不上——这段记忆被人编辑过。" : "和机器记录一致。";
                memStatus.color = fake ? HudKit.Bad : HudKit.Ok;
                Stamp(fake ? "已篡改" : "一致", fake ? HudKit.Bad : HudKit.Ok);
                if (fake) { Shake(8f, .4f); EdgePulse(HudKit.Bad, .9f); }
            }
            else
            {
                memStatus.text = "正在覆写……";
                // 文字一块块碎掉：随机把字符换成空格，同时往下掉一点、变淡
                string s = memStream.text;
                var chars = new List<int>();
                var plain = System.Text.RegularExpressions.Regex.Replace(s, "<.*?>", "");
                var arr = plain.ToCharArray();
                for (int i = 0; i < arr.Length; i++) if (arr[i] != '\n' && arr[i] != ' ') chars.Add(i);
                for (int i = chars.Count - 1; i > 0; i--) { int j = Random.Range(0, i + 1); (chars[i], chars[j]) = (chars[j], chars[i]); }
                var rt = memStream.rectTransform;
                Vector2 basePos = rt.anchoredPosition;
                for (float e = 0f; e < 1f; e += Time.unscaledDeltaTime)
                {
                    int n = Mathf.FloorToInt(chars.Count * HudKit.InCubic(e));
                    for (int i = 0; i < n; i++) arr[chars[i]] = i % 3 == 0 ? '.' : ' ';
                    if (memStream == null) yield break;
                    memStream.text = new string(arr);
                    memStream.color = HudKit.A(HudKit.Amber, 1f - e * .8f);
                    rt.anchoredPosition = basePos + new Vector2(0, -10f * e);
                    yield return null;
                }
                if (memStream == null) yield break;
                memStream.text = "";
                memStatus.text = "记忆已删除。以后再也没法核对它是真是假。";
                memStatus.color = HudKit.Amber;
                Stamp("已删除", HudKit.Amber);
            }
            memResultShown = true;
            // 结果看 7 秒自动关（Esc 立刻关）
            for (float e = 0f; e < 7f && memDialog != null; e += Time.unscaledDeltaTime) yield return null;
            CloseMemory();
        }

        /// <summary>盖章：大字从放大 2.2 倍砸下来，转一点角度，周围亮一下。</summary>
        void Stamp(string text, Color color)
        {
            if (memDialog == null) return;
            var box = HudKit.Box(memDialog, "Stamp", HudKit.A(HudKit.Black, .3f), color).rectTransform
                .Place(new Vector2(1, 1), new Vector2(.5f, .5f), new Vector2(-90, -96), new Vector2(HudKit.TextWidth(text, 24) + 28f, 40));
            HudKit.Txt(box, "T", text, 24, color, TextAnchor.MiddleCenter).rectTransform.Stretch();
            box.localRotation = Quaternion.Euler(0, 0, -8f);
            var g = box.gameObject.AddComponent<CanvasGroup>();
            HudTween.Run(box, .28f, t => { box.localScale = Vector3.one * Mathf.Lerp(2.2f, 1f, t); g.alpha = t; }, HudKit.InCubic);
        }

        void CloseMemory()
        {
            if (memDialog == null) return;
            var d = memDialog;
            memDialog = null;
            memOpen = false;
            CloseBox(d);
        }

        // ---------------- 金继式替换卡 ----------------

        RectTransform swapCard;
        Switch seamSwitch;
        bool swapShown;
        Text swapNote;

        void UpdateSwapCard()
        {
            if (session == null || session.SwapFault == null) return;
            bool want = session.Swapped && !reportOpen;
            if (want && swapCard == null) OpenSwapCard();
            else if (!want && swapCard != null) { var c = swapCard; swapCard = null; seamSwitch = null; CloseBox(c); }
            if (swapCard == null || seamSwitch == null) return;
            if (seamSwitch.on != session.SeamVisible)
            {
                SetSwitch(seamSwitch, session.SeamVisible, HudKit.Amber);
                swapNote.text = session.SeamVisible ? "接缝描金：一看就知道这里换过，不同来源的零件也是故事的一部分。"
                                                   : "接缝藏起来：看不出修过，物主拿回去像没坏过一样。";
                Punch(swapCard, 1.03f);
            }
        }

        void OpenSwapCard()
        {
            var f = session.SwapFault;
            const float W = 300f, H = 132f;
            var bg = HudKit.Box(panelLayer, "SwapCard 换件", HudKit.Field, HudKit.AmberDim);
            bg.raycastTarget = true;
            swapCard = bg.rectTransform.Place(new Vector2(1, 0), new Vector2(1, 0), new Vector2(-16, 48), new Vector2(W, H));
            var chip = HudKit.Img(swapCard, "Chip", HudKit.Fill, HudKit.Amber).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, -10), new Vector2(40, 18));
            HudKit.Txt(chip, "T", f.code, 12, HudKit.Black, TextAnchor.MiddleCenter).rectTransform.Stretch();
            HudKit.Txt(swapCard, "Title", f.label, 12, HudKit.Hot).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(58, -10), new Vector2(230, 18));
            // 配方里存的是物体名（RX_...），给玩家看的是人话
            string a = Friendly(f.originalPart, "原装零件"), b = Friendly(f.replacementPart, "别家机器的零件");
            var swapLine = HudKit.Txt(swapCard, "Parts", $"{a}  ▸  {b}", 12, HudKit.Ink);
            swapLine.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, -34), new Vector2(W - 20, 16));
            HudKit.Txt(swapCard, "V", "V", 12, HudKit.Dim).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(W - 24, -56), new Vector2(14, 20));
            seamSwitch = BuildSwitch(swapCard, new Vector2(10, -56), 180f, "留痕修", "隐形修", () => session.SetSeamVisible(!session.SeamVisible));
            SetSwitch(seamSwitch, session.SeamVisible, HudKit.Amber, animate: false);
            swapNote = HudKit.Txt(swapCard, "Note", session.SeamVisible ? "接缝描金：一看就知道这里换过，不同来源的零件也是故事的一部分。" : "接缝藏起来：看不出修过，物主拿回去像没坏过一样。",
                                  12, HudKit.Dim, TextAnchor.UpperLeft, wrap: true);
            swapNote.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, -82), new Vector2(W - 20, 44));
            OpenBox(swapCard, .15f);
        }

        // ---------------- 拆后盖进度 ----------------

        RectTransform coverWidget;
        readonly List<Image> screwCells = new List<Image>();
        Text coverText;
        bool coverExtractor;
        int lastScrews = -1;

        void OpenCoverProgress(bool extractor)
        {
            coverExtractor = extractor;
            if (session == null || session.ScrewCount == 0) return;
            if (coverWidget == null)
            {
                int n = session.ScrewCount;
                float W = 26f * n + 150f;
                coverWidget = HudKit.Box(panelLayer, "CoverProgress 螺丝", HudKit.FieldDeep, HudKit.AmberDim).rectTransform
                    .Place(new Vector2(.5f, 0f), new Vector2(.5f, 0f), new Vector2(0, 44), new Vector2(W, 30));
                coverText = HudKit.Txt(coverWidget, "T", "", 12, HudKit.Ink);
                coverText.rectTransform.Place(new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(10, 0), new Vector2(130, 18));
                screwCells.Clear();
                for (int i = 0; i < n; i++)
                {
                    var cell = HudKit.Img(coverWidget, "Screw" + i, HudKit.Frame, HudKit.AmberDim);
                    cell.rectTransform.Place(new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(140 + i * 26, 0), new Vector2(20, 20));
                    screwCells.Add(cell);
                }
                OpenBox(coverWidget);
                lastScrews = -1;
            }
        }

        void CloseCoverProgress()
        {
            if (coverWidget == null) return;
            var w = coverWidget;
            coverWidget = null;
            HudTween.After(w, .6f, () => CloseBox(w));
        }

        void UpdateCoverProgress()
        {
            if (coverWidget == null || session == null) return;
            int outN = session.ScrewsOut;
            int strippedIndex = session.strippedScrew != null ? session.coverFasteners.FindIndex(g => g != null && g.transform == session.strippedScrew) : -1;
            bool stuck = session.ExtractorReady && outN < session.ScrewCount && !session.Busy;
            coverText.text = stuck ? "卡住了 · 再按 C" : coverExtractor ? $"取丝器  {outN}/{session.ScrewCount}" : $"拧螺丝  {outN}/{session.ScrewCount}";
            coverText.color = stuck ? HudKit.Bad : HudKit.Ink;
            if (outN != lastScrews)
            {
                for (int i = 0; i < screwCells.Count; i++)
                {
                    var c = screwCells[i];
                    bool done = i < outN;
                    var want = done ? HudKit.Ok : HudKit.AmberDim;
                    if (c.color != want && done) { HudTween.Run(c, .4f, t => c.color = Color.Lerp(HudKit.Hot, HudKit.Ok, t)); Punch(c.rectTransform, 1.4f); }
                    else if (!done) c.color = want;
                }
                lastScrews = outN;
            }
            // 滑丝那颗闪红：卡住时是它自己那格；用取丝器时它最后出来，所以是"下一格"
            int flash = stuck ? strippedIndex : coverExtractor && outN == screwCells.Count - 1 ? outN : -1;
            if (flash >= 0 && flash < screwCells.Count && flash >= outN)
                screwCells[flash].color = Color.Lerp(HudKit.BadDim, HudKit.Bad, .5f + .5f * Mathf.Sin(Time.unscaledTime * 10f));
        }

        // ---------------- 故障开关面板（T） ----------------

        RectTransform togglePanel;
        readonly Dictionary<int, Switch> faultSwitches = new Dictionary<int, Switch>();
        readonly List<(int index, Image bg, Text text)> conditionChips = new List<(int, Image, Text)>();

        public void ToggleFaultPanel()
        {
            if (togglePanel != null)
            {
                var p = togglePanel;
                togglePanel = null;
                float x0 = p.anchoredPosition.x;
                HudTween.Run(p, .25f, t => p.anchoredPosition = new Vector2(Mathf.Lerp(x0, 360f, t), p.anchoredPosition.y), HudKit.InCubic, 0f, () => { if (p != null) Destroy(p.gameObject); });
                return;
            }
            if (experiment == null) return;
            faultSwitches.Clear();
            conditionChips.Clear();
            var list = faults.FindAll(f => f.id > 0);
            float H = 64f + list.Count * 24f + 50f;
            var bg = HudKit.Box(panelLayer, "Toggles 故障开关", HudKit.Field, HudKit.Amber);
            bg.raycastTarget = true;
            togglePanel = bg.rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(360, -16), new Vector2(330, H));
            HudKit.Txt(togglePanel, "Title", "A/B 实验 · 故障开关", 12, HudKit.Hot).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, -8), new Vector2(250, 16));
            HudKit.Txt(togglePanel, "Hint", "T 关闭", 12, HudKit.Dim, TextAnchor.MiddleRight).rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-10, -8), new Vector2(80, 16));
            // 实验条件按钮
            for (int i = 0; i < experiment.conditions.Count; i++)
            {
                int index = i;
                var c = HudKit.Box(togglePanel, "Cond" + i, HudKit.FieldDeep, HudKit.AmberDim);
                c.raycastTarget = true;
                float w = (310f - (experiment.conditions.Count - 1) * 3f) / experiment.conditions.Count;
                c.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(10 + i * (w + 3f), -30), new Vector2(w, 22));
                var tx = HudKit.Txt(c.transform, "T", ShortName(experiment.conditions[i].name), 12, HudKit.Amber, TextAnchor.MiddleCenter);
                tx.rectTransform.Stretch();
                var b = c.gameObject.AddComponent<HudButton>();
                b.glow = c.transform.Find("Frame").GetComponent<Image>();
                b.idle = HudKit.AmberDim; b.hover = HudKit.Hot;
                b.onClick = () => experiment.Apply(index);
                conditionChips.Add((index, c, tx));
            }
            float y = -62f;
            foreach (var f in list)
            {
                var row = HudKit.Rect(togglePanel, "F " + f.code).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, y), new Vector2(310, 22));
                HudKit.Txt(row, "Code", f.code, 12, HudKit.Amber).rectTransform.Place(new Vector2(0, .5f), new Vector2(0, .5f), Vector2.zero, new Vector2(50, 18));
                HudKit.Txt(row, "Label", f.label, 12, HudKit.Ink).rectTransform.Place(new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(50, 0), new Vector2(170, 18));
                int id = f.id;
                var sw = BuildSwitch(row, new Vector2(226, -1), 84f, "开", "关", () => experiment.SetFault(id, TraceFaults.Gain(id) <= 0f));
                SetSwitch(sw, TraceFaults.Gain(id) > 0f, HudKit.Amber, animate: false);
                faultSwitches[id] = sw;
                // 一行一行从右边滑进来
                var rr = row; var p0 = rr.anchoredPosition; var cg = rr.gameObject.AddComponent<CanvasGroup>(); cg.alpha = 0f;
                HudTween.Run(rr, .25f, t => { rr.anchoredPosition = p0 + new Vector2(30f * (1f - t), 0); cg.alpha = t; }, HudKit.OutCubic, .15f + faultSwitches.Count * .03f);
                y -= 24f;
            }
            HudKit.Txt(togglePanel, "Foot", "关掉的故障：画面上消失，扫描也找不到；切换写入 CSV。", 12, HudKit.Dim, TextAnchor.UpperLeft, wrap: true)
                .rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, y - 6), new Vector2(310, 36));
            var panel = togglePanel;
            HudTween.Run(panel, .35f, t => panel.anchoredPosition = new Vector2(Mathf.LerpUnclamped(360f, -16f, t), -16f), HudKit.OutBack);
        }

        static string Friendly(string objectName, string fallback) =>
            string.IsNullOrEmpty(objectName) || objectName.Contains("_") ? fallback : objectName;

        static string ShortName(string n)
        {
            if (string.IsNullOrEmpty(n)) return "?";
            int cut = n.IndexOfAny(new[] { ' ', '·', '（', '(' });
            return cut > 0 ? n.Substring(0, cut) : n.Length > 3 ? n.Substring(0, 3) : n;
        }

        void UpdateTogglePanel()
        {
            if (togglePanel == null || experiment == null) return;
            foreach (var kv in faultSwitches)
            {
                bool on = TraceFaults.Gain(kv.Key) > 0f;
                if (kv.Value.on != on) SetSwitch(kv.Value, on, HudKit.Amber);
            }
            foreach (var (index, bg, text) in conditionChips)
            {
                bool cur = index == experiment.current;
                bg.color = cur ? HudKit.Amber : HudKit.FieldDeep;
                text.color = cur ? HudKit.Black : HudKit.Amber;
            }
        }

        // ---------------- 结案报告（Tab） ----------------

        bool reportOpen;
        public bool ReportOpen => reportOpen;
        public bool MemoryDialogOpen => memDialog != null;
        Coroutine reportRoutine;
        RectTransform report;
        Image reportShade;

        public void OpenReport()
        {
            if (reportOpen) return;
            reportOpen = true;
            reportShade = HudKit.Img(overlayLayer, "ReportShade", HudKit.Fill, Color.clear);
            reportShade.rectTransform.Stretch();
            reportShade.raycastTarget = true;
            var dither = HudKit.Img(reportShade.transform, "Dither", HudKit.Dither, Color.clear, Image.Type.Tiled);
            dither.rectTransform.Stretch();
            var shade = reportShade;
            HudTween.Run(shade, .3f, t => { shade.color = HudKit.A(HudKit.Black, .62f * t); dither.color = HudKit.A(HudKit.Amber, .05f * t); });
            reportRoutine = StartCoroutine(BuildReport());
        }

        public void CloseReport()
        {
            if (!reportOpen) return;
            reportOpen = false;
            if (reportRoutine != null) StopCoroutine(reportRoutine);
            reportRoutine = null;
            var r = report; report = null;
            var s = reportShade; reportShade = null;
            if (r != null) CloseBox(r);
            if (s != null) HudTween.Run(s, .3f, t => s.color = HudKit.A(HudKit.Black, .62f * (1f - t)), HudKit.Linear, .1f, () => { if (s != null) Destroy(s.gameObject); });
        }

        IEnumerator BuildReport()
        {
            const float W = 760f, H = 560f;
            report = HudKit.Box(overlayLayer, "Report 结案报告", HudKit.FieldDeep, HudKit.Amber).rectTransform
                .Place(new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(W, H));
            var me = report;
            HudKit.Img(me, "Lines", HudKit.Scanlines, HudKit.A(HudKit.Amber, .04f), Image.Type.Tiled).rectTransform.Stretch(1f);
            var chip = HudKit.Img(me, "Chip", HudKit.Fill, HudKit.Amber).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(14, -14), new Vector2(84, 20));
            HudKit.Txt(chip, "T", "结案报告", 12, HudKit.Black, TextAnchor.MiddleCenter).rectTransform.Stretch();
            HudKit.Txt(me, "Title", $"委托 #{caseNumber}  {itemTitle}", 24, HudKit.Hot).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(108, -10), new Vector2(500, 28));
            int secs = Mathf.FloorToInt(Time.unscaledTime - startTime);
            HudKit.Txt(me, "Meta", $"条件 {(experiment != null ? experiment.Current.name : "-")} · 用时 {secs / 60:00}:{secs % 60:00} · Tab / Esc 关闭", 12, HudKit.Dim, TextAnchor.MiddleRight)
                .rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-14, -14), new Vector2(330, 20));
            HudKit.Img(me, "Rule", HudKit.Fill, HudKit.AmberDim).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(14, -44), new Vector2(W - 28, 1));
            bool opened = false;
            OpenBox(me, 0f, () => opened = true);
            while (!opened) { if (me == null || !reportOpen) yield break; yield return null; }

            // ---- 左栏：分类进度 + 陈述对照 + 修复选择 ----
            float y = -58f;
            Section(me, "按类别", new Vector2(14, y));
            y -= 22f;
            int total = 0, found = 0;
            for (int g = 0; g < GroupOrder.Length; g++)
            {
                var inGroup = faults.FindAll(f => f.category == GroupOrder[g] && f.discovery != FaultDiscovery.None);
                if (inGroup.Count == 0) continue;
                int n = inGroup.FindAll(f => IsFound(f.id)).Count, live = inGroup.FindAll(f => TraceFaults.Gain(f.id) > 0f).Count;
                total += live; found += n;
                HudKit.Txt(me, "G" + g, GroupNames[g], 12, HudKit.Ink).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(14, y), new Vector2(90, 16));
                var barBg = HudKit.Img(me, "GB" + g, HudKit.Fill, HudKit.AmberFaint).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(104, y - 5), new Vector2(150, 6));
                var bar = HudKit.Img(barBg, "B", HudKit.Fill, HudKit.Ok).rectTransform.Place(new Vector2(0, .5f), new Vector2(0, .5f), Vector2.zero, new Vector2(0, 6));
                float target = live > 0 ? 150f * n / live : 0f;
                HudTween.Run(bar, .6f, t => bar.sizeDelta = new Vector2(target * t, 6), HudKit.OutCubic, g * .12f);
                HudKit.Txt(me, "GN" + g, $"{n}/{live}", 12, n == live && live > 0 ? HudKit.Ok : HudKit.Amber, TextAnchor.MiddleRight).rectTransform
                    .Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(262, y), new Vector2(60, 16));
                y -= 20f;
            }
            y -= 6f;
            var bigNum = HudKit.Txt(me, "Total", "0", 48, HudKit.Hot, TextAnchor.MiddleLeft);
            bigNum.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(14, y - 4), new Vector2(120, 52));
            HudKit.Txt(me, "TotalOf", $"/ {total} 条线索读出", 12, HudKit.Dim).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(84, y - 20), new Vector2(200, 16));
            int foundFinal = found;
            HudTween.Run(bigNum, .9f, t => bigNum.text = Mathf.RoundToInt(foundFinal * t).ToString(), HudKit.OutCubic);
            y -= 64f;

            Section(me, "和物主陈述对照", new Vector2(14, y));
            y -= 24f;
            int sup = 0, con = 0, add = 0;
            foreach (var f in faults)
                if (IsFound(f.id))
                {
                    if (f.relation == StatementRelation.Supports) sup++;
                    else if (f.relation == StatementRelation.Contradicts) con++;
                    else if (f.relation == StatementRelation.Adds) add++;
                }
            float cx = 14f;
            foreach (var (label, n, color) in new[] { ("印证", sup, HudKit.Ok), ("矛盾", con, HudKit.Bad), ("补充", add, HudKit.Amber) })
            {
                var c = HudKit.Img(me, "Rel " + label, HudKit.Fill, color).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(cx, y), new Vector2(40, 18));
                HudKit.Txt(c, "T", label, 12, HudKit.Black, TextAnchor.MiddleCenter).rectTransform.Stretch();
                HudKit.Txt(me, "RelN " + label, "× " + n, 12, HudKit.Ink).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(cx + 46, y), new Vector2(40, 18));
                Punch(c, 1.2f);
                cx += 104f;
            }
            y -= 26f;
            string verdict = con > 0 ? "物主的说法和机器上的痕迹有对不上的地方。" : sup > 0 ? "痕迹和物主的说法基本一致。" : "还没有能和陈述对照的线索。";
            var vt = HudKit.Txt(me, "Verdict", verdict, 12, con > 0 ? HudKit.Bad : HudKit.Ink, TextAnchor.UpperLeft, wrap: true);
            vt.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(14, y), new Vector2(320, 34));
            FadeIn(vt, .3f);
            y -= 44f;

            Section(me, "修复选择", new Vector2(14, y));
            y -= 22f;
            if (session != null)
            {
                if (session.MemoryFault != null)
                {
                    string m = session.MemoryRead == null ? "没有处理" : session.MemoryRead.Value ? (session.MemoryFault.memoryIsFake ? "读取了 · 发现被篡改" : "读取了") : "删除了";
                    ChoiceLine(me, session.MemoryFault.code + " 残留记忆", m, new Vector2(14, y)); y -= 20f;
                }
                if (session.SwapFault != null)
                {
                    string m = !session.Swapped ? "保留原件" : session.SeamVisible ? "换件 · 留痕修（接缝描金）" : "换件 · 隐形修";
                    ChoiceLine(me, session.SwapFault.code + " 零件", m, new Vector2(14, y)); y -= 20f;
                }
            }

            // ---- 右栏：拼出来的故事 + 漏掉的 ----
            float rx = 360f, ry = -58f;
            HudKit.Img(me, "VRule", HudKit.Fill, HudKit.AmberFaint).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(rx - 14, -56), new Vector2(1, H - 72));
            Section(me, "从痕迹拼出来的故事", new Vector2(rx, ry));
            ry -= 24f;
            var foundList = faults.FindAll(f => f.discovery != FaultDiscovery.None && IsFound(f.id));
            foundList.Sort((a, b) => FoundAt(a.id).CompareTo(FoundAt(b.id)));
            float delay = .4f;
            foreach (var f in foundList)
            {
                if (ry < -H + 150f) break;
                // 代号单独一个字块：放在同一行里的话，Unity 会在空格处换行，代号就孤零零占一行
                HudKit.Txt(me, "StoryCode " + f.code, f.code, 12, HudKit.Ok).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(rx, ry), new Vector2(44, 16));
                var line = HudKit.Txt(me, "Story " + f.code, f.clue, 12, HudKit.Ink, TextAnchor.UpperLeft, wrap: true);
                line.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(rx + 48, ry), new Vector2(W - rx - 66, 32));
                FadeIn(line, delay);
                delay += .15f;
                ry -= Mathf.Max(1f, Mathf.Ceil(HudKit.TextWidth(f.clue, 12) / (W - rx - 66f))) * 15f + 6f;
            }
            if (foundList.Count == 0) { HudKit.Txt(me, "None", "（还没有读出任何线索）", 12, HudKit.Dim).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(rx, ry), new Vector2(300, 16)); ry -= 20f; }

            ry = Mathf.Min(ry - 8f, -H + 150f + 0f);
            Section(me, "漏掉的", new Vector2(rx, ry));
            ry -= 22f;
            int missed = 0;
            foreach (var f in faults)
            {
                if (f.discovery == FaultDiscovery.None || IsFound(f.id) || TraceFaults.Gain(f.id) <= 0f) continue;
                if (missed++ >= 5) break;
                string hint = f.discovery == FaultDiscovery.Wipe ? "表面盖着东西，要擦掉才看得见" : f.discovery == FaultDiscovery.UvScan ? "白光下看不见，换紫外灯试试" : "用扫描灯多照一会儿";
                string place = CategoryName(f.category);
                HudKit.Txt(me, "Miss " + f.code, $"<color=#{ColorUtility.ToHtmlStringRGB(HudKit.Dim)}>{f.code}</color>  {place} · {hint}", 12, HudKit.Amber)
                    .rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(rx, ry), new Vector2(W - rx - 18, 16));
                ry -= 18f;
            }
            if (missed == 0) HudKit.Txt(me, "AllFound", "全部读出。", 12, HudKit.Ok).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(rx, ry), new Vector2(300, 16));
            if (experiment != null) experiment.Log("report_open", found, $"{found}/{total}");
        }

        void Section(RectTransform parent, string title, Vector2 pos)
        {
            var t = HudKit.Txt(parent, "S " + title, title, 12, HudKit.Hot);
            t.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), pos, new Vector2(300, 16));
            t.gameObject.AddComponent<HudScramble>().Play(title, .35f);
            var h = HudKit.Img(parent, "SH " + title, HudKit.Hatch, HudKit.AmberFaint, Image.Type.Tiled).rectTransform;
            float w = HudKit.TextWidth(title, 12);
            h.Place(new Vector2(0, 1), new Vector2(0, 1), pos + new Vector2(w + 8f, -5f), new Vector2(Mathf.Max(20f, 320f - w - 8f), 6));
        }

        void ChoiceLine(RectTransform parent, string what, string choice, Vector2 pos)
        {
            HudKit.Txt(parent, "C " + what, what, 12, HudKit.Ink).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), pos, new Vector2(130, 16));
            HudKit.Txt(parent, "CV " + what, choice, 12, choice == "没有处理" || choice == "保留原件" ? HudKit.Dim : HudKit.Amber).rectTransform
                .Place(new Vector2(0, 1), new Vector2(0, 1), pos + new Vector2(130, 0), new Vector2(200, 16));
        }

        static void FadeIn(Graphic g, float delay)
        {
            var cg = g.gameObject.AddComponent<CanvasGroup>();
            cg.alpha = 0f;
            HudTween.Run(cg, .35f, t => cg.alpha = t, HudKit.OutCubic, delay);
        }

        // ---------------- 档案悬停：重看线索 ----------------

        RectTransform rowTip;
        Row tipRow;

        /// <summary>鼠标放到档案里已读出的一行上，旁边弹出那条线索的全文（卡片收走以后也能再读）。</summary>
        void UpdateRowTip()
        {
            Row over = null;
            var mouse = Mouse.current;
            if (mouse != null && archive != null && rowsShown && !reportOpen && !panelsHidden)
            {
                var p = mouse.position.ReadValue();
                foreach (var r in rows)
                    if (r.revealed && !string.IsNullOrEmpty(r.f.clue) && RectTransformUtility.RectangleContainsScreenPoint(r.rt, p, cam)) { over = r; break; }
            }
            if (over == tipRow) return;
            tipRow = over;
            if (rowTip != null) { Destroy(rowTip.gameObject); rowTip = null; }
            if (over == null) return;
            var f = over.f;
            const float W = 320f;
            int lines = Mathf.Max(1, Mathf.CeilToInt(HudKit.TextWidth(f.clue, 12) / (W - 20f)));
            bool rel = f.relation != StatementRelation.None && !string.IsNullOrEmpty(f.statementQuote);
            float H = 34f + lines * 15f + (rel ? 22f : 0f) + 8f;
            rowTip = HudKit.Box(panelLayer, "RowTip 线索全文", HudKit.FieldDeep, HudKit.Amber).rectTransform;
            rowTip.anchorMin = rowTip.anchorMax = new Vector2(.5f, .5f);
            rowTip.pivot = new Vector2(0f, 1f);
            rowTip.sizeDelta = new Vector2(W, H);
            float x = panelLayer.InverseTransformPoint(archive.TransformPoint(new Vector3(archive.rect.xMax, 0f, 0f))).x + 8f;
            float y = panelLayer.InverseTransformPoint(over.rt.position).y + 9f;
            rowTip.localPosition = new Vector3(x, y, 0f);
            HudKit.Txt(rowTip, "Label", $"{f.code}  {f.label}", 12, HudKit.Hot).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, -8), new Vector2(W - 20, 16));
            HudKit.Txt(rowTip, "Clue", f.clue, 12, HudKit.Ink, TextAnchor.UpperLeft, wrap: true).rectTransform
                .Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, -30), new Vector2(W - 20, lines * 15f + 4f));
            if (rel)
            {
                var (relText, relColor) = Relation(f.relation);
                var chip = HudKit.Img(rowTip, "Rel", HudKit.Fill, relColor).rectTransform.Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(10, 8), new Vector2(40, 16));
                HudKit.Txt(chip, "T", relText, 12, HudKit.Black, TextAnchor.MiddleCenter).rectTransform.Stretch();
                HudKit.Txt(rowTip, "Quote", "「" + f.statementQuote + "」", 12, f.relation == StatementRelation.Contradicts ? HudKit.Bad : HudKit.Dim)
                    .rectTransform.Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(56, 8), new Vector2(W - 66, 16));
            }
            var tip = rowTip;
            HudTween.Run(tip, .15f, t => tip.localScale = new Vector3(t, 1f, 1f), HudKit.OutCubic);
        }

        bool IsFound(int id) => foundNow.TryGetValue(id, out var v) && v;
        float FoundAt(int id) => foundAtNow.TryGetValue(id, out var v) ? v : float.MaxValue;
    }
}
