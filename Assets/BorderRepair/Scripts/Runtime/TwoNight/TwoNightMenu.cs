using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BorderRepair.TwoNight
{
    /// <summary>
    /// 两晚切片主菜单：开始新游戏 / 继续 / 重新开始（确认后只删本切片存档）/ 退出。
    /// 没有有效存档时“继续”不可用，并写明原因（没有存档、损坏、版本不符）。
    /// 命令行（Player）：
    /// - -twoNightSaveDir &lt;目录&gt;：存档放到指定目录（自检用，不碰玩家的真存档）；
    /// - -twoNightCore：直接打开七号鼠标维修核心（回归测试入口，不是玩家正常入口）。
    /// </summary>
    public class TwoNightMenu : MonoBehaviour
    {
        public const string CoreScene = "TwoNightSlice";

        [SerializeField] TwoNightEconomy economy;
        [SerializeField] Font font;
        [SerializeField] bool unifiedClinic;

        public Button NewButton { get; private set; }
        public Button ContinueButton { get; private set; }
        public Button RestartButton { get; private set; }
        public Button ConfirmYes { get; private set; }
        public Button ConfirmNo { get; private set; }
        public Text StatusText => status;
        public SaveLoadResult LastRead { get; private set; }

        // Optional clinic variants can load their own scene set directly from either menu.
        public static Func<bool, bool> LoadClinicVariant;
        public Button ReturnButton { get; private set; }

        public void OfferReturn(UnityEngine.Events.UnityAction resume)
        {
            if (ReturnButton == null)
                ReturnButton = TwoNightUi.Button(NewButton.transform.parent, "ReturnToOrder", "返回当前工单",
                    font, new Vector2(40, -434), new Vector2(300, 42), resume, true);
            var note = NewButton.transform.parent.Find("Note") as RectTransform;
            if (note != null) note.anchoredPosition = new Vector2(370, -442);
            if (note != null) note.sizeDelta = new Vector2(360, 68);
        }

        UnityEngine.Events.UnityAction startBerth;

        public void OfferBerthClinic(UnityEngine.Events.UnityAction enter)
        {
            startBerth = enter;
            NewButton.transform.parent.Find("Title").GetComponent<Text>().text = "港口修理店";
            NewButton.transform.parent.Find("Sub").GetComponent<Text>().text = "泊位 04 · 地下维修诊所";
            TwoNightUi.Button(NewButton.transform.parent, "EnterBerthClinic", "进入 B1 诊所（第一晚）",
                font, new Vector2(40, -434), new Vector2(300, 42), () =>
                {
                    TwoNightRun.NewGame(economy, true);
                    enter();
                }, true);
            var note = NewButton.transform.parent.Find("Note") as RectTransform;
            if (note != null) note.anchoredPosition = new Vector2(370, -442);
            if (note != null) note.sizeDelta = new Vector2(360, 68);
        }

        Text status;
        GameObject confirm;

        public void Configure(TwoNightEconomy e, Font f) { economy = e; font = f; }
        public void ConfigureUnified() => unifiedClinic = true;

        public static void ApplyCommandLine()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-twoNightSaveDir");
            if (string.IsNullOrEmpty(TwoNightSave.OverrideDirectory) && i >= 0 && i + 1 < args.Length) TwoNightSave.OverrideDirectory = args[i + 1];
        }

        void Awake()
        {
            ApplyCommandLine();
            TwoNightPlayerCheck.StartIfRequested();
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-twoNightCore") >= 0 && !Application.isEditor) { SceneManager.LoadScene(CoreScene); return; }
            Build();
        }

        void Start() { if (ContinueButton != null) Refresh(); }

        public void Refresh()
        {
            LastRead = TwoNightSave.Read();
            bool ok = LastRead.status == SaveStatus.Ok;
            ContinueButton.interactable = ok;
            switch (LastRead.status)
            {
                case SaveStatus.None: status.text = "没有存档。从第一晚开始。"; break;
                case SaveStatus.Ok:
                    var s = LastRead.state;
                    if (s.phase == TwoNightPhase.Night2Ended || s.phase == TwoNightPhase.Night3Ended)
                    {
                        string heading = s.phase == TwoNightPhase.Night2Ended ? "第二晚已打烊，继续第三晚。" : "第三晚已结账，查看账本。";
                        status.text = heading + "\n" + LocalTime(s.savedAtUtc) + "　" + TwoNightUi.Money(s.Cash);
                        break;
                    }
                    status.text = $"存档：第一晚已结束（{LocalTime(s.savedAtUtc)}）。现金 {TwoNightUi.Money(s.Cash)}，七号内部工单 {s.unit07WorkOrderId} 待修。";
                    break;
                default:
                    status.text = $"<color=#F2B95A>存档不能用：{LastRead.message}</color>\n可以“重新开始”（只删除这个切片的存档）。";
                    break;
            }
        }

        static string LocalTime(string utc) => DateTime.TryParse(utc, null, System.Globalization.DateTimeStyles.RoundtripKind, out var t) ? t.ToLocalTime().ToString("MM-dd HH:mm") : "";

        public void NewGame()
        {
            if (startBerth != null) { TwoNightRun.NewGame(economy, true); startBerth(); return; }
            TwoNightRun.NewGame(economy, unifiedClinic);
            if (unifiedClinic && LoadClinicVariant?.Invoke(false) == true) return;
            SceneManager.LoadScene(unifiedClinic ? TwoNightScenes.Clinic : TwoNightScenes.Counter);
        }

        public void Continue()
        {
            var r = TwoNightSave.Read();
            LastRead = r;
            if (r.status != SaveStatus.Ok) { Refresh(); return; }
            // A legacy checkpoint can resume in the shared room after its completed delivery.
            if (unifiedClinic) { r.state.unifiedClinic = true; r.state.communicatorTrade = ClinicTradeState.Delivered; }
            var state = r.state;
            bool ready = state.phase switch
            {
                TwoNightPhase.Night1Ended => TwoNightRun.BeginNight2(state),
                TwoNightPhase.Night2Ended => TwoNightRun.BeginNight3(state),
                TwoNightPhase.Night3Ended => state.threeNightStory,
                _ => false
            };
            if (!ready) { status.text = "存档阶段不对，不能继续。"; return; }
            TwoNightRun.Set(state);
            if (r.state.unifiedClinic && LoadClinicVariant?.Invoke(true) == true) return;
            SceneManager.LoadScene(unifiedClinic || r.state.unifiedClinic ? TwoNightScenes.Clinic : TwoNightScenes.Robot);
        }

        public void AskRestart() => confirm.SetActive(true);

        public void ConfirmRestart()
        {
            confirm.SetActive(false);
            TwoNightSave.Delete();
            NewGame();
        }

        void AddLanguageButtons(Transform panel)
        {
            string[] labels = { "中文", "日本語", "English" };
            var buttons = new Button[labels.Length];
            for (int i = 0; i < labels.Length; i++)
            {
                var language = (GameLanguage)i;
                buttons[i] = TwoNightUi.Button(panel, "Language" + language, labels[i], font,
                    new Vector2(40 + 116 * i, -130), new Vector2(108, 32), () =>
                    {
                        GameLocalization.Select(language);
                        for (int n = 0; n < buttons.Length; n++)
                            buttons[n].interactable = (GameLanguage)n != GameLocalization.Language;
                    });
                buttons[i].interactable = language != GameLocalization.Language;
            }
        }

        void Build()
        {
            var root = new GameObject("TwoNightMenuUI");
            root.transform.SetParent(transform, false);
            TwoNightUi.Canvas(root, 10);
            var p = TwoNightUi.Panel(root.transform, "Menu", new Vector2(0.5f, 0.5f), new Vector2(-380, 260), new Vector2(760, 520));
            TwoNightUi.Label(p, "Title", "港口修理店 · 两晚切片", font, 34, new Vector2(40, -36), new Vector2(680, 50), TwoNightUi.TextMain, TextAnchor.UpperLeft, FontStyle.Bold);
            TwoNightUi.Label(p, "Sub", "第一晚：收藏家的通讯器、账本、七号打烊后的异常。第二晚：开始检查七号。", font, 17, new Vector2(40, -92), new Vector2(680, 50), TwoNightUi.TextDim);
            AddLanguageButtons(p);
            NewButton = TwoNightUi.Button(p, "New", "开始新游戏", font, new Vector2(40, -170), new Vector2(300, 52), NewGame, true);
            ContinueButton = TwoNightUi.Button(p, "Continue", "继续", font, new Vector2(40, -236), new Vector2(300, 52), Continue);
            RestartButton = TwoNightUi.Button(p, "Restart", "重新开始（删除存档）", font, new Vector2(40, -302), new Vector2(300, 52), AskRestart);
            TwoNightUi.Button(p, "Quit", "退出", font, new Vector2(40, -368), new Vector2(300, 52), Application.Quit);
            status = TwoNightUi.Label(p, "Status", "", font, 17, new Vector2(370, -170), new Vector2(360, 250), TwoNightUi.TextMain);
            TwoNightUi.Label(p, "Note", "存档位置：" + TwoNightSave.FilePath, font, 13, new Vector2(40, -450), new Vector2(680, 50), TwoNightUi.TextDim);

            confirm = TwoNightUi.Panel(root.transform, "Confirm", new Vector2(0.5f, 0.5f), new Vector2(-300, 120), new Vector2(600, 240)).gameObject;
            TwoNightUi.Label(confirm.transform, "Q", "重新开始会删除这个切片的存档（只删 checkpoint.json，不动其它文件），从第一晚开始。确定吗？", font, 19, new Vector2(30, -30), new Vector2(540, 110), TwoNightUi.TextMain);
            ConfirmYes = TwoNightUi.Button(confirm.transform, "Yes", "确定重新开始", font, new Vector2(30, -170), new Vector2(240, 46), ConfirmRestart, true);
            ConfirmNo = TwoNightUi.Button(confirm.transform, "No", "取消", font, new Vector2(330, -170), new Vector2(240, 46), () => confirm.SetActive(false));
            confirm.SetActive(false);
        }
    }
}
