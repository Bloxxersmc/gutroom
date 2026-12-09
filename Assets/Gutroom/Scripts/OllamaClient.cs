using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Networking;

namespace Gutroom
{
    [Serializable] public class Msg { public string role; public string content; public Msg() { } public Msg(string r, string c) { role = r; content = c; } }

    /// <summary>Talks to a local Ollama server. One request at a time, highest priority first.</summary>
    public class OllamaClient : MonoBehaviour
    {
        [Serializable] class Opts { public float temperature = 1.0f; public float top_p = 0.95f; public int num_predict = 80; public float repeat_penalty = 1.15f; public int num_ctx = 2048; }
        [Serializable] class ChatReq { public string model; public List<Msg> messages; public bool stream; public Opts options; public string keep_alive = "30m"; }
        [Serializable] class ChatResp { public Msg message; }
        [Serializable] class TagModel { public string name; public long size; }
        [Serializable] class TagList { public List<TagModel> models; }

        class Job { public BotBrain who; public List<Msg> msgs; public int prio; public Action<string> done; public float t; }

        public static OllamaClient I;
        public string host = "http://127.0.0.1:11434";
        public string model = "";
        public bool online;
        public string status = "connecting to Ollama...";
        public float lastLatency;
        public readonly List<string> models = new List<string>();
        static readonly string[] Preferred = { "llama3.2:3b", "llama3.2:latest", "llama3.1:8b", "qwen2.5:3b", "qwen2.5:1.5b", "qwen2.5:0.5b" };

        readonly List<Job> queue = new List<Job>();
        bool busy;

#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern string GutroomPageArg(string name);
#endif

        void Awake()
        {
            I = this;
            var env = Environment.GetEnvironmentVariable("GUTROOM_MODEL");
            if (!string.IsNullOrEmpty(env)) model = env;
#if UNITY_WEBGL && !UNITY_EDITOR
            try
            {
                var h = GutroomPageArg("ollama"); if (!string.IsNullOrEmpty(h)) host = h.TrimEnd('/');
                var m = GutroomPageArg("model"); if (!string.IsNullOrEmpty(m)) model = m;
            }
            catch { }
#endif
        }

        IEnumerator Start() => Connect();

        /// <summary>Point at another Ollama server (the phone build talks to the PC over Wi-Fi).</summary>
        public void Reconnect(string newHost)
        {
            host = newHost.Trim().TrimEnd('/');
            if (!host.StartsWith("http")) host = "http://" + host;
            if (!host.Substring(7).Contains(":")) host += ":11434";
            online = false; models.Clear(); status = "connecting to " + host + "...";
            StopAllCoroutines(); busy = false;
            StartCoroutine(Connect());
        }

        IEnumerator Connect()
        {
            using (var req = UnityWebRequest.Get(host + "/api/tags"))
            {
                req.timeout = 5;
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success)
                {
#if UNITY_WEBGL && !UNITY_EDITOR
                    status = "AI offline: run Ollama locally with OLLAMA_ORIGINS=* (see page) and reload";
#else
                    status = Application.platform == RuntimePlatform.Android
                        ? "AI offline: set your PC's Ollama address on the start screen (bots use canned lines)"
                        : "Ollama offline: bots use canned lines (start Ollama and restart)";
#endif
                    yield break;
                }
                var tags = JsonUtility.FromJson<TagList>(req.downloadHandler.text);
                if (tags?.models != null) foreach (var m in tags.models) models.Add(m.name);
            }
            if (models.Count == 0) { status = "Ollama has no models: run  ollama pull qwen2.5:1.5b"; yield break; }
            if (string.IsNullOrEmpty(model) || !models.Contains(model))
            {
                model = models[0];
                foreach (var p in Preferred) if (models.Contains(p)) { model = p; break; }
            }
            online = true;
            status = "loading " + model + "...";
            // warm the model up so the first line isn't slow
            yield return Send(new List<Msg> { new Msg("user", "Say hi.") }, 1, s => status = "AI: " + model);
        }

        public void CycleModel()
        {
            if (models.Count == 0) return;
            int i = (models.IndexOf(model) + 1) % models.Count;
            model = models[i];
            status = "AI: " + model + " (loading...)";
        }

        public void Request(BotBrain who, List<Msg> msgs, int prio, Action<string> done)
        {
            for (int i = queue.Count - 1; i >= 0; i--)
                if (queue[i].who == who)
                {
                    if (queue[i].prio > prio) { done(""); return; }      // something more important is already queued
                    queue[i].done("");                                      // drop the stale one
                    queue.RemoveAt(i);
                }
            if (prio <= 1 && queue.Count >= 3) { done(""); return; }      // don't pile up idle chatter
            queue.Add(new Job { who = who, msgs = msgs, prio = prio, done = done, t = Time.time });
        }

        void Update()
        {
            if (busy || !online || queue.Count == 0) return;
            int best = 0;
            for (int i = 1; i < queue.Count; i++)
                if (queue[i].prio > queue[best].prio || queue[i].prio == queue[best].prio && queue[i].t < queue[best].t) best = i;
            var job = queue[best];
            queue.RemoveAt(best);
            StartCoroutine(Run(job));
        }

        IEnumerator Run(Job j)
        {
            string result = null;
            yield return Send(j.msgs, 80, s => result = s);
            j.done(result);
        }

        IEnumerator Send(List<Msg> msgs, int maxTokens, Action<string> done)
        {
            busy = true;
            float t0 = Time.realtimeSinceStartup;
            var body = JsonUtility.ToJson(new ChatReq { model = model, messages = msgs, stream = false, options = new Opts { num_predict = maxTokens } });
            using (var req = new UnityWebRequest(host + "/api/chat", "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                req.timeout = 90;
                yield return req.SendWebRequest();
                busy = false;
                lastLatency = Time.realtimeSinceStartup - t0;
                if (req.result != UnityWebRequest.Result.Success)
                {
                    Debug.LogWarning("[Gutroom] Ollama error: " + req.error + " " + req.downloadHandler.text);
                    status = "Ollama error: " + req.error;
                    done(null);
                    yield break;
                }
                var resp = JsonUtility.FromJson<ChatResp>(req.downloadHandler.text);
                done(Clean(resp?.message?.content));
            }
        }

        /// <summary>Strip stage directions, quotes, name prefixes and thinking so only spoken words remain.</summary>
        public static string Clean(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            s = Regex.Replace(s, @"<think>[\s\S]*?</think>", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\*[^*]*\*", " ");
            s = Regex.Replace(s, @"\([^)]*\)", " ");
            s = Regex.Replace(s, @"\[[^\]]*\]", " ");
            s = Regex.Replace(s, @"^\s*[A-Za-z .]{1,24}:\s*", "");
            s = s.Replace("\"", "").Replace("“", "").Replace("”", "");
            s = Regex.Replace(s, @"[^ -~ -ſ’—]", "");
            s = Regex.Replace(s, @"\s+", " ").Trim();
            if (s.Length > 230)
            {
                int cut = s.LastIndexOfAny(new[] { '.', '!', '?' }, 229);
                s = cut > 40 ? s.Substring(0, cut + 1) : s.Substring(0, 227) + "...";
            }
            return s.Length < 2 ? null : s;
        }
    }
}
