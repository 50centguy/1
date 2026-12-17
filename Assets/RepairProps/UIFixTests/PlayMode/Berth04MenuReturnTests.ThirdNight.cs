#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using BorderRepair.TwoNight;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.UI.Tests
{
    public sealed partial class Berth04MenuReturnTests
    {
        [UnityTest, Category("BerthStoryLive"), Timeout(600000)]
        public IEnumerator NewStory_CartridgeRepairAndDeliveryClosesThirdNight()
        {
            yield return OpenDepotCartridgeShift(captureDepot: true);
            var state = clinic.State;
            int openingCash = state.Cash;
            Assert.AreEqual(585, openingCash, "Three paid repairs, three purchased parts and the depot fee.");
            var original = clinic.PendingReceiveItem;
            Assert.IsTrue(original != null, "The physical cartridge must be on the intake pad.");
            Assert.IsTrue(clinic.Interact(ClinicTradeAction.Receive), clinic.LastMessage);
            Assert.IsTrue(clinic.Carrying);
            yield return Click(clinic.Counter.DialogueButton);
            Assert.IsTrue(clinic.Interact(ClinicTradeAction.Console), clinic.LastMessage);
            var bridge = original.GetComponent<RepairPropStationBridge>();
            yield return Until(() => bridge != null && bridge.CanInteract, "original cartridge on the workbench");
            var flow = bridge.Flow;
            Assert.AreSame(original, clinic.Station.Inspector.CurrentItem);
            Assert.AreEqual(RepairPropKind.Cartridge, flow.Definition.kind);
            Assert.AreSame(clinic.Station.Session, flow.Session);
            Assert.NotNull(flow.CommandPolicy);
            const string sku = "mc-interface";
            Assert.AreEqual(0, ClinicSupplies.Available(state, sku));
            var shop = Object.FindFirstObjectByType<RepairPropEconomyController>();
            var panel = shop.GetComponent<RepairPropShopPanel>();
            var terminal = RepairBenchV2Runtime.Current.Props.First(p => p.Kind == RepairBenchPropKind.Terminal);
            terminal.Activate(bridge);
            yield return Until(() => shop.IsOpen && panel.OnScreen && panel.DeviceReady, "procurement terminal ready");
            yield return Click(panel.QuantityButton(sku, true));
            Assert.AreEqual(1, shop.Cart[sku]);
            yield return Click(panel.PurchaseButton);
            Assert.AreEqual(openingCash - 24, state.Cash);
            Assert.AreEqual(1, ClinicSupplies.Available(state, sku));
            yield return Click(panel.Window.Find("×").GetComponent<Button>());
            yield return Until(() => !shop.IsOpen && bridge.CanInteract, "bench input restored");

            for (int step = 0; !flow.Completed && step < 120; step++)
            {
                var command = RepairPropWorkflowStatus.NextCommand(flow);
                Assert.NotNull(command, RepairPropWorkflowStatus.NextStep(flow));
                Assert.IsTrue(bridge.SelectTarget(command.target), command.target);
                bool ran = command.target == flow.Definition.rootObjectName ?
                    bridge.ExecuteWholeItemFromPanel(command.id) : bridge.ExecuteFromPanel(command.id);
                Assert.IsTrue(ran, command.id + " · " + flow.LastFeedback);
                yield return Until(() => !bridge.BenchPresentation.IsAnimating, "parts settled after " + command.id);
                yield return null;
            }
            Assert.IsTrue(flow.Completed, "The visor guide must reach a verified, reassembled cartridge.");
            CollectionAssert.IsSubsetOf(new[] { "module.remove.old", "module.install.new", "complete" }, flow.History);
            Assert.GreaterOrEqual(flow.History.Count(id => id == "test.read"), 2, "initial read and retest");
            Assert.AreEqual(1, flow.GetState("pass.read"));
            Assert.AreEqual(1, ClinicSupplies.Allocated(state, sku));
            Assert.AreSame(clinic.DeliveryAnchor, original.transform.parent);
            Assert.IsTrue(clinic.Interact(ClinicTradeAction.Deliver), clinic.LastMessage);
            var counter = clinic.Counter;
            var ledger = counter.LedgerText.transform.parent;
            var keep = ledger.Find("KeepOwner").GetComponent<Button>();
            var format = ledger.Find("FormatOwner").GetComponent<Button>();
            Assert.IsTrue(keep.isActiveAndEnabled && format.isActiveAndEnabled);
            StringAssert.Contains("350", keep.GetComponentInChildren<Text>().text);
            StringAssert.Contains("700", format.GetComponentInChildren<Text>().text);
            Assert.IsFalse(state.cartridgeQuotePrepared);
            Assert.AreSame(clinic.DeliveryAnchor, original.transform.parent);

            // Hold only the dealer's locomotion so even a fast machine exercises input before pickup.
            var npcs = ClinicNpcRuntime.Current;
            yield return Until(() => npcs.Customer != null && npcs.CustomerName == "Gen", "Frankie approaching the delivery pad");
            var dealer = npcs.Customer;
            var oldKeyboard = Keyboard.current;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            dealer.enabled = false;
            try
            {
                yield return Click(format);
                Assert.AreEqual(TwoNightPhase.Night3Ledger, state.phase);
                Assert.IsFalse(clinic.MidnightCheckoutDue);
                Assert.IsFalse(original.transform.IsChildOf(dealer.transform));
                Assert.IsTrue(counter.DeliveryDialogueActive, "waiting hint during physical handover");
                Assert.IsFalse(clinic.Interact(ClinicTradeAction.Deliver), "first early counter click");
                Assert.IsFalse(clinic.Interact(ClinicTradeAction.Deliver), "repeated early counter click");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.F));
                yield return null;
                Assert.IsTrue(keyboard.fKey.isPressed);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                Assert.IsFalse(counter.LedgerVisible);
                Assert.IsFalse(clinic.MidnightCheckoutDue);
                Assert.AreEqual(TwoNightPhase.Night3Ledger, state.phase);
                Assert.AreEqual(TwoNightPhase.Night2Ended, TwoNightSave.Read().state.phase, "no premature final checkpoint");
            }
            finally
            {
                if (dealer) dealer.enabled = true;
                InputSystem.RemoveDevice(keyboard);
                if (oldKeyboard != null && oldKeyboard.added) oldKeyboard.MakeCurrent();
            }
            Assert.IsTrue(state.formattedCartridge);
            Assert.AreEqual(TwoNightPhase.Night3Ledger, state.phase);
            Assert.AreEqual(1, ClinicSupplies.Consumed(state, sku));
            Assert.AreEqual(700, state.transactions.Single(t => t.id == TwoNightRun.CartridgeIncomeId).amount);
            Assert.AreEqual(openingCash - 24 + 700, state.Cash);
            yield return Until(() => original != null && original.GetComponentInParent<ClinicNpc>()?.NpcName == "Gen",
                "Frankie collected the exact cartridge that was repaired");
            Assert.IsTrue(clinic.MidnightCheckoutDue);
            Assert.IsTrue(clinic.Interact(ClinicTradeAction.Deliver));
            Assert.IsTrue(counter.LedgerVisible);
            StringAssert.Contains("24:00", ledger.Find("Title").GetComponent<Text>().text);
            yield return Click(counter.ConfirmButton);
            var checkpoint = TwoNightSave.Read();
            Assert.AreEqual(SaveStatus.Ok, checkpoint.status, checkpoint.message);
            Assert.AreEqual(TwoNightPhase.Night3Ended, checkpoint.state.phase);
            Assert.IsTrue(checkpoint.state.formattedCartridge && checkpoint.state.paidRent && !checkpoint.state.privateRepair);
            Assert.AreEqual(61, checkpoint.state.Cash);
            Assert.AreEqual(-1200, checkpoint.state.transactions.Single(t => t.id == TwoNightRun.RentReceiptId).amount);
            var entries = state.transactions.Select(t => (t.id, t.amount)).ToArray();
            Assert.AreEqual(entries, checkpoint.state.transactions.Select(t => (t.id, t.amount)).ToArray());
            string ending = counter.LedgerText.text;
            yield return Click(ledger.Find("NextPage").GetComponent<Button>());
            Assert.AreNotEqual(ending, counter.LedgerText.text);
            yield return Click(counter.ConfirmButton);
            yield return Until(() => SceneManager.GetActiveScene().name == TwoNightScenes.ClinicMenu, "end-of-night menu");
            TwoNightRun.Clear();
            yield return Click(Object.FindFirstObjectByType<TwoNightMenu>().ContinueButton);
            yield return WaitForClinic();
            Assert.IsTrue(clinic.Counter.LedgerVisible);
            Assert.AreEqual(ending, clinic.Counter.LedgerText.text);
            Assert.AreEqual(entries, clinic.State.transactions.Select(t => (t.id, t.amount)).ToArray());
        }
    }
}
#endif
