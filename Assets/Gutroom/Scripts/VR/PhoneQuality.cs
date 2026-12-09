using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Gutroom.VR
{
    /// <summary>
    /// Rendering budget for two eyes on a phone. The anatomy, wounds and tearing are untouched; what scales is
    /// eye resolution, anti-aliasing, shadows from the room lights, SSAO and the post stack. Film grain,
    /// vignette and chromatic aberration are always off in the headset (they shimmer or double up in stereo).
    /// </summary>
    public static class PhoneQuality
    {
        public static float EyeScale = 0.8f;
        public static int Msaa = 1;
        public static bool Post = true, Shadows = true;

        public static void Apply(int q)
        {
            bool phone = Application.platform == RuntimePlatform.Android;
            EyeScale = q == 0 ? 0.6f : q == 1 ? 0.8f : 1f;
            Msaa = q == 2 ? 2 : 1;
            Post = q > 0;
            Shadows = q > 0;
            if (!phone && !VRMode.Sim) { EyeScale = 1f; Msaa = 2; Post = true; Shadows = true; q = 2; }

            Application.targetFrameRate = phone ? 60 : -1;
            QualitySettings.vSyncCount = phone ? 0 : 1;

            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                urp.shadowDistance = q == 2 ? 20f : 10f;
                urp.shadowCascadeCount = 1;
                // SSAO is a full-screen pass per eye: only on High
                var f = typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", BindingFlags.NonPublic | BindingFlags.Instance);
                if (f?.GetValue(urp) is ScriptableRendererData[] list)
                    foreach (var rd in list)
                        if (rd) foreach (var feat in rd.rendererFeatures) if (feat && feat.name == "SSAO") feat.SetActive(q == 2);
            }

            // point/spot light shadows are the big cost (a cube map each); keep the main light's
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type != LightType.Directional && l.shadows != LightShadows.None)
                    l.shadows = q == 2 ? LightShadows.Soft : q == 1 ? LightShadows.Hard : LightShadows.None;

            foreach (var vol in Object.FindObjectsByType<Volume>(FindObjectsSortMode.None))
            {
                var p = vol.profile;
                if (!p) continue;
                if (p.TryGet<FilmGrain>(out var fg)) fg.active = false;
                if (p.TryGet<Vignette>(out var vg)) vg.active = false;
                if (p.TryGet<ChromaticAberration>(out var ca)) ca.active = false;
                if (p.TryGet<Bloom>(out var bl)) bl.active = q == 2;
            }
        }
    }
}
