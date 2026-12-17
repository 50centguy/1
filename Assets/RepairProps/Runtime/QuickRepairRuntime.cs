using System;
using System.Collections.Generic;
using BorderRepair.TwoNight;
using BorderRepair.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BorderRepair.RepairProps
{
    /// <summary>
    /// One button for players who do not know what to do next: each press does the next step of the repair (or, in the
    /// surgery close-up, of the operation), with its motion played by itself; a press while it plays finishes it. It is in
    /// every build. Nothing is written behind the flow's back: the step is the one the guide names, it goes through the
    /// entry points the player's own click reaches, and they still decide. A missing part is bought with the shop's cash.
    /// </summary>
    [AddComponentMenu("")]
    public sealed class QuickRepairRuntime : MonoBehaviour
    {
        const float Height = 46, Wide = 190, Narrow = 136, IdleSeconds = 12f;

        public static QuickRepairRuntime Current { get; private set; }

        UnifiedClinicDirector clinic;
        RepairPropEconomyController economy;
        ClinicCleaningController cleaning;
        Canvas canvas;
        RectTransform area, box, note;
        Button button;
        Text title, step, noteText;
        Image bracket;
        Font font;
        RepairPropStationBridge bridge;
        GameObject bridgeItem;
        float nextLook, noteUntil, stillSince;
        string done;
        bool introduced;
        readonly Vector3[] corners = new Vector3[4];

        public Button StepButton => button;
        public bool Showing => canvas != null && canvas.enabled;
        /// <summary>What the next press does, as the button says it.</summary>
        public string StepText => step != null ? step.text : "";

        static string Say(string zh, string ja, string en) =>
            GameLocalization.Language == GameLanguage.Japanese ? ja : GameLocalization.Language == GameLanguage.English ? en : zh;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetHooks() { SceneManager.sceneLoaded -= OnSceneLoaded; Current = null; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install() => SceneManager.sceneLoaded += OnSceneLoaded;

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!RepairBenchV2Runtime.IsClinicScene(scene.path) || UnityEngine.XR.XRSettings.isDeviceActive) return;
            var host = new GameObject("QuickRepair (runtime only)");
            SceneManager.MoveGameObjectToScene(host, scene);
            host.AddComponent<QuickRepairRuntime>();
        }

        void Awake()
        {
            Current = this;
            font = RepairPropCyberStyle.UiFontOr(UIFontProvider.GetCjkFont(Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")));
            BuildUi();
        }

        void OnDestroy() { if (Current == this) Current = null; }

        // ------------------------------------------------------------------------------------------------ where
        bool Surgery
        {
            get { var closeup = SurgeryCloseupRuntime.Current; return closeup != null && closeup.HasControl && closeup.ShowsInterface; }
        }

        // The item on the bench, while the bench is the player's.
        RepairPropStationBridge Bench()
        {
            if (clinic == null) clinic = FindFirstObjectByType<UnifiedClinicDirector>();
            if (clinic == null || !clinic.Initialized || !clinic.ConsoleOpen || clinic.Counter != null && clinic.Counter.DialogueVisible) return null;
            var item = clinic.Station != null && clinic.Station.Inspector != null ? clinic.Station.Inspector.CurrentItem : null;
            if (item != bridgeItem || bridge == null)
            {
                bridgeItem = item;
                bridge = item != null ? item.GetComponentInChildren<RepairPropStationBridge>(true) : null;
            }
            if (bridge == null || !bridge.WorkspaceVisible) return null;
            // The shop, the booth and the manual have the bench to themselves; a running motion and the wash do not hide it.
            bool motion = bridge.Gesture != null && bridge.Gesture.Busy;
            return bridge.CanInteract || motion || Washing || clinic.Station.InputLocked && !clinic.Station.BenchInputOccupied ? bridge : null;
        }

        bool Washing
        {
            get
            {
                if (cleaning == null) cleaning = FindFirstObjectByType<ClinicCleaningController>();
                return cleaning != null && cleaning.Cleaning;
            }
        }

        void LateUpdate()
        {
            bool surgery = Surgery;
            var bench = surgery || ClinicStartScreenRuntime.Blocking ? null : Bench();
            bool show = surgery || bench != null;
            if (canvas.enabled != show)
            {
                canvas.enabled = show;
                stillSince = Time.unscaledTime;
                nextLook = 0;
                if (!show) noteUntil = 0;
                else if (!introduced)
                {
                    introduced = true;
                    Tell(Say("不会修？点这里，一次做一步。", "困ったらここ。押すたびに1手進みます。", "Stuck? Press here. Each press does one step."), 9f);
                }
            }
            if (!show) return;
            Place(bench);
            if (Time.unscaledTime >= nextLook)
            {
                nextLook = Time.unscaledTime + .15f;
                title.text = Say("快速维修 ▶", "クイック修理 ▶", "QUICK REPAIR ▶");
                step.text = surgery ? OperationStep() : BenchStep(bench);
                string now = surgery ? step.text : bench.Flow.History.Count.ToString();
                if (now != done) { done = now; stillSince = Time.unscaledTime; }
            }
            // Nothing done for a while: it points itself out.
            float pulse = .5f + .5f * Mathf.Sin(Time.unscaledTime * 4.5f);
            bool idle = Time.unscaledTime - stillSince > IdleSeconds;
            bracket.color = new Color(1f, .78f, .25f, idle || Time.unscaledTime < noteUntil ? .45f + .5f * pulse : 0);
            bracket.rectTransform.offsetMin = Vector2.one * (-5 - 3 * pulse);
            bracket.rectTransform.offsetMax = Vector2.one * (5 + 3 * pulse);
            bool telling = Time.unscaledTime < noteUntil;
            if (note.gameObject.activeSelf != telling) note.gameObject.SetActive(telling);
        }

        // At the bench: right of the phase rail and the step header, left of the column. In the close-up: left of its column.
        void Place(RepairPropStationBridge bench)
        {
            float column = Mathf.Clamp(area.rect.width * .28f, 316, 360) + 16, right = area.rect.width - column - 10, left = 0;
            if (bench != null)
            {
                right = area.rect.width - 130;   // clear of the corner's own tab
                var panel = bench.ContextPanel != null ? bench.ContextPanel.PanelRectTransform : null;
                if (panel != null && panel.gameObject.activeInHierarchy)
                {
                    panel.GetWorldCorners(corners);
                    right = Mathf.Min(right, corners[0].x / canvas.scaleFactor - 10);
                }
                if (bench.ArOverlay != null && bench.ArOverlay.HeaderRect.width > 1) left = bench.ArOverlay.HeaderRect.xMax + 12;
                var rail = bench.ContextPanel != null ? bench.ContextPanel.StageRail : null;
                if (rail != null && rail.gameObject.activeInHierarchy)
                {
                    rail.GetWorldCorners(corners);
                    left = Mathf.Max(left, corners[2].x / canvas.scaleFactor + 12);
                }
            }
            float width = left > 0 ? Mathf.Clamp(right - left, Narrow, Wide) : Wide;
            float x = left > 0 ? Mathf.Min(left, right - width) : right - width;
            box.sizeDelta = new Vector2(width, Height);
            box.anchoredPosition = new Vector2(x, -12);
            float noteWidth = Mathf.Min(260, noteText.preferredWidth + 24);
            note.sizeDelta = new Vector2(noteWidth, noteText.preferredHeight + 12);
            note.anchoredPosition = new Vector2(Mathf.Max(8, x + width - noteWidth), -12 - Height - 10);
        }

        // ------------------------------------------------------------------------------------------------ what
        string BenchStep(RepairPropStationBridge bench)
        {
            if (Washing) return cleaning.AllClean ? Say("放下清洁工具", "清掃道具を置く", "Put the cleaning tools away") : Say("洗干净", "きれいにする", "Clean it");
            if (bench.Gesture != null && bench.Gesture.Busy) return Say("直接做完这个动作", "この動作を終わらせる", "Finish this motion");
            var next = RepairPropWorkflowStatus.NextCommand(bench.Flow);
            if (next != null) return GameLocalization.Display(next.label);
            if (bench.NeedsPurchase) return Say("买一块配件", "部品を1つ買う", "Buy the part");
            return Say("看看还差什么", "足りないものを見る", "See what is missing");
        }

        string OperationStep()
        {
            var op = SurgeryProcedureRuntime.Current;
            if (op == null) return "";
            if (op.Complete) return Say("手术完成，离开", "手術完了・離れる", "Finished: leave the table");
            if (op.Running) return Say("直接做完这个动作", "この動作を終わらせる", "Finish this motion");
            var next = op.Next();
            return next != null ? GameLocalization.Display(next.label) : Say("看看还差什么", "足りないものを見る", "See what is missing");
        }

        /// <summary>Does the next step. Also what the button does.</summary>
        public void Step()
        {
            nextLook = 0;
            noteUntil = 0;
            stillSince = Time.unscaledTime;
            if (Surgery) { Operate(); return; }
            var bench = Bench();
            if (bench != null) Repair(bench);
        }

        void Operate()
        {
            var closeup = SurgeryCloseupRuntime.Current;
            var op = SurgeryProcedureRuntime.Current;
            if (op == null) return;
            if (op.Complete) { closeup.Leave(); return; }
            if (op.Running) { op.FastForward(); return; }
            var next = op.Next();
            if (next == null) { Tell(GameLocalization.Display(op.NextStepText)); return; }
            if (!closeup.RunFromPanel(next.id)) Tell(GameLocalization.Display(op.LastMessage));
        }

        void Repair(RepairPropStationBridge bench)
        {
            if (Washing)
            {
                if (cleaning.AllClean) { cleaning.SetCleaning(false); return; }
                foreach (var surface in cleaning.Surfaces) if (surface != null) surface.CleanAll();
                return;
            }
            var gesture = bench.Gesture;
            if (gesture != null && gesture.Busy)
            {
                // A run of screws hands itself on from one to the next: to its end.
                for (int guard = 0; gesture.Busy && guard < 40; guard++) if (!gesture.CompleteNow()) break;
                return;
            }
            if (!bench.CanInteract) { Tell(Say("等这个动作结束。", "動作が終わるまで待ってください。", "Wait for the motion to end.")); return; }
            var next = RepairPropWorkflowStatus.NextCommand(bench.Flow);
            if (next != null) Do(bench, next);
            else if (bench.NeedsPurchase) Buy(bench);
            else Tell(GameLocalization.Display(RepairPropWorkflowStatus.NextStep(bench.Flow)));
        }

        void Do(RepairPropStationBridge bench, PropCommand command)
        {
            var station = bench.Station;
            string root = bench.Flow.Definition.rootObjectName;
            var feel = RepairPropFeel.For(command);
            var held = station.ActiveTool;
            bool Run(PropCommand c) => c.target == root ? bench.ExecuteWholeItemFromPanel(c.id) : bench.SelectTarget(c.target) && bench.ExecuteFromPanel(c.id);
            void After()
            {
                if (RepairPropStationBridge.ByHand(command)) station.SelectTool(held);   // the hand is as it was
            }
            bool ran;
            if (bench.Gesture == null || !RepairPropFeel.Enabled || feel == PropFeel.Tap)
            {
                ran = Run(command);
                if (ran) After();
            }
            else
            {
                station.SelectTool(command.tool);
                ran = bench.Gesture.RunAuto(new List<PropCommand> { command }, Run, () =>
                {
                    if (!bench.CanInteract) return;
                    After();
                    bench.SelectTarget(root);
                    // The screws of one cover come out (or go home) as one step.
                    if (feel != PropFeel.Unscrew && feel != PropFeel.Screw) return;
                    var next = RepairPropWorkflowStatus.NextCommand(bench.Flow);
                    if (next != null && next != command && RepairPropFeel.For(next) == feel) Do(bench, next);
                });
            }
            if (ran) return;
            bench.Flow.CanExecute(command.id, command.target, command.tool, out string why);
            Tell(string.IsNullOrEmpty(why) ? Say("维修台没有接受这一步，再点一次。", "作業台が受け付けませんでした。もう一度。", "The bench did not take that. Press again.") : GameLocalization.Display(why));
        }

        // One of the part the job is waiting for, paid from the shop's cash under the shop's own rules.
        void Buy(RepairPropStationBridge bench)
        {
            if (economy == null) economy = FindFirstObjectByType<RepairPropEconomyController>();
            string sku = bench.Flow.Definition != null ? RepairPropSupplyPolicy.SkuFor(bench.Flow.Definition.kind) : null;
            var product = sku != null ? ClinicSupplies.Find(sku) : null;
            if (economy == null || product == null || !economy.CanOpen)
            {
                Tell(GameLocalization.Display(RepairPropWorkflowStatus.NextStep(bench.Flow)));
                return;
            }
            int cash = economy.State.Cash;
            if (!ClinicSupplies.Purchase(economy.State, new Dictionary<string, int> { { sku, 1 } }, Guid.NewGuid().ToString("N"), out var why))
            {
                Tell(GameLocalization.Display(why));
                return;
            }
            economy.Clinic.RefreshEconomyStatus();
            string name = GameLocalization.Display(product.Name);
            int paid = cash - economy.State.Cash;
            Tell(Say("买了 1 块" + name + "，花了 " + paid + "。", name + "を1つ購入（" + paid + "）。", "Bought 1 " + name + " for " + paid + "."));
        }

        void Tell(string words, float seconds = 5f)
        {
            if (string.IsNullOrEmpty(words)) return;
            noteText.text = words;
            noteUntil = Time.unscaledTime + seconds;
        }

        // ------------------------------------------------------------------------------------------------ drawing
        void BuildUi()
        {
            var host = new GameObject("QuickRepairCanvas", typeof(RectTransform));
            host.transform.SetParent(transform, false);
            canvas = host.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 84;
            var scaler = host.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720); scaler.matchWidthOrHeight = .5f;
            host.AddComponent<GraphicRaycaster>();
            area = (RectTransform)host.transform;

            box = Rect("QuickRepair", area);
            box.anchorMin = box.anchorMax = box.pivot = new Vector2(0, 1);
            box.sizeDelta = new Vector2(Wide, Height);
            var fill = box.gameObject.AddComponent<Image>();
            RepairPropCyberStyle.Framed(fill, RepairPropCyberStyle.Amber, RepairPropCyberStyle.Hot);
            button = box.gameObject.AddComponent<Button>(); button.targetGraphic = fill;
            var tint = button.colors;
            tint.normalColor = tint.selectedColor = new Color(.88f, .88f, .88f); tint.highlightedColor = Color.white; tint.pressedColor = new Color(.7f, .7f, .7f);
            button.colors = tint;
            var keys = button.navigation; keys.mode = Navigation.Mode.None; button.navigation = keys;
            button.onClick.AddListener(Step);
            title = Words(box, 17, Color.black, TextAnchor.UpperCenter);
            Stretch(title.rectTransform, 6, 0, 6, 5);
            step = Words(box, 12, new Color(.16f, .08f, .01f), TextAnchor.LowerCenter);
            Stretch(step.rectTransform, 6, 5, 6, 26);
            step.resizeTextForBestFit = true; step.resizeTextMinSize = 8; step.resizeTextMaxSize = 12;
            step.verticalOverflow = VerticalWrapMode.Truncate;
            var ring = Rect("Bracket", box);
            Stretch(ring, -5, -5, -5, -5);
            bracket = ring.gameObject.AddComponent<Image>();
            bracket.sprite = RepairPropCyberStyle.Bracket; bracket.type = Image.Type.Sliced; bracket.raycastTarget = false;
            // The visor's labels keep clear of the windows they find by their handles.
            var clear = Rect("Keep clear", box).gameObject.AddComponent<HudWindowDrag>();
            clear.window = box; clear.key = "quick-repair";

            note = Rect("Note", area);
            note.anchorMin = note.anchorMax = note.pivot = new Vector2(0, 1);
            var back = note.gameObject.AddComponent<Image>(); back.raycastTarget = false;
            RepairPropCyberStyle.Framed(back, RepairPropCyberStyle.FieldDeep, RepairPropCyberStyle.Amber);
            noteText = Words(note, 13, RepairPropCyberStyle.Ink, TextAnchor.MiddleLeft);
            Stretch(noteText.rectTransform, 12, 6, 12, 6);
            note.sizeDelta = new Vector2(260, 30);
            note.gameObject.SetActive(false);
            canvas.enabled = false;
        }

        static RectTransform Rect(string name, Transform parent)
        {
            var r = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            r.SetParent(parent, false);
            return r;
        }

        // Plain Text: the words are already in the player's language.
        Text Words(Transform parent, int size, Color color, TextAnchor anchor)
        {
            var text = Rect("Words", parent).gameObject.AddComponent<Text>();
            text.font = font; text.fontSize = size; text.color = color; text.alignment = anchor; text.raycastTarget = false; text.supportRichText = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        static void Stretch(RectTransform r, float left, float bottom, float right, float top)
        {
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = new Vector2(left, bottom); r.offsetMax = new Vector2(-right, -top);
        }
    }
}
