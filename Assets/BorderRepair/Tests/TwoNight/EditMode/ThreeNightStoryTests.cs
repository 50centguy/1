using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;

namespace BorderRepair.TwoNight.Tests
{
    [Category("BerthStory")]
    public class ThreeNightStoryTests
    {
        const string Cartridge = TwoNightRun.CartridgeCaseId;
        string previousDirectory;
        string directory;

        [SetUp]
        public void SetUp()
        {
            previousDirectory = TwoNightSave.OverrideDirectory;
            directory = Path.Combine(Path.GetTempPath(), "B1-story-" + Guid.NewGuid().ToString("N"));
            TwoNightSave.OverrideDirectory = directory;
        }

        [TearDown]
        public void TearDown()
        {
            TwoNightSave.OverrideDirectory = previousDirectory;
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }

        static TwoNightState NewB1()
        {
            return new TwoNightState { threeNightStory = true, clinicOrigin = ClinicOrigin.Berth04,
                unifiedClinic = true, startingCash = 500, rent = 1200, rentDueNight = 3, night = 1,
                phase = TwoNightPhase.Night1Counter, supplyRulesVersion = 1, supplies = new ClinicSupplyState(),
                customerQueueCount = 3 };
        }

        static void Buy(TwoNightState s, string sku)
        {
            Assert.IsTrue(ClinicSupplies.Purchase(s, new Dictionary<string, int> { { sku, 1 } },
                Guid.NewGuid().ToString("N"), out var reason), reason);
        }

        static void Repair(TwoNightState s, string caseId, int index, int fee)
        {
            string sku = ClinicSupplies.RequiredSku(caseId);
            Assert.IsTrue(TwoNightRun.ReceiveCustomer(s, caseId, index, fee, 0));
            Buy(s, sku);
            Assert.IsTrue(ClinicSupplies.Reserve(s, caseId, sku, out var reason), reason);
            Assert.IsTrue(TwoNightRun.CompleteCustomerRepair(s, true, caseId));
        }

        static void CloseFirstNight(TwoNightState s)
        {
            Assert.IsTrue(TwoNightRun.ConfirmLedger(s));
            Assert.IsTrue(TwoNightRun.FinishIncident(s));
            Assert.IsTrue(TwoNightRun.RegisterUnit07(s, new Unit07SafeState { seated = true, clamped = true,
                powerOff = true, rotorsStopped = true, trayStowed = true, robotUpright = true }, out var reason), reason);
        }

        static TwoNightState FirstNight()
        {
            var s = NewB1();
            Assert.IsFalse(TwoNightRun.ReceiveCustomer(s, Cartridge, 0, 65, 0));
            string[] cases = { "repair-prop-receiver", "repair-prop-power", "repair-prop-omamori" };
            int[] fees = { 75, 130, 65 };
            for (int i = 0; i < cases.Length; i++)
            {
                Repair(s, cases[i], i, fees[i]);
                Assert.IsTrue(TwoNightRun.DeliverCustomer(s, cases[i]));
            }
            CloseFirstNight(s);
            Assert.AreEqual(665, s.Cash);
            return s;
        }

        static TwoNightState Reload(TwoNightState s)
        {
            Assert.IsTrue(TwoNightSave.Write(s, out var message), message);
            var result = TwoNightSave.Read();
            Assert.AreEqual(SaveStatus.Ok, result.status, result.message);
            return result.state;
        }

        static void CloseSecondNight(TwoNightState s, bool privateRepair)
        {
            Assert.IsTrue(TwoNightRun.BeginNight2(s));
            Assert.IsTrue(TwoNightRun.FinishNight2(s, privateRepair));
            Assert.IsFalse(TwoNightRun.FinishNight2(s, !privateRepair));
            Assert.AreEqual(privateRepair, s.unit07Repaired);
        }

        static void ThirdNight(TwoNightState s, bool format)
        {
            Assert.IsTrue(TwoNightRun.BeginNight3(s));
            Assert.IsNull(s.ActiveTrade);
            Assert.IsFalse(TwoNightRun.ReceiveCustomer(s, "repair-prop-power", 0, 130, 0));
            Assert.IsFalse(TwoNightRun.PrepareCartridgeDelivery(s, format));
            Repair(s, Cartridge, 0, 65);
            Assert.AreEqual(350, TwoNightRun.CartridgeServiceFee);
            Assert.AreEqual(350, s.ActiveTrade.income);
            Assert.IsFalse(TwoNightRun.CompleteCustomerRepair(s, true, Cartridge));
            Assert.IsFalse(TwoNightRun.DeliverCustomer(s, Cartridge));
            Assert.IsTrue(TwoNightRun.PrepareCartridgeDelivery(s, format));
            Assert.AreEqual(format ? 700 : 350, s.ActiveTrade.income);
            Assert.IsFalse(TwoNightRun.PrepareCartridgeDelivery(s, !format));
            Assert.IsTrue(TwoNightRun.DeliverCustomer(s, Cartridge));
            Assert.IsFalse(TwoNightRun.DeliverCustomer(s, Cartridge));
            Assert.AreEqual(1, ClinicSupplies.Consumed(s, "mc-interface"));
            Assert.AreEqual(3, s.customerTrades.Count);
            Assert.AreEqual(75, s.communicatorIncome);
        }

        [TestCase(true, false, 991, false)]
        [TestCase(true, true, 1341, true)]
        [TestCase(false, false, 911, false)]
        [TestCase(false, true, 1261, true)]
        public void FourRoutesUseSingleReceipts(bool privateRepair, bool format, int gross, bool paid)
        {
            var s = FirstNight();
            CloseSecondNight(s, privateRepair);
            ThirdNight(s, format);
            Assert.AreEqual(gross, s.Cash);
            Assert.IsTrue(TwoNightRun.SettleThirdNight(s));
            Assert.AreEqual(TwoNightPhase.Night3Ended, s.phase);
            Assert.AreEqual(paid, s.paidRent);
            Assert.AreEqual(format, s.formattedCartridge);
            Assert.AreEqual(paid ? gross - s.rent : gross, s.Cash);
            Assert.IsFalse(TwoNightRun.SettleThirdNight(s));
            Assert.AreEqual(paid, s.HasTransaction(TwoNightRun.RentReceiptId));
        }

        [Test]
        public void ExtraStockCanLeaveFormattedCompliantRouteBelowRent()
        {
            var s = FirstNight();
            CloseSecondNight(s, false);
            Assert.IsTrue(TwoNightRun.BeginNight3(s));
            Assert.IsTrue(ClinicSupplies.Purchase(s, new Dictionary<string, int> { { "ps-output", 2 } },
                Guid.NewGuid().ToString("N"), out var reason), reason);
            Repair(s, Cartridge, 0, 65);
            Assert.IsTrue(TwoNightRun.PrepareCartridgeDelivery(s, true));
            Assert.IsTrue(TwoNightRun.DeliverCustomer(s, Cartridge));
            Assert.IsTrue(TwoNightRun.SettleThirdNight(s));
            Assert.IsFalse(s.paidRent);
            Assert.AreEqual(1151, s.Cash);
            Assert.AreEqual(2, ClinicSupplies.Available(s, "ps-output"));
        }

        [Test]
        public void MissingPartLeavesCartridgeInRepairAndCleanedContactNeedsNoPurchase()
        {
            var s = FirstNight();
            CloseSecondNight(s, true);
            Assert.IsTrue(TwoNightRun.BeginNight3(s));
            Assert.IsTrue(TwoNightRun.ReceiveCustomer(s, Cartridge, 0, 65, 0));
            Assert.IsFalse(TwoNightRun.CompleteCustomerRepair(s, true, Cartridge));
            Assert.AreEqual(ClinicTradeState.InRepair, s.ActiveTrade.state);
            s.ActiveTrade.noPartUsed = true;
            Assert.IsTrue(TwoNightRun.CompleteCustomerRepair(s, true, Cartridge));
            Assert.IsTrue(TwoNightRun.PrepareCartridgeDelivery(s, false));
            Assert.IsTrue(TwoNightRun.DeliverCustomer(s, Cartridge));
            Assert.AreEqual(0, ClinicSupplies.Consumed(s, "mc-interface"));
        }

        [TestCase(-1, true)]
        [TestCase(0, true)]
        [TestCase(1, false)]
        public void RentBoundaryUsesBalanceBeforeClosing(int rentMinusCash, bool paid)
        {
            var s = FirstNight();
            CloseSecondNight(s, true);
            ThirdNight(s, false);
            int gross = s.Cash;
            s.rent = gross + rentMinusCash;
            Assert.IsTrue(TwoNightRun.SettleThirdNight(s));
            Assert.AreEqual(paid, s.paidRent);
            Assert.AreEqual(paid ? -rentMinusCash : gross, s.Cash);
            Assert.AreEqual(paid ? 0 : 1, s.RentShortfall);
        }

        [TestCase(true, true)]
        [TestCase(false, false)]
        public void CheckpointsResumeOnceAndFinalResultCanBeReopened(bool privateRepair, bool format)
        {
            var s = FirstNight();
            s.Phone.flags.Add("test-call");
            s = Reload(s);
            Assert.AreEqual(TwoNightState.CurrentVersion, s.version);
            CloseSecondNight(s, privateRepair);
            s = Reload(s);
            int count = s.transactions.Count;
            ThirdNight(s, format);
            Assert.IsFalse(TwoNightSave.Write(s, out _));
            Assert.AreEqual(TwoNightPhase.Night2Ended, TwoNightSave.Read().state.phase);
            Assert.IsTrue(TwoNightRun.SettleThirdNight(s));
            s = Reload(s);
            Assert.AreEqual(count + 3 + (s.paidRent ? 1 : 0), s.transactions.Count);
            Assert.AreEqual(ClinicTradeState.Delivered, s.ActiveTrade.state);
            Assert.Contains("test-call", s.Phone.flags);
            Assert.IsFalse(TwoNightRun.BeginNight3(s));
            Assert.IsFalse(TwoNightRun.SettleThirdNight(s));
        }

        [TestCase("branch")]
        [TestCase("quote")]
        [TestCase("allocation")]
        [TestCase("rent")]
        [TestCase("night")]
        public void ContradictoryNewReceiptsCannotReplaceOrLoadCheckpoint(string change)
        {
            var s = FirstNight();
            CloseSecondNight(s, false);
            ThirdNight(s, true);
            Assert.IsTrue(TwoNightRun.SettleThirdNight(s));
            Reload(s);
            switch (change)
            {
                case "branch": s.privateRepair = true; break;
                case "quote": s.formattedCartridge = false; break;
                case "allocation": s.supplies.reservations.RemoveAll(r => r.caseId == Cartridge); break;
                case "rent": s.paidRent = false; break;
                case "night": s.transactions.Find(t => t.id == TwoNightRun.CartridgeIncomeId).night = 1; break;
            }
            Assert.IsFalse(TwoNightSave.Write(s, out _));
            Assert.AreEqual(SaveStatus.Ok, TwoNightSave.Read().status);
            File.WriteAllText(TwoNightSave.FilePath, UnityEngine.JsonUtility.ToJson(s));
            Assert.AreEqual(SaveStatus.Corrupt, TwoNightSave.Read().status);
        }

        [Test]
        public void OldB1WithCartridgeOnFirstNightStaysTwoNights()
        {
            var s = NewB1();
            s.threeNightStory = false;
            s.customerQueueCount = 1;
            Repair(s, Cartridge, 0, 65);
            Assert.IsTrue(TwoNightRun.DeliverCustomer(s, Cartridge));
            CloseFirstNight(s);
            s = Reload(s);
            Assert.AreEqual(65, s.ActiveTrade.income);
            Assert.AreEqual(541, s.Cash);
            Assert.AreEqual(TwoNightState.LegacyVersion, s.version);
            Assert.IsFalse(s.threeNightStory);
            Assert.IsTrue(TwoNightRun.BeginNight2(s));
            Assert.IsFalse(TwoNightRun.FinishNight2(s, false));
            Assert.IsFalse(TwoNightRun.BeginNight3(s));
        }
    }
}
