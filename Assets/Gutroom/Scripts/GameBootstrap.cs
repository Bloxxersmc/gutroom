using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Gutroom
{
    /// <summary>The only object in the scene: builds the whole game at startup.</summary>
    public class GameBootstrap : MonoBehaviour
    {
        public static GameBootstrap I;
        public List<Room> rooms;

        void Awake()
        {
            I = this;
            QualitySettings.vSyncCount = 1;
            Physics.defaultSolverIterations = 12;
            Physics.defaultSolverVelocityIterations = 4;
            Physics.defaultMaxDepenetrationVelocity = 4f;
            Time.fixedDeltaTime = 1f / 75f;
            Sfx.Init();
            Vocal.Init();

            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.2f, 0.19f, 0.18f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.012f;
            RenderSettings.fogColor = new Color(0.06f, 0.055f, 0.05f);
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;

            var level = new GameObject("Level");
            rooms = LevelBuilder.Build(level.transform, out var spawn, out var spawnYaw);
            PostFx();
            var player = PlayerController.Spawn(spawn, spawnYaw);
            new GameObject("Ollama").AddComponent<OllamaClient>();
            new GameObject("Voice").AddComponent<Voice>();
            new GameObject("HUD").AddComponent<Hud>();
            if (VR.VRMode.Wanted()) VR.VRMode.Boot(player);
            SpawnBots();

            foreach (var a in System.Environment.GetCommandLineArgs())
                if (a == "-gutroomtest") { if (VR.VRMode.Sim) gameObject.AddComponent<VR.VRTest>(); else gameObject.AddComponent<AutoTest>(); }
        }

        IEnumerator Start()
        {
            yield return null;
            yield return null;
            foreach (var p in LevelBuilder.Probes) if (p) p.RenderProbe();
        }

        void SpawnBots()
        {
            var spots = new (string room, Vector3 pos)[]
            {
                ("living room", new Vector3(3.5f, 0, 2.2f)),
                ("living room", new Vector3(5.5f, 0, 4.2f)),
                ("kitchen", new Vector3(11f, 0, 1.4f)),
                ("bedroom", new Vector3(3.2f, 0, 10.5f)),
                ("bathroom", new Vector3(7.5f, 0, 10.8f)),
                ("office", new Vector3(10.8f, 0, 11.2f)),
            };
            foreach (var s in spots)
                Bot.Spawn(Personas.Random(), s.pos, Random.Range(0, 360f), rooms.Find(r => r.name == s.room));
        }

        public Room RoomAt(Vector3 p)
        {
            foreach (var r in rooms) if (r.Contains(p)) return r;
            Room best = rooms[0]; float bd = float.MaxValue;
            foreach (var r in rooms) { float d = Vector3.Distance(r.Center, Util.Flat(p)); if (d < bd) { bd = d; best = r; } }
            return best;
        }

        static void PostFx()
        {
            var go = new GameObject("PostFX");
            var vol = go.AddComponent<Volume>();
            vol.isGlobal = true;
            var prof = ScriptableObject.CreateInstance<VolumeProfile>();
            vol.profile = prof;
            var tm = prof.Add<Tonemapping>(true); tm.mode.Override(TonemappingMode.ACES);
            var bloom = prof.Add<Bloom>(true); bloom.intensity.Override(0.7f); bloom.threshold.Override(1.1f); bloom.clamp.Override(6f); bloom.scatter.Override(0.7f);
            var vig = prof.Add<Vignette>(true); vig.intensity.Override(0.28f); vig.smoothness.Override(0.5f);
            var ca = prof.Add<ColorAdjustments>(true);
            ca.postExposure.Override(1.1f); ca.contrast.Override(12f); ca.saturation.Override(-5f); ca.colorFilter.Override(new Color(1f, 0.96f, 0.9f));
            var fg = prof.Add<FilmGrain>(true); fg.type.Override(FilmGrainLookup.Medium1); fg.intensity.Override(0.35f);
            var chr = prof.Add<ChromaticAberration>(true); chr.intensity.Override(0.12f);
        }
    }
}
