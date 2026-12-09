using System.Collections.Generic;
using UnityEngine;

namespace Gutroom
{
    /// <summary>IMGUI overlay: crosshair, floating speech bubbles, chat input, chat log, help, screen blood.</summary>
    public class Hud : MonoBehaviour
    {
        public static Hud I;
        public bool typing;
        bool showHelp = true, focusNext;
        string input = "";
        BotBrain talkTarget;
        GUIStyle bubble, small, big, log;
        Texture2D white;
        float scale;

        struct Splat { public Vector2 pos; public float size, born, life; public int tex; public float rot; }
        readonly List<Splat> splats = new List<Splat>();

        void Awake()
        {
            I = this;
            white = Texture2D.whiteTexture;
        }

        public void Splatter(float amount)
        {
            int n = Mathf.Clamp(Mathf.RoundToInt(amount * 4), 1, 5);
            for (int i = 0; i < n; i++)
                splats.Add(new Splat
                {
                    pos = new Vector2(Random.Range(0.1f, 0.9f), Random.Range(0.1f, 0.9f)),
                    size = Random.Range(0.12f, 0.35f) * Mathf.Clamp(amount, 0.4f, 1.3f),
                    born = Time.time, life = Random.Range(3f, 6f), tex = Random.Range(0, 4), rot = Random.Range(0, 360f)
                });
            if (splats.Count > 30) splats.RemoveRange(0, splats.Count - 30);
        }

        void Update()
        {
            var pl = PlayerController.I;
            if (!typing)
            {
                if (Input.GetKeyDown(KeyCode.F1)) showHelp = !showHelp;
                if (Input.GetKeyDown(KeyCode.V) && Voice.I) Voice.I.Toggle();
                if (Input.GetKeyDown(KeyCode.F2) && OllamaClient.I) OllamaClient.I.CycleModel();
                if (Input.GetKeyDown(KeyCode.T) || Input.GetKeyDown(KeyCode.Return))
                {
                    talkTarget = FindTalkTarget();
                    if (talkTarget) { typing = true; input = ""; focusNext = true; }
                    else ChatLog.Add("", "Nobody alive close enough to talk to.", Color.gray);
                }
            }
            splats.RemoveAll(s => Time.time - s.born > s.life);
        }

        BotBrain FindTalkTarget()
        {
            var pl = PlayerController.I;
            if (!pl) return null;
            var bp = pl.Aimed(8f, out _);
            if (bp && bp.bot && bp.bot.alive) return bp.bot.brain;
            BotBrain best = null; float bd = 6f;
            foreach (var b in Bot.All)
            {
                if (!b.alive) continue;
                Vector3 to = b.SpeechPos - pl.CamT.position;
                float d = to.magnitude;
                if (d < bd && Vector3.Dot(pl.CamT.forward, to.normalized) > 0.3f) { bd = d; best = b.brain; }
            }
            return best;
        }

        void Styles()
        {
            scale = Mathf.Max(0.75f, Screen.height / 1080f);
            if (bubble != null && Mathf.Approximately(bubble.fontSize, Mathf.RoundToInt(19 * scale))) return;
            bubble = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(19 * scale), wordWrap = true, richText = true, alignment = TextAnchor.UpperCenter };
            bubble.normal.textColor = Color.white;
            small = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(15 * scale), richText = true, wordWrap = true };
            small.normal.textColor = new Color(0.85f, 0.85f, 0.85f);
            big = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(22 * scale), richText = true, alignment = TextAnchor.MiddleCenter };
            big.normal.textColor = Color.white;
            log = new GUIStyle(small) { fontSize = Mathf.RoundToInt(16 * scale) };
        }

        void Box(Rect r, Color c)
        {
            var old = GUI.color; GUI.color = c; GUI.DrawTexture(r, white); GUI.color = old;
        }

        void OnGUI()
        {
            if (VR.VRMode.On || VR.VRMode.Menu) return;   // the headset has its own HUD
            Styles();
            var pl = PlayerController.I;
            if (!pl) return;

            // screen blood
            for (int i = 0; i < splats.Count; i++)
            {
                var s = splats[i];
                float a = 1f - Mathf.Clamp01((Time.time - s.born) / s.life);
                float sz = s.size * Screen.height;
                var r = new Rect(s.pos.x * Screen.width - sz / 2, s.pos.y * Screen.height - sz / 2 + (Time.time - s.born) * 6f * scale, sz, sz);
                var old = GUI.color; GUI.color = new Color(0.45f, 0.0f, 0.0f, 0.9f * a);
                var m = GUI.matrix;
                GUIUtility.RotateAroundPivot(s.rot, r.center);
                GUI.DrawTexture(r, Tex.Splat(s.tex));
                GUI.matrix = m; GUI.color = old;
            }

            // speech bubbles
            var cam = pl.cam;
            foreach (var b in Bot.All)
            {
                var br = b.brain;
                bool speaking = br.line != null && Time.time < br.lineUntil;
                bool dots = br.thinking && b.alive;
                if (!speaking && !dots) continue;
                Vector3 wp = b.SpeechPos;
                Vector3 sp = cam.WorldToScreenPoint(wp);
                float d = Vector3.Distance(cam.transform.position, wp);
                if (sp.z < 0.1f || d > 22f) continue;
                float alpha = Mathf.Clamp01((22f - d) / 6f);
                string txt = speaking ? br.line : new string('.', 1 + (int)(Time.time * 3f) % 3);
                string content = $"<b><color=#{Util.Hex(br.p.nameColor)}>{br.p.name}</color></b>\n{txt}";
                float w = 340f * scale;
                float h = bubble.CalcHeight(new GUIContent(content), w - 16 * scale);
                var rect = new Rect(sp.x - w / 2, Screen.height - sp.y - h - 8 * scale, w, h + 10 * scale);
                rect.x = Mathf.Clamp(rect.x, 4, Screen.width - w - 4);
                rect.y = Mathf.Clamp(rect.y, 4, Screen.height - rect.height - 4);
                Box(rect, new Color(0, 0, 0, 0.55f * alpha));
                var old = GUI.color; GUI.color = new Color(1, 1, 1, alpha);
                GUI.Label(new Rect(rect.x + 8 * scale, rect.y + 5 * scale, w - 16 * scale, h), content, bubble);
                GUI.color = old;
            }

            // crosshair + target info
            float cx = Screen.width / 2f, cy = Screen.height / 2f;
            var aimed = pl.Aimed(4f, out _);
            Color ch = aimed ? new Color(1f, 0.3f, 0.3f, 0.9f) : new Color(1, 1, 1, 0.7f);
            Box(new Rect(cx - 1, cy - 7 * scale, 2, 14 * scale), ch);
            Box(new Rect(cx - 7 * scale, cy - 1, 14 * scale, 2), ch);
            if (aimed && aimed.bot)
                GUI.Label(new Rect(cx - 200, cy + 14 * scale, 400, 30 * scale),
                    $"{aimed.bot.persona.name}  -  {aimed.label}{(aimed.bot.alive ? "" : "  (dead)")}", new GUIStyle(small) { alignment = TextAnchor.UpperCenter });
            if (pl.grabbed && pl.ripProgress > 0.02f)
            {
                var bar = new Rect(cx - 90 * scale, cy + 46 * scale, 180 * scale, 10 * scale);
                Box(bar, new Color(0, 0, 0, 0.6f));
                Box(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(pl.ripProgress), bar.height), new Color(0.75f, 0.05f, 0.05f, 0.95f));
                GUI.Label(new Rect(cx - 90 * scale, cy + 58 * scale, 180 * scale, 24 * scale), "RIPPING", new GUIStyle(small) { alignment = TextAnchor.UpperCenter });
            }

            // status + tool
            string tool = pl.tool == PlayerController.Tool.Hands ? "HANDS  (LMB grab, hold R or yank to rip, RMB throw/punch)"
                        : pl.tool == PlayerController.Tool.Knife ? "KNIFE  (LMB slash)" : pl.tool == PlayerController.Tool.Pistol ? "PISTOL  (LMB shoot)"
                        : "NAIL GUN  (LMB nail a body part to the floor/wall, RMB pull nails out)";
            GUI.Label(new Rect(12 * scale, Screen.height - 34 * scale, 900 * scale, 30 * scale), "<b>" + tool + "</b>", small);
            string ai = OllamaClient.I ? OllamaClient.I.status : "";
            GUI.Label(new Rect(12 * scale, 8 * scale, 900 * scale, 24 * scale),
                $"{ai}   |   voices {(Voice.I && Voice.I.on ? "ON" : "OFF")} (V)   |   F1 help", small);

            // chat log
            int shown = 0;
            float y = Screen.height - 70 * scale;
            for (int i = ChatLog.Lines.Count - 1; i >= 0 && shown < 7; i--)
            {
                var e = ChatLog.Lines[i];
                float age = Time.time - e.time;
                if (age > 25f) break;
                float a = Mathf.Clamp01((25f - age) / 5f);
                string s = string.IsNullOrEmpty(e.name) ? $"<i>{e.text}</i>" : $"<b><color=#{Util.Hex(e.color)}>{e.name}:</color></b> {e.text}";
                float h = log.CalcHeight(new GUIContent(s), 560 * scale);
                y -= h + 2;
                var old = GUI.color; GUI.color = new Color(1, 1, 1, a);
                Box(new Rect(10 * scale, y, 570 * scale, h), new Color(0, 0, 0, 0.35f * a));
                GUI.Label(new Rect(14 * scale, y, 560 * scale, h), s, log);
                GUI.color = old;
                shown++;
            }

            if (showHelp)
            {
                var r = new Rect(Screen.width - 380 * scale, 40 * scale, 360 * scale, 330 * scale);
                Box(r, new Color(0, 0, 0, 0.55f));
                GUI.Label(new Rect(r.x + 12 * scale, r.y + 8 * scale, r.width - 24 * scale, r.height), Help, small);
            }

            if (typing) ChatBox();
            if (Cursor.lockState != CursorLockMode.Locked && !typing && !AutoTest.Running)
                GUI.Label(new Rect(0, cy - 60 * scale, Screen.width, 40 * scale), "Click to play", big);
        }

        const string Help =
            "<b>GUTROOM</b>\n" +
            "WASD move, Shift run, Ctrl crouch, Space jump\n" +
            "1 Hands  2 Knife  3 Pistol  4 Nail gun  (wheel)\n\n" +
            "<b>Hands:</b> hold LMB to grab a body part.\n" +
            "Hold <b>R</b> or yank the mouse away: the skin stretches,\n" +
            "the joint pops, then it TEARS off.\n" +
            "Scroll = hold distance, RMB = throw / punch.\n" +
            "<b>Nail gun:</b> nail a limb to the floor, then grab the\n" +
            "body and pull: it tears off at the nailed limb.\n" +
            "Open the belly/chest with the knife, grab inside to\n" +
            "pull out organs: heart, lungs, liver, kidneys...\n" +
            "Slash the stomach open with the knife to spill guts,\n" +
            "grab the guts and pull them out.\n\n" +
            "<b>T</b> talk to the bot you look at\n" +
            "<b>G</b> spawn another resident\n" +
            "<b>V</b> voices on/off   <b>F2</b> switch AI model\n" +
            "<b>F1</b> hide this   <b>Esc</b> free mouse";

        void ChatBox()
        {
            var e = Event.current;
            if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
            {
                string msg = input.Trim();
                typing = false;
                if (msg.Length > 0 && talkTarget && talkTarget.bot.alive)
                {
                    ChatLog.Add("You", msg, new Color(1f, 1f, 0.6f));
                    talkTarget.PlayerSays(msg);
                }
                e.Use();
                return;
            }
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { typing = false; e.Use(); return; }
            var r = new Rect(Screen.width / 2f - 320 * scale, Screen.height - 120 * scale, 640 * scale, 34 * scale);
            Box(new Rect(r.x - 6, r.y - 28 * scale, r.width + 12, r.height + 34 * scale), new Color(0, 0, 0, 0.7f));
            GUI.Label(new Rect(r.x, r.y - 26 * scale, r.width, 24 * scale), $"Say to <b>{(talkTarget ? talkTarget.p.name : "?")}</b>  (Enter send, Esc cancel)", small);
            GUI.SetNextControlName("chat");
            input = GUI.TextField(r, input, 200, new GUIStyle(GUI.skin.textField) { fontSize = Mathf.RoundToInt(18 * scale) });
            if (focusNext) { GUI.FocusControl("chat"); focusNext = false; }
        }
    }
}
