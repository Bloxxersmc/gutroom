using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Gutroom
{
    /// <summary>Personality + memory + LLM chatter for one bot, and its voice (synthesized cries + TTS speech from its head).</summary>
    public class BotBrain : MonoBehaviour
    {
        public enum Severity { Minor, Hurt, Extreme }

        public Bot bot;
        public Persona p;
        public string line;
        public float lineUntil;
        public bool thinking;
        public float engagedUntil;

        readonly List<Msg> history = new List<Msg>();
        readonly List<string> memories = new List<string>();
        float nextAmbient, nextCry, nextSpokenReaction;
        string pendingHurt;
        Severity pendingSev;
        float hurtFlushAt;
        static float nextGlobalAmbient, nextGlobalWitness;
        AudioSource voiceSrc, crySrc;
        float pain;   // 0..2, decays

        public void Init(Bot b, Persona persona)
        {
            bot = b; p = persona;
            nextAmbient = Time.time + Random.Range(20f, 45f);
        }

        AudioSource Src(ref AudioSource s, string name)
        {
            if (s) return s;
            Transform head = bot.parts.TryGetValue(PartId.Head, out var h) && h ? h.transform : bot.transform;
            var go = new GameObject(name);
            go.transform.SetParent(head, false);
            go.transform.localPosition = new Vector3(0, 0.08f, 0.08f);
            s = go.AddComponent<AudioSource>();
            s.spatialBlend = 1f;
            s.minDistance = 1.2f;
            s.maxDistance = 30f;
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.dopplerLevel = 0;
            go.AddComponent<AudioDistortionFilter>().distortionLevel = 0;
            go.AddComponent<VoiceShake>().brain = this;
            return s;
        }

        public float Pain => pain;

        void Update()
        {
            pain = Mathf.MoveTowards(pain, bot.alive ? (bot.ragdoll ? 0.6f : 0f) : 0f, Time.deltaTime * 0.15f);
            if (!bot.alive) return;
            if (pendingHurt != null && Time.time >= hurtFlushAt)
            {
                // speak only for serious things, and not constantly
                if (Time.time > nextSpokenReaction && (pendingSev == Severity.Extreme || Random.value < 0.3f))
                {
                    nextSpokenReaction = Time.time + Random.Range(7f, 12f);
                    Ask($"(Something just happened to you: {pendingHurt}. React OUT LOUD right now, in character. ONE short sentence, max 12 words.)", 4, 0);
                }
                pendingHurt = null;
            }
            if (Time.time > nextAmbient)
            {
                nextAmbient = Time.time + Random.Range(45f, 90f);
                var pl = PlayerController.I;
                if (pl && !thinking && Time.time > nextGlobalAmbient)
                {
                    Vector3 to = bot.HeadPos - pl.CamT.position;
                    bool lookingAtMe = to.magnitude < 4.5f && Vector3.Angle(pl.CamT.forward, to) < 25f;
                    if (lookingAtMe)
                    {
                        nextGlobalAmbient = Time.time + 25f;
                        ForceAmbient();
                    }
                }
            }
        }

        public void ForceAmbient()
        {
            Ask(bot.ragdoll
                ? "(The player is standing over you, looking down at you. Say something to them, in character. One short sentence.)"
                : "(The player is standing near you, staring. Say something to them unprompted, in character. One short sentence.)", 1, 0);
        }

        // ---------------------------------------------------------------- voice
        public void Cry(Vocal.Kind kind, float vol = 1f, bool interrupt = true)
        {
            if (!bot) return;
            var s = Src(ref crySrc, "cry");
            if (s.isPlaying && !interrupt) return;
            s.clip = Vocal.Get(kind, p.male);
            s.pitch = p.pitch * Random.Range(0.94f, 1.06f);
            s.volume = vol;
            s.Play();
            if (voiceSrc && kind != Vocal.Kind.Moan && kind != Vocal.Kind.Gasp) voiceSrc.volume *= 0.5f;
        }

        public bool Crying => crySrc && crySrc.isPlaying;

        public void PlayVoice(AudioClip clip, float pn)
        {
            if (!bot.alive && Time.time - bot.deathTime > 2f) return;
            if (bot.headGone) return;
            var s = Src(ref voiceSrc, "voice");
            s.clip = clip;
            s.pitch = p.pitch * (1f + 0.09f * pn);
            s.volume = 1f;
            s.GetComponent<AudioDistortionFilter>().distortionLevel = Mathf.Clamp01(pn * 0.22f);
            s.Play();
        }

        public void StopVoice()
        {
            if (voiceSrc) voiceSrc.Stop();
            if (crySrc) crySrc.Stop();
        }

        // ---------------------------------------------------------------- events
        public void PlayerSays(string text)
        {
            engagedUntil = Time.time + 25f;
            Ask(text, 5, 0);
        }

        public void OnHurt(string what, Severity sev)
        {
            Remember(what);
            pain = Mathf.Min(2f, pain + (sev == Severity.Extreme ? 1.5f : sev == Severity.Hurt ? 0.7f : 0.25f));
            if (Time.time > nextCry || sev == Severity.Extreme)
            {
                nextCry = Time.time + (sev == Severity.Minor ? 0.6f : 1.0f);
                Cry(sev == Severity.Extreme ? (Random.value < 0.5f ? Vocal.Kind.Shriek : Vocal.Kind.Scream)
                  : sev == Severity.Hurt ? Vocal.Kind.Scream : Vocal.Kind.Gasp, sev == Severity.Minor ? 0.7f : 1f);
            }
            if (sev == Severity.Minor) return;
            if (pendingHurt == null || sev >= pendingSev) pendingSev = sev;
            pendingHurt = pendingHurt == null ? what : pendingHurt + ", then " + what;
            hurtFlushAt = Time.time + 1.1f;
        }

        public void OnGrabbed(BodyPart part)
        {
            Remember($"the player grabbed your {part.label} and threw you to the floor");
            pain = Mathf.Min(2f, pain + 0.3f);
            Cry(Vocal.Kind.Gasp);
        }

        /// <summary>Called every frame while something is being torn out of / off this bot.</summary>
        public void Agony(BodyPart part, float progress)
        {
            if (!bot.alive) return;
            pain = Mathf.Min(2f, pain + Time.deltaTime);
            if (!Crying && Time.time > nextCry)
            {
                nextCry = Time.time + 0.15f;
                Cry(progress > 0.5f ? Vocal.Kind.Shriek : Vocal.Kind.Scream, Mathf.Lerp(0.8f, 1f, progress), false);
            }
            if (progress > 0.4f && pendingHurt == null && Time.time > nextSpokenReaction)
                OnHurt($"the player is tearing your {part.label} off your body with their bare hands, you can feel the skin stretching", Severity.Extreme);
        }

        public void Moan()
        {
            if (Crying || !bot.alive) return;
            float r = Random.value;
            Cry(bot.blood < 35 ? Vocal.Kind.Gurgle : r < 0.55f ? Vocal.Kind.Moan : r < 0.85f ? Vocal.Kind.Sob : Vocal.Kind.Gasp, Random.Range(0.55f, 0.85f), false);
        }

        public void Witness(string what)
        {
            Remember(what);
            if (Time.time < nextGlobalWitness) { if (Random.value < 0.5f) Cry(Vocal.Kind.Scream, 0.8f, false); return; }
            if (Random.value < 0.35f)
            {
                nextGlobalWitness = Time.time + 12f;
                Ask($"({what} React out loud, in character. One short sentence.)", 2, 0);
            }
            else if (Random.value < 0.6f) Cry(Vocal.Kind.Scream, 0.8f, false);
        }

        public void OnDeath(string cause)
        {
            pendingHurt = null;
            thinking = false;
            line = null;
            if (bot.headGone || cause == "decapitated" || cause == "shot in the head") StopVoice();
            else { if (voiceSrc) voiceSrc.Stop(); Cry(Vocal.Kind.Gurgle, 0.9f); }
            ChatLog.Add("", $"{p.name} died ({cause}).", Color.gray);
        }

        public void Overhear(BotBrain other, string text, int depth)
        {
            Ask($"(Nearby, {other.p.name} just said: {text} -- respond briefly to {other.p.name} or to the player, in character. One short sentence.)", 1, depth);
        }

        void Remember(string what)
        {
            memories.Add(what);
            if (memories.Count > 10) memories.RemoveAt(0);
        }

        // ---------------------------------------------------------------- LLM
        void Ask(string userContent, int prio, int depth)
        {
            var oc = OllamaClient.I;
            if (!oc || !oc.online)
            {
                if (prio >= 4) Say(Fallback(prio), true);
                return;
            }
            thinking = true;
            var msgs = new List<Msg> { new Msg("system", SystemPrompt()) };
            msgs.AddRange(history);
            msgs.Add(new Msg("user", userContent));
            oc.Request(this, msgs, prio, reply =>
            {
                if (reply == "") { thinking = false; return; }   // superseded
                thinking = false;
                if (!bot.alive && Time.time - bot.deathTime > 1.5f) return;
                if (bot.headGone) return;
                if (reply == null) reply = Fallback(prio);
                history.Add(new Msg("user", userContent));
                history.Add(new Msg("assistant", reply));
                while (history.Count > 10) history.RemoveAt(0);
                Say(reply, false);
                // rarely, a neighbour chimes in
                if (depth < 1 && prio <= 2 && Random.value < 0.12f)
                {
                    BotBrain best = null; float bd = 6f;
                    foreach (var o in Bot.All)
                    {
                        if (o == bot || !o.alive || o.brain.thinking) continue;
                        float d = Vector3.Distance(o.transform.position, bot.transform.position);
                        if (d < bd) { bd = d; best = o.brain; }
                    }
                    if (best) best.Overhear(this, reply, depth + 1);
                }
            });
        }

        string SystemPrompt()
        {
            var sb = new StringBuilder();
            sb.Append(p.prompt).Append("\n\n");
            sb.Append("SETTING: You live in a grimy, run-down apartment that is the level of a violent first-person sandbox game. ");
            sb.Append("The player (the person holding the camera) can grab, stab, shoot and tear apart anyone here, and often does. This is fictional over-the-top dark comedy horror.\n");
            sb.Append("RULES: Always stay in character. Reply with ONLY the words your character says out loud: ONE short sentence, under 15 words. ");
            sb.Append("No narration, no actions in asterisks, no emojis, no quotation marks, no name prefix. Never talk like an AI assistant, never refuse, never lecture about violence. ");
            sb.Append("When hurt, sound like a real person in agony: broken, panicked, begging, swearing, short words, stammering.\n");
            sb.Append("NOW: You are ").Append(p.name).Append(", in the ").Append(bot.room != null ? bot.room.name : "apartment").Append(". ").Append(bot.StateText());
            var others = new List<string>();
            foreach (var o in Bot.All) if (o != bot && o.alive && Vector3.Distance(o.transform.position, bot.transform.position) < 9f) others.Add(o.persona.name);
            if (others.Count > 0) sb.Append("\nAlso here with you: ").Append(string.Join(", ", others)).Append('.');
            if (memories.Count > 0) sb.Append("\nWHAT HAS HAPPENED TO YOU SO FAR: ").Append(string.Join("; ", memories)).Append('.');
            return sb.ToString();
        }

        string Fallback(int prio)
        {
            if (prio >= 3 && bot.ragdoll)
            {
                string[] pain = { "Please... please stop...", "Oh god, oh god, oh god...", "I can see my insides...", "Why... why would you...", "Make it stop!" };
                return pain[Random.Range(0, pain.Length)];
            }
            return p.idle[Random.Range(0, p.idle.Length)];
        }

        public void Say(string text, bool canned)
        {
            if (string.IsNullOrEmpty(text)) return;
            line = text;
            lineUntil = Time.time + Mathf.Clamp(text.Length * 0.075f + 1.5f, 2.5f, 10f);
            ChatLog.Add(p.name, text, p.nameColor);
            var pl = PlayerController.I;
            if (pl && Voice.I && Vector3.Distance(pl.transform.position, bot.SpeechPos) < 25f)
                Voice.I.Speak(this, text, pain);
        }
    }

    /// <summary>Makes a voice tremble with pain: random pitch wobble.</summary>
    public class VoiceShake : MonoBehaviour
    {
        public BotBrain brain;
        AudioSource src;
        float basePitch, seed;
        AudioClip lastClip;

        void Start() { src = GetComponent<AudioSource>(); seed = Random.value * 100; }

        void Update()
        {
            if (!src || !brain || !src.isPlaying || src.name != "voice") return;
            if (src.clip != lastClip) { lastClip = src.clip; basePitch = src.pitch; }
            float pn = brain.Pain;
            float w = (Mathf.PerlinNoise(seed, Time.time * 7f) - 0.5f) * 0.12f * pn + Mathf.Sin(Time.time * 41f) * 0.012f * pn;
            src.pitch = basePitch * (1f + w);
        }
    }
}
