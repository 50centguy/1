using System;
using UnityEngine;

namespace BorderRepair.RepairProps
{
    /// <summary>The sounds of the link into the operating table, made in code.</summary>
    internal static class SurgeryLinkSounds
    {
        const int Rate = 44100;
        static AudioClip scrape, tick, seat, drain, heart, tap, relay, whirr, locked, shut, pop, breath;
        static readonly AudioClip[] servos = new AudioClip[6];

        public static AudioClip Scrape => scrape != null ? scrape : scrape = Make("Link scrape", .6f, 1, (t, n) => n.high * Arc(t, .6f) * (.6f + .4f * Mathf.Sign(Mathf.Sin(t * 119))) * .22f);
        public static AudioClip Tick => tick != null ? tick : tick = Make("Link tick", .05f, 2, (t, n) => (Sin(2100, t) * .5f + n.white * .25f) * Mathf.Exp(-t * 130) * .5f);
        public static AudioClip Seat => seat != null ? seat : seat = Make("Link seat", .42f, 3, (t, n) => Thump(t, 72, 14) + n.high * 1.6f * Mathf.Exp(-t * 90));
        public static AudioClip Drain => drain != null ? drain : drain = Make("Link drain", .65f, 4, (t, n) => Slide(t, 240, 52, .65f) * .30f);
        public static AudioClip Heart => heart != null ? heart : heart = Make("Link heart", .5f, 5, (t, n) =>
            (Sin(52, t) * Mathf.Exp(-t * 22) + (t > .17f ? .7f * Sin(46, t - .17f) * Mathf.Exp(-(t - .17f) * 24) : 0)) * .8f);
        public static AudioClip Tap => tap != null ? tap : tap = Make("Link arm tap", .12f, 6, (t, n) => (Thump(t, 130, 40) + n.high * .8f * Mathf.Exp(-t * 90)) * .5f);
        public static AudioClip Relay => relay != null ? relay : relay = Make("Link relay", .25f, 7, (t, n) => (Thump(t, 95, 26) + n.high * 1.8f * Mathf.Exp(-t * 90)) * .45f);
        public static AudioClip Whirr => whirr != null ? whirr : whirr = Make("Link focus", .45f, 8, (t, n) => Motor(t, 90, 210, .45f, n) * .22f);
        public static AudioClip Locked => locked != null ? locked : locked = Make("Link locked", .34f, 9, (t, n) => t < .09f ? Sin(880, t) * Mathf.Exp(-t * 15) * .3f : Sin(1318, t) * Mathf.Exp(-(t - .09f) * 15) * .3f);
        public static AudioClip Shut => shut != null ? shut : shut = Make("Link shut", .36f, 10, (t, n) => Slide(t, 420, 60, .36f) * .3f);
        public static AudioClip Pop => pop != null ? pop : pop = Make("Link pop", .42f, 11, (t, n) => Thump(t, 64, 13) + n.high * 2f * Mathf.Exp(-t * 80));
        public static AudioClip Breath => breath != null ? breath : breath = Make("Link breath", .9f, 12, (t, n) => n.low * Arc(t, .9f) * Arc(t, .9f) * .55f);
        /// <summary>An arm taking up its channel; each a little higher than the one before.</summary>
        public static AudioClip Servo(int arm) => servos[arm] != null ? servos[arm] : servos[arm] = Make("Link servo " + arm, .22f, 20 + arm, (t, n) => Motor(t, 150 + arm * 16, 300 + arm * 34, .22f, n) * .30f);

        struct Noise { public float white, low, high; }

        static float Sin(float f, float t) => Mathf.Sin(t * f * 2 * Mathf.PI);
        static float Arc(float t, float length) => Mathf.Sin(Mathf.PI * t / length);
        static float Thump(float t, float f, float k) => Sin(f, t) * Mathf.Exp(-t * k) * .8f;
        static float Edge(float t, float length, float rise, float fall) => Mathf.Clamp01(t / rise) * Mathf.Clamp01((length - t) / fall);

        static float Slide(float t, float f0, float f1, float length)
        {
            // phase of an exponential sweep
            float r = Mathf.Log(f1 / f0) / length;
            return Mathf.Sin(2 * Mathf.PI * f0 * (Mathf.Exp(r * t) - 1) / r) * Edge(t, length, .01f, .12f);
        }

        static float Motor(float t, float f0, float f1, float length, Noise n)
        {
            float phase = f0 * t + (f1 - f0) * t * t / (2 * length), x = 0;
            foreach (int k in new[] { 1, 2, 3, 5 }) x += Mathf.Sin(2 * Mathf.PI * phase * k) / k;
            return (x * .7f + n.high * .4f) * Edge(t, length, .02f, .06f);
        }

        static AudioClip Make(string name, float length, int seed, Func<float, Noise, float> sample)
        {
            int count = (int)(Rate * length);
            var data = new float[count];
            var random = new System.Random(seed);
            float low = 0, high = 0;
            for (int i = 0; i < count; i++)
            {
                float white = (float)random.NextDouble() * 2 - 1;
                low += (white - low) * .10f;      // about 700 Hz
                high += (white - high) * .45f;    // about 4 kHz, less the low end
                data[i] = Mathf.Clamp(sample(i / (float)Rate, new Noise { white = white, low = low * 2.2f, high = high - low }), -1, 1);
            }
            for (int i = 0; i < 64 && i < count; i++) data[count - 1 - i] *= i / 64f;   // no click at the end
            var clip = AudioClip.Create(name, count, 1, Rate, false);
            clip.hideFlags = HideFlags.HideAndDontSave;
            clip.SetData(data, 0);
            return clip;
        }
    }
}
