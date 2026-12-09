using UnityEngine;

namespace Gutroom.VR
{
    /// <summary>The flat HUD can't be seen in a headset, so the essentials float in the world just below your gaze.</summary>
    public class VRHud : MonoBehaviour
    {
        public static VRHud I;
        PlayerController pl;
        TextMesh info, sub;
        string lastLine = ""; float lineT = -10;

        void Awake()
        {
            I = this;
            pl = GetComponent<PlayerController>();
            info = Make("vrhud", new Vector3(0, -0.17f, 0.9f), 0.0075f, new Color(0.9f, 0.88f, 0.85f, 0.85f));
            sub = Make("vrsub", new Vector3(0, -0.3f, 0.9f), 0.0085f, new Color(1f, 0.92f, 0.75f, 0.95f));
            ChatLog.OnLine += s => { lastLine = s; lineT = Time.time; };
        }

        TextMesh Make(string name, Vector3 at, float size, Color c)
        {
            var go = new GameObject(name);
            go.transform.SetParent(pl.CamT, false);
            go.transform.localPosition = at;
            var t = go.AddComponent<TextMesh>();
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = 48; t.characterSize = size; t.anchor = TextAnchor.UpperCenter; t.alignment = TextAlignment.Center;
            t.color = c;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = t.font.material;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return t;
        }

        void Update()
        {
            bool show = VRMode.On;
            info.gameObject.SetActive(show); sub.gameObject.SetActive(show);
            if (!show) return;
            string s = pl.tool switch
            {
                PlayerController.Tool.Knife => "KNIFE  slash fast",
                PlayerController.Tool.Pistol => "PISTOL  pinch or squeeze to fire",
                PlayerController.Tool.Nails => "NAIL GUN  pinch to nail",
                _ => "HANDS  fist to grab, pull to rip",
            };
            var hr = HandRig.I;
            float rip = 0;
            if (hr) foreach (var h in hr.Both) if (h.grip.Held) rip = Mathf.Max(rip, h.grip.ripProgress);
            if (rip > 0.02f)
            {
                int n = Mathf.RoundToInt(Mathf.Clamp01(rip) * 20);
                s += "\n" + new string('|', n) + new string('.', 20 - n);
            }
            var ht = HandTracker.I;
            if (ht && ht.status != "tracking") s += "\n" + ht.status;
            else if (hr && !hr.L.visible && !hr.R.visible && !VRMode.Sim) s += "\nhold your hands up in front of the camera";
            info.text = s;
            sub.text = Time.time - lineT < 6f ? Wrap(lastLine, 48) : "";
        }

        static string Wrap(string s, int w)
        {
            var sb = new System.Text.StringBuilder();
            int col = 0;
            foreach (var word in s.Split(' '))
            {
                if (col + word.Length > w && col > 0) { sb.Append('\n'); col = 0; }
                sb.Append(word).Append(' ');
                col += word.Length + 1;
            }
            return sb.ToString();
        }
    }
}
