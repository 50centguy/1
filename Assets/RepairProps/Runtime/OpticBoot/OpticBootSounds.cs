using UnityEngine;

namespace BorderRepair.RepairProps
{
    /// <summary>The few sounds the boot adds over VisorColdStart.wav, made in code: a relay tick per test line, the link
    /// breaking up, the lock, and the cold iris motor.</summary>
    public static class OpticBootSounds
    {
        const int Rate = 44100;
        static AudioClip tick, fault, locked, iris;

        public static AudioClip Tick => tick != null ? tick : tick = Make("Optic tick", .05f, 11, (t, n) =>
            (Mathf.Sin(t * 6.2832f * 2100f) * .5f + n * .5f) * Mathf.Exp(-t * 130f) * .5f);

        public static AudioClip Fault => fault != null ? fault : fault = Make("Optic fault", .62f, 12, (t, n) =>
        {
            float slot = Mathf.Floor(t * 22f);
            float gate = HudMotion.Noise(slot * 3.7f + 1.3f) > .30f ? 1f : .05f;
            float buzz = Mathf.Sign(Mathf.Sin(t * 6.2832f * (70f + 90f * HudMotion.Noise(slot)))) * .40f;
            float crushed = Mathf.Round(n * 4f) / 4f * .35f;
            return (buzz + crushed) * gate * (1f - t / .62f * .5f) * .5f;
        });

        public static AudioClip Locked => locked != null ? locked : locked = Make("Optic lock", .26f, 13, (t, n) =>
        {
            float f = t < .09f ? 880f : 1318f, local = t < .09f ? t : t - .09f;
            return Mathf.Sin(t * 6.2832f * f) * Mathf.Exp(-local * 17f) * .30f;
        });

        public static AudioClip Iris => iris != null ? iris : iris = Make("Optic iris motor", 1.2f, 14, (t, n) =>
        {
            // two short pulls, then the run (OpticBootView.ApertureAt)
            bool on = t < .14f || t > .34f && t < .42f || t > .56f && t < 1.16f;
            if (!on) return 0;
            float f = Mathf.Lerp(170f, 520f, t > .56f ? (t - .56f) / .60f : t / .42f);
            float tooth = Mathf.Repeat(t * f, 1f) * 2f - 1f;
            float edge = t > .56f ? Mathf.Clamp01((t - .56f) * 30f) * Mathf.Clamp01((1.16f - t) * 10f) : 1f;
            return (tooth * .20f + n * .10f) * edge;
        });

        static AudioClip Make(string name, float length, int seed, System.Func<float, float, float> sample)
        {
            int count = (int)(Rate * length);
            var data = new float[count];
            var random = new System.Random(seed);
            for (int i = 0; i < count; i++)
                data[i] = Mathf.Clamp(sample(i / (float)Rate, (float)random.NextDouble() * 2f - 1f), -1f, 1f);
            for (int i = 0; i < 64 && i < count; i++) data[count - 1 - i] *= i / 64f;   // no click at the end
            var clip = AudioClip.Create(name, count, 1, Rate, false);
            clip.hideFlags = HideFlags.HideAndDontSave;
            clip.SetData(data, 0);
            return clip;
        }
    }
}
