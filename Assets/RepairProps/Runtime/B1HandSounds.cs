using System.Collections.Generic;
using UnityEngine;

namespace BorderRepair.RepairProps
{
    public enum B1HandSound { Flint, Flame, Crackle, Exhale, Sip, Crumple, Clink, Plop, Boil, Stream, Stub, Switch }

    // What the hand does, synthesised once on first use like B1FiddleSounds (no recordings). The loops (crackle, boil,
    // stream) fold their last tenth of a second over their start so they repeat without a click.
    public static class B1HandSounds
    {
        const int Rate = 22050;
        static readonly Dictionary<B1HandSound, AudioClip> clips = new Dictionary<B1HandSound, AudioClip>();

        public static bool Loops(B1HandSound s) => s == B1HandSound.Crackle || s == B1HandSound.Boil || s == B1HandSound.Stream;

        public static AudioClip Get(B1HandSound s)
        {
            if (clips.TryGetValue(s, out var c) && c != null) return c;
            var rng = new System.Random(101 + (int)s);
            float N() => (float)rng.NextDouble() * 2 - 1;
            float U() => (float)rng.NextDouble();
            float[] d;
            switch (s)
            {
                case B1HandSound.Flint:
                    // the thumb drags the wheel over the flint, then the click of it stopping
                    d = new float[Rate / 4];
                    {
                        float hp = 0, prev = 0;
                        for (int i = 0; i < d.Length; i++)
                        {
                            float t = i / (float)Rate, x = N();
                            hp = .8f * (hp + x - prev); prev = x;
                            float drag = t < .07f ? Mathf.Sin(t / .07f * Mathf.PI) : 0;
                            float grit = U() < .08f ? 1.8f : 1;
                            d[i] = hp * .45f * drag * grit + Mathf.Sin(t * 2 * Mathf.PI * 3100) * .35f * Mathf.Exp(-(t - .075f) * 90) * (t > .075f ? 1 : 0);
                        }
                    }
                    break;
                case B1HandSound.Flame:
                    d = new float[Rate * 6 / 10];
                    {
                        float lp = 0;
                        for (int i = 0; i < d.Length; i++)
                        {
                            float t = i / (float)Rate; lp += (N() - lp) * .06f;
                            d[i] = lp * 1.6f * Mathf.Clamp01(t / .03f) * Mathf.Exp(-t * 4.5f);
                        }
                    }
                    break;
                case B1HandSound.Crackle:
                    // paper and tobacco catching as the ember is drawn: sparse ticks over a breath of hiss
                    d = new float[Rate * 2];
                    {
                        float lp = 0;
                        for (int i = 0; i < d.Length; i++) { lp += (N() - lp) * .02f; d[i] = lp * .25f; }
                        int ticks = 70;
                        for (int k = 0; k < ticks; k++)
                        {
                            int at = (int)(U() * d.Length); float a = .15f + .35f * U(); float f0 = 1500 + 2500 * U();
                            for (int i = 0; i < Rate / 200 && at + i < d.Length; i++) { float t = i / (float)Rate; d[at + i] += (N() * .6f + Mathf.Sin(2 * Mathf.PI * f0 * t) * .4f) * a * Mathf.Exp(-t * 900); }
                        }
                    }
                    break;
                case B1HandSound.Exhale:
                    d = new float[Rate * 3 / 2];
                    {
                        float lp = 0, bp = 0;
                        for (int i = 0; i < d.Length; i++)
                        {
                            float t = i / (float)Rate, x = N();
                            lp += (x - lp) * .25f; bp += (lp - bp) * .08f;
                            float env = Mathf.Clamp01(t / .12f) * Mathf.Clamp01((1.5f - t) / .9f);
                            d[i] = (lp - bp) * .9f * env;
                        }
                    }
                    break;
                case B1HandSound.Sip:
                    // a short slurp off the rim, then the swallow
                    d = new float[Rate * 7 / 10];
                    {
                        float lp = 0;
                        for (int i = 0; i < d.Length; i++)
                        {
                            float t = i / (float)Rate; float a = Mathf.Lerp(.05f, .35f, Mathf.Clamp01(t / .25f));
                            lp += (N() - lp) * a;
                            float slurp = t < .3f ? lp * .5f * Mathf.Sin(t / .3f * Mathf.PI) : 0;
                            float gulp = t > .42f ? Mathf.Sin(2 * Mathf.PI * (190 - 90 * (t - .42f)) * (t - .42f)) * .55f * Mathf.Exp(-(t - .42f) * 14) : 0;
                            d[i] = slurp + gulp;
                        }
                    }
                    break;
                case B1HandSound.Crumple:
                    d = new float[Rate * 7 / 10];
                    {
                        float hp = 0, prev = 0;
                        for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate, x = N(); hp = .7f * (hp + x - prev); prev = x; d[i] = hp * .12f * Mathf.Clamp01((.7f - t) / .3f); }
                        for (int k = 0; k < 45; k++)
                        {
                            int at = (int)(U() * d.Length * .85f); float a = .2f + .5f * U();
                            for (int i = 0; i < Rate / 60 && at + i < d.Length; i++) { float t = i / (float)Rate; d[at + i] += N() * a * Mathf.Exp(-t * 260); }
                        }
                    }
                    break;
                case B1HandSound.Clink:
                    // enamel set down on a hard top
                    d = new float[Rate * 35 / 100];
                    for (int i = 0; i < d.Length; i++)
                    {
                        float t = i / (float)Rate;
                        d[i] = (Mathf.Sin(2 * Mathf.PI * 2350 * t) * .5f + Mathf.Sin(2 * Mathf.PI * 3720 * t) * .3f + Mathf.Sin(2 * Mathf.PI * 5230 * t) * .15f) * Mathf.Exp(-t * 26)
                               + N() * .3f * Mathf.Exp(-t * 400);
                    }
                    break;
                case B1HandSound.Plop:
                    d = new float[Rate * 18 / 100];
                    for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate; d[i] = Mathf.Sin(2 * Mathf.PI * (520 - 1400 * t) * t) * .5f * Mathf.Exp(-t * 30) + N() * .05f * Mathf.Exp(-t * 60); }
                    break;
                case B1HandSound.Boil:
                    // the element ticking under the water and the first bubbles: the kettle sets the volume and pitch by heat
                    d = new float[Rate * 3];
                    {
                        float lp = 0, lp2 = 0;
                        for (int i = 0; i < d.Length; i++) { lp += (N() - lp) * .03f; lp2 += (lp - lp2) * .05f; d[i] = lp2 * 2.2f + lp * .25f; }
                        for (int k = 0; k < 90; k++)
                        {
                            int at = (int)(U() * d.Length); float f0 = 260 + 500 * U(); float a = .08f + .2f * U();
                            for (int i = 0; i < Rate / 25 && at + i < d.Length; i++) { float t = i / (float)Rate; d[at + i] += Mathf.Sin(2 * Mathf.PI * (f0 * t + 2600 * t * t)) * a * Mathf.Exp(-t * 55); }
                        }
                    }
                    break;
                case B1HandSound.Stream:
                    d = new float[Rate * 2];
                    {
                        float lp = 0, prev = 0, hp = 0;
                        for (int i = 0; i < d.Length; i++)
                        {
                            float t = i / (float)Rate, x = N(); lp += (x - lp) * .35f; hp = .96f * (hp + lp - prev); prev = lp;
                            d[i] = hp * .45f * (1 + .25f * Mathf.Sin(t * 2 * Mathf.PI * 7.3f));
                        }
                    }
                    break;
                case B1HandSound.Stub:
                    d = new float[Rate * 4 / 10];
                    {
                        float hp = 0, prev = 0;
                        for (int i = 0; i < d.Length; i++)
                        {
                            float t = i / (float)Rate, x = N(); hp = .9f * (hp + x - prev); prev = x;
                            d[i] = hp * .35f * Mathf.Exp(-t * 9) * (U() < .15f ? 1.7f : 1) + (t < .05f ? N() * .3f * (1 - t / .05f) : 0);
                        }
                    }
                    break;
                default: // Switch: a rocker clicking over
                    d = new float[Rate / 10];
                    for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate; d[i] = (N() * .5f + Mathf.Sin(2 * Mathf.PI * 1250 * t) * .5f) * Mathf.Exp(-t * 180) + N() * .3f * Mathf.Exp(-(t - .025f) * (t - .025f) * 6e5f); }
                    break;
            }
            if (Loops(s)) d = Folded(d, Rate / 10);
            c = AudioClip.Create("B1 hand - " + s, d.Length, 1, Rate, false);
            c.SetData(d, 0);
            clips[s] = c;
            return c;
        }

        // The tail faded over the head, the tail cut off: the loop's end runs into its start.
        static float[] Folded(float[] d, int fade)
        {
            var o = new float[d.Length - fade];
            System.Array.Copy(d, o, o.Length);
            for (int i = 0; i < fade; i++)
            {
                float k = i / (float)fade;
                o[i] = d[i] * k + d[o.Length + i] * (1 - k);
            }
            return o;
        }
    }
}
