using UnityEngine;

namespace Gutroom
{
    /// <summary>Arterial spray that pulses with the bot's heartbeat and fades once the heart stops.</summary>
    public class SpurtControl : MonoBehaviour
    {
        public ParticleSystem ps;
        public Bot heart;
        public float until;
        bool stopping;

        void Update()
        {
            if (stopping) return;
            if (heart && !heart.alive) until = Mathf.Min(until, Time.time + 2.5f);
            if (Time.time > until)
            {
                stopping = true;
                var em0 = ps.emission; em0.enabled = false;
                Destroy(gameObject, 2.5f);
                return;
            }
            bool beating = heart && heart.alive;
            float beat = beating ? Mathf.Pow(Mathf.Max(0, Mathf.Sin(Time.time * 7.5f)), 4f) : 0f;
            float fade = Mathf.Clamp01((until - Time.time) / 3f);
            var em = ps.emission;
            em.rateOverTime = beating ? 15f + 170f * beat : 25f * fade;
            var main = ps.main;
            main.startSpeedMultiplier = beating ? 0.5f + 1.6f * beat : 0.3f;
        }
    }
}
