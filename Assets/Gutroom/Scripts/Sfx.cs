using UnityEngine;

namespace Gutroom
{
    /// <summary>Procedurally synthesized sound effects (no audio assets needed).</summary>
    public static class Sfx
    {
        public static AudioClip Gunshot, Splat, Rip, Slice, Thud, Squelch, Whoosh;
        const int SR = 44100;

        public static void Init()
        {
            if (Gunshot) return;
            Gunshot = Gen("gunshot", 0.6f, 1, (t, n, s) =>
            {
                s.lp += (n - s.lp) * 0.35f;
                return s.lp * Mathf.Exp(-t * 20f) * 0.9f + Mathf.Sin(2 * Mathf.PI * 55 * t) * Mathf.Exp(-t * 9f) * 0.7f + n * Mathf.Exp(-t * 90f) * 0.6f;
            });
            Splat = Gen("splat", 0.35f, 2, (t, n, s) =>
            {
                s.lp += (n - s.lp) * 0.07f;
                float env = Mathf.Exp(-t * 12f) * (1 - Mathf.Exp(-t * 400f));
                float wob = 0.55f + 0.45f * Mathf.Sin(2 * Mathf.PI * (20 + 40 * t) * t);
                return s.lp * env * 4f * wob + Mathf.Sin(2 * Mathf.PI * 85 * t) * Mathf.Exp(-t * 18f) * 0.5f;
            });
            Squelch = Gen("squelch", 0.6f, 3, (t, n, s) =>
            {
                s.lp += (n - s.lp) * 0.05f;
                float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.6f)) * Mathf.Exp(-t * 3f);
                float gurgle = 0.5f + 0.5f * Mathf.Sin(2 * Mathf.PI * (11 + 9 * Mathf.Sin(t * 13)) * t);
                return s.lp * env * 5f * gurgle;
            });
            Rip = Gen("rip", 0.75f, 4, (t, n, s) =>
            {
                float env = Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.75f)), 0.6f);
                if (s.rnd.NextDouble() < 0.004 + 0.04 * env) s.crack = (float)(s.rnd.NextDouble() * 2 - 1);
                s.crack *= 0.985f;
                s.lp += (s.crack + n * 0.2f - s.lp) * 0.3f;
                s.lp2 += (n - s.lp2) * 0.04f;
                return s.lp * env * 2f + s.lp2 * env * 2.5f;
            });
            Slice = Gen("slice", 0.3f, 5, (t, n, s) =>
            {
                s.lp += (n - s.lp) * 0.5f; s.lp2 += (s.lp - s.lp2) * 0.08f;
                float env = Mathf.Exp(-t * 14f) * (1 - Mathf.Exp(-t * 600f));
                return (s.lp - s.lp2) * env * 2f + Mathf.Sin(2 * Mathf.PI * 120 * t) * Mathf.Exp(-t * 30f) * 0.3f;
            });
            Thud = Gen("thud", 0.3f, 6, (t, n, s) =>
            {
                s.lp += (n - s.lp) * 0.04f;
                return Mathf.Sin(2 * Mathf.PI * (90 - 120 * t) * t) * Mathf.Exp(-t * 16f) + s.lp * Mathf.Exp(-t * 25f) * 3f;
            });
            Whoosh = Gen("whoosh", 0.25f, 7, (t, n, s) =>
            {
                float k = 0.05f + 0.3f * Mathf.Sin(Mathf.PI * t / 0.25f);
                s.lp += (n - s.lp) * k; s.lp2 += (s.lp - s.lp2) * 0.05f;
                return (s.lp - s.lp2) * Mathf.Pow(Mathf.Sin(Mathf.PI * t / 0.25f), 2f) * 1.5f;
            });
        }

        class St { public float lp, lp2, crack; public System.Random rnd; }

        static AudioClip Gen(string name, float len, int seed, System.Func<float, float, St, float> f)
        {
            int n = (int)(len * SR);
            var d = new float[n];
            var st = new St { rnd = new System.Random(seed * 7919) };
            float peak = 0.0001f;
            for (int i = 0; i < n; i++)
            {
                float noise = (float)(st.rnd.NextDouble() * 2 - 1);
                d[i] = f(i / (float)SR, noise, st);
                peak = Mathf.Max(peak, Mathf.Abs(d[i]));
            }
            float g = 0.9f / peak;
            for (int i = 0; i < n; i++) d[i] *= g;
            // tiny fade-out to avoid clicks
            for (int i = Mathf.Max(0, n - 200); i < n; i++) d[i] *= (n - i) / 200f;
            var c = AudioClip.Create(name, n, 1, SR, false);
            c.SetData(d, 0);
            return c;
        }

        public static AudioClip Crunch() => Vocal.Crunch();

        public static AudioSource Play(AudioClip c, Vector3 pos, float vol = 1f, float pitchVar = 0.12f, bool spatial = true)
        {
            if (!c) return null;
            var go = new GameObject("sfx");
            go.transform.position = pos;
            var a = go.AddComponent<AudioSource>();
            a.clip = c;
            a.volume = vol;
            a.pitch = 1f + Random.Range(-pitchVar, pitchVar);
            a.spatialBlend = spatial ? 1f : 0f;
            a.minDistance = 1.5f;
            a.maxDistance = 40f;
            a.rolloffMode = AudioRolloffMode.Logarithmic;
            a.Play();
            Object.Destroy(go, c.length / a.pitch + 0.1f);
            return a;
        }
    }
}
