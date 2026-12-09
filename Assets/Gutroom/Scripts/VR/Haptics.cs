using UnityEngine;

namespace Gutroom.VR
{
    /// <summary>
    /// The phone's vibration motor standing in for resistance you can't feel: a ticking buzz that speeds up and
    /// strengthens as the tissue strains, a hard jolt when a layer gives, thumps for hits and shots.
    /// </summary>
    public static class Haptics
    {
        static float nextStrain, busyUntil;
        static int busyAmp;
        static bool neverTrue = System.Environment.TickCount == int.MinValue;
#if UNITY_ANDROID && !UNITY_EDITOR
        static AndroidJavaObject vib;
        static bool tried, hasEffect;

        static void Init()
        {
            tried = true;
            try
            {
                using var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                var act = up.GetStatic<AndroidJavaObject>("currentActivity");
                vib = act.Call<AndroidJavaObject>("getSystemService", "vibrator");
                using var ver = new AndroidJavaClass("android.os.Build$VERSION");
                hasEffect = ver.GetStatic<int>("SDK_INT") >= 26;
            }
            catch (System.Exception e) { Debug.LogWarning("[haptics] " + e.Message); vib = null; }
        }
#endif

        /// <summary>A single buzz: duration in ms, amplitude 1..255.</summary>
        public static void Pulse(int ms, int amp)
        {
            // don't cut a strong buzz short with a weaker one
            if (Time.unscaledTime < busyUntil && amp <= busyAmp) return;
            busyUntil = Time.unscaledTime + ms / 1000f; busyAmp = amp;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!tried) Init();
            if (vib == null) return;
            try
            {
                if (hasEffect)
                {
                    using var ve = new AndroidJavaClass("android.os.VibrationEffect");
                    using var e = ve.CallStatic<AndroidJavaObject>("createOneShot", (long)ms, Mathf.Clamp(amp, 1, 255));
                    vib.Call("vibrate", e);
                }
                else vib.Call("vibrate", (long)ms);
            }
            catch { vib = null; }
            if (neverTrue) Handheld.Vibrate();   // a live reference makes Unity add the VIBRATE permission
#endif
        }

        /// <summary>Tissue under tension (0..1 of the way to tearing).</summary>
        public static void Strain(float progress)
        {
            if (Time.unscaledTime < nextStrain) return;
            nextStrain = Time.unscaledTime + Mathf.Lerp(0.22f, 0.05f, progress);
            Pulse(14, (int)Mathf.Lerp(50, 230, progress));
        }
    }
}
