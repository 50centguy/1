using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BorderRepair.TwoNight
{
    public partial class TwoNightCounterDirector
    {
        const int LinesPerPage = 5;
        Text thirdTitle;
        Button keep, format, previousPage, nextPage;
        string thirdSaveError;
        bool leaveAfterThirdSave;
        int page;

        internal static string Line(string zh, string ja, string en) => GameLocalization.Language switch
        {
            GameLanguage.Japanese => ja,
            GameLanguage.English => en,
            _ => zh
        };

        public static string CartridgeOffer(bool erase)
        {
            var name = erase ? Line("格式化属主区", "所有者記録を消去", "Format owner record") :
                Line("保留 K.MORITA", "K.MORITA を残す", "Keep K.MORITA");
            int fee = TwoNightRun.CartridgeQuote(erase);
            return name + "  ·  " + TwoNightUi.Money(fee) + " CR";
        }

        public static string CartridgeIntake => Line("从回收船上淘的。接口叫人撬坏了，先修好让我看看。",
            "回収船で見つけた。誰かが端子をこじ開けたらしい。まずは直してくれ。",
            "Found it on the salvage boat. Someone pried the port open. Get it reading again.");
        public static string CartridgeTerms => Line("保留原数据核心。完成只读复测后，交件时确认属主区处理方式。",
            "元のデータコアを残す。読み取り再試験の後、引き渡し時に所有者記録の扱いを決める。",
            "Keep the original data core. After the read-only retest, choose what to do with the owner record at handover.");

        void BuildThirdNightUi(RectTransform panel)
        {
            thirdTitle = panel.Find("Title").GetComponent<Text>();
            keep = TwoNightUi.Button(panel, "KeepOwner", "", font, new Vector2(30, -440), new Vector2(308, 52), () => ChooseCartridge(false));
            format = TwoNightUi.Button(panel, "FormatOwner", "", font, new Vector2(365, -440), new Vector2(325, 52), () => ChooseCartridge(true));
            previousPage = TwoNightUi.Button(panel, "PreviousPage", "◀", font, new Vector2(30, -450), new Vector2(72, 46), () => TurnPage(-1));
            nextPage = TwoNightUi.Button(panel, "NextPage", "▶", font, new Vector2(112, -450), new Vector2(72, 46), () => TurnPage(1));
        }

        static void Caption(Button button, string value) => button.GetComponentInChildren<Text>().text = value;

        public void ShowCartridgeQuote()
        {
            if (!State.ThirdNightOpen || State.cartridgeQuotePrepared ||
                State.ActiveTrade?.state != ClinicTradeState.ReadyForDelivery) return;
            thirdTitle.text = Line("交件前 · 属主区", "引き渡し前 · 所有者記録", "Before handover · Owner record");
            LedgerText.text = Line("Frankie：接口修好了。名字留着，我照价付。抹掉属主区，我加钱。\n\n排线的胶布上写着「别格式化」。",
                "Frankie：端子は直ったな。名前を残すなら修理代だけだ。所有者記録を消すなら上乗せする。\n\nケーブルのテープには「初期化するな」とある。",
                "Frankie: The port works. Keep the name and I pay the repair fee. Wipe the owner record and I pay extra.\n\nSomeone wrote “Do not format” on the cable tape.");
            Caption(keep, CartridgeOffer(false));
            Caption(format, CartridgeOffer(true));
            SetThirdControls(quote: true, pages: false);
        }

        void ChooseCartridge(bool erase)
        {
            if (!ledger.activeSelf || !TwoNightRun.PrepareCartridgeDelivery(State, erase)) return;
            ledger.SetActive(false);
            clinic.Interact(ClinicTradeAction.Deliver);
        }

        void SetThirdControls(bool quote, bool pages)
        {
            keep.gameObject.SetActive(quote);
            format.gameObject.SetActive(quote);
            previousPage.gameObject.SetActive(pages);
            nextPage.gameObject.SetActive(pages);
            ConfirmButton.gameObject.SetActive(!quote);
            ConfirmButton.interactable = true;
            retry.SetActive(false);
            ledger.SetActive(true);
        }

        void ShowThirdNightLedger()
        {
            bool ended = State.phase == TwoNightPhase.Night3Ended;
            thirdTitle.text = Line("第三晚 24:00 · 柜台账本", "三夜目 24:00 · 帳簿", "Night 3, 24:00 · Counter ledger");
            SetThirdControls(quote: false, pages: ended);
            if (!ended)
            {
                LedgerText.text = Line("卡匣已交还。", "カートリッジを引き渡した。", "Cartridge handed back.") +
                    "\n\n" + Line("柜台现金", "レジ残高", "Cash in till") + "  " + TwoNightUi.Money(State.Cash) +
                    "\n" + Line("今夜到期的房租", "今夜支払いの家賃", "Rent due tonight") + "  " + TwoNightUi.Money(State.rent);
                Caption(ConfirmButton, Line("确认结账", "精算する", "Close the till"));
                return;
            }
            Caption(ConfirmButton, thirdSaveError != null ? Line("重试保存", "保存を再試行", "Retry save") :
                Line("主菜单", "メインメニュー", "Main menu"));
            ConfirmButton.gameObject.SetActive(thirdSaveError != null || Application.CanStreamedLevelBeLoaded(TwoNightScenes.ClinicMenu));
            RenderPage();
            if (thirdSaveError != null) LedgerText.text += "\n" + thirdSaveError;
        }

        void ConfirmThirdNight()
        {
            var state = State;
            if (state.phase != TwoNightPhase.Night3Ended)
            {
                if (!TwoNightRun.SettleThirdNight(state)) return;
                page = 0;
            }
            else if (thirdSaveError == null)
            {
                if (!Application.CanStreamedLevelBeLoaded(TwoNightScenes.ClinicMenu)) return;
                leaveAfterThirdSave = true;
            }

            // Final calls can change the checkpoint while the ledger is open.
            thirdSaveError = TwoNightSave.Write(state, out string reason) ? null : reason;
            if (thirdSaveError == null && leaveAfterThirdSave)
            {
                leaving = true;
                ConfirmButton.interactable = false;
                SceneManager.LoadScene(TwoNightScenes.ClinicMenu);
                return;
            }
            ShowThirdNightLedger();
        }

        string Ending()
        {
            if (State.paidRent)
                return State.privateRepair
                    ? Line("美代子：房租我收了。巡查再来，你自己扛。\n七号：老板，我去守门。",
                           "美代子：家賃は受け取ったよ。次の巡回は自分で何とかしな。\n七号：店長、見張りに戻ります。",
                           "Miyoko: Rent's paid. Next time the inspectors come, you're on your own.\nUnit 07: I'll watch the door, boss.")
                    : Line("美代子：行，下个月一号继续。\n七号：已回座。明晚见，老板。",
                           "美代子：よし。来月も一日に頼むよ。\n七号：ドックに戻りました。店長、また明日。",
                           "Miyoko: All right. First of next month, same as usual.\nUnit 07: Back on the dock. See you tomorrow, boss.");
            return State.privateRepair
                ? Line("美代子：钥匙给我。\n巡查员：七号封条异常，锁机收缴。　STANDBY",
                       "美代子：鍵を渡しな。\n巡査：七号、封印異常。機体をロックし押収する。　STANDBY",
                       "Miyoko: The keys, please.\nInspector: Unit 07's seal is broken. Lock it for seizure.  STANDBY")
                : Line("美代子：收拾收拾走吧。\n搬运工：工具和七号一起装车，抵房租。",
                       "美代子：荷物まとめな。店じまいだよ。\n運送屋：工具も七号も積んでくれ。家賃のかただ。",
                       "Miyoko: Pack up. Time to go.\nMover: Load the tools and Unit 07. They go toward the rent.");
        }

        int LastPage => (State.transactions.Count + LinesPerPage - 1) / LinesPerPage;

        void TurnPage(int offset)
        {
            page = Mathf.Clamp(page + offset, 0, LastPage);
            ShowThirdNightLedger();
        }

        void RenderPage()
        {
            previousPage.interactable = page > 0;
            nextPage.interactable = page < LastPage;
            if (page == 0)
            {
                LedgerText.text = Ending() + "\n\n" +
                    (State.formattedCartridge ? Line("卡匣 · 属主区已格式化", "カートリッジ · 所有者記録消去済み", "Cartridge · Owner record formatted")
                                              : Line("卡匣 · 保留 K.MORITA", "カートリッジ · K.MORITA を保持", "Cartridge · K.MORITA retained")) +
                    "\n" + Line("结余", "最終残高", "Closing balance") + "  " + TwoNightUi.Money(State.Cash) +
                    "\n\n" + Line("▶ 查看三晚收支明细", "▶ 三夜分の明細を見る", "▶ View transactions for all three nights");
                return;
            }
            var body = new StringBuilder();
            body.AppendLine(Line("三晚收支", "三夜分の明細", "Three-night ledger") + "   " + page + " / " + LastPage);
            body.AppendLine(Line("开业资金", "開業資金", "Opening cash") + "  " + TwoNightUi.Money(State.startingCash));
            foreach (var row in State.transactions.Skip((page - 1) * LinesPerPage).Take(LinesPerPage))
                body.AppendLine("N" + row.night + "   " + GameLocalization.Display(row.label) + "   " + row.amount.ToString("+#,0;-#,0;0"));
            LedgerText.text = body.ToString();
        }
    }
}
