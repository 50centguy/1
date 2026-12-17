using System;
using System.Collections.Generic;
using BorderRepair.TwoNight;
using BorderRepair.UI;
using UnityEngine;
using UnityEngine.UI;

namespace BorderRepair.RepairProps
{
    /// <summary>
    /// The start menu as the last thing the eye sees before it fails: the B1's street front in the snow, the menu as the
    /// optic's own HUD. Choosing a line makes the eye lock on to what it means in the picture; a save is a lit door and
    /// UNIT 07's file. Beginning a night breaks the link and leaves black, where the opening (and OpticBoot) take over.
    /// Draws only: StartMenu puts the menu's real buttons over the rects given here.
    /// </summary>
    [AddComponentMenu("")]
    public sealed class StartMenuView : MonoBehaviour
    {
        public enum Row { Return, New, Continue, Language, Quit }
        public enum SaveKind { None, Ok, Broken }
        public enum Exit { None, Night, Door, Off }

        public struct Save
        {
            public SaveKind kind;
            public TwoNightPhase phase;
            public bool privateRepair;
            public string order, time, message;
            public int cash, rent, due, shortfall;
        }

        sealed class Line
        {
            public Row row;
            public RectTransform rect;
            public Image chip, edge, rule;
            public Text index, label, sub;
            public float at;
        }

        /// <summary>Where the lines of the menu start.</summary>
        public const float Left = 80;
        const float Intro = 1.1f;
        // The two photographs (1920x1080, top-left origin) and what stands where in them.
        static readonly Rect DoorPx = new(1180, 546, 168, 224), SignPx = new(1066, 100, 572, 206);

        Material plate;
        RawImage quad, face;
        RectTransform root, hud, hudBox, lockBox, tagBox, card, confirm;
        Image lockFrame, tagEdge, confirmBar, yesChip, noChip;
        readonly Image[] lead = new Image[3];
        Image leadDot, warnBar;
        Text tagHead, tagBody, title, subtitle, nerve, hints, warnText, confirmText, yesText, noText, confirmHead;
        Text cardName, cardOrder, cardState, cardTime, cardMessage;
        readonly Text[] cardLabels = new Text[4], cardValues = new Text[4];
        readonly Image[] languageChips = new Image[3];
        readonly Text[] languageTexts = new Text[3];
        readonly List<Line> lines = new();
        readonly List<OpticGlitchText> glitched = new();
        readonly List<Image> tinted = new();
        OpticGlitchText warnGlitch;
        Texture2D faceOk, faceBlink, faceBroken;
        Font font;
        Save save;
        bool inGame, confirming, confirmYes;
        float clock, selectedAt, open, gain = 1, exitAt, cardAt, hoverFx = 99;
        Exit exit;
        Action exitDone;
        Vector2 drift, driftTo;
        Rect view = new(0, 0, 1, 1);

        static readonly int OpenTexId = Shader.PropertyToID("_OpenTex"), ViewId = Shader.PropertyToID("_View"), ClockId = Shader.PropertyToID("_Clock"),
            AspectId = Shader.PropertyToID("_Aspect"), OpenId = Shader.PropertyToID("_Open"), GainId = Shader.PropertyToID("_Gain"), SurgeId = Shader.PropertyToID("_Surge"),
            GlitchId = Shader.PropertyToID("_Glitch"), RedId = Shader.PropertyToID("_Red"), LineId = Shader.PropertyToID("_Line"), BlackId = Shader.PropertyToID("_Black");

        public Row Selected { get; private set; } = Row.New;
        public bool Leaving => exit != Exit.None;
        public bool Confirming => confirming;
        public bool ConfirmYes => confirmYes;
        public float Glitch { get; private set; }
        /// <summary>False when the picture is missing: the plain menu is better than a black one.</summary>
        public bool Ready { get; private set; } = true;
        public IEnumerable<Row> Rows { get { foreach (var line in lines) yield return line.row; } }
        public bool Enabled(Row row) => row != Row.Continue || save.kind == SaveKind.Ok;

        static string Say(string zh, string ja, string en) =>
            GameLocalization.Language == GameLanguage.Japanese ? ja : GameLocalization.Language == GameLanguage.English ? en : zh;

        // ---- building -------------------------------------------------------------------------------------------

        public void Build(bool overClinic, Save data)
        {
            inGame = overClinic; save = data;
            font = RepairPropCyberStyle.UiFontOr(UIFontProvider.GetCjkFont(Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")));
            root = (RectTransform)transform;
            quad = New<RawImage>("Street", root);
            Stretch(quad.rectTransform, 0);
            quad.raycastTarget = false;
            var closed = Resources.Load<Texture2D>("BorderRepairCyber/StartMenu/StartMenuClosed");
            var lit = Resources.Load<Texture2D>("BorderRepairCyber/StartMenu/StartMenuOpen");
            var shader = Resources.Load<Shader>("BorderRepairCyber/StartMenuPlate");
            if (shader != null && shader.isSupported && closed != null && lit != null)
            {
                plate = new Material(shader) { name = "Start menu street", hideFlags = HideFlags.HideAndDontSave };
                plate.SetTexture(OpenTexId, lit);
                quad.texture = closed; quad.material = plate;
            }
            else { quad.color = Color.black; Ready = false; }

            hud = (RectTransform)new GameObject("HUD", typeof(RectTransform)).transform;
            hud.SetParent(root, false);
            Stretch(hud, 0);
            hudBox = hud;
            var brackets = Picture("Brackets", hud, RepairPropCyberStyle.Bracket, RepairPropCyberStyle.AmberDim);
            brackets.type = Image.Type.Sliced; brackets.pixelsPerUnitMultiplier = .5f;
            Stretch(brackets.rectTransform, 28);
            tinted.Add(brackets);

            var bar = Picture("Title bar", hud, RepairPropCyberStyle.Line, RepairPropCyberStyle.Amber);
            Put(bar.rectTransform, new Vector2(0, 1), new Vector2(80, -92), new Vector2(7, 68));
            tinted.Add(bar);
            title = Label(hud, 60, RepairPropCyberStyle.Hot, new Vector2(0, 1), new Vector2(106, -90), new Vector2(600, 72), TextAnchor.MiddleLeft);
            subtitle = Label(hud, 12, RepairPropCyberStyle.Amber, new Vector2(0, 1), new Vector2(107, -174), new Vector2(500, 16), TextAnchor.MiddleLeft);
            var hatch = Picture("Hatch", hud, RepairPropCyberStyle.Hatch, RepairPropCyberStyle.AmberDim);
            hatch.type = Image.Type.Tiled;
            Put(hatch.rectTransform, new Vector2(0, 1), new Vector2(107, -200), new Vector2(296, 8));

            BuildLock();
            var rows = new List<Row>();
            if (inGame) rows.Add(Row.Return);
            rows.AddRange(new[] { Row.New, Row.Continue, Row.Language, Row.Quit });
            float top = inGame ? 76 : 48;
            for (int i = 0; i < rows.Count; i++) BuildRow(rows[i], i, top - i * 56);
            BuildCard();

            nerve = Label(hud, 12, RepairPropCyberStyle.Dim, Vector2.zero, new Vector2(80, 66), new Vector2(520, 16), TextAnchor.MiddleLeft);
            hints = Label(hud, 12, RepairPropCyberStyle.Dim, Vector2.zero, new Vector2(80, 44), new Vector2(520, 16), TextAnchor.MiddleLeft);

            warnBar = Picture("Link lost", root, RepairPropCyberStyle.Fill, RepairPropCyberStyle.Bad);
            Put(warnBar.rectTransform, new Vector2(.5f, .5f), Vector2.zero, new Vector2(460, 60));
            warnText = Label(warnBar.transform, 36, Color.black, new Vector2(.5f, .5f), Vector2.zero, new Vector2(460, 60), TextAnchor.MiddleCenter);
            warnGlitch = warnText.GetComponent<OpticGlitchText>();
            warnBar.gameObject.SetActive(false);
            BuildConfirm();

            Selected = inGame ? Row.Return : save.kind == SaveKind.Ok ? Row.Continue : Row.New;
            open = OpenFor(Selected);
            Relabel();
            Advance(0);
        }

        void BuildRow(Row row, int index, float y)
        {
            var line = new Line { row = row };
            line.rect = (RectTransform)new GameObject("Row " + row, typeof(RectTransform)).transform;
            line.rect.SetParent(hud, false);
            Put(line.rect, new Vector2(0, .5f), new Vector2(Left, y), new Vector2(336, 46));
            line.rule = Picture("Rule", line.rect, RepairPropCyberStyle.Line, RepairPropCyberStyle.AmberFaint);
            Put(line.rule.rectTransform, Vector2.zero, new Vector2(0, -4), new Vector2(336, 1));
            line.chip = Picture("Chip", line.rect, RepairPropCyberStyle.Fill, RepairPropCyberStyle.Amber);
            Put(line.chip.rectTransform, new Vector2(0, .5f), Vector2.zero, new Vector2(336, 46));
            line.edge = Picture("Edge", line.rect, RepairPropCyberStyle.Line, RepairPropCyberStyle.Hot);
            Put(line.edge.rectTransform, new Vector2(0, .5f), new Vector2(-11, 0), new Vector2(6, 46));
            line.index = Label(line.rect, 12, RepairPropCyberStyle.Amber, new Vector2(0, .5f), new Vector2(14, 0), new Vector2(30, 16), TextAnchor.MiddleLeft);
            line.index.text = (index + 1).ToString("00");
            line.label = Label(line.rect, 36, RepairPropCyberStyle.Ink, new Vector2(0, .5f), new Vector2(50, 0), new Vector2(240, 44), TextAnchor.MiddleLeft);
            line.sub = Label(line.rect, 12, RepairPropCyberStyle.Dim, new Vector2(1, .5f), new Vector2(-14, 0), new Vector2(140, 16), TextAnchor.MiddleRight);
            line.at = .42f + index * .09f;
            if (row == Row.Language)
                for (int i = 0; i < 3; i++)
                {
                    languageChips[i] = Picture("Language", line.rect, RepairPropCyberStyle.Fill, RepairPropCyberStyle.Clear);
                    Put(languageChips[i].rectTransform, new Vector2(0, .5f), new Vector2(158 + i * 58, 0), new Vector2(54, 26));
                    languageTexts[i] = Label(languageChips[i].transform, 12, RepairPropCyberStyle.Ink, new Vector2(.5f, .5f), Vector2.zero, new Vector2(54, 26), TextAnchor.MiddleCenter);
                    languageTexts[i].text = i == 0 ? "中文" : i == 1 ? "日本語" : "English";
                }
            lines.Add(line);
        }

        void BuildLock()
        {
            for (int i = 0; i < 3; i++)
            {
                lead[i] = Picture("Lead", hud, RepairPropCyberStyle.Line, RepairPropCyberStyle.Amber);
                Put(lead[i].rectTransform, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero);
            }
            leadDot = Picture("Dot", hud, RepairPropCyberStyle.Line, RepairPropCyberStyle.Hot);
            Put(leadDot.rectTransform, new Vector2(.5f, .5f), Vector2.zero, new Vector2(7, 7));
            lockFrame = Picture("Lock", hud, RepairPropCyberStyle.Bracket, RepairPropCyberStyle.Amber);
            lockFrame.type = Image.Type.Sliced; lockFrame.pixelsPerUnitMultiplier = .42f;
            lockBox = lockFrame.rectTransform;
            Put(lockBox, new Vector2(.5f, .5f), Vector2.zero, Vector2.one);

            var field = Picture("Tag", hud, RepairPropCyberStyle.Fill, RepairPropCyberStyle.Field);
            tagBox = field.rectTransform;
            Put(tagBox, new Vector2(.5f, .5f), Vector2.zero, new Vector2(204, 54));
            tagBox.pivot = new Vector2(0, 1);
            tagEdge = Picture("Edge", tagBox, RepairPropCyberStyle.Line, RepairPropCyberStyle.Amber);
            Put(tagEdge.rectTransform, new Vector2(0, .5f), Vector2.zero, new Vector2(4, 54));
            tagHead = Label(tagBox, 12, RepairPropCyberStyle.Hot, new Vector2(0, 1), new Vector2(14, -9), new Vector2(186, 16), TextAnchor.MiddleLeft);
            tagBody = Label(tagBox, 12, RepairPropCyberStyle.Dim, new Vector2(0, 1), new Vector2(14, -30), new Vector2(186, 16), TextAnchor.MiddleLeft);
        }

        Image cardFill;
        Text cardCaption;

        void BuildCard()
        {
            cardFill = Picture("File", hud, RepairPropCyberStyle.Fill, RepairPropCyberStyle.FieldDeep);
            card = cardFill.rectTransform;
            Put(card, new Vector2(.5f, .5f), Vector2.zero, new Vector2(286, 250));
            card.pivot = new Vector2(0, 1);
            RepairPropCyberStyle.Framed(cardFill, new Color(.012f, .009f, .006f, .96f), RepairPropCyberStyle.Amber);
            var titleBar = RepairPropCyberStyle.TitleBar(card, " ", font);
            cardCaption = titleBar.GetComponentInChildren<Text>();
            face = New<RawImage>("UNIT 07", card);
            face.raycastTarget = false;
            Put(face.rectTransform, new Vector2(0, 1), new Vector2(14, -16), new Vector2(132, 102));
            faceOk = Face(false, false); faceBlink = Face(true, false); faceBroken = Face(false, true);
            cardName = Label(card, 24, RepairPropCyberStyle.Hot, new Vector2(0, 1), new Vector2(160, -18), new Vector2(116, 28), TextAnchor.MiddleLeft);
            cardOrder = Label(card, 12, RepairPropCyberStyle.Amber, new Vector2(0, 1), new Vector2(160, -52), new Vector2(116, 16), TextAnchor.MiddleLeft);
            cardState = Label(card, 12, RepairPropCyberStyle.Warn, new Vector2(0, 1), new Vector2(160, -74), new Vector2(116, 16), TextAnchor.MiddleLeft);
            cardTime = Label(card, 12, RepairPropCyberStyle.Dim, new Vector2(0, 1), new Vector2(160, -98), new Vector2(116, 16), TextAnchor.MiddleLeft);
            var rule = Picture("Rule", card, RepairPropCyberStyle.Line, RepairPropCyberStyle.AmberDim);
            Put(rule.rectTransform, new Vector2(0, 1), new Vector2(14, -132), new Vector2(258, 1));
            for (int i = 0; i < 4; i++)
            {
                cardLabels[i] = Label(card, 12, RepairPropCyberStyle.Dim, new Vector2(0, 1), new Vector2(14, -144 - i * 24), new Vector2(120, 16), TextAnchor.MiddleLeft);
                cardValues[i] = Label(card, 12, RepairPropCyberStyle.Ink, new Vector2(1, 1), new Vector2(-14, -144 - i * 24), new Vector2(200, 16), TextAnchor.MiddleRight);
            }
            cardMessage = Label(card, 12, RepairPropCyberStyle.Bad, new Vector2(0, 1), new Vector2(14, -144), new Vector2(258, 92), TextAnchor.UpperLeft);
            cardMessage.horizontalOverflow = HorizontalWrapMode.Wrap;
            cardMessage.lineSpacing = 1.5f;
        }

        void BuildConfirm()
        {
            var shade = Picture("Confirm", root, RepairPropCyberStyle.Fill, new Color(0, 0, 0, .62f));
            confirm = shade.rectTransform;
            Stretch(confirm, 0);
            var box = Picture("Box", confirm, RepairPropCyberStyle.Fill, Color.black);
            Put(box.rectTransform, new Vector2(.5f, .5f), Vector2.zero, new Vector2(520, 214));
            RepairPropCyberStyle.Framed(box, new Color(.030f, .006f, .004f, .97f), RepairPropCyberStyle.Bad);
            var hatch = Picture("Hatch", box.transform, RepairPropCyberStyle.Hatch, RepairPropCyberStyle.BadDim);
            hatch.type = Image.Type.Tiled;
            Put(hatch.rectTransform, new Vector2(.5f, 1), new Vector2(0, -8), new Vector2(500, 8));
            confirmBar = Picture("Bar", box.transform, RepairPropCyberStyle.Fill, RepairPropCyberStyle.Bad);
            Put(confirmBar.rectTransform, new Vector2(.5f, 1), new Vector2(0, -24), new Vector2(492, 38));
            confirmHead = Label(confirmBar.transform, 24, Color.black, new Vector2(.5f, .5f), Vector2.zero, new Vector2(492, 38), TextAnchor.MiddleCenter);
            confirmText = Label(box.transform, 12, RepairPropCyberStyle.Ink, new Vector2(.5f, 1), new Vector2(0, -80), new Vector2(470, 56), TextAnchor.MiddleCenter);
            confirmText.horizontalOverflow = HorizontalWrapMode.Wrap;
            confirmText.lineSpacing = 1.6f;
            yesChip = Picture("Yes", box.transform, RepairPropCyberStyle.Fill, RepairPropCyberStyle.Clear);
            Put(yesChip.rectTransform, new Vector2(.5f, 0), new Vector2(-124, 18), new Vector2(230, 42));
            RepairPropCyberStyle.Framed(yesChip, RepairPropCyberStyle.Clear, RepairPropCyberStyle.Bad);
            yesText = Label(yesChip.transform, 24, RepairPropCyberStyle.Bad, new Vector2(.5f, .5f), Vector2.zero, new Vector2(230, 42), TextAnchor.MiddleCenter);
            noChip = Picture("No", box.transform, RepairPropCyberStyle.Fill, RepairPropCyberStyle.Clear);
            Put(noChip.rectTransform, new Vector2(.5f, 0), new Vector2(124, 18), new Vector2(230, 42));
            RepairPropCyberStyle.Framed(noChip, RepairPropCyberStyle.Clear, RepairPropCyberStyle.Amber);
            noText = Label(noChip.transform, 24, RepairPropCyberStyle.Amber, new Vector2(.5f, .5f), Vector2.zero, new Vector2(230, 42), TextAnchor.MiddleCenter);
            confirm.gameObject.SetActive(false);
        }

        // UNIT 07's screen as it is in the game: green, two bars for eyes.
        static Texture2D Face(bool blink, bool broken)
        {
            const int W = 22, H = 17;
            var texture = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave, name = "Unit 07 face" };
            var px = new Color32[W * H];
            void Box(int x, int y, int w, int h, Color32 c) { for (int j = y; j < y + h; j++) for (int i = x; i < x + w; i++) px[(H - 1 - j) * W + i] = c; }
            var lit = new Color32(120, 235, 140, 255);
            Box(0, 0, W, H, new Color32(16, 18, 15, 255));
            Box(1, 1, W - 2, H - 2, broken ? new Color32(26, 10, 8, 255) : new Color32(14, 52, 30, 255));
            if (broken)
            {
                var red = new Color32(255, 77, 56, 255);
                for (int i = 0; i < 4; i++) { Box(4 + i, 4 + i, 1, 1, red); Box(7 - i, 4 + i, 1, 1, red); Box(14 + i, 4 + i, 1, 1, red); Box(17 - i, 4 + i, 1, 1, red); }
                Box(7, 12, 8, 1, red);
            }
            else
            {
                if (blink) { Box(5, 7, 2, 1, lit); Box(15, 7, 2, 1, lit); }
                else { Box(5, 4, 2, 5, lit); Box(15, 4, 2, 5, lit); }
                Box(8, 12, 6, 1, lit); Box(7, 13, 1, 1, lit); Box(14, 13, 1, 1, lit);   // it is waiting to be repaired
            }
            texture.SetPixels32(px);
            texture.Apply(false, true);
            return texture;
        }

        // ---- what it is told ------------------------------------------------------------------------------------

        public RectTransform RectOf(Row row) => lines.Find(l => l.row == row)?.rect;
        public RectTransform LanguageRect(int index) => languageChips[index].rectTransform;
        public RectTransform YesRect => yesChip.rectTransform;
        public RectTransform NoRect => noChip.rectTransform;

        public void SetSave(Save data) { save = data; if (!Enabled(Selected) && !inGame) Selected = Row.New; Relabel(); }

        public bool Select(Row row)
        {
            if (Leaving || row == Selected || !Enabled(row) || lines.Find(l => l.row == row) == null) return false;
            Selected = row; selectedAt = clock; hoverFx = 0;
            RelabelTarget();
            return true;
        }

        public void ShowConfirm(bool on)
        {
            if (confirming == on) return;
            confirming = on; confirmYes = false; hoverFx = 0;
            confirm.gameObject.SetActive(on);
        }

        public bool SelectConfirm(bool yes) { if (confirmYes == yes) return false; confirmYes = yes; return true; }

        /// <summary>-1..1 across the screen.</summary>
        public void Look(Vector2 pointer) => driftTo = new Vector2(Mathf.Clamp(pointer.x, -1, 1), Mathf.Clamp(pointer.y, -1, 1));

        public static float Length(Exit kind) => kind == Exit.Night ? 1.05f : kind == Exit.Door ? .70f : kind == Exit.Off ? .34f : 0;

        public void Leave(Exit kind, Action done)
        {
            if (Leaving || kind == Exit.None) return;
            exit = kind; exitAt = clock; exitDone = done;
        }

        /// <summary>The way out did not lead anywhere (a save that would not load): back to the menu.</summary>
        public void Stay() { exit = Exit.None; exitDone = null; Relabel(); }

        public void Relabel()
        {
            bool english = GameLocalization.Language == GameLanguage.English;
            title.text = Say("港口修理店", "港の修理店", "Harbor Repair Shop");
            title.fontSize = english ? 48 : 60;
            subtitle.text = Say("HARBOR REPAIR SHOP  //  B1 义体维修", "HARBOR REPAIR SHOP  //  B1 義体修理", "B1  //  CYBERWARE REPAIR");
            var (progress, destination) = save.phase switch
            {
                TwoNightPhase.Night2Ended => (Say("第二晚已打烊", "第二夜 閉店", "Night two closed"), Say("第三晚", "第三夜", "Night Three")),
                TwoNightPhase.Night3Ended => (Say("第三晚已结账", "第三夜 精算済み", "Night three settled"), Say("查看账本", "帳簿を見る", "View ledger")),
                _ => (Say("第一晚已结束", "第一夜 終了", "Night one over"), Say("第二晚", "第二夜", "Night Two"))
            };
            hints.text = Say("方向键 选择    Enter / 左键 确认    F1 操作", "方向キー 選択    Enter / 左クリック 決定    F1 操作ガイド", "Arrows  select    Enter / click  confirm    F1  controls");
            warnText.text = Say("视觉链路中断", "視覚リンク切断", "VISUAL LINK LOST");
            foreach (var line in lines)
            {
                line.label.text = line.row switch
                {
                    Row.Return => Say("返回工单", "作業に戻る", "Back to work"),
                    Row.New => Say("开始第一晚", "第一夜へ", "Night One"),
                    Row.Continue => Say("继续", "続ける", "Continue"),
                    Row.Language => Say("语言", "言語", "Language"),
                    _ => Say("退出", "終了", "Quit"),
                };
                line.label.fontSize = english ? 24 : 36;
                line.sub.text = line.row switch
                {
                    Row.Return => Say("暂停中", "一時停止", "Paused"),
                    Row.New => save.kind == SaveKind.None ? Say("从雪夜开业", "雪の夜から", "From the snow") : Say("重新开始", "最初から", "Start over"),
                    Row.Continue => save.kind == SaveKind.Ok ? destination : save.kind == SaveKind.Broken ? Say("存档不能用", "読込不可", "Unreadable") : Say("没有存档", "セーブなし", "No save"),
                    _ => "",
                };
            }
            for (int i = 0; i < 3; i++)
            {
                bool on = (int)GameLocalization.Language == i;
                languageChips[i].color = on ? RepairPropCyberStyle.Amber : RepairPropCyberStyle.AmberFaint;
                languageTexts[i].color = on ? Color.black : RepairPropCyberStyle.Ink;
            }
            confirmHead.text = Say("重新开始", "最初から始める", "START OVER");
            confirmText.text = save.kind == SaveKind.Ok
                ? Say($"{progress}，现金 {save.cash:N0}。\n从第一晚开始会删除此存档。", $"{progress}・所持金 {save.cash:N0}。\n最初から始めるとこのセーブは削除されます。", $"{progress}. Cash {save.cash:N0}.\nStarting over deletes this save.")
                : Say("现有的存档读不了。\n从第一晚开始会删除它。", "今のセーブは読み込めません。\n最初から始めると削除されます。", "The save on disk cannot be read.\nStarting over deletes it.");
            yesText.text = Say("删除并开始", "削除して開始", "Delete it");
            noText.text = Say("取消", "やめる", "Cancel");

            bool broken = save.kind == SaveKind.Broken;
            var accent = broken ? RepairPropCyberStyle.Bad : RepairPropCyberStyle.Amber;
            RepairPropCyberStyle.SetFrame(card, accent);
            if (cardCaption != null)
            {
                cardCaption.text = broken ? Say("存档 // 读不了", "セーブ // 破損", "SAVE // UNREADABLE") : Say("存档 // 七号", "セーブ // 七号", "SAVE // UNIT 07");
                var chip = (RectTransform)cardCaption.transform.parent;
                chip.sizeDelta = new Vector2(cardCaption.preferredWidth + 13, 0);
                chip.GetComponent<Image>().color = accent;
            }
            cardName.text = Say("七号", "七号", "UNIT 07");
            cardOrder.text = save.order ?? "";
            cardState.text = broken ? Say("无法读取", "読込不可", "Unreadable") : save.phase switch
            {
                TwoNightPhase.Night2Ended or TwoNightPhase.Night3Ended => save.privateRepair
                    ? Say("已复测", "再検査済み", "Retested") : Say("原厂代检", "メーカー点検", "Factory service"),
                _ => Say("待修", "修理待ち", "Awaiting repair")
            };
            cardState.color = broken ? RepairPropCyberStyle.Bad : RepairPropCyberStyle.Warn;
            cardTime.text = save.time ?? "";
            string[] names = { Say("进度", "進行", "Progress"), Say("现金", "所持金", "Cash"), Say("房租", "家賃", "Rent"), Say("还差", "不足", "Short by") };
            string[] values =
            {
                progress, save.cash.ToString("N0"),
                Say($"{save.rent:N0} · 第 {save.due} 晚到期", $"{save.rent:N0} ・ 第{save.due}夜まで", $"{save.rent:N0}, due night {save.due}"),
                save.shortfall > 0 ? save.shortfall.ToString("N0") : Say("够了", "足りる", "Covered"),
            };
            for (int i = 0; i < 4; i++)
            {
                cardLabels[i].text = names[i]; cardValues[i].text = values[i];
                cardLabels[i].enabled = cardValues[i].enabled = !broken;
                cardValues[i].color = i == 1 ? RepairPropCyberStyle.Hot : i == 3 ? save.shortfall > 0 ? RepairPropCyberStyle.Bad : RepairPropCyberStyle.Ok : RepairPropCyberStyle.Ink;
            }
            cardMessage.enabled = broken;
            cardMessage.text = save.message ?? "";
            RelabelTarget();
            foreach (var text in GetComponentsInChildren<Text>(true))
                if (text.font != null && text.font.dynamic && !string.IsNullOrEmpty(text.text)) text.font.RequestCharactersInTexture(text.text, text.fontSize);
        }

        void RelabelTarget()
        {
            tagBody.color = RepairPropCyberStyle.Dim;
            switch (Selected)
            {
                case Row.New:
                    tagHead.text = Say("B1 店门 // 铁栅已拉", "B1 入口 // 格子戸 閉", "B1 DOOR // GATE DRAWN");
                    tagBody.text = save.kind == SaveKind.None ? Say("室内无灯", "室内 消灯", "No light inside") : Say("会删除现有存档", "今のセーブは削除", "Deletes the save");
                    if (save.kind != SaveKind.None) tagBody.color = RepairPropCyberStyle.Bad;
                    break;
                case Row.Language:
                    tagHead.text = Say("灯箱 // 可读文字", "看板 // 可読文字", "SIGN // READABLE TEXT");
                    tagBody.text = Say("界面与对白", "画面と会話", "Interface and dialogue");
                    break;
                default:
                    tagHead.text = tagBody.text = "";
                    break;
            }
        }

        float OpenFor(Row row) => inGame ? 1 : save.kind == SaveKind.Ok && row != Row.New ? 1 : 0;

        // ---- every frame ----------------------------------------------------------------------------------------

        static float Ramp(float t, float from, float to) => Mathf.Clamp01((t - from) / (to - from));
        static float Hit(float t, float at, float length) { if (t < at || t > at + length) return 0; float u = 1 - (t - at) / length; return u * u; }

        public void Advance(float dt)
        {
            clock += dt; hoverFx += dt;
            float slot = Mathf.Floor(clock * 22);
            drift = Vector2.Lerp(drift, driftTo, 1 - Mathf.Exp(-dt * 2.2f));
            open = Mathf.MoveTowards(open, OpenFor(Selected), dt / .45f);
            gain = Mathf.MoveTowards(gain, (confirming ? .45f : Selected == Row.Quit ? .42f : 1f) * (inGame ? .72f : 1f), dt / .35f);

            // now and then the link slips: the fault that is coming
            float beat = Mathf.Floor(clock / 6.3f);
            float slip = clock > 3 ? .34f * Hit(clock, beat * 6.3f + 1.5f + 3f * HudMotion.Noise(beat), .22f) : 0;
            float g = Mathf.Max(Mathf.Max(slip, .80f * Hit(clock, .10f, .6f)), .16f * Hit(hoverFx, 0, .16f));

            float u = Leaving ? clock - exitAt : -1, red = 0, line = 0, black = 0, surge = 0, push = 0;
            bool warned = false;
            if (exit == Exit.Night)
            {
                g = Mathf.Max(g, u < .30f ? Mathf.Lerp(.30f, .62f, u / .30f) : .62f + .38f * HudMotion.Noise(slot));
                red = Ramp(u, .26f, .34f);
                warned = u > .34f && u < .74f;
                line = Ramp(u, .70f, .88f);
                black = Ramp(u, .90f, 1.0f);
                push = .05f * Ramp(u, 0, .7f);
            }
            else if (exit == Exit.Door)
            {
                push = .34f * Mathf.Pow(Ramp(u, 0, .7f), 1.7f);
                surge = Ramp(u, .05f, .5f);
                black = Ramp(u, .42f, .68f);
            }
            else if (exit == Exit.Off)
            {
                line = Ramp(u, .02f, .22f);
                black = Ramp(u, .22f, .32f);
            }
            black = Mathf.Max(black, 1 - Ramp(clock, .08f, .34f));
            Glitch = Mathf.Clamp01(g);

            View(push);
            if (plate != null)
            {
                plate.SetVector(ViewId, new Vector4(view.x, view.y, view.width, view.height));
                plate.SetFloat(ClockId, clock); plate.SetFloat(OpenId, open); plate.SetFloat(GainId, gain); plate.SetFloat(SurgeId, surge);
                plate.SetFloat(AspectId, root.rect.height > 1 ? root.rect.width / root.rect.height : 1.778f);
                plate.SetFloat(GlitchId, Glitch); plate.SetFloat(RedId, red); plate.SetFloat(LineId, line); plate.SetFloat(BlackId, black);
            }
            bool show = clock > .16f && line <= 0 && black < .9f && !(exit == Exit.Door && u > .16f);
            if (hudBox.gameObject.activeSelf != show) hudBox.gameObject.SetActive(show);
            if (warnBar.gameObject.activeSelf != warned) warnBar.gameObject.SetActive(warned);
            if (show) Hud(slot, red, black);
            if (confirming) Confirm();
            foreach (var t in glitched) t.Set(t == warnGlitch ? Glitch * .22f : t.Small ? Glitch * .35f : Glitch, slot);

            if (Leaving && u >= Length(exit) && exitDone != null)
            {
                var done = exitDone; exitDone = null;
                done();
            }
        }

        // The photograph drifts a little, as a head does; the window into it is computed here so the lock stays on the door.
        void View(float push)
        {
            float w = Mathf.Max(1, root.rect.width), h = Mathf.Max(1, root.rect.height), aspect = w / h, photo = 16f / 9f;
            float zoom = 1.055f + .012f * Mathf.Sin(clock * .21f) + push;
            float vw = aspect >= photo ? 1 : aspect / photo, vh = aspect >= photo ? photo / aspect : 1;
            // a wide screen keeps the sign, a narrow one keeps room for the file beside the door
            var home = new Vector2(.5f + Mathf.Max(0, photo - aspect) * .20f, .5f + Mathf.Max(0, 1 - vh) * .30f);
            vw /= zoom; vh /= zoom;
            var centre = home + new Vector2(drift.x * .010f + .003f * Mathf.Sin(clock * .37f), drift.y * .008f + .003f * Mathf.Sin(clock * .29f + 1));
            var door = new Vector2(DoorPx.center.x / 1920f, 1 - DoorPx.center.y / 1080f);
            centre = Vector2.Lerp(centre, door, push * 1.2f);
            centre.x = Mathf.Clamp(centre.x, vw * .5f + .014f, 1 - vw * .5f - .014f);
            centre.y = Mathf.Clamp(centre.y, vh * .5f + .014f, 1 - vh * .5f - .014f);
            if (vw + .028f > 1) centre.x = .5f;
            if (vh + .028f > 1) centre.y = .5f;
            view = new Rect(centre.x - vw * .5f, centre.y - vh * .5f, vw, vh);
            quad.uvRect = view;
        }

        Rect OnCanvas(Rect px)
        {
            float w = root.rect.width, h = root.rect.height;
            float x0 = (px.xMin / 1920f - view.x) / view.width, x1 = (px.xMax / 1920f - view.x) / view.width;
            float y0 = (1 - px.yMax / 1080f - view.y) / view.height, y1 = (1 - px.yMin / 1080f - view.y) / view.height;
            return Rect.MinMaxRect((x0 - .5f) * w, (y0 - .5f) * h, (x1 - .5f) * w, (y1 - .5f) * h);
        }

        void Hud(float slot, float red, float black)
        {
            float w = root.rect.width;
            float throwX = HudMotion.Noise(slot + 61) < Glitch * .4f ? Mathf.Round((HudMotion.Noise(slot + 17) - .5f) * 46 * Glitch) : 0;
            hud.anchoredPosition = new Vector2(throwX, 0);
            var accent = red > .5f ? RepairPropCyberStyle.Bad : RepairPropCyberStyle.Amber;
            foreach (var image in tinted) { var c = accent; c.a = image.color.a; image.color = c; }
            title.color = red > .5f ? RepairPropCyberStyle.Bad : RepairPropCyberStyle.Hot;
            subtitle.enabled = clock > .5f;
            subtitle.color = accent;

            float selected = clock - selectedAt;
            foreach (var l in lines)
            {
                float u = HudMotion.EaseOut(Ramp(clock, l.at, l.at + .22f));
                l.rect.gameObject.SetActive(u > 0);
                var at = l.rect.anchoredPosition; at.x = Left - 44 * (1 - u); l.rect.anchoredPosition = at;
                bool on = l.row == Selected, off = !Enabled(l.row);
                float wide = on ? HudMotion.EaseOut(Ramp(selected, 0, .14f)) : 0;
                l.chip.enabled = l.edge.enabled = on;
                l.chip.rectTransform.sizeDelta = new Vector2(336 * wide, 46);
                l.chip.color = accent;
                bool inverse = on && wide > .5f;
                l.label.color = inverse ? Color.black : red > .5f ? off ? RepairPropCyberStyle.BadDim : RepairPropCyberStyle.Bad : off ? RepairPropCyberStyle.AmberDim : RepairPropCyberStyle.Ink;
                l.index.color = inverse ? Color.black : red > .5f ? RepairPropCyberStyle.BadDim : off ? RepairPropCyberStyle.AmberDim : RepairPropCyberStyle.Amber;
                l.sub.color = inverse ? new Color(.16f, .09f, .02f) : l.row == Row.Continue && save.kind == SaveKind.Broken ? RepairPropCyberStyle.Bad : off ? RepairPropCyberStyle.AmberDim : RepairPropCyberStyle.Dim;
                if (l.row != Row.Language) continue;
                for (int i = 0; i < 3; i++)
                {
                    bool picked = (int)GameLocalization.Language == i;
                    languageChips[i].color = picked ? on ? Color.black : accent : on ? new Color(0, 0, 0, .18f) : RepairPropCyberStyle.AmberFaint;
                    languageTexts[i].color = picked ? on ? RepairPropCyberStyle.Hot : Color.black : on ? Color.black : RepairPropCyberStyle.Ink;
                }
            }

            Lock(selected, accent);

            // the readout nobody looks at: the nerve link is getting slower
            float late = Mathf.Min(clock, 240) / 240f;
            int ms = (int)(62 + 14 * late + 5 * HudMotion.Noise(Mathf.Floor(clock * 1.3f)) + 60 * Glitch);
            nerve.text = "OPTIC/01  " + Say("在线", "接続中", "ONLINE") + "    -11 C    " + Say("视神经", "視神経", "NERVE") + " " + ms + " ms";
            nerve.color = ms > 92 ? RepairPropCyberStyle.Bad : ms > 78 ? RepairPropCyberStyle.Warn : RepairPropCyberStyle.Dim;
            hints.enabled = clock > Intro && !Leaving;
            nerve.enabled = clock > .8f;
        }

        void Lock(float selected, Color accent)
        {
            bool sign = Selected == Row.Language, none = Selected == Row.Quit || Selected == Row.Return;
            bool ready = clock > Intro * .8f && !none;
            lockFrame.enabled = leadDot.enabled = ready;
            var target = OnCanvas(sign ? SignPx : DoorPx);
            float snap = HudMotion.EaseOut(Ramp(selected, .04f, .30f));
            if (selectedAt <= 0) snap = HudMotion.EaseOut(Ramp(clock, Intro * .8f, Intro * .8f + .4f));
            float spread = Mathf.Lerp(70, 8, snap);
            lockBox.anchoredPosition = target.center;
            lockBox.sizeDelta = target.size + new Vector2(spread, spread) * 2;
            var c = accent; c.a = Mathf.Lerp(.25f, 1, snap);
            lockFrame.color = c;

            // row -> elbow -> target, drawn out in that order
            var row = lines.Find(l => l.row == Selected);
            float half = root.rect.width * .5f;
            var from = new Vector2(Left + 336 - half, row.rect.anchoredPosition.y);
            var to = new Vector2(target.xMin - spread - 4, target.center.y);
            // the sign's line climbs past the title, so it turns close to the sign
            float elbow = Mathf.Round(sign ? to.x - 26 : Mathf.Lerp(from.x, to.x, .34f));
            float drawn = selectedAt <= 0 ? Ramp(clock, Intro * .8f, Intro * .8f + .35f) : Ramp(selected, .02f, .26f);
            Segment(lead[0], from, new Vector2(elbow, from.y), Ramp(drawn, 0, .35f), ready, accent);
            Segment(lead[1], new Vector2(elbow, from.y), new Vector2(elbow, to.y), Ramp(drawn, .35f, .6f), ready, accent);
            Segment(lead[2], new Vector2(elbow, to.y), to, Ramp(drawn, .6f, 1), ready, accent);
            leadDot.rectTransform.anchoredPosition = to;
            leadDot.enabled = ready && drawn >= 1;

            bool file = Selected == Row.Continue && save.kind == SaveKind.Ok;
            bool tagged = ready && !file && tagHead.text.Length > 0;
            float grow = HudMotion.EaseOut(selectedAt <= 0 ? Ramp(clock, Intro + .15f, Intro + .4f) : Ramp(selected, .18f, .40f));
            tagBox.gameObject.SetActive(tagged && grow > 0);
            if (tagged)
            {
                tagBox.anchoredPosition = new Vector2(Mathf.Min(target.xMax + 24, half - 28 - 216), target.yMax);
                if (sign) tagBox.anchoredPosition = new Vector2(target.xMin, target.yMin - 18);
                tagBox.localScale = new Vector3(1, Mathf.Max(.02f, grow), 1);
                tagEdge.color = accent;
            }
            bool carded = file && ready || save.kind == SaveKind.Broken && Selected == Row.New && ready;
            card.gameObject.SetActive(carded && grow > 0);
            if (!carded) return;
            if (save.kind == SaveKind.Broken) tagBox.gameObject.SetActive(false);
            card.anchoredPosition = new Vector2(Mathf.Min(target.xMax + 28, half - 28 - 298), target.yMax + 96);
            card.localScale = new Vector3(1, Mathf.Max(.02f, grow), 1);
            if (save.kind == SaveKind.Broken) face.texture = faceBroken;
            else
            {
                float blink = Mathf.Repeat(clock, 4.1f);
                face.texture = blink < .13f || blink > .34f && blink < .42f && Mathf.Floor(clock / 4.1f) % 2 == 0 ? faceBlink : faceOk;
            }
        }

        static void Segment(Image image, Vector2 a, Vector2 b, float k, bool on, Color color)
        {
            image.enabled = on && k > 0;
            if (!image.enabled) return;
            b = Vector2.Lerp(a, b, k);
            color.a = .85f;
            image.color = color;
            image.rectTransform.anchoredPosition = (a + b) * .5f;
            image.rectTransform.sizeDelta = new Vector2(Mathf.Abs(b.x - a.x) + 1.5f, Mathf.Abs(b.y - a.y) + 1.5f);
        }

        void Confirm()
        {
            yesChip.color = confirmYes ? RepairPropCyberStyle.Bad : RepairPropCyberStyle.Clear;
            yesText.color = confirmYes ? Color.black : RepairPropCyberStyle.Bad;
            noChip.color = confirmYes ? RepairPropCyberStyle.Clear : RepairPropCyberStyle.Amber;
            noText.color = confirmYes ? RepairPropCyberStyle.Amber : Color.black;
        }

        // ---- small parts ----------------------------------------------------------------------------------------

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

        void OnDestroy()
        {
            if (plate != null) DestroyImmediate(plate);
            foreach (var t in new[] { faceOk, faceBlink, faceBroken }) if (t != null) DestroyImmediate(t);
        }
    }
}
