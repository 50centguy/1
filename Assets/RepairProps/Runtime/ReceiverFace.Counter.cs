using UnityEngine;
using UnityEngine.UI;

namespace BorderRepair.RepairProps
{
    public sealed partial class ReceiverFace
    {
        Text recordSchedule;
        AudioClip counterSignal;
        int counterMinute = -1;
        bool receivesLiveSignal;

        public bool ShowsOriginalRecord { get; private set; }
        public bool OriginalRecordVisible => ShowsOriginalRecord && Lit && !Booting && Page == 1 && counterMinute < 0;

        void DrawOriginalRecord()
        {
            Set(ReceiverIntake.ChannelLabel, "只读", ReceiverIntake.CallTime, ReceiverIntake.LastSignal);
            recordSchedule.enabled = true;
        }

        internal void ShowCounterClock(int minute)
        {
            counterMinute = minute;
            Refresh(true);
        }

        internal float PlayCounterSignal()
        {
            if (receivesLiveSignal) return 0;
            receivesLiveSignal = true;
            Refresh(true);
            counterSignal = Synth("RX · 23:17 signal", 1.52f, CounterSignalSample);
            speaker.spatialBlend = .26f;
            speaker.pitch = 1;
            speaker.clip = counterSignal;
            speaker.Play();
            return counterSignal.length;
        }

        static float CounterSignalSample(float t)
        {
            // Three received tone bursts on the same carrier, with brief switching noise.
            float burst = Pulse(t - .13f, .105f) + Pulse(t - .44f, .105f) + Pulse(t - .75f, .405f);
            float carrier = Mathf.Sin(t * 2 * Mathf.PI * 1380f) + .24f * Mathf.Sin(t * 2 * Mathf.PI * 2760f);
            float sample = Mathf.Floor(t * 22050f);
            float noise = Mathf.Repeat(Mathf.Sin(sample * 12.9898f) * 43758.5453f, 1f) * 2f - 1f;
            float fade = Pulse(t, 1.52f);
            return burst * carrier * .68f + noise * (.025f + .016f * burst) * fade;
        }

        static float Pulse(float t, float duration) =>
            Mathf.Clamp01(t / .012f) * Mathf.Clamp01((duration - t) / .022f);

    }
}
