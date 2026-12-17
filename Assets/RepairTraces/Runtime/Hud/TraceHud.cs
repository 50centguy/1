using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace BorderRepair.RepairTraces
{
    /// <summary>
    /// 修理台的义眼 HUD（代替原来的文字界面），全部用代码搭，不需要任何美术资源。
    ///
    /// 画面上有：
    ///   左上 委托单（物主陈述打字出现） · 左边 线索档案（没发现的格子会显示分析进度）
    ///   鼠标 准星（扫描时显示分析进度弧，擦的时候变成笔刷圈） · 底部 按键提示（按下会亮）
    ///   发现线索：3D 位置上的括号收拢 → 引线拉出线索卡（和物主陈述对照）→ 卡片收成数据包飞进档案
    ///   横幅：实验条件 / 紫外灯 / 拆后盖 / 螺丝滑丝 / 换件 · 残留记忆对话框 · 金继式替换卡 · 故障开关面板 · 结案报告（Tab）
    ///   H = 隐藏界面（录视频、截图用）
    ///
    /// 这个类分成 3 个文件：TraceHud.cs（框架、档案、准星、横幅）、TraceHud.Discovery.cs（发现动画）、TraceHud.Panels.cs（对话框和面板）。
    /// 界面只"看"游戏状态（TraceSurface 的进度、TraceBenchSession 的状态），不改玩法逻辑；按钮也是调用原来的公开方法。
    /// </summary>
    [DefaultExecutionOrder(100)]
    public partial class TraceHud : MonoBehaviour
    {
        public TraceExperiment experiment;
        public TraceBenchSession session;
        public TraceScanner scanner;
        public TraceInspector inspector;
        public Camera cam;

        [Tooltip("档案里预先列出还没发现的线索格子（关掉 = 发现一条才出现一条，玩家不知道总共有几条）")]
        public bool showUnknownSlots = true;
        [Tooltip("线索卡按字数停留：每个字几秒（按每秒读 5 个字算 = 0.2）")]
        public float secondsPerChar = 0.2f;
        [Tooltip("线索卡最少停留几秒")]
        public float minCardSeconds = 5f;
        public string caseNumber = "01";

        // ---------------- 结构 ----------------

        Canvas canvas;
        RectTransform root, worldLayer, panelLayer, overlayLayer, fxLayer, cursorLayer;
        CanvasGroup panelGroup;
        bool panelsHidden;

        RepairTraceItem item;
        readonly List<TraceFaultSpec> faults = new List<TraceFaultSpec>();
        string itemTitle = "", ownerLine = "", statement = "";
        float startTime;

        // 每帧算一次：每个故障是否发现、进度、发现时间
        readonly Dictionary<int, bool> foundNow = new Dictionary<int, bool>();
        readonly Dictionary<int, float> progressNow = new Dictionary<int, float>();
        readonly Dictionary<int, float> foundAtNow = new Dictionary<int, float>();
        readonly Dictionary<TraceInfo, float> lastProgress = new Dictionary<TraceInfo, float>();
        TraceInfo focus;          // 准星正在"分析"的痕迹（这一帧进度涨得最多的那个）
        float focusUntil;

        static readonly string[] GroupNames = { "物主的故事", "前人乱修", "赛博痕迹", "修复选择" };
        static readonly FaultCategory[] GroupOrder = { FaultCategory.Story, FaultCategory.PreviousRepair, FaultCategory.Cyber, FaultCategory.RepairChoice };

        // 每帧要跟着刷新的小东西（引线、标记……），返回 false 就移除
        readonly List<Func<bool>> live = new List<Func<bool>>();

        // ---------------- 生命周期 ----------------

        void Awake()
        {
            if (cam == null) cam = GetComponent<Camera>();
            if (cam == null) cam = Camera.main;
            if (inspector == null) inspector = FindFirstObjectByType<TraceInspector>();
            if (scanner == null) scanner = FindFirstObjectByType<TraceScanner>();
            if (experiment == null) experiment = FindFirstObjectByType<TraceExperiment>();
            if (session == null) session = FindFirstObjectByType<TraceBenchSession>();
            // 有了新界面，旧的文字界面就不画了
            if (inspector != null) inspector.drawGui = false;
            if (session != null) session.drawGui = false;
            TraceInspector.PointerOverPanel = PointerOverPanel;
        }

        void OnDestroy()
        {
            TraceInspector.PointerOverPanel = null;
            Cursor.visible = true;
            if (experiment != null)
                foreach (var s in experiment.surfaces) if (s != null) s.Discovered -= OnDiscovered;
            if (session != null) session.Notice -= OnNotice;
        }

        void Start()
        {
            startTime = Time.unscaledTime;
            CollectFaults();
            EnsureEventSystem();
            BuildCanvas();
            BuildHeader();
            BuildArchive();
            BuildKeyBar();
            BuildReticle();
            BuildFx();
            if (GetComponent<TraceWipeFx>() == null) gameObject.AddComponent<TraceWipeFx>();
            if (experiment != null)
                foreach (var s in experiment.surfaces) if (s != null) s.Discovered += OnDiscovered;
            if (session != null) session.Notice += OnNotice;
            lastCondition = experiment != null ? experiment.current : -1;
            lastUv = scanner != null && scanner.uvMode;
            StartCoroutine(DiscoveryLoop());
            StartCoroutine(BootSequence());
        }

        void CollectFaults()
        {
            item = session != null && session.item != null ? session.item : experiment != null ? experiment.item : null;
            faults.Clear();
            if (item != null)
            {
                foreach (var f in item.faults)
                    if (f.discovery != FaultDiscovery.None || f.choice != FaultChoiceKind.None) faults.Add(f);
                string n = item.itemName ?? "";
                int cut = n.IndexOf('（');
                itemTitle = cut > 0 ? n.Substring(0, cut) : n;
                ownerLine = cut > 0 ? "物主  " + n.Substring(cut + 1).TrimEnd('）') : "";
                statement = item.ownerStatement ?? "";
                return;
            }
            // 没有物品档案（比如测试面板）：用场景里的痕迹列表
            var seen = new HashSet<int>();
            if (experiment != null)
                foreach (var s in experiment.surfaces)
                    if (s != null)
                        foreach (var t in s.traces)
                            if (seen.Add(t.id))
                                faults.Add(new TraceFaultSpec { id = t.id, code = "T" + t.id, label = t.label, clue = t.story, category = FaultCategory.Story, discovery = (FaultDiscovery)(int)t.foundBy, relation = StatementRelation.None });
            itemTitle = "痕迹测试面板";
        }

        void EnsureEventSystem()
        {
            if (EventSystem.current != null || FindFirstObjectByType<EventSystem>() != null) return;
            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
            go.AddComponent<InputSystemUIInputModule>();
        }

        void BuildCanvas()
        {
            var go = new GameObject("TraceHud Canvas") { layer = 5 };
            canvas = go.AddComponent<Canvas>();
            // 跟着相机的画布：截图（Camera.Render）也能拍到界面
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = (cam != null ? cam.nearClipPlane : 0.01f) + 0.04f;
            canvas.sortingOrder = 50;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            // 和游戏里的义眼界面同一个基准（1280×720）：1080p 下 12 号点阵字正好 18 像素、2K 正好 24 像素，笔画不会粗细不匀
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            root = HudKit.Rect(go.transform, "Root").Stretch();
            worldLayer = HudKit.Rect(root, "World Markers").Stretch();
            panelLayer = HudKit.Rect(root, "Panels").Stretch();
            panelGroup = panelLayer.gameObject.AddComponent<CanvasGroup>();
            fxLayer = HudKit.Rect(root, "FX").Stretch();
            overlayLayer = HudKit.Rect(root, "Overlay").Stretch();
            cursorLayer = HudKit.Rect(root, "Cursor").Stretch();
        }

        // ---------------- 打开 / 关上一个框（像老显示器：先是一条线，再撑开） ----------------

        public static void OpenBox(RectTransform rt, float delay = 0f, Action done = null)
        {
            rt.localScale = new Vector3(0f, 0.02f, 1f);
            HudTween.Run(rt, 0.16f, t => rt.localScale = new Vector3(t, 0.02f, 1f), HudKit.OutCubic, delay,
                () => HudTween.Run(rt, 0.2f, t => rt.localScale = new Vector3(1f, Mathf.Lerp(0.02f, 1f, t), 1f), HudKit.OutCubic, 0f, done));
        }

        public static void CloseBox(RectTransform rt, bool destroy = true, Action done = null)
        {
            if (rt == null) return;
            HudTween.Run(rt, 0.12f, t => rt.localScale = new Vector3(1f, Mathf.Lerp(1f, 0.02f, t), 1f), HudKit.InCubic, 0f,
                () => HudTween.Run(rt, 0.12f, t => rt.localScale = new Vector3(1f - t, 0.02f, 1f), HudKit.InCubic, 0f, () =>
                {
                    done?.Invoke();
                    if (destroy && rt != null) Destroy(rt.gameObject);
                }));
        }

        // ---------------- 委托单 ----------------

        RectTransform header;
        Text statusText;
        CanvasGroup quoteGroup;

        void BuildHeader()
        {
            header = HudKit.Box(panelLayer, "Header 委托单", HudKit.Field, HudKit.AmberDim).rectTransform
                .Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(16, -16), new Vector2(380, 156));
            var chip = HudKit.Img(header, "Chip", HudKit.Fill, HudKit.Amber).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, -10), new Vector2(84, 18));
            HudKit.Txt(chip, "T", "委托 #" + caseNumber, 12, HudKit.Black, TextAnchor.MiddleCenter).rectTransform.Stretch();
            var title = HudKit.Txt(header, "Title", itemTitle, 24, HudKit.Hot);
            title.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, -30), new Vector2(360, 30));
            title.gameObject.AddComponent<HudType>().charsPerSecond = 30f;
            HudKit.Txt(header, "Owner", ownerLine, 12, HudKit.Dim).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, -62), new Vector2(360, 16));
            var quote = HudKit.Txt(header, "Quote", statement.Length > 0 ? "「" + statement + "」" : "", 12, HudKit.Ink, TextAnchor.UpperLeft, wrap: true);
            quote.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, -82), new Vector2(360, 52));
            quoteGroup = quote.gameObject.AddComponent<CanvasGroup>();
            quoteGroup.alpha = 0f;
            statusText = HudKit.Txt(header, "Status", "", 12, HudKit.Amber);
            statusText.rectTransform.Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(10, 6), new Vector2(360, 16));
            HudKit.Img(header, "Rule", HudKit.Fill, HudKit.AmberFaint).rectTransform.Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(10, 24), new Vector2(360, 1));
            header.localScale = Vector3.zero;
        }

        float nextStatus;

        void UpdateHeader()
        {
            if (statusText == null || Time.unscaledTime < nextStatus) return;
            nextStatus = Time.unscaledTime + 0.25f;
            string cond = experiment != null ? experiment.Current.name : "-";
            string lamp = scanner != null && scanner.uvMode ? "紫外" : "白光";
            string cover = session != null ? (session.Disassembled ? " · 后盖 已拆" : " · 后盖 装着") : "";
            int secs = Mathf.FloorToInt(Time.unscaledTime - startTime);
            statusText.text = $"条件 {cond} · 灯 {lamp}{cover}   <color=#{ColorUtility.ToHtmlStringRGB(HudKit.Dim)}>{secs / 60:00}:{secs % 60:00}</color>";
        }

        // ---------------- 线索档案 ----------------

        class Row
        {
            public TraceFaultSpec f;
            public RectTransform rt;
            public Image bg, chip, bar, barBg, strike;
            public Text code, label, state;
            public CanvasGroup group;
            public bool revealed, off, visible;
            public float shown;      // 进度条现在画到多少（平滑追上真实进度）
            public string stateKey = "";
        }

        RectTransform archive;
        Text archiveCount;
        readonly List<Row> rows = new List<Row>();
        readonly Dictionary<int, Row> rowById = new Dictionary<int, Row>();
        readonly List<Image> segments = new List<Image>();
        int discoverableCount;

        void BuildArchive()
        {
            discoverableCount = 0;
            foreach (var f in faults) if (f.discovery != FaultDiscovery.None) discoverableCount++;

            archive = HudKit.Box(panelLayer, "Archive 线索档案", HudKit.Field, HudKit.AmberDim).rectTransform;
            HudKit.Txt(archive, "Title", "线索档案", 12, HudKit.Hot).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, -8), new Vector2(120, 16));
            archiveCount = HudKit.Txt(archive, "Count", $"0/{discoverableCount}", 12, HudKit.Hot, TextAnchor.MiddleRight);
            archiveCount.rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-10, -8), new Vector2(80, 16));
            // 分段进度条：每条线索一格
            float gap = 2f, segW = (280f - gap * (discoverableCount - 1)) / Mathf.Max(1, discoverableCount);
            for (int i = 0; i < discoverableCount; i++)
            {
                var seg = HudKit.Img(archive, "Seg" + i, HudKit.Fill, HudKit.AmberFaint);
                seg.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(10 + i * (segW + gap), -28), new Vector2(segW, 4));
                segments.Add(seg);
            }
            float y = -40f;
            for (int g = 0; g < GroupOrder.Length; g++)
            {
                var inGroup = faults.FindAll(f => f.category == GroupOrder[g]);
                if (inGroup.Count == 0) continue;
                var gh = HudKit.Txt(archive, "Group", GroupNames[g], 12, HudKit.Dim);
                gh.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, y), new Vector2(100, 16));
                var hatch = HudKit.Img(archive, "Hatch", HudKit.Hatch, HudKit.AmberFaint, Image.Type.Tiled);
                hatch.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(16 + HudKit.TextWidth(GroupNames[g], 12), y - 5), new Vector2(270 - HudKit.TextWidth(GroupNames[g], 12), 6));
                y -= 18f;
                foreach (var f in inGroup) { rows.Add(BuildRow(f, y)); y -= 19f; }
                y -= 4f;
            }
            archive.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(16, -180), new Vector2(300, -y + 6));
            foreach (var r in rows) rowById[r.f.id] = r;
            archive.localScale = Vector3.zero;
        }

        Row BuildRow(TraceFaultSpec f, float y)
        {
            var r = new Row { f = f };
            r.rt = HudKit.Rect(archive, "Row " + f.code).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(6, y), new Vector2(288, 18));
            r.group = r.rt.gameObject.AddComponent<CanvasGroup>();
            r.bg = HudKit.Img(r.rt, "Bg", HudKit.Fill, Color.clear);
            r.bg.rectTransform.Stretch();
            r.chip = HudKit.Img(r.rt, "Chip", HudKit.Fill, HudKit.A(HudKit.Amber, .18f));
            r.chip.rectTransform.Place(new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(4, 0), new Vector2(40, 14));
            r.code = HudKit.Txt(r.chip.transform, "Code", f.code, 12, HudKit.Amber, TextAnchor.MiddleCenter);
            r.code.rectTransform.Stretch();
            bool choiceOnly = f.discovery == FaultDiscovery.None;
            r.label = HudKit.Txt(r.rt, "Label", choiceOnly ? f.label : "· · · · · ·", 12, choiceOnly ? HudKit.Ink : HudKit.Dim);
            r.label.rectTransform.Place(new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(50, 0), new Vector2(170, 16));
            r.label.gameObject.AddComponent<HudScramble>();
            r.barBg = HudKit.Img(r.rt, "BarBg", HudKit.Fill, HudKit.AmberFaint);
            r.barBg.rectTransform.Place(new Vector2(1, .5f), new Vector2(1, .5f), new Vector2(-4, 0), new Vector2(56, 3));
            r.bar = HudKit.Img(r.barBg.transform, "Bar", HudKit.Fill, HudKit.Amber);
            r.bar.rectTransform.Place(new Vector2(0, .5f), new Vector2(0, .5f), Vector2.zero, new Vector2(0, 3));
            r.state = HudKit.Txt(r.rt, "State", choiceOnly ? "未处理" : "", 12, HudKit.Dim, TextAnchor.MiddleRight);
            r.state.rectTransform.Place(new Vector2(1, .5f), new Vector2(1, .5f), new Vector2(-4, 0), new Vector2(70, 16));
            r.barBg.enabled = r.bar.enabled = !choiceOnly;
            r.strike = HudKit.Img(r.rt, "Strike", HudKit.Fill, HudKit.Dim);
            r.strike.rectTransform.Place(new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(48, 0), new Vector2(0, 1));
            r.visible = showUnknownSlots || choiceOnly;
            r.group.alpha = 0f;
            return r;
        }

        void UpdateRows()
        {
            int found = 0, seg = 0;
            foreach (var r in rows)
            {
                var f = r.f;
                bool off = TraceFaults.Gain(f.id) <= 0f;
                if (off != r.off)
                {
                    r.off = off;
                    // 故障开关被单独改了（不是切换实验条件一起带来的）：横幅提示
                    if (booted && Time.frameCount != conditionFrame)
                        Banner($"故障 {f.code} {(off ? "已关闭" : "已打开")}", "A/B 实验 · 画面和判定一起变 · 写入记录", off ? HudKit.Dim : HudKit.Amber, 1.4f);
                    var strike = r.strike.rectTransform;
                    HudTween.Run(strike, .25f, t => strike.sizeDelta = new Vector2((off ? t : 1f - t) * 236f, 1f));
                    if (rowsShown) HudTween.Run(r.group, .25f, t => r.group.alpha = Mathf.Lerp(r.group.alpha, off ? .35f : (r.visible ? 1f : 0f), t));
                    if (!r.revealed && f.discovery != FaultDiscovery.None) r.state.text = off ? "已关闭" : "";
                }
                if (f.discovery == FaultDiscovery.None)
                {
                    SetState(r, ChoiceState(f));
                    continue;
                }
                bool isFound = foundNow.TryGetValue(f.id, out var fd) && fd;
                if (isFound) found++;
                if (r.revealed)
                {
                    if (f.choice == FaultChoiceKind.Memory) SetState(r, MemoryState());
                    continue;
                }
                float p = progressNow.TryGetValue(f.id, out var pv) ? pv : 0f;
                r.shown = Mathf.MoveTowards(r.shown, Mathf.Clamp01(p), Time.unscaledDeltaTime * 2.5f);
                r.bar.rectTransform.sizeDelta = new Vector2(56f * r.shown, 3f);
                // 正在被分析的那一行：底色微微闪
                bool analysing = focus != null && focus.id == f.id && Time.unscaledTime < focusUntil;
                r.bg.color = analysing ? HudKit.A(HudKit.Amber, .08f + .06f * Mathf.Sin(Time.unscaledTime * 18f)) : Color.clear;
            }
            foreach (var r in rows) if (r.revealed && r.f.discovery != FaultDiscovery.None) seg++;
            for (int i = 0; i < segments.Count; i++)
            {
                var want = i < seg ? HudKit.Ok : HudKit.AmberFaint;
                if (segments[i].color != want && !HudTween.Running(segments[i])) segments[i].color = want;
            }
        }

        string ChoiceState(TraceFaultSpec f)
        {
            if (session == null) return "";
            if (f.choice == FaultChoiceKind.PartSwap) return !session.Swapped ? "未处理" : session.SeamVisible ? "留痕修" : "隐形修";
            return "";
        }

        string MemoryState()
        {
            if (session == null || session.MemoryFault == null) return "已读出";
            return session.MemoryRead == null ? "待选择" : session.MemoryRead.Value ? "已读取" : "已删除";
        }

        void SetState(Row r, string s)
        {
            if (r.stateKey == s) return;
            r.stateKey = s;
            r.state.text = s;
            r.state.color = s == "待选择" ? HudKit.Hot : s == "未处理" ? HudKit.Dim : s == "已删除" ? HudKit.Amber : HudKit.Ok;
            Punch(r.rt, 1.06f);
        }

        /// <summary>线索读出来了：问号解码成名字，代号变绿，右边写"已读出"，整行闪一下。</summary>
        void RevealRow(Row r)
        {
            if (r == null || r.revealed) return;
            r.revealed = true;
            r.visible = true;
            if (r.group.alpha < .99f) HudTween.Run(r.group, .2f, t => r.group.alpha = t);
            r.label.color = HudKit.Ink;
            r.label.GetComponent<HudScramble>().Play(r.f.label, .55f);
            r.chip.color = HudKit.Ok;
            r.code.color = HudKit.Black;
            r.barBg.enabled = r.bar.enabled = false;
            r.stateKey = "";
            SetState(r, r.f.choice == FaultChoiceKind.Memory ? MemoryState() : "已读出");
            var bg = r.bg;
            HudTween.Run(bg, .9f, t => bg.color = HudKit.A(HudKit.Hot, .45f * (1f - t)));
            int n = 0;
            foreach (var x in rows) if (x.revealed && x.f.discovery != FaultDiscovery.None) n++;
            archiveCount.text = $"{n}/{discoverableCount}";
            Punch(archiveCount.rectTransform, 1.35f);
            if (n - 1 >= 0 && n - 1 < segments.Count)
            {
                var segImg = segments[n - 1];
                HudTween.Run(segImg, .6f, t => segImg.color = Color.Lerp(HudKit.Hot, HudKit.Ok, t));
            }
        }

        /// <summary>弹一下：放大再弹回来。</summary>
        static void Punch(RectTransform rt, float amount)
        {
            if (rt == null) return;
            HudTween.Run(("punch", rt), .35f, t => rt.localScale = Vector3.one * Mathf.Lerp(amount, 1f, t), HudKit.OutElastic);
        }

        // ---------------- 按键提示 ----------------

        class Chip { public string key, label; public RectTransform rt; public Image bg, keyBg; public Text keyText, labelText; public Func<bool> active; }
        readonly List<Chip> chips = new List<Chip>();
        RectTransform keyBar;

        void BuildKeyBar()
        {
            keyBar = HudKit.Rect(panelLayer, "KeyBar 按键").Place(new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, -60), new Vector2(10, 22));
            var defs = new List<(string key, string label, Func<bool> active)>
            {
                ("右键", "扫描", () => scanner != null && scanner.scanning),
                ("左键", "擦拭", () => inspector != null && inspector.IsWiping),
                ("U", "紫外灯", () => scanner != null && scanner.uvMode),
            };
            if (session != null)
            {
                defs.Add(("C", "拆后盖", () => session.Disassembled || session.Busy));
                defs.Add(("K", "换零件", () => session.Swapped));
                defs.Add(("V", "修法", () => false));
                defs.Add(("T", "故障开关", () => togglePanel != null));
            }
            defs.Add(("1-9", "实验条件", () => false));
            defs.Add(("Tab", "结案", () => reportOpen));
            defs.Add(("H", "隐藏界面", () => false));
            float x = 0f;
            foreach (var d in defs)
            {
                float kw = HudKit.TextWidth(d.key, 12) + 10f, lw = HudKit.TextWidth(d.label, 12) + 12f;
                var c = new Chip { key = d.key, label = d.label, active = d.active };
                c.bg = HudKit.Box(keyBar, "Chip " + d.key, HudKit.FieldDeep, HudKit.AmberDim);
                c.rt = c.bg.rectTransform.Place(new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(x, 0), new Vector2(kw + lw, 22));
                c.keyBg = HudKit.Img(c.rt, "Key", HudKit.Fill, HudKit.Amber);
                c.keyBg.rectTransform.Place(new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(2, 0), new Vector2(kw - 2, 18));
                c.keyText = HudKit.Txt(c.keyBg.transform, "T", d.key, 12, HudKit.Black, TextAnchor.MiddleCenter);
                c.keyText.rectTransform.Stretch();
                c.labelText = HudKit.Txt(c.rt, "L", d.label, 12, HudKit.Amber, TextAnchor.MiddleCenter);
                c.labelText.rectTransform.Place(new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(kw, 0), new Vector2(lw, 18));
                chips.Add(c);
                x += kw + lw + 6f;
            }
            keyBar.sizeDelta = new Vector2(x - 6f, 22f);
            foreach (var c in chips) c.rt.anchoredPosition -= new Vector2(keyBar.sizeDelta.x * .5f, 0f);
            keyBar.anchorMin = keyBar.anchorMax = new Vector2(.5f, 0f);
            keyBar.pivot = new Vector2(.5f, 0f);
            foreach (var c in chips) { c.rt.anchorMin = c.rt.anchorMax = new Vector2(.5f, .5f); }
        }

        void FlashChip(string key)
        {
            var c = chips.Find(x => x.key == key);
            if (c == null) return;
            var bg = c.bg;
            HudTween.Run(("chip", bg), .35f, t => bg.color = Color.Lerp(HudKit.A(HudKit.Hot, .55f), HudKit.FieldDeep, t));
            Punch(c.keyBg.rectTransform, 1.25f);
        }

        void UpdateChips()
        {
            foreach (var c in chips)
            {
                bool on = c.active != null && c.active();
                var frame = c.bg.transform.Find("Frame").GetComponent<Image>();
                frame.color = on ? HudKit.Hot : HudKit.AmberDim;
                c.labelText.color = on ? HudKit.Hot : HudKit.Amber;
            }
            var cc = chips.Find(x => x.key == "C");
            if (cc != null && session != null) cc.labelText.text = session.Disassembled ? "装后盖" : "拆后盖";
        }

        // ---------------- 准星 ----------------

        RectTransform reticle, reticleSpin, brushRing;
        readonly RectTransform[] corners = new RectTransform[4];
        Image ring, ringBg, dot;
        Text reticleLabel, reticleSub, uvTag;
        float gap = 18f, spin;

        void BuildReticle()
        {
            reticle = HudKit.Rect(cursorLayer, "Reticle 准星").Place(new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(80, 80));
            reticleSpin = HudKit.Rect(reticle, "Spin").Place(new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, Vector2.zero);
            float[] rot = { 0f, -90f, 180f, 90f };
            for (int i = 0; i < 4; i++)
            {
                var c = HudKit.Img(reticleSpin, "Corner" + i, HudKit.Corner, HudKit.Hot, Image.Type.Simple).rectTransform;
                c.pivot = new Vector2(0f, 1f);
                c.sizeDelta = new Vector2(12, 12);
                c.localRotation = Quaternion.Euler(0, 0, rot[i]);
                corners[i] = c;
            }
            ringBg = HudKit.Img(reticle, "RingBg", HudKit.Ring, HudKit.AmberFaint, Image.Type.Simple);
            ringBg.rectTransform.Place(new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(52, 52));
            ring = HudKit.Img(reticle, "Ring", HudKit.Ring, HudKit.Hot, Image.Type.Filled);
            ring.type = Image.Type.Filled;
            ring.fillMethod = Image.FillMethod.Radial360;
            ring.fillOrigin = (int)Image.Origin360.Top;
            ring.fillClockwise = true;
            ring.fillAmount = 0f;
            ring.rectTransform.Place(new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(52, 52));
            brushRing = HudKit.Img(reticle, "Brush", HudKit.Ring, HudKit.Amber, Image.Type.Simple).rectTransform
                .Place(new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(30, 30));
            dot = HudKit.Img(reticle, "Dot", HudKit.Fill, HudKit.Hot);
            dot.rectTransform.Place(new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(2, 2));
            reticleLabel = HudKit.Txt(reticle, "Label", "", 12, HudKit.Hot);
            reticleLabel.rectTransform.Place(new Vector2(.5f, .5f), new Vector2(0, .5f), new Vector2(34, 8), new Vector2(240, 16));
            reticleSub = HudKit.Txt(reticle, "Sub", "", 12, HudKit.Dim);
            reticleSub.rectTransform.Place(new Vector2(.5f, .5f), new Vector2(0, .5f), new Vector2(34, -8), new Vector2(240, 16));
            uvTag = HudKit.Txt(reticle, "UV", "UV", 12, HudKit.Black, TextAnchor.MiddleCenter);
            var uvBg = HudKit.Img(reticle, "UVBg", HudKit.Fill, HudKit.Amber);
            uvBg.rectTransform.Place(new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(-30, 26), new Vector2(22, 14));
            uvTag.transform.SetParent(uvBg.transform, false);
            uvTag.rectTransform.Stretch();
            uvBg.gameObject.AddComponent<HudBlink>().period = .7f;
        }

        void UpdateReticle()
        {
            var mouse = Mouse.current;
            bool have = mouse != null && cam != null;
            Vector2 screen = have ? mouse.position.ReadValue() : Vector2.zero;
            bool over = have && PointerOverPanel(screen);
            bool show = have && !over && !reportOpen;
            reticle.gameObject.SetActive(show);
            if (Application.isFocused && !Application.isBatchMode) Cursor.visible = !show;
            if (!show) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(cursorLayer, screen, cam, out var local);
            reticle.localPosition = local;

            bool scanning = scanner != null && scanner.scanning;
            bool wiping = inspector != null && inspector.IsWiping;
            bool uv = scanner != null && scanner.uvMode;
            float dt = Time.unscaledDeltaTime;
            spin += dt * (scanning ? 150f : 22f);
            reticleSpin.localRotation = Quaternion.Euler(0, 0, -spin);
            float wantGap = wiping ? 4f : scanning ? 12f : 18f;
            gap = Mathf.Lerp(gap, wantGap, 1f - Mathf.Exp(-dt * 14f));
            Vector2[] pos = { new Vector2(-gap, gap), new Vector2(gap, gap), new Vector2(gap, -gap), new Vector2(-gap, -gap) };
            for (int i = 0; i < 4; i++) { corners[i].localPosition = pos[i]; corners[i].gameObject.SetActive(!wiping); }

            bool hasFocus = focus != null && Time.unscaledTime < focusUntil;
            float p = hasFocus ? Mathf.Clamp01(focus.progress / Mathf.Max(focus.threshold, 1e-4f)) : 0f;
            ring.fillAmount = Mathf.Lerp(ring.fillAmount, scanning || wiping ? p : 0f, 1f - Mathf.Exp(-dt * 12f));
            ring.enabled = ringBg.enabled = scanning && !wiping;
            brushRing.gameObject.SetActive(wiping);
            if (wiping) brushRing.sizeDelta = Vector2.one * BrushPixels() * 2f;
            uvTag.transform.parent.gameObject.SetActive(uv);
            dot.enabled = !wiping;

            string name = hasFocus ? FocusName() : "";
            if (scanning)
            {
                reticleLabel.text = hasFocus ? $"{name}  {Mathf.RoundToInt(p * 100)}%" : "扫描中";
                reticleSub.text = hasFocus ? (uv ? "荧光反应 · 分析中" : "表面痕迹 · 分析中") : (uv ? "紫外 · 无荧光反应" : "无反应");
                reticleSub.color = hasFocus ? HudKit.Amber : HudKit.Dim;
            }
            else if (wiping)
            {
                reticleLabel.text = hasFocus ? $"擦拭 ▸ {name}  {Mathf.RoundToInt(p * 100)}%" : "擦拭";
                reticleSub.text = hasFocus ? "下面有东西" : "";
                reticleSub.color = HudKit.Amber;
            }
            else { reticleLabel.text = ""; reticleSub.text = ""; }
        }

        string FocusName()
        {
            if (focus == null) return "";
            return rowById.TryGetValue(focus.id, out var r) && r.revealed ? r.f.label : "未知痕迹";
        }

        /// <summary>笔刷在屏幕上多大（界面单位）：笔刷是按 3.5 毫米做的，按到相机的距离换算。</summary>
        float BrushPixels()
        {
            var mouse = Mouse.current;
            if (cam == null || mouse == null) return 15f;
            var ray = cam.ScreenPointToRay(mouse.position.ReadValue());
            float dist = Physics.Raycast(ray, out var hit, 5f) ? hit.distance : 0.4f;
            float worldH = 2f * dist * Mathf.Tan(cam.fieldOfView * .5f * Mathf.Deg2Rad);
            return 0.0035f / worldH * root.rect.height;
        }

        // ---------------- 每帧 ----------------

        int lastCondition;
        bool lastUv;

        float lastScale = -1f;

        /// <summary>
        /// 窗口大小变了（画布缩放变了）：uGUI 不会自动重排已有的文字，点阵字会糊成一团，这里手动让所有字重画一次。
        /// </summary>
        void RefreshTextOnScaleChange()
        {
            if (canvas == null || Mathf.Approximately(canvas.scaleFactor, lastScale)) return;
            lastScale = canvas.scaleFactor;
            foreach (var t in canvas.GetComponentsInChildren<Text>(true)) { t.SetAllDirty(); }
        }

        void Update()
        {
            RefreshTextOnScaleChange();
            SampleProgress();
            HandleKeys();
            UpdateHeader();
            UpdateModes();
            UpdateRows();
            UpdateRowTip();
            UpdateChips();
            UpdateReticle();
            UpdateMemory();
            UpdateSwapCard();
            UpdateTogglePanel();
            UpdateCoverProgress();
        }

        void LateUpdate()
        {
            for (int i = live.Count - 1; i >= 0; i--)
            {
                bool keep;
                try { keep = live[i](); }
                catch (MissingReferenceException) { keep = false; }
                if (!keep) live.RemoveAt(i);
            }
        }

        /// <summary>每帧读一次所有痕迹的状态；顺便找出"这一帧进度涨得最多的"那个，就是准星正在分析的。</summary>
        void SampleProgress()
        {
            foundNow.Clear(); progressNow.Clear(); foundAtNow.Clear();
            if (experiment == null) return;
            TraceInfo best = null; float bestDelta = 0f;
            foreach (var s in experiment.surfaces)
            {
                if (s == null) continue;
                foreach (var t in s.traces)
                {
                    float p = t.progress / Mathf.Max(t.threshold, 1e-4f);
                    if (t.found) { foundNow[t.id] = true; if (!foundAtNow.ContainsKey(t.id) || t.foundAt < foundAtNow[t.id]) foundAtNow[t.id] = t.foundAt; }
                    else if (!foundNow.ContainsKey(t.id)) foundNow[t.id] = false;
                    progressNow[t.id] = Mathf.Max(progressNow.TryGetValue(t.id, out var q) ? q : 0f, t.found ? 1f : p);
                    float last = lastProgress.TryGetValue(t, out var l) ? l : t.progress;
                    float d = t.progress - last;
                    lastProgress[t] = t.progress;
                    if (!t.found && d > bestDelta) { bestDelta = d; best = t; }
                }
            }
            if (best != null) { focus = best; focusUntil = Time.unscaledTime + .45f; }
        }

        void HandleKeys()
        {
            var keys = Keyboard.current;
            var mouse = Mouse.current;
            if (mouse != null)
            {
                if (mouse.rightButton.wasPressedThisFrame) FlashChip("右键");
                if (mouse.leftButton.wasPressedThisFrame) FlashChip("左键");
            }
            if (keys == null) return;
            if (keys.uKey.wasPressedThisFrame) FlashChip("U");
            if (keys.cKey.wasPressedThisFrame) FlashChip("C");
            if (keys.kKey.wasPressedThisFrame) FlashChip("K");
            if (keys.vKey.wasPressedThisFrame) FlashChip("V");
            for (int i = 0; i < 9; i++) if (keys[(Key)((int)Key.Digit1 + i)].wasPressedThisFrame) FlashChip("1-9");
            if (keys.tKey.wasPressedThisFrame) { FlashChip("T"); ToggleFaultPanel(); }
            if (keys.tabKey.wasPressedThisFrame) { FlashChip("Tab"); if (reportOpen) CloseReport(); else OpenReport(); }
            if (keys.escapeKey.wasPressedThisFrame)
            {
                if (reportOpen) CloseReport();
                else if (memDialog != null && memResultShown) CloseMemory();
            }
            if (keys.hKey.wasPressedThisFrame)
            {
                panelsHidden = !panelsHidden;
                float from = panelGroup.alpha, to = panelsHidden ? 0f : 1f;
                HudTween.Run(panelGroup, .25f, t => panelGroup.alpha = Mathf.Lerp(from, to, t));
            }
        }

        /// <summary>鼠标在这个框上吗（没有鼠标时总是 false）。</summary>
        bool PointerOver(RectTransform rt)
        {
            var mouse = Mouse.current;
            return mouse != null && rt != null && RectTransformUtility.RectangleContainsScreenPoint(rt, mouse.position.ReadValue(), cam);
        }

        /// <summary>鼠标在可点的界面上（或有对话框挡着）时，扫描灯和擦拭不响应。</summary>
        bool PointerOverPanel(Vector2 screen)
        {
            if (reportOpen || (memDialog != null && memOpen)) return true;
            return OverClickable(screen);
        }

        // ---------------- 模式变化：横幅 + 扫过屏幕的光带 ----------------

        Image edgeFrame, uvFrame, sweep;
        Text uvCorner;
        float uvAmount;
        RectTransform banner;

        void BuildFx()
        {
            edgeFrame = HudKit.Img(fxLayer, "EdgePulse", HudKit.Frame, Color.clear);
            edgeFrame.rectTransform.Stretch(6f);
            uvFrame = HudKit.Img(fxLayer, "UVFrame", HudKit.Bracket, Color.clear);
            uvFrame.rectTransform.Stretch(14f);
            uvCorner = HudKit.Txt(fxLayer, "UVCorner", "UV-365nm  紫外检查", 12, Color.clear, TextAnchor.MiddleRight);
            uvCorner.rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-24, -22), new Vector2(240, 16));
            sweep = HudKit.Img(fxLayer, "Sweep", HudKit.Band, Color.clear, Image.Type.Simple);
            sweep.rectTransform.anchorMin = new Vector2(0, 1); sweep.rectTransform.anchorMax = new Vector2(1, 1);
            sweep.rectTransform.pivot = new Vector2(.5f, .5f);
            sweep.rectTransform.sizeDelta = new Vector2(0, 180);
        }

        /// <summary>一条亮带从屏幕上面扫到下面（换模式时）。</summary>
        void Sweep(Color c)
        {
            var rt = sweep.rectTransform;
            float h = root.rect.height;
            HudTween.Run(sweep, .55f, t =>
            {
                rt.anchoredPosition = new Vector2(0, Mathf.Lerp(90f, -h - 90f, t));
                sweep.color = HudKit.A(c, .22f * Mathf.Sin(t * Mathf.PI));
            }, HudKit.InOutCubic);
        }

        /// <summary>屏幕边框闪一下（发现线索、出错）。</summary>
        void EdgePulse(Color c, float strength = .8f)
        {
            HudTween.Run(edgeFrame, .7f, t => edgeFrame.color = HudKit.A(c, strength * (1f - t)));
        }

        /// <summary>整个界面抖一下。</summary>
        void Shake(float pixels, float seconds)
        {
            HudTween.Run(root, seconds, t =>
            {
                float k = pixels * (1f - t);
                root.anchoredPosition = new Vector2((HudKit.Noise(t * 91f) - .5f) * 2f * k, (HudKit.Noise(t * 57f + 3f) - .5f) * 2f * k);
            }, HudKit.Linear, 0f, () => root.anchoredPosition = Vector2.zero);
        }

        /// <summary>顶部横幅：标题乱码解码出现，副标题打字，停一会儿收回去。</summary>
        public void Banner(string title, string sub, Color color, float hold = 2f)
        {
            if (banner != null) { HudTween.Kill(banner); Destroy(banner.gameObject); }
            float w = Mathf.Max(HudKit.TextWidth(title, 24), HudKit.TextWidth(sub ?? "", 12)) + 44f;
            var bg = HudKit.Box(overlayLayer, "Banner", HudKit.FieldDeep, HudKit.A(color, .7f));
            banner = bg.rectTransform.Place(new Vector2(.5f, 1f), new Vector2(.5f, 1f), new Vector2(0, 70), new Vector2(w, string.IsNullOrEmpty(sub) ? 40 : 56));
            HudKit.Img(banner, "Accent", HudKit.Fill, color).rectTransform.Place(new Vector2(0, .5f), new Vector2(0, .5f), Vector2.zero, new Vector2(4, banner.sizeDelta.y));
            var t1 = HudKit.Txt(banner, "Title", title, 24, color == HudKit.Amber ? HudKit.Hot : color, TextAnchor.MiddleCenter);
            t1.rectTransform.Place(new Vector2(.5f, 1f), new Vector2(.5f, 1f), new Vector2(0, -6), new Vector2(w, 28));
            t1.gameObject.AddComponent<HudScramble>().Play(title, .4f);
            if (!string.IsNullOrEmpty(sub))
            {
                var t2 = HudKit.Txt(banner, "Sub", sub, 12, HudKit.Ink, TextAnchor.MiddleCenter);
                t2.rectTransform.Place(new Vector2(.5f, 0f), new Vector2(.5f, 0f), new Vector2(0, 6), new Vector2(w, 16));
                var g2 = t2.gameObject.AddComponent<CanvasGroup>();
                g2.alpha = 0f;
                HudTween.Run(g2, .3f, t => g2.alpha = t, HudKit.OutCubic, .2f);
            }
            var b = banner;
            HudTween.Run(b, .38f, t => b.anchoredPosition = new Vector2(0, Mathf.LerpUnclamped(70f, -14f, t)), HudKit.OutBack, 0f,
                () => HudTween.Run(b, .25f, t => b.anchoredPosition = new Vector2(0, Mathf.Lerp(-14f, 70f, t)), HudKit.InCubic, hold,
                    () => { if (b != null) Destroy(b.gameObject); }));
        }

        void UpdateModes()
        {
            bool uv = scanner != null && scanner.uvMode;
            uvAmount = Mathf.MoveTowards(uvAmount, uv ? 1f : 0f, Time.unscaledDeltaTime * 3f);
            float breathe = .55f + .25f * Mathf.Sin(Time.unscaledTime * 3f);
            uvFrame.color = HudKit.A(HudKit.Amber, uvAmount * breathe * .7f);
            uvCorner.color = HudKit.A(HudKit.Hot, uvAmount * (Mathf.Repeat(Time.unscaledTime, .9f) < .6f ? 1f : .35f));

            if (!booted) return;
            bool conditionChanged = false;
            if (experiment != null && experiment.current != lastCondition)
            {
                lastCondition = experiment.current;
                conditionChanged = true;
                Banner("实验条件 " + experiment.Current.name, "参数已切换 · 计时重新开始 · 写入记录", HudKit.Amber);
                Sweep(HudKit.Amber);
            }
            if (uv != lastUv)
            {
                lastUv = uv;
                if (!conditionChanged)
                    Banner(uv ? "紫外检查" : "白光检查", uv ? "UV-365nm · 肉眼看不见的痕迹会发出荧光" : "回到普通扫描灯", HudKit.Amber, 1.6f);
                Sweep(HudKit.Hot);
            }
            if (conditionChanged) conditionFrame = Time.frameCount;
        }

        int conditionFrame = -1;

        void OnNotice(string what)
        {
            switch (what)
            {
                case "cover_start": Banner("拆卸后盖", "4 颗螺丝 · 普通十字起子", HudKit.Amber, 1.2f); OpenCoverProgress(false); break;
                case "screw_stripped":
                    Banner("螺丝滑丝", "右上螺丝的十字槽被磨圆，起子打滑 ▸ 再按 C 换取丝器", HudKit.Bad, 2.6f);
                    OpenCoverProgress(false);
                    Shake(6f, .35f);
                    EdgePulse(HudKit.Bad);
                    break;
                case "extractor": Banner("换用取丝器", "反牙钻头咬住磨圆的螺丝头，慢慢退出来", HudKit.Amber, 1.6f); OpenCoverProgress(true); break;
                case "cover_off": Banner("后盖已拆下", "内侧朝上放在右边 · 里面可以检查了", HudKit.Ok, 1.8f); CloseCoverProgress(); break;
                case "cover_on": Banner("后盖已装回", "", HudKit.Amber, 1.2f); break;
                case "swap": Banner("金继式替换", "原装射频小板已停产 · 换上另一台机器的板子", HudKit.Amber, 1.8f); break;
                case "restore": Banner("换回原件", "", HudKit.Amber, 1.2f); break;
            }
        }

        // ---------------- 开场 ----------------

        bool booted, rowsShown;

        IEnumerator BootSequence()
        {
            yield return null;
            Sweep(HudKit.Hot);
            OpenBox(header, .1f);
            yield return Wait(.5f);
            var qg = quoteGroup;
            HudTween.Run(qg, .5f, t => qg.alpha = t);
            OpenBox(archive, 0f);
            yield return Wait(.4f);
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                if (!r.visible) continue;
                var rt = r.rt; var g = r.group; var basePos = rt.anchoredPosition;
                HudTween.Run(g, .25f, t => { g.alpha = t * (r.off ? .35f : 1f); rt.anchoredPosition = basePos + new Vector2(14f * (1f - t), 0f); }, HudKit.OutCubic, i * .035f);
            }
            rowsShown = true;
            HudTween.Run(keyBar, .4f, t => keyBar.anchoredPosition = new Vector2(0, Mathf.LerpUnclamped(-60f, 12f, t)), HudKit.OutBack, .1f);
            yield return Wait(.5f);
            booted = true;
            if (session != null) Banner("开始检查", "右键 扫描 · 左键 擦拭 · C 拆后盖 · Tab 结案报告", HudKit.Amber, 2.2f);
        }

        static IEnumerator Wait(float seconds)
        {
            for (float e = 0f; e < seconds; e += Time.unscaledDeltaTime) yield return null;
        }

        static string CategoryName(FaultCategory c)
        {
            int i = Array.IndexOf(GroupOrder, c);
            return i >= 0 ? GroupNames[i] : "";
        }
    }
}
