using BorderRepair.TwoNight;
using UnityEngine;

namespace BorderRepair.RepairProps
{
    // The counter's short scene clock starts when the player confirms the channel.
    // The actual receiver, the caption and the live cue share this one minute transition.
    internal sealed class ReceiverDeliveryBeat
    {
        const float SecondsPerSceneMinute = 1.6f;
        enum Phase { Approach, Reply, Clock, Listen, Hold, Finished }

        readonly ClinicNpc customer;
        readonly TwoNightCounterDirector counter;
        readonly ReceiverFace receiver;
        Phase phase;
        float nextAt;
        int sceneMinute;

        public ReceiverDeliveryBeat(ClinicNpc customer, TwoNightCounterDirector counter, ReceiverFace receiver)
        {
            this.customer = customer;
            this.counter = counter;
            this.receiver = receiver;
            counter.BeginDeliveryDialogue();
            nextAt = Time.unscaledTime + 11f;
        }

        public bool HoldWhilePlaying(bool atCounter)
        {
            if (phase == Phase.Finished) return false;
            if (receiver == null || counter == null)
            {
                Finish();
                return false;
            }
            if (phase == Phase.Approach && (atCounter || Time.unscaledTime >= nextAt))
            {
                phase = Phase.Reply;
                Ask();
            }
            else if (phase == Phase.Clock && Time.unscaledTime >= nextAt)
            {
                sceneMinute++;
                receiver.ShowCounterClock(sceneMinute);
                if (sceneMinute == ReceiverIntake.CallMinute)
                {
                    phase = Phase.Listen;
                    nextAt = Time.unscaledTime + receiver.PlayCounterSignal() + .3f;
                    counter.ShowDeliveryLine("柜台时钟  " + ReceiverIntake.CallTime);
                }
            }
            else if (phase == Phase.Listen && Time.unscaledTime >= nextAt)
            {
                phase = Phase.Hold;
                customer.Talking = true;
                counter.ShowDeliveryLine("小遥：……那次出海以后，搜救早就停了。风浪大的时候，他就这么敲。", Finish);
            }
            return phase != Phase.Finished;
        }

        void Ask()
        {
            customer.Talking = true;
            counter.ShowDeliveryLine("小遥：十一点十七分还在吗？", Answer);
        }

        void Answer()
        {
            customer.Talking = false;
            counter.ShowDeliveryLine("我：嗯，频道没动。", WaitForSignal);
        }

        void WaitForSignal()
        {
            phase = Phase.Clock;
            sceneMinute = ReceiverIntake.CallMinute - 1;
            receiver.ShowCounterClock(sceneMinute);
            counter.ShowDeliveryLine("柜台时钟  " + ReceiverIntake.FormatMinute(sceneMinute));
            nextAt = Time.unscaledTime + SecondsPerSceneMinute;
        }

        public void Finish()
        {
            if (phase == Phase.Finished) return;
            phase = Phase.Finished;
            if (customer != null) customer.Talking = false;
            if (counter != null)
            {
                counter.EndDeliveryDialogue();
                if (counter.isActiveAndEnabled && counter.gameObject.scene.isLoaded && counter.State?.phase == TwoNightPhase.Night1Ledger)
                    counter.DeliveryCompleted();
            }
        }
    }
}
