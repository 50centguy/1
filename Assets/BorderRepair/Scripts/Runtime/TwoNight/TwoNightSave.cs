using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace BorderRepair.TwoNight
{
    public enum SaveStatus { None, Ok, Corrupt, VersionMismatch, Unsafe }

    public struct SaveLoadResult
    {
        public SaveStatus status;
        public TwoNightState state;
        public string message;
    }

    /// <summary>
    /// 两晚切片的检查点：Application.persistentDataPath/TwoNightSlice/checkpoint.json（JsonUtility）。
    /// 旧档保留第一晚检查点，新 B1 存在每晚结束。写入先写临时文件再替换，写失败返回可读原因。
    /// 读取时核对版本、阶段、账目（id 唯一、现金 = 初始 + 账目之和）和安全状态，任何一项不对都当损坏处理，不抛异常。
    /// 测试用 OverrideDirectory 换目录，不碰玩家的真存档；“重新开始”只删这一个文件。
    /// </summary>
    public static class TwoNightSave
    {
        public const string FileName = "checkpoint.json";
        public static string OverrideDirectory;

        public static string Directory => !string.IsNullOrEmpty(OverrideDirectory) ? OverrideDirectory : Path.Combine(Application.persistentDataPath, "TwoNightSlice");
        public static string FilePath => Path.Combine(Directory, FileName);

        public static bool Exists => File.Exists(FilePath);

        public static bool Write(TwoNightState s, out string message)
        {
            message = null;
            if (s == null) { message = "没有可保存的进度。"; return false; }
            if (CheckpointNight(s) == 0) { message = "只能在本晚结束时保存。"; return false; }
            if (s.unit07 == null || !s.unit07.IsSafe) { message = "七号还没安全停靠，不能保存：" + (s.unit07 != null ? s.unit07.WhyUnsafe() : "状态未知") + "。"; return false; }
            var problems = Validate(s);
            if (problems.Count > 0) { message = "Checkpoint is inconsistent: " + string.Join("; ", problems); return false; }
            try
            {
                s.version = s.threeNightStory ? TwoNightState.CurrentVersion : TwoNightState.LegacyVersion;
                s.savedAtUtc = DateTime.UtcNow.ToString("o");
                System.IO.Directory.CreateDirectory(Directory);
                var tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(s, true), new UTF8Encoding(false));
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
                else File.Move(tmp, FilePath);
                message = "已保存。";
                return true;
            }
            catch (Exception e)
            {
                message = "保存失败：" + e.Message + "（存档位置：" + FilePath + "）";
                Debug.LogWarning("[TwoNight] " + message);
                return false;
            }
        }

        public static SaveLoadResult Read()
        {
            if (!File.Exists(FilePath)) return new SaveLoadResult { status = SaveStatus.None, message = "没有存档。" };
            TwoNightState s;
            try
            {
                s = JsonUtility.FromJson<TwoNightState>(File.ReadAllText(FilePath));
            }
            catch (Exception e)
            {
                return new SaveLoadResult { status = SaveStatus.Corrupt, message = "存档读不出来（" + e.GetType().Name + "）。" };
            }
            if (s == null) return new SaveLoadResult { status = SaveStatus.Corrupt, message = "存档是空的。" };
            // JsonUtility materializes an empty nested serializable object even for an absent/null field.
            // The explicit rules version distinguishes that legacy placeholder from enabled stock tracking.
            if (s.supplyRulesVersion == 0 && s.supplies != null &&
                (s.supplies.receipts == null || s.supplies.receipts.Count == 0) &&
                (s.supplies.reservations == null || s.supplies.reservations.Count == 0)) s.supplies = null;
            if (s.version == 1 && s.supplies == null && s.supplyRulesVersion == 0)
            {
                // Explicit migration: old checkpoints had free prototype parts, never purchased stock.
                s.legacyFreeSupplies = true;
                s.version = TwoNightState.LegacyVersion;
            }
            if (s.version != TwoNightState.LegacyVersion && s.version != TwoNightState.CurrentVersion)
                return new SaveLoadResult { status = SaveStatus.VersionMismatch, message = $"存档版本 {s.version} 与当前版本 {TwoNightState.CurrentVersion} 不一致。" };
            if (s.threeNightStory != (s.version == TwoNightState.CurrentVersion))
                return new SaveLoadResult { status = SaveStatus.Corrupt, message = "剧情标记与存档版本不一致。" };
            if (s.thirdNightTrade != null && string.IsNullOrEmpty(s.thirdNightTrade.caseId) &&
                !s.thirdNightTrade.thirdNight && s.thirdNightTrade.state == ClinicTradeState.AwaitingReceive)
                s.thirdNightTrade = null;
            if (!s.communicatorAmountsRecorded && !s.threeNightStory)
            {
                // Original version-1 saves used the fixed 400 / 100 settlement.
                s.communicatorIncome = 400;
                s.communicatorPartsCost = 100;
                s.communicatorAmountsRecorded = true;
            }
            if (s.customerTrades == null) s.customerTrades = new List<ClinicCustomerTrade>();
            if (s.customerQueueCount <= 0 && s.customerTrades.Count == 0) s.customerQueueCount = 1;
            var problems = Validate(s);
            if (problems.Count > 0) return new SaveLoadResult { status = SaveStatus.Corrupt, message = "存档内容不一致：" + string.Join("；", problems) + "。" };
            if (s.unit07 == null || !s.unit07.IsSafe)
                return new SaveLoadResult { status = SaveStatus.Unsafe, message = "存档里七号不是安全停靠状态。" };
            return new SaveLoadResult { status = SaveStatus.Ok, state = s, message = "存档正常。" };
        }

        static int CheckpointNight(TwoNightState s)
        {
            if (s.phase == TwoNightPhase.Night1Ended) return 1;
            if (s.threeNightStory && s.phase == TwoNightPhase.Night2Ended) return 2;
            if (s.threeNightStory && s.phase == TwoNightPhase.Night3Ended) return 3;
            return 0;
        }

        static int AuditStory(TwoNightState s, List<string> problems)
        {
            if (!s.unifiedClinic || s.legacyFreeSupplies || !s.communicatorAmountsRecorded ||
                s.customerTrades == null || s.customerTrades.Count == 0 ||
                s.customerTrades.Exists(t => t == null || t.thirdNight || t.caseId == TwoNightRun.CartridgeCaseId))
                problems.Add("Invalid first-night story history");

            int previousNight = 1;
            foreach (var entry in s.transactions)
            {
                if (entry == null) continue;
                if (entry.night < previousNight || entry.night > s.night) problems.Add("Invalid ledger chronology");
                previousNight = entry.night;
            }

            if ((s.night == 1 && s.privateRepair) || s.unit07Repaired != s.privateRepair)
                problems.Add("Invalid Unit 07 outcome");
            int extra = 0;
            if (s.night >= 2)
            {
                int amount = s.privateRepair ? -TwoNightRun.PrivateRepairCost : -TwoNightRun.CompliantReturnCost;
                RequireEntry(s, TwoNightRun.Unit07BranchId, 2, amount, problems);
                extra++;
            }
            if (s.night != 3)
            {
                if (s.thirdNightTrade != null || s.cartridgeQuotePrepared || s.formattedCartridge || s.paidRent) problems.Add("Premature third-night outcome");
                return extra;
            }

            var trade = s.thirdNightTrade;
            int quote = TwoNightRun.CartridgeQuote(s.formattedCartridge);
            if (trade == null || !trade.thirdNight || trade.caseId != TwoNightRun.CartridgeCaseId || trade.queueIndex != 0 ||
                trade.state != ClinicTradeState.Delivered || trade.returnedUnpaid ||
                trade.decision != BorderRepair.Data.RepairDecision.Repair || !s.cartridgeQuotePrepared ||
                trade.income != quote || trade.partsCost != 0)
                problems.Add("Invalid cartridge delivery");
            else
            {
                RequireEntry(s, trade.IncomeId, 3, trade.income, problems);
                RequireEntry(s, trade.PartsId, 3, -trade.partsCost, problems);
                extra += 2;
            }
            if (s.paidRent)
            {
                RequireEntry(s, TwoNightRun.RentReceiptId, 3, -s.rent, problems);
                var last = s.transactions.Count > 0 ? s.transactions[s.transactions.Count - 1] : null;
                if (last?.id != TwoNightRun.RentReceiptId) problems.Add("Rent must close the ledger");
                extra++;
            }
            else
            {
                long balance = s.startingCash;
                foreach (var t in s.transactions) if (t != null) balance += t.amount;
                if (balance >= s.rent) problems.Add("Affordable rent left unpaid");
            }
            return extra;
        }

        static void RequireEntry(TwoNightState s, string id, int night, int amount, List<string> problems)
        {
            var entry = s.transactions.Find(t => t != null && t.id == id);
            if (entry == null || entry.night != night || entry.amount != amount) problems.Add("Receipt mismatch: " + id);
        }

        static List<string> Validate(TwoNightState s)
        {
            var p = new List<string>();
            int checkpointNight = CheckpointNight(s);
            if (checkpointNight == 0 || s.night != checkpointNight) p.Add("阶段与夜数不匹配");
            if (s.transactions == null) { p.Add("没有账目"); return p; }
            var ids = new HashSet<string>();
            foreach (var t in s.transactions)
                if (t == null || string.IsNullOrEmpty(t.id) || !ids.Add(t.id)) p.Add("账目 id 为空或重复");
            var income = s.transactions.Find(t => t != null && t.id == TwoNightRun.CommunicatorIncomeId);
            var parts = s.transactions.Find(t => t != null && t.id == TwoNightRun.CommunicatorPartsId);
            bool trackedQueue = s.unifiedClinic && s.customerTrades != null && s.customerTrades.Count > 0;
            bool firstReturned = trackedQueue && s.customerTrades[0] != null && s.customerTrades[0].returnedUnpaid;
            int expectedEntries = trackedQueue ? s.customerTrades.FindAll(t => t != null && !t.returnedUnpaid).Count * 2 : 2;
            if (s.threeNightStory) expectedEntries += AuditStory(s, p);
            if (s.supplies?.receipts != null) expectedEntries += s.supplies.receipts.Count;
            var inhaler = s.transactions.Find(t => t != null && t.id == TwoNightRun.MoritaInhalerReceipt);
            if (inhaler != null)
            {
                expectedEntries++;
                if (!s.unifiedClinic || inhaler.night != 1 || inhaler.amount != TwoNightRun.MoritaInhalerPrice)
                    p.Add("Invalid Morita inhaler receipt");
            }
            bool firstSettlementInvalid = firstReturned ?
                income != null || parts != null || s.communicatorIncome != 0 || s.communicatorPartsCost != 0 :
                income == null || parts == null || income.amount != s.communicatorIncome || parts.amount != -s.communicatorPartsCost ||
                income.night != 1 || parts.night != 1;
            if (s.transactions.Count != expectedEntries || firstSettlementInvalid || s.communicatorIncome < 0 || s.communicatorPartsCost < 0)
                p.Add("Invalid communicator settlement amounts or night");
            if (string.IsNullOrEmpty(s.communicatorCaseId)) p.Add("Missing settled customer case");
            long cash = s.startingCash;
            foreach (var t in s.transactions) if (t != null) cash += t.amount;
            if (s.startingCash < 0 || cash < 0 || cash > int.MaxValue) p.Add("Invalid cash total");
            if (!s.communicatorSettled || firstSettlementInvalid) p.Add("通讯器结单记录不完整");
            if (!s.ledgerConfirmed || !s.unit07IncidentShown || !s.unit07Registered) p.Add("第一晚流程记录不完整");
            if (!s.threeNightStory && s.unit07Repaired) p.Add("七号在第一晚不可能已修好");
            if (s.unit07WorkOrderId != TwoNightRun.Unit07WorkOrderId) p.Add("Invalid internal work order");
            if (s.unifiedClinic && (s.communicatorTrade != ClinicTradeState.Delivered || string.IsNullOrEmpty(s.communicatorCaseId)))
                p.Add("Customer item has not been delivered");
            // Only a migrated single-case legacy checkpoint may omit trade history.
            if (s.unifiedClinic && (s.customerQueueCount < 1 || s.customerTrades == null ||
                (s.customerTrades.Count == 0 && s.customerQueueCount != 1)))
                p.Add("Customer queue history missing");
            if (s.unifiedClinic && s.customerTrades != null && s.customerTrades.Count > 0)
            {
                var caseIds = new HashSet<string>();
                if (s.customerTrades.Count != s.customerQueueCount) p.Add("Customer queue incomplete");
                for (int i = 0; i < s.customerTrades.Count; i++)
                {
                    var trade = s.customerTrades[i];
                    if (trade == null || trade.queueIndex != i || string.IsNullOrEmpty(trade.caseId) || !caseIds.Add(trade.caseId) ||
                        trade.state != ClinicTradeState.Delivered || trade.income < 0 || trade.partsCost < 0)
                    { p.Add("Invalid customer trade record"); continue; }
                    var receipt = s.transactions.Find(t => t != null && t.id == trade.IncomeId);
                    var cost = s.transactions.Find(t => t != null && t.id == trade.PartsId);
                    if (trade.returnedUnpaid)
                    {
                        if (trade.income != 0 || trade.partsCost != 0 || receipt != null || cost != null ||
                            (trade.decision != BorderRepair.Data.RepairDecision.Refuse &&
                             trade.decision != BorderRepair.Data.RepairDecision.RecommendReplacement))
                            p.Add("Invalid unpaid customer return");
                    }
                    else if (trade.decision != BorderRepair.Data.RepairDecision.Repair || receipt == null || cost == null ||
                        receipt.amount != trade.income || cost.amount != -trade.partsCost || receipt.night != 1 || cost.night != 1)
                        p.Add("Customer trade receipt mismatch");
                    if (i == 0 && trade.caseId != s.communicatorCaseId) p.Add("Communicator trade identity mismatch");
                }
            }
            ClinicSupplies.Validate(s, p);
            if (s.rent <= 0 || s.rentDueNight < 2) p.Add("房租数据无效");
            return p;
        }

        /// <summary>“重新开始”：只删本切片的存档文件。</summary>
        public static void Delete()
        {
            try
            {
                if (File.Exists(FilePath)) File.Delete(FilePath);
                if (File.Exists(FilePath + ".tmp")) File.Delete(FilePath + ".tmp");
            }
            catch (Exception e) { Debug.LogWarning("[TwoNight] 删除存档失败：" + e.Message); }
        }
    }
}
