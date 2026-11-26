using System;
using System.Collections.Generic;
using BorderRepair.Controls;
using BorderRepair.FirstOrder;
using BorderRepair.TwoNight;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BorderRepair.RepairProps
{
    /// <summary>The active work order's document, shared by the visor and the paper on the bench.</summary>
    public sealed class ReceiverServiceManual : MonoBehaviour
    {
        ServiceManualEdition edition = ServiceManualEdition.For(RepairPropKind.Receiver);
        readonly Dictionary<ServiceManualEdition, int> bookmarks = new Dictionary<ServiceManualEdition, int>();
        BorderRepair.Data.RepairCaseData paperCase;
        bool deskOrderChecked;
        string Resource => edition.Folder;
        Text readerTitle, deskHintText;
        int lastWakeCount;
        static readonly Color Accent = new Color(.63f, .86f, .88f);
        static readonly Color Surface = new Color(.07f, .115f, .14f, .98f);
        static readonly string[] TabNames = { "01  本体分解図", "02  故障診断", "03  再試験" };
        readonly Texture2D[] pages = new Texture2D[3];
        readonly Texture2D[] points = new Texture2D[3];
        readonly Button[] tabs = new Button[3];
        readonly Button[] pointButtons = new Button[3];

        UnifiedClinicDirector clinic;
        FirstPersonWalker cursorOwner;
        Func<bool> cursorRequest;
        RepairPropStationBridge benchOwner;
        Canvas canvas;
        Font font;
        Material boardMaterial, printMaterial, clipMaterial;
        RectTransform root, reader, viewport, pin, walkingHint, pointRow;
        ScrollRect scroll;
        RawImage pageImage, pointImage;
        Text counter, zoomText, pinTitle;
        Button previous, next, zoomOut, zoomIn;
        GameObject backdrop;
        Vector2 lastSize;
        int pageIndex, pinned = -1;
        float zoom = 1;
        bool walkingOpen;
        [SerializeField, Min(1f)] float helpDelay = 45f;
        RepairPropStationBridge trackedBench;
        RepairPropFlow trackedFlow;
        readonly HashSet<string> seenRepairActions = new HashSet<string>();
        string previousStep;
        float stalledSeconds;
        Text marginNote;

        internal bool HasBenchNote(RepairPropStationBridge owner) => owner != null && owner == trackedBench && stalledSeconds >= helpDelay;

        internal void TrackBenchTime(RepairPropStationBridge bridge)
        {
            if (!isActiveAndEnabled) return;
            if (bridge != null) SelectEdition(bridge.Flow.Definition.kind);
            if (bridge != trackedBench || (bridge == null && trackedFlow != null))
            {
                if (trackedFlow != null) trackedFlow.Changed -= CheckProgress;
                trackedBench = bridge;
                trackedFlow = bridge != null ? bridge.Flow : null;
                stalledSeconds = 0;
                seenRepairActions.Clear();
                if (trackedFlow != null)
                {
                    lastWakeCount = trackedFlow.GetState("count.wake");
                    seenRepairActions.UnionWith(trackedFlow.History);
                    previousStep = RepairPropWorkflowStatus.NextCommand(trackedFlow)?.id;
                    trackedFlow.Changed += CheckProgress;
                }
            }
            if (bridge == null || ReaderOpen || Time.timeScale <= 0 || (!Application.isFocused && !Application.isBatchMode)
                || !CanUseAtBench(bridge) || (bridge.BenchPresentation != null && bridge.BenchPresentation.IsAnimating)) return;
            stalledSeconds = Mathf.Min(helpDelay, stalledSeconds + Mathf.Min(Time.unscaledDeltaTime, .5f));
        }

        void CheckProgress()
        {
            var history = trackedFlow.History;
            if (history.Count == 0) return;
            var command = trackedFlow.Definition.FindCommand(history[history.Count - 1]);
            var step = RepairPropWorkflowStatus.NextCommand(trackedFlow)?.id;
            bool newAction = command != null && command.kind != PropCommandKind.Pose && seenRepairActions.Add(command.id);
            int wakeCount = trackedFlow.GetState("count.wake");
            if (newAction || previousStep != step || (wakeCount > lastWakeCount && wakeCount <= 3)) stalledSeconds = 0;
            lastWakeCount = wakeCount;
            previousStep = step;
        }

        static string BenchNote(RepairPropFlow flow)
        {
            var phase = RepairPropWorkflowStatus.Phase(flow);
            if (flow.Definition.kind != RepairPropKind.Receiver) return ServiceManualEdition.FieldNote(flow, phase);
            var command = RepairPropWorkflowStatus.NextCommand(flow);
            if (command == null) return RepairPropWorkflowStatus.NextStep(flow);
            if (phase == RepairPropPhase.Retest) return "第 03 页 · 对照初测记录，下一项是「" + command.label + "」。";
            if (command.kind == PropCommandKind.Measure)
            {
                var point = command.probeId == "coax" ? "P1" : command.probeId == "board" ? "P2" : command.probeId == "lead" ? "P3" : null;
                if (point == null) return "第 02 页 · 对照检查图和仪表读数，记录观察到的现象。";
                return "第 02 页 · 可以固定 " + point + " 特写，对照图上的位置测量，再比较正常读数。";
            }
            switch (command.id)
            {
                case "fixture.connect": return "第 02 页 · 看初测接线图。先接好外部测试线，再给整机供电。";
                case "power.on": return "第 02 页 · 测试线已接好，开启测试供电后再看接收器的反应。";
                case "test.signal": return "第 02 页 · 用标准信号观察锁频和噪声，先记录现象。";
                case "test.identity": return "第 02 页 · 还差原调谐记录的只读核对，保留原频段。";
                case "power.off": case "fixture.disconnect": return "第 02 页 · 开盖前先让接收器断电，并拔下外部测试线。";
            }
            string page = phase == RepairPropPhase.Delivery ? "03" : "01";
            return "第 " + page + " 页 · 对照装配图和台面状态，当前可以「" + command.label + "」。";
        }

        public RepairBenchProp DeskProp { get; private set; }
        public bool ReaderOpen => backdrop != null && backdrop.activeSelf;
        public bool PointPinned => pin != null && pin.gameObject.activeInHierarchy;

        public bool Install(Vector3 origin, Vector3 towardPlayer)
        {
            pages[0] = Resources.Load<Texture2D>(Resource + "Page1");
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (pages[0] == null || lit == null || unlit == null) return false;

            var right = Vector3.Cross(towardPlayer, Vector3.up).normalized;
            var paper = new GameObject("RX_Blueprint");
            paper.transform.SetParent(transform, false);
            // The receiver's parts tray occupies .55–.85 m from the bench datum, and the bench's right end beyond it is
            // full (cassettes, walkman). The board lies on the front corner of the mat, just short of that tray.
            // (Codex's B1 refit lays it past the tray on the corner worktop that B1CornerWorkshop adds: .947 right, .265
            // toward the player. That worktop is not in this branch yet.)
            const float paperWidth = .164f, paperDepth = .226f;
            paper.transform.SetPositionAndRotation(origin + right * .43f + towardPlayer * .24f + Vector3.up * .009f,
                Quaternion.LookRotation(-towardPlayer, Vector3.up));

            boardMaterial = new Material(lit) { color = new Color(.25f, .235f, .199f), name = "RX memo board" };
            clipMaterial = new Material(lit) { color = new Color(.35f, .38f, .395f), name = "RX retaining clip" };
            clipMaterial.SetFloat("_Metallic", .58f);
            var basePlate = Primitive(PrimitiveType.Cube, "Fibre clipboard", paper.transform, Vector3.zero,
                new Vector3(paperWidth, .008f, paperDepth), boardMaterial);
            Primitive(PrimitiveType.Cube, "Paper edge", paper.transform, new Vector3(0, .0049f, 0),
                new Vector3(paperWidth * .92f, .0016f, paperDepth * .93f), boardMaterial);
            // The off-white margin sits in the texture so the sheet is readable under the dark bench lighting.
            printMaterial = new Material(unlit) { name = "RX blueprint ink" };
            var print = Resources.Load<Texture2D>(Resource + "DeskPrint");
            printMaterial.SetTexture("_BaseMap", print != null ? print : pages[0]);
            var sheet = Primitive(PrimitiveType.Quad, "Japanese blueprint", paper.transform,
                new Vector3(0, .0061f, 0), new Vector3(paperWidth * .92f, paperDepth * .93f, 1), printMaterial);
            sheet.transform.localRotation = Quaternion.Euler(90, 0, 0);
            Primitive(PrimitiveType.Cube, "Metal clip", paper.transform, new Vector3(0, .009f, paperDepth * .45f),
                new Vector3(paperWidth * .34f, .007f, .016f), clipMaterial);
            // A single thin collider on the board is both the seated and walking hit target.
            basePlate.GetComponent<Collider>().enabled = true;
            DeskProp = paper.AddComponent<RepairBenchProp>();
            DeskProp.Configure(RepairBenchPropKind.Manual, "整備資料 / " + edition.Code);
            DeskProp.Initialize(towardPlayer);
            EscapeRouter.Register(EscapeRouter.Layer.Panel, this, () => ReaderOpen);
            EnsureUi();
            return true;
        }

        static GameObject Primitive(PrimitiveType type, string objectName, Transform parent, Vector3 position, Vector3 scale, Material material)
        {
            var obj = GameObject.CreatePrimitive(type);
            obj.name = objectName;
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = position;
            obj.transform.localScale = scale;
            obj.GetComponent<Renderer>().sharedMaterial = material;
            obj.GetComponent<Collider>().enabled = false;
            return obj;
        }

        public void BindClinic(UnifiedClinicDirector owner)
        {
            clinic = owner;
        }

        void SelectEdition(RepairPropKind kind)
        {
            var nextEdition = ServiceManualEdition.For(kind);
            if (nextEdition == edition) return;
            bookmarks[edition] = pageIndex;
            Close();
            SetPin(-1);
            benchOwner = null;
            edition = nextEdition;
            bookmarks.TryGetValue(edition, out pageIndex);
            zoom = 1;
            Array.Clear(pages, 0, pages.Length);
            Array.Clear(points, 0, points.Length);
            pageImage.texture = null;
            pointImage.texture = null;
            stalledSeconds = 0;
            readerTitle.text = "VSR-07  /  " + edition.Code + "  " + edition.Title;
            deskHintText.text = "整備資料 / " + edition.Code + "  ·  開く";
            DeskProp.Configure(RepairBenchPropKind.Manual, "整備資料 / " + edition.Code);
            printMaterial.SetTexture("_BaseMap", Resources.Load<Texture2D>(Resource + "DeskPrint"));
        }

        void FollowDeskOrder()
        {
            var session = clinic.Station?.Session;
            var order = clinic.State?.phase == TwoNightPhase.Night1Counter ? session?.CurrentCase : null;
            if (order != null && clinic.HasPendingCase && clinic.State.ActiveTrade != null && !session.IsLastCase)
                order = session.Shift.cases[session.CaseIndex + 1];
            if (deskOrderChecked && order == paperCase) return;
            deskOrderChecked = true;
            paperCase = order;
            var flow = order != null && order.itemPrefab != null ? order.itemPrefab.GetComponent<RepairPropFlow>() : null;
            DeskProp.gameObject.SetActive(flow != null && flow.Definition != null);
            if (DeskProp.gameObject.activeSelf) SelectEdition(flow.Definition.kind);
            else { Close(); SetPin(-1); HideWalkingHint(); }
        }

        public bool OpenAtBench(RepairPropStationBridge bridge)
        {
            if (!isActiveAndEnabled || !CanUseAtBench(bridge) || bridge.gameObject.scene != gameObject.scene) return false;
            SelectEdition(bridge.Flow.Definition.kind);
            benchOwner = bridge;
            Show(false);
            return true;
        }

        public static bool CanUseAtBench(RepairPropStationBridge bridge)
        {
            // ItemInspector keeps a captured right-button drag after it crosses UI.
            // Open only after that drag (or a middle-button pan) ends.
            return bridge != null && bridge.CanInteract && !RepairInput.RightHeld && !RepairInput.MiddleHeld &&
                (bridge.Gesture == null || !bridge.Gesture.Busy) &&
                (bridge.ContextPanel == null || !bridge.ContextPanel.AppearanceOpen) && !BlockingMenu();
        }

        void Update()
        {
            if (clinic == null || !clinic.Initialized) return;
            if (clinic.RoomWalking) FollowDeskOrder();
            if ((benchOwner != null && !benchOwner.WorkspaceVisible) || (benchOwner == null && !walkingOpen && ReaderOpen))
            {
                benchOwner = null;
                Close();
                SetPin(-1);
            }
            if (pinned >= 0 && benchOwner == null) SetPin(-1);
            if (ReaderOpen)
            {
                if (walkingOpen && !clinic.RoomWalking || BlockingMenu() || EscapeRouter.Pressed(EscapeRouter.Layer.Panel))
                    Close();
                HideWalkingHint();
                return;
            }

            var walker = clinic.Robot?.Flow?.Rig?.Walker;
            bool canAim = clinic.CanAimAtWorkSurface && clinic.RoomCamera != null && walker != null &&
                !walker.ClickConsumedThisFrame && !BlockingMenu();
            if (!canAim)
            {
                HideWalkingHint();
                return;
            }
            var centre = new Vector2(Screen.width * .5f, Screen.height * .5f);
            bool hitPaper = Physics.Raycast(clinic.RoomCamera.ScreenPointToRay(centre), out var hit, clinic.WalkingReach,
                ~0, QueryTriggerInteraction.Ignore) && hit.transform.GetComponentInParent<RepairBenchProp>() == DeskProp;
            if (hitPaper)
            {
                EnsureUi();
                walkingHint.gameObject.SetActive(true);
                if (RepairInput.LeftPressed) Show(true);
            }
            else HideWalkingHint();
        }

        void LateUpdate()
        {
            if (root == null) return;
            if (ReaderOpen && root.rect.size != lastSize) LayoutPage(false);
            if (pin != null)
                pin.gameObject.SetActive(pinned >= 0 && !ReaderOpen && benchOwner != null &&
                    benchOwner.CanInteract && !BlockingMenu() &&
                    (benchOwner.ContextPanel == null || !benchOwner.ContextPanel.AppearanceOpen));
        }

        static bool BlockingMenu() => RepairPropLauncher.Current != null && RepairPropLauncher.Current.MenuOpen ||
            ClinicCallRuntime.Current != null && ClinicCallRuntime.Current.Active;

        void HideWalkingHint()
        {
            if (walkingHint != null && walkingHint.gameObject.activeSelf) walkingHint.gameObject.SetActive(false);
        }

        void Show(bool walking)
        {
            EnsureUi();
            walkingOpen = walking;
            if (walking)
            {
                cursorOwner = clinic.Robot.Flow.Rig.Walker;
                cursorRequest = () => ReaderOpen && walkingOpen;
                cursorOwner.CursorRequests.Add(cursorRequest);
            }
            HideWalkingHint();
            canvas.sortingOrder = 89;
            backdrop.SetActive(true);
            ShowPage(pageIndex, false);
        }

        void Close()
        {
            if (backdrop != null) backdrop.SetActive(false);
            if (canvas != null) canvas.sortingOrder = 57;
            if (cursorOwner != null && cursorRequest != null) cursorOwner.CursorRequests.Remove(cursorRequest);
            cursorOwner = null;
            cursorRequest = null;
            walkingOpen = false;
        }

        void OnDisable()
        {
            Close();
            benchOwner = null;
            SetPin(-1);
            if (pin != null) pin.gameObject.SetActive(false);
            HideWalkingHint();
            if (trackedFlow != null) trackedFlow.Changed -= CheckProgress;
            trackedFlow = null;
            trackedBench = null;
            stalledSeconds = 0;
        }

        void OnDestroy()
        {
            if (trackedFlow != null) trackedFlow.Changed -= CheckProgress;
            Close();
            if (boardMaterial != null) Destroy(boardMaterial);
            if (clipMaterial != null) Destroy(clipMaterial);
            if (printMaterial != null) Destroy(printMaterial);
        }

        void EnsureUi()
        {
            if (root != null) return;
            font = RepairPropCyberStyle.SignKana ?? RepairPropCyberStyle.UiFont ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            root = new GameObject("RX_ManualCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)).GetComponent<RectTransform>();
            root.SetParent(transform, false);
            canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 57;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.matchWidthOrHeight = .5f;

            walkingHint = Box("RX_DeskHint", root);
            ToolAnchor(walkingHint, new Vector2(.5f, .5f), new Vector2(-104, -62), new Vector2(208, 29));
            Paint(walkingHint, false);
            deskHintText = Label(walkingHint, "整備資料 / " + edition.Code + "  ·  開く", 14);
            walkingHint.gameObject.SetActive(false);

            pin = Box("RX_PinnedPoint", root);
            ToolAnchor(pin, new Vector2(0, 1), new Vector2(14, -131), new Vector2(176, 250));
            Paint(pin, false);
            pinTitle = Label(Strip(pin, "Caption", 0, .83f, 0, 24, 6), "", 12);
            ButtonAt(pin, "RX_Unpin", "×", .83f, 1, 0, 24, () => SetPin(-1));
            var photo = Strip(pin, "Image", 0, 1, 24, 220, 6);
            pointImage = photo.gameObject.AddComponent<RawImage>();
            pointImage.raycastTarget = false;
            pin.gameObject.SetActive(false);

            var cover = Box("RX_ManualShield", root);
            cover.anchorMin = Vector2.zero; cover.anchorMax = Vector2.one;
            cover.offsetMin = cover.offsetMax = Vector2.zero;
            cover.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, .20f);
            backdrop = cover.gameObject;

            reader = Box("RX_ManualReader", cover);
            Paint(reader, true);
            readerTitle = Label(Strip(reader, "Title", 0, .86f, 0, 32, 10), "VSR-07  /  " + edition.Code + "  " + edition.Title, 16);
            ButtonAt(reader, "RX_Close", "閉じる", .86f, 1, 0, 32, Close);
            for (int i = 0; i < tabs.Length; i++)
            {
                var index = i;
                tabs[i] = ButtonAt(reader, "RX_Page" + (i+1), TabNames[i], i/3f, (i+1)/3f, 34, 27, () => ShowPage(index, true));
            }

            pointRow = Strip(reader, "RX_PointPicker", 0, 1, 64, 28, 3);
            for (int i = 0; i < pointButtons.Length; i++)
            {
                var index = i;
                pointButtons[i] = ButtonAt(pointRow, "RX_PinP" + (i+1), "P" + (i+1) + " を固定", i/3f, (i+1)/3f, 0, 27,
                    () => SetPin(pinned == index ? -1 : index));
            }

            marginNote = Label(Strip(reader, "RX_ManualMarginNote", 0, 1, 64, 46, 9), "", 15);
            marginNote.font = RepairPropCyberStyle.UiFont ?? font;
            marginNote.alignment = TextAnchor.MiddleLeft;
            marginNote.horizontalOverflow = HorizontalWrapMode.Wrap;
            viewport = Box("RX_PageViewport", reader);
            viewport.gameObject.AddComponent<Image>().color = new Color(.038f, .052f, .065f);
            viewport.gameObject.AddComponent<RectMask2D>();
            var document = viewport.gameObject.AddComponent<ReceiverManualScroll>();
            document.Zoom = StepZoom;
            scroll = document;
            scroll.viewport = viewport;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.inertia = false;
            var image = Box("RX_PageImage", viewport);
            image.anchorMin = image.anchorMax = new Vector2(.5f, 1);
            image.pivot = new Vector2(.5f, 1);
            scroll.content = image;
            pageImage = image.gameObject.AddComponent<RawImage>();
            pageImage.raycastTarget = false;

            var bottom = Box("RX_ReaderControls", reader);
            bottom.anchorMin = new Vector2(0, 0); bottom.anchorMax = new Vector2(1, 0);
            bottom.offsetMin = new Vector2(3, 4); bottom.offsetMax = new Vector2(-3, 34);
            previous = ButtonAt(bottom, "RX_Previous", "前へ", 0, .15f, 0, 30, () => ShowPage(pageIndex - 1, true));
            counter = Label(Strip(bottom, "PageCounter", .15f, .29f, 0, 30, 2), "", 12);
            next = ButtonAt(bottom, "RX_Next", "次へ", .29f, .44f, 0, 30, () => ShowPage(pageIndex + 1, true));
            zoomOut = ButtonAt(bottom, "RX_ZoomOut", "−", .53f, .64f, 0, 30, () => StepZoom(-.5f));
            zoomText = Label(Strip(bottom, "ZoomReadout", .64f, .83f, 0, 30, 2), "", 13);
            zoomIn = ButtonAt(bottom, "RX_ZoomIn", "＋", .83f, .98f, 0, 30, () => StepZoom(.5f));

            backdrop.SetActive(false);
        }

        void ShowPage(int index, bool reset)
        {
            pageIndex = Mathf.Clamp(index, 0, pages.Length - 1);
            if (pages[pageIndex] == null) pages[pageIndex] = Resources.Load<Texture2D>(Resource + "Page" + (pageIndex+1));
            pageImage.texture = pages[pageIndex];
            if (reset) zoom = 1;
            bool showPoints = pageIndex == 1 && benchOwner != null && !walkingOpen;
            pointRow.gameObject.SetActive(showPoints);
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = new Vector2(6, 38);
            bool showNote = HasBenchNote(benchOwner) && !walkingOpen;
            var noteRow = (RectTransform)marginNote.transform.parent;
            noteRow.gameObject.SetActive(showNote);
            float pageTop = showPoints ? 96 : 65;
            if (showNote)
            {
                marginNote.text = "义眼批注　" + BenchNote(benchOwner.Flow);
                noteRow.offsetMax = new Vector2(-9, -pageTop);
                noteRow.offsetMin = new Vector2(9, -pageTop - 46);
                pageTop += 46;
            }
            viewport.offsetMax = new Vector2(-6, -pageTop);
            for (int i = 0; i < tabs.Length; i++) tabs[i].interactable = i != pageIndex;
            counter.text = $"{pageIndex + 1:00} / {pages.Length:00}";
            previous.interactable = pageIndex > 0;
            next.interactable = pageIndex + 1 < pages.Length;
            UpdatePointButtons();
            LayoutPage(false);
        }

        void StepZoom(float delta)
        {
            float nextZoom = Mathf.Clamp(zoom + delta, 1, 4);
            if (nextZoom == zoom) return;
            bool preservePosition = zoom > 1 && nextZoom > 1;
            zoom = nextZoom;
            LayoutPage(preservePosition);
        }

        void LayoutPage(bool preservePosition)
        {
            var texture = pageImage.texture;
            if (texture == null) return;
            lastSize = root.rect.size;
            if (lastSize.x <= 0 || lastSize.y <= 0) return;
            var pos = preservePosition && scroll.content.rect.width > 0 ? scroll.normalizedPosition : new Vector2(.5f, 1);
            float top = 108f;
            ToolAnchor(reader, new Vector2(0, 1), new Vector2(14, -top),
                new Vector2(Mathf.Min(530, lastSize.x - 28), Mathf.Max(266, lastSize.y - top - 18)));
            Canvas.ForceUpdateCanvases();
            float scale = Mathf.Min(viewport.rect.width / texture.width, viewport.rect.height / texture.height);
            scroll.content.sizeDelta = new Vector2(texture.width, texture.height) * scale * zoom;
            scroll.content.anchoredPosition = Vector2.zero;
            Canvas.ForceUpdateCanvases();
            scroll.normalizedPosition = new Vector2(Mathf.Clamp01(pos.x), Mathf.Clamp01(pos.y));
            pageImage.SetAllDirty();
            zoomText.text = $"{Mathf.RoundToInt(zoom*100)}%";
            zoomOut.interactable = zoom > 1;
            zoomIn.interactable = zoom < 4;
        }

        void SetPin(int index)
        {
            pinned = index;
            if (pinned >= 0)
            {
                if (points[pinned] == null) points[pinned] = Resources.Load<Texture2D>(Resource + "Point" + (pinned + 1));
                pointImage.texture = points[pinned];
                pinTitle.text = "P" + (pinned + 1) + "  " + edition.Points[pinned];
                Close(); // Switch back to live tool use, with only the reference card on screen.
            }
            if (pointButtons[0] != null) UpdatePointButtons();
        }

        void UpdatePointButtons()
        {
            for (int i = 0; i < pointButtons.Length; i++)
                pointButtons[i].GetComponentInChildren<Text>().text = "P" + (i + 1) + (i == pinned ? "  固定解除" : " を固定");
        }

        static RectTransform Box(string name, Transform parent)
        {
            var box = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            box.SetParent(parent, false);
            return box;
        }

        static void ToolAnchor(RectTransform box, Vector2 anchor, Vector2 position, Vector2 size)
        {
            box.anchorMin = box.anchorMax = anchor;
            box.pivot = new Vector2(0, 1);
            box.anchoredPosition = position;
            box.sizeDelta = size;
        }

        static RectTransform Strip(RectTransform parent, string name, float left, float right, float top, float height, float margin)
        {
            var slot = Box(name, parent);
            slot.anchorMin = new Vector2(left, 1); slot.anchorMax = new Vector2(right, 1);
            slot.offsetMin = new Vector2(margin, -top-height); slot.offsetMax = new Vector2(-margin, -top);
            return slot;
        }

        static Image Paint(RectTransform box, bool acceptsPointer)
        {
            var image = box.gameObject.AddComponent<Image>();
            RepairPropCyberStyle.Framed(image, Surface, Accent);
            image.raycastTarget = acceptsPointer;
            return image;
        }

        Text Label(RectTransform parent, string text, int size)
        {
            var label = RepairPropCyberStyle.Caption(parent, text, font, size, Accent, TextAnchor.MiddleCenter);
            label.rectTransform.anchorMin = Vector2.zero; label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
            label.raycastTarget = false;
            return label;
        }

        Button ButtonAt(RectTransform parent, string name, string text, float left, float right, float top, float height, Action action)
        {
            var slot = Strip(parent, name, left, right, top, height, 2);
            var image = Paint(slot, true);
            var button = slot.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() => action());
            Label(slot, text, 14);
            return button;
        }

        public static Button CreateVisorButton(RectTransform parent, RepairPropStationBridge owner)
        {
            var manual = RepairBenchV2Runtime.Current != null ? RepairBenchV2Runtime.Current.Manual : null;
            if (manual == null || owner == null || owner.Flow?.Definition == null || manual.gameObject.scene != owner.gameObject.scene) return null;
            manual.font = RepairPropCyberStyle.SignKana ?? RepairPropCyberStyle.UiFont ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var button = manual.ButtonAt(parent, "RX_VisorManual", "整備資料 / " + ServiceManualEdition.For(owner.Flow.Definition.kind).Code, 0, 0, 90, 28,
                () => manual.OpenAtBench(owner));
            button.GetComponent<RectTransform>().offsetMin = new Vector2(14, -118);
            button.GetComponent<RectTransform>().offsetMax = new Vector2(171, -90);
            return button;
        }
    }

    sealed class ReceiverManualScroll : ScrollRect
    {
        public Action<float> Zoom;

        public override void OnScroll(PointerEventData data)
        {
            if (data.scrollDelta.y != 0) Zoom?.Invoke(Mathf.Sign(data.scrollDelta.y) * .5f);
        }
    }
}
