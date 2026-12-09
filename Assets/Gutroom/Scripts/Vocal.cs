using System.Collections.Generic;
using UnityEngine;

namespace Gutroom
{
    /// <summary>
    /// A small vocal-tract synthesizer: glottal pulses with jitter, shimmer, vibrato and vocal-fry rasp,
    /// filtered through vowel formants, plus breath noise. Makes screams, shrieks, sobs, moans and gasps
    /// for male and female voices, and bone crunches.
    /// </summary>
    public static class Vocal
    {
        const int SR = 44100;
        public enum Kind { Scream, Shriek, Sob, Moan, Gasp, Gurgle }
        static readonly Dictionary<(Kind, bool), List<AudioClip>> bank = new Dictionary<(Kind, bool), List<AudioClip>>();
        public static readonly List<AudioClip> Crunches = new List<AudioClip>();

        // formant tables: (freq, bandwidth) for F1..F4
        static readonly float[][] AH = { new[] { 800f, 80 }, new[] { 1200f, 90 }, new[] { 2700f, 120 }, new[] { 3600f, 150 } };
        static readonly float[][] AE = { new[] { 680f, 70 }, new[] { 1750f, 90 }, new[] { 2500f, 120 }, new[] { 3600f, 150 } };
        static readonly float[][] EE = { new[] { 300f, 60 }, new[] { 2300f, 100 }, new[] { 3000f, 120 }, new[] { 3700f, 150 } };
        static readonly float[][] OH = { new[] { 480f, 70 }, new[] { 850f, 80 }, new[] { 2600f, 120 }, new[] { 3400f, 150 } };
        static readonly float[][] UH = { new[] { 600f, 80 }, new[] { 1100f, 90 }, new[] { 2500f, 120 }, new[] { 3500f, 150 } };

        public static void Init()
        {
            if (bank.Count > 0) return;
            float t0 = Time.realtimeSinceStartup;
            for (int g = 0; g < 2; g++)
            {
                bool male = g == 0;
                for (int i = 0; i < 6; i++) Add(Kind.Scream, male, Scream(male, i, false));
                for (int i = 0; i < 4; i++) Add(Kind.Shriek, male, Scream(male, 100 + i, true));
                for (int i = 0; i < 4; i++) Add(Kind.Sob, male, Sob(male, 200 + i));
                for (int i = 0; i < 5; i++) Add(Kind.Moan, male, Moan(male, 300 + i));
                for (int i = 0; i < 3; i++) Add(Kind.Gasp, male, Gasp(male, 400 + i));
                for (int i = 0; i < 3; i++) Add(Kind.Gurgle, male, Gurgle(male, 500 + i));
            }
            for (int i = 0; i < 6; i++) Crunches.Add(Crunch(600 + i));
            Debug.Log($"[Gutroom] vocal synth bank built in {Time.realtimeSinceStartup - t0:F2}s");
        }

        static void Add(Kind k, bool male, AudioClip c)
        {
            if (!bank.TryGetValue((k, male), out var l)) bank[(k, male)] = l = new List<AudioClip>();
            l.Add(c);
        }

        public static AudioClip Get(Kind k, bool male)
        {
            Init();
            var l = bank[(k, male)];
            return l[Random.Range(0, l.Count)];
        }

        public static AudioClip Crunch() { Init(); return Crunches[Random.Range(0, Crunches.Count)]; }

        // ------------------------------------------------------------ DSP helpers
        struct Biquad
        {
            float b0, b1, b2, a1, a2, x1, x2, y1, y2;
            public void BandPass(float f, float bw)
            {
                float w = 2 * Mathf.PI * Mathf.Clamp(f, 40, SR * 0.45f) / SR, q = Mathf.Max(0.5f, f / bw);
                float al = Mathf.Sin(w) / (2 * q), cs = Mathf.Cos(w), a0 = 1 + al;
                b0 = al / a0; b1 = 0; b2 = -al / a0; a1 = -2 * cs / a0; a2 = (1 - al) / a0;
            }
            public void HighPass(float f, float q = 0.707f)
            {
                float w = 2 * Mathf.PI * f / SR, al = Mathf.Sin(w) / (2 * q), cs = Mathf.Cos(w), a0 = 1 + al;
                b0 = (1 + cs) / 2 / a0; b1 = -(1 + cs) / a0; b2 = (1 + cs) / 2 / a0; a1 = -2 * cs / a0; a2 = (1 - al) / a0;
            }
            public void LowPass(float f, float q = 0.707f)
            {
                float w = 2 * Mathf.PI * f / SR, al = Mathf.Sin(w) / (2 * q), cs = Mathf.Cos(w), a0 = 1 + al;
                b0 = (1 - cs) / 2 / a0; b1 = (1 - cs) / a0; b2 = (1 - cs) / 2 / a0; a1 = -2 * cs / a0; a2 = (1 - al) / a0;
            }
            public float Run(float x)
            {
                float y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1; x1 = x; y2 = y1; y1 = y;
                return y;
            }
        }

        delegate void Frame(float t, out float f0, out float amp, out float breath, out float rasp, out float vowelMix);

        /// <summary>Core voice: f0/amp contour from a frame function, vowel interpolated between two formant sets.</summary>
        static float[] Voice(float len, int seed, bool male, float[][] vA, float[][] vB, Frame frame, float drive)
        {
            var rnd = new System.Random(seed * 7121 + (male ? 1 : 2));
            float R() => (float)(rnd.NextDouble() * 2 - 1);
            int n = (int)(len * SR);
            var o = new float[n];
            var fA = new Biquad[4];
            float fscale = male ? 1f : 1.17f;
            float phase = 0, jit = 0, shim = 0, prevPulse = 0;
            int period = 0;
            float spectralTilt = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                frame(t, out float f0, out float amp, out float breath, out float rasp, out float mix);
                if ((i & 63) == 0)
                {
                    jit += (R() * 0.02f - jit) * 0.3f;
                    shim += (R() * 0.15f - shim) * 0.3f;
                    for (int k = 0; k < 4; k++)
                    {
                        float f = Mathf.Lerp(vA[k][0], vB[k][0], mix) * fscale;
                        // in a scream the jaw opens and F1 rides up toward the pitch
                        if (k == 0) f = Mathf.Max(f, f0 * 1.05f);
                        fA[k].BandPass(f, Mathf.Lerp(vA[k][1], vB[k][1], mix) * (1.3f + rasp));
                    }
                }
                float f0j = f0 * (1 + jit);
                phase += f0j / SR;
                if (phase >= 1) { phase -= 1; period++; }
                // Rosenberg-ish glottal pulse; its derivative excites the tract
                float oq = 0.6f;
                float g = phase < oq ? 0.5f * (1 - Mathf.Cos(Mathf.PI * phase / oq)) : Mathf.Cos(Mathf.PI * (phase - oq) / (2 * (1 - oq)));
                if (phase >= oq && phase - oq > (1 - oq)) g = 0;
                float dg = g - prevPulse; prevPulse = g;
                // period doubling / fry: alternate pulses louder and softer
                float sub = (period & 1) == 0 ? 1f : 1f - rasp * 0.8f;
                float src = dg * 40f * sub * (1 + shim) * amp;
                src += R() * breath * amp * 0.35f;
                spectralTilt += (src - spectralTilt) * 0.6f;
                float y = 0;
                float[] gains = { 1f, 0.7f, 0.35f, 0.18f };
                for (int k = 0; k < 4; k++) y += fA[k].Run(spectralTilt) * gains[k];
                o[i] = y;
            }
            Normalize(o, drive);
            return o;
        }

        static void Normalize(float[] o, float drive)
        {
            float peak = 1e-5f;
            foreach (var v in o) peak = Mathf.Max(peak, Mathf.Abs(v));
            for (int i = 0; i < o.Length; i++)
            {
                float x = o[i] / peak * drive;
                o[i] = (float)System.Math.Tanh(x) / (float)System.Math.Tanh(drive) * 0.92f;
            }
            int fade = Mathf.Min(400, o.Length / 4);
            for (int i = 0; i < fade; i++) { o[i] *= i / (float)fade; o[o.Length - 1 - i] *= i / (float)fade; }
        }

        static AudioClip Clip(string name, float[] d)
        {
            var c = AudioClip.Create(name, d.Length, 1, SR, false);
            c.SetData(d, 0);
            return c;
        }

        static float Env(float t, float a, float len, float r) => Mathf.Clamp01(t / a) * Mathf.Clamp01((len - t) / r);

        // ------------------------------------------------------------ voices
        static AudioClip Scream(bool male, int seed, bool shriek)
        {
            var rnd = new System.Random(seed);
            float Rv(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            float len = shriek ? Rv(0.9f, 1.5f) : Rv(1.1f, 2.1f);
            float peak = male ? Rv(shriek ? 430 : 300, shriek ? 560 : 420) : Rv(shriek ? 780 : 560, shriek ? 1050 : 760);
            float start = peak * Rv(0.55f, 0.75f);
            float vib = Rv(4.5f, 7.5f), vibD = Rv(0.015f, 0.04f);
            float crack = Rv(0.3f, 0.7f) * len;
            bool breaks = rnd.NextDouble() < 0.6;
            var vA = rnd.NextDouble() < 0.5 ? AH : AE;
            var vB = shriek ? EE : rnd.NextDouble() < 0.5 ? AH : OH;
            var d = Voice(len, seed, male, vA, vB, (float t, out float f0, out float amp, out float breath, out float rasp, out float mix) =>
            {
                float rise = 1 - Mathf.Exp(-t * 14f);
                f0 = Mathf.Lerp(start, peak, rise) * (1 - 0.18f * Mathf.Clamp01((t - len * 0.6f) / (len * 0.4f)));
                f0 *= 1 + Mathf.Sin(t * vib * 6.283f) * vibD * Mathf.Clamp01(t * 3);
                if (breaks && t > crack && t < crack + 0.08f) f0 *= 1.35f;   // voice break
                amp = Env(t, 0.04f, len, 0.35f) * (0.85f + 0.15f * Mathf.Sin(t * 3.1f));
                breath = shriek ? 0.6f : 0.45f;
                rasp = Mathf.Clamp01(0.35f + 0.4f * Mathf.Sin(t * 2.3f + seed));
                mix = Mathf.Clamp01(t / len * 1.3f);
            }, shriek ? 3.2f : 2.6f);
            return Clip((shriek ? "shriek" : "scream") + seed, d);
        }

        static AudioClip Sob(bool male, int seed)
        {
            var rnd = new System.Random(seed);
            float Rv(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            int bursts = rnd.Next(3, 6);
            float len = bursts * 0.42f + 0.3f;
            float baseF = male ? Rv(170, 240) : Rv(300, 420);
            var d = Voice(len, seed, male, UH, OH, (float t, out float f0, out float amp, out float breath, out float rasp, out float mix) =>
            {
                float bt = (t % 0.42f) / 0.42f;
                int bi = (int)(t / 0.42f);
                float hic = bt < 0.12f ? 0f : Mathf.Sin(Mathf.PI * (bt - 0.12f) / 0.88f);
                f0 = baseF * (1.25f - 0.3f * bt) * (1 + 0.05f * Mathf.Sin(t * 37f));
                amp = (bi < bursts ? hic : 0) * (1 - 0.1f * bi);
                breath = 0.9f;
                rasp = 0.5f;
                mix = bt;
            }, 2f);
            // a sharp inhale at the start of every burst
            var r2 = new System.Random(seed + 9);
            for (int b = 0; b < bursts; b++)
            {
                int s0 = (int)(b * 0.42f * SR);
                float lp = 0;
                for (int i = 0; i < (int)(0.05f * SR) && s0 + i < d.Length; i++)
                {
                    float n = (float)(r2.NextDouble() * 2 - 1);
                    lp += (n - lp) * 0.3f;
                    d[s0 + i] += lp * 0.5f * Mathf.Sin(Mathf.PI * i / (0.05f * SR));
                }
            }
            return Clip("sob" + seed, d);
        }

        static AudioClip Moan(bool male, int seed)
        {
            var rnd = new System.Random(seed);
            float Rv(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            float len = Rv(1.2f, 2.4f);
            float baseF = male ? Rv(95, 135) : Rv(180, 250);
            float rise = Rv(1.1f, 1.5f);
            var d = Voice(len, seed, male, UH, OH, (float t, out float f0, out float amp, out float breath, out float rasp, out float mix) =>
            {
                float u = t / len;
                f0 = baseF * Mathf.Lerp(rise, 0.85f, u) * (1 + 0.02f * Mathf.Sin(t * 5.5f * 6.283f));
                amp = Env(t, 0.25f, len, 0.6f);
                breath = 1.1f;
                rasp = 0.75f;
                mix = u;
            }, 1.6f);
            return Clip("moan" + seed, d);
        }

        static AudioClip Gasp(bool male, int seed)
        {
            var rnd = new System.Random(seed);
            float len = 0.45f + (float)rnd.NextDouble() * 0.25f;
            var d = Voice(len, seed, male, AH, UH, (float t, out float f0, out float amp, out float breath, out float rasp, out float mix) =>
            {
                f0 = male ? 180 : 330;
                amp = Env(t, 0.06f, len, 0.25f) * 0.4f;
                breath = 6f;
                rasp = 0.2f;
                mix = t / len;
            }, 1.4f);
            return Clip("gasp" + seed, d);
        }

        static AudioClip Gurgle(bool male, int seed)
        {
            var rnd = new System.Random(seed);
            float len = 1.2f + (float)rnd.NextDouble() * 0.8f;
            float rate = 9 + (float)rnd.NextDouble() * 6;
            var d = Voice(len, seed, male, OH, UH, (float t, out float f0, out float amp, out float breath, out float rasp, out float mix) =>
            {
                float bub = 0.5f + 0.5f * Mathf.Sin(t * rate * 6.283f + Mathf.Sin(t * 23f) * 2f);
                f0 = (male ? 90 : 170) * (1 + 0.3f * bub);
                amp = Env(t, 0.1f, len, 0.4f) * (0.3f + 0.7f * bub * bub);
                breath = 1.5f;
                rasp = 1f;
                mix = bub;
            }, 2.2f);
            return Clip("gurgle" + seed, d);
        }

        /// <summary>Bone breaking: a dense burst of dry cracks with a woody body, a low thump and a wet tail.</summary>
        static AudioClip Crunch(int seed)
        {
            var rnd = new System.Random(seed);
            float R() => (float)(rnd.NextDouble() * 2 - 1);
            float len = 0.55f;
            int n = (int)(len * SR);
            var o = new float[n];
            var hp = new Biquad(); hp.HighPass(1800);
            var body = new Biquad(); body.BandPass(700 + (float)rnd.NextDouble() * 500, 250);
            var low = new Biquad(); low.LowPass(160);
            var wet = new Biquad(); wet.BandPass(400, 200);
            float crack = 0, lpN = 0;
            int cracks = 18 + rnd.Next(18);
            float spread = 0.06f + (float)rnd.NextDouble() * 0.12f;
            var at = new float[cracks];
            for (int c = 0; c < cracks; c++) at[c] = Mathf.Pow((float)rnd.NextDouble(), 1.8f) * spread;
            System.Array.Sort(at);
            int ci = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                while (ci < cracks && at[ci] <= t) { crack += R() * (1.5f - ci / (float)cracks); ci++; }
                crack *= 0.93f;
                float sharp = hp.Run(crack + R() * crack * 0.5f) * 1.6f;
                float woody = body.Run(crack) * 3f;
                float thump = low.Run(R()) * Mathf.Exp(-t * 30f) * 6f + Mathf.Sin(2 * Mathf.PI * (70 - 40 * t) * t) * Mathf.Exp(-t * 25f) * 0.6f;
                lpN += (R() - lpN) * 0.08f;
                float squish = wet.Run(lpN) * Mathf.Exp(-(t - 0.05f) * (t - 0.05f) * 60f) * 3f * (0.5f + 0.5f * Mathf.Sin(t * 90f));
                o[i] = sharp + woody + thump + squish;
            }
            Normalize(o, 2f);
            return Clip("crunch" + seed, o);
        }
    }
}
