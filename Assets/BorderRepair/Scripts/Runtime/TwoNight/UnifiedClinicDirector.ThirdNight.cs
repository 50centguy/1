using System.Linq;
using System.Reflection;
using BorderRepair.Data;
using UnityEngine;

namespace BorderRepair.TwoNight
{
    public partial class UnifiedClinicDirector
    {
        RepairShiftData storyShift;

        GameObject cartridgeAwaitingPickup;
        bool frankieCollectedCartridge;

        public bool MidnightCheckoutDue => State?.threeNightStory == true && State.phase == TwoNightPhase.Night3Ledger &&
            (State.clinicOrigin != ClinicOrigin.Berth04 || frankieCollectedCartridge);

        public void BeginFrankiePickup(GameObject original)
        {
            cartridgeAwaitingPickup = original;
            counter.BeginDeliveryDialogue();
            counter.ShowDeliveryLine(TwoNightCounterDirector.Line("等 Frankie 到柜台取走卡匣。",
                "Frankie がカウンターでカートリッジを受け取るまでお待ちください。",
                "Wait for Frankie to collect the cartridge at the counter."));
        }

        public void FinishFrankiePickup(GameObject original, Transform dealer)
        {
            if (!original || !dealer || original != cartridgeAwaitingPickup || original.transform.parent != dealer) return;
            frankieCollectedCartridge = true;
            cartridgeAwaitingPickup = null;
            counter.EndDeliveryDialogue();
            LastMessage = "24:00  ·  " + CheckoutLabel;
            RefreshStatus();
        }
        public string CheckoutLabel => TwoNightCounterDirector.Line("柜台结账", "カウンターで精算", "Close the till");

        bool UsesCounter => State.CustomerCounterOpen || State.phase == TwoNightPhase.Night1Ledger ||
            (State.threeNightStory && (State.phase == TwoNightPhase.Night3Ledger || State.phase == TwoNightPhase.Night3Ended));

        // The prototype exposes its session only after Awake. Bind a per-room copy of the
        // station's serialized shift before then, retaining the actual case/flow/prefab references.
        void SelectStoryShift()
        {
            var slot = typeof(RepairStationController).GetField("shift", BindingFlags.Instance | BindingFlags.NonPublic);
            var source = slot?.GetValue(station) as RepairShiftData;
            if (!source || source.cases.Count(c => c && c.caseId == TwoNightRun.CartridgeCaseId) != 1)
                throw new System.InvalidOperationException("B1 requires exactly one cartridge in the station shift.");
            storyShift = Instantiate(source);
            bool cartridgeOnly = State.night == 3;
            storyShift.cases.RemoveAll(c => (c.caseId == TwoNightRun.CartridgeCaseId) != cartridgeOnly);
            slot.SetValue(station, storyShift);
        }

        void OnDestroy()
        {
            if (storyShift) Destroy(storyShift);
        }
    }
}
