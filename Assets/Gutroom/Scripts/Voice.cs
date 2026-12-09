using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text;
using UnityEngine;
using Proc = System.Diagnostics;

namespace Gutroom
{
    /// <summary>
    /// Offline text-to-speech. Windows SAPI renders each line to a WAV file (in a long-lived PowerShell process);
    /// the game then plays it from the speaker's head in 3D, pitch-shifted per character, shaky and distorted when they are in pain.
    /// </summary>
    public class Voice : MonoBehaviour
    {
        public static Voice I;
        public bool on = true;
        Proc.Process proc;
        int nextId;
        readonly ConcurrentQueue<string> done = new ConcurrentQueue<string>();
        readonly System.Collections.Generic.Dictionary<int, Job> jobs = new System.Collections.Generic.Dictionary<int, Job>();
        string dir;

        class Job { public BotBrain who; public string path; public float pain; }

        const string Script = @"
Add-Type -AssemblyName System.Speech
$s = New-Object System.Speech.Synthesis.SpeechSynthesizer
$fmt = New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo(22050, [System.Speech.AudioFormat.AudioBitsPerSample]::Sixteen, [System.Speech.AudioFormat.AudioChannel]::Mono)
$voices = $s.GetInstalledVoices() | ForEach-Object { $_.VoiceInfo.Name }
while ($true) {
  $l = [Console]::In.ReadLine()
  if ($l -eq $null) { break }
  $p = $l.Split('|', 7)
  if ($p.Length -lt 7) { continue }
  try {
    $want = $voices | Where-Object { $_ -like ('*' + $p[2] + '*') } | Select-Object -First 1
    if ($want) { $s.SelectVoice($want) }
    elseif ($p[1] -eq '1') { $s.SelectVoiceByHints([System.Speech.Synthesis.VoiceGender]::Male) }
    else { $s.SelectVoiceByHints([System.Speech.Synthesis.VoiceGender]::Female) }
    $s.Rate = [int]$p[3]
    $s.Volume = 100
    $s.SetOutputToWaveFile($p[5], $fmt)
    $pb = New-Object System.Speech.Synthesis.PromptBuilder
    $style = New-Object System.Speech.Synthesis.PromptStyle
    if ($p[4] -eq '2') { $style.Emphasis = 'Strong'; $style.Rate = 'Fast'; $style.Volume = 'ExtraLoud' }
    elseif ($p[4] -eq '1') { $style.Rate = 'Fast'; $style.Volume = 'Loud' }
    $pb.StartStyle($style)
    $pb.AppendText($p[6])
    $pb.EndStyle()
    $s.Speak($pb)
    $s.SetOutputToNull()
    [Console]::Out.WriteLine('done|' + $p[0])
  } catch { try { $s.SetOutputToNull() } catch {}; [Console]::Out.WriteLine('fail|' + $p[0]) }
}";

#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void GutroomSpeak(string text, int male, int seed, float pitch, float rate, float volume, int urgent);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void GutroomStopSpeech();

        void Awake() { I = this; }

        /// <summary>Browser build: the page's speechSynthesis speaks (Edge's natural voices sound far better than SAPI).</summary>
        public void Speak(BotBrain who, string text, float pain)
        {
            if (!on || !who) return;
            var p = who.p;
            var pl = PlayerController.I;
            float d = pl ? Vector3.Distance(pl.transform.position, who.bot.SpeechPos) : 3f;
            float vol = Mathf.Clamp01(Mathf.Lerp(1f, 0.25f, d / 16f));
            int seed = Mathf.Abs(p.name.GetHashCode());
            try { GutroomSpeak(text, p.male ? 1 : 0, seed, p.pitch * (1f + 0.18f * pain), 1f + p.rate * 0.06f + pain * 0.12f, vol, pain >= 1.5f ? 1 : 0); } catch { }
        }

        public void Toggle() { on = !on; if (!on) try { GutroomStopSpeech(); } catch { } }
#else
        void Awake()
        {
            I = this;
            if (Application.platform != RuntimePlatform.WindowsPlayer && Application.platform != RuntimePlatform.WindowsEditor) { on = false; return; }
            try
            {
                dir = Path.Combine(Application.temporaryCachePath, "voice");
                Directory.CreateDirectory(dir);
                foreach (var f in Directory.GetFiles(dir, "*.wav")) try { File.Delete(f); } catch { }
                var b64 = Convert.ToBase64String(Encoding.Unicode.GetBytes(Script));
                proc = new Proc.Process
                {
                    StartInfo = new Proc.ProcessStartInfo
                    {
                        FileName = "powershell.exe",
                        Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + b64,
                        UseShellExecute = false,
                        RedirectStandardInput = true,
                        RedirectStandardOutput = true,
                        CreateNoWindow = true,
                    }
                };
                proc.OutputDataReceived += (_, e) => { if (e.Data != null) done.Enqueue(e.Data); };
                proc.Start();
                proc.BeginOutputReadLine();
                proc.StandardInput.AutoFlush = true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gutroom] TTS unavailable: " + e.Message);
                proc = null;
                on = false;
            }
        }

        /// <summary>pain: 0 calm, 1 hurt, 2 agony.</summary>
        public void Speak(BotBrain who, string text, float pain)
        {
            if (!on || proc == null || proc.HasExited || !who) return;
            text = text.Replace('|', ' ').Replace('\n', ' ').Replace('\r', ' ').Replace("*", "");
            int id = nextId++;
            var path = Path.Combine(dir, $"v{id}.wav");
            jobs[id] = new Job { who = who, path = path, pain = pain };
            var p = who.p;
            int rate = Mathf.Clamp(p.rate + (pain >= 2 ? 2 : pain >= 1 ? 1 : 0), -10, 10);
            int style = pain >= 2 ? 2 : pain >= 1 ? 1 : 0;
            try { proc.StandardInput.WriteLine($"{id}|{(p.male ? 1 : 0)}|{p.voice}|{rate}|{style}|{path}|{text}"); }
            catch { on = false; }
        }

        void Update()
        {
            while (done.TryDequeue(out var msg))
            {
                var parts = msg.Split('|');
                if (parts.Length < 2 || !int.TryParse(parts[1], out int id) || !jobs.TryGetValue(id, out var job)) continue;
                jobs.Remove(id);
                if (parts[0] != "done") continue;
                AudioClip clip = null;
                try { clip = LoadWav(job.path); } catch (Exception e) { Debug.LogWarning("[Gutroom] wav load: " + e.Message); }
                try { File.Delete(job.path); } catch { }
                if (clip && on && job.who && job.who.bot) job.who.PlayVoice(clip, job.pain);
            }
        }

        static AudioClip LoadWav(string path)
        {
            var b = File.ReadAllBytes(path);
            int ch = BitConverter.ToInt16(b, 22), sr = BitConverter.ToInt32(b, 24), bits = BitConverter.ToInt16(b, 34);
            int pos = 12, dataPos = -1, dataLen = 0;
            while (pos + 8 <= b.Length)
            {
                string idc = Encoding.ASCII.GetString(b, pos, 4);
                int len = BitConverter.ToInt32(b, pos + 4);
                if (idc == "data") { dataPos = pos + 8; dataLen = Mathf.Min(len, b.Length - dataPos); break; }
                pos += 8 + len + (len & 1);
            }
            if (dataPos < 0 || bits != 16) return null;
            int n = dataLen / 2 / ch;
            if (n < 64) return null;
            var d = new float[n];
            for (int i = 0; i < n; i++) d[i] = BitConverter.ToInt16(b, dataPos + i * 2 * ch) / 32768f;
            var c = AudioClip.Create("tts", n, 1, sr, false);
            c.SetData(d, 0);
            return c;
        }

        public void Toggle() => on = !on;

        void OnDestroy()
        {
            try { if (proc != null && !proc.HasExited) { proc.StandardInput.Close(); proc.Kill(); } } catch { }
        }
#endif
    }
}
