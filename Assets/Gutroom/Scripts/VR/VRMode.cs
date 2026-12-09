using UnityEngine;

namespace Gutroom.VR
{
    /// <summary>
    /// Phone-in-a-headset mode: stereo rendering with lens correction, gyro head tracking and camera hand tracking.
    /// On Android it is the default; on PC pass -vr (and -vrsim to drive the hands from a script).
    /// Settings persist in PlayerPrefs and are edited on the phone's start screen before putting it in the headset.
    /// </summary>
    public class VRMode : MonoBehaviour
    {
        public static bool On;              // VR rendering + hand controls active
        public static bool Menu;            // start/settings screen showing (phone held in hand)
        public static bool Sim;             // PC test: no gyro/camera, scripted hands
        public static VRMode I;

        // headset + tracking settings
        public static float Ipd = 0.064f;
        public static float LensSep = 0.064f;
        public static float ScreenToLens = 0.042f;
        public static float K1 = 0.34f, K2 = 0.55f;
        public static bool Distort = true;
        public static float CamFov = 66f;
        public static float Reach = 1.35f;
        public static int Quality = 1;      // 0 low, 1 medium, 2 high
        public static bool FlipCam;
        public static bool SwapEyes;
        public static bool InvertRoll;
        public static string OllamaHost = "";

        PlayerController pl;
        VRRig rig;
        HandRig hands;
        Vector2 scroll;

        public static bool Wanted()
        {
            foreach (var a in System.Environment.GetCommandLineArgs())
            {
                if (a == "-vr") return true;
                if (a == "-vrsim") { Sim = true; return true; }
            }
#if UNITY_ANDROID && !UNITY_EDITOR
            return true;
#else
            return false;
#endif
        }

        public static void Boot(PlayerController player)
        {
            Load();
            var go = new GameObject("VRMode");
            I = go.AddComponent<VRMode>();
            I.pl = player;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
#if UNITY_ANDROID && !UNITY_EDITOR
            Screen.orientation = ScreenOrientation.LandscapeLeft;
            Menu = true;
#else
            Menu = false;
            I.Enter();
#endif
        }

        void Enter()
        {
            Menu = false;
            On = true;
            if (!string.IsNullOrEmpty(OllamaHost) && OllamaClient.I && OllamaClient.I.host != OllamaHost) OllamaClient.I.Reconnect(OllamaHost);
            PhoneQuality.Apply(Quality);
            if (!rig) rig = pl.gameObject.AddComponent<VRRig>();
            rig.enabled = true;
            rig.Rebuild();
            if (!hands) hands = pl.gameObject.AddComponent<HandRig>();
            hands.enabled = true;
            if (!Sim && !HandTracker.I) HandTracker.Create();
            if (HandTracker.I) { HandTracker.I.hfovDeg = CamFov; HandTracker.I.flipX = FlipCam; }
            if (!VRHud.I) pl.gameObject.AddComponent<VRHud>();
        }

        void Exit()
        {
            On = false; Menu = true;
            if (rig) { rig.Teardown(); rig.enabled = false; }
            if (hands) { hands.ReleaseAll(); hands.enabled = false; }
        }

        void Update()
        {
            // Android back button: leave the headset view for the settings screen, or quit from it
            if (Input.GetKeyDown(KeyCode.Escape) && !Sim)
            {
                if (On) Exit();
                else Application.Quit();
            }
        }

        // ---------------------------------------------------------------- settings screen
        void OnGUI()
        {
            if (!Menu) return;
            float s = Mathf.Max(1f, Screen.dpi > 0 ? Screen.dpi / 160f : Screen.height / 720f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1));
            float W = Screen.width / s, H = Screen.height / s;
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(0, 0, W, H), Texture2D.blackTexture);
            var big = new GUIStyle(GUI.skin.label) { fontSize = 26, fontStyle = FontStyle.Bold, normal = { textColor = new Color(0.85f, 0.1f, 0.1f) } };
            var lab = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true, normal = { textColor = new Color(0.9f, 0.88f, 0.86f) } };
            var btn = new GUIStyle(GUI.skin.button) { fontSize = 20, fontStyle = FontStyle.Bold };
            var sm = new GUIStyle(GUI.skin.button) { fontSize = 15 };

            GUILayout.BeginArea(new Rect(20, 12, W - 40, H - 24));
            scroll = GUILayout.BeginScrollView(scroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar);
            GUILayout.Label("GUTROOM VR", big);
            GUILayout.Label("Extremely graphic violence, 18+. Put the phone in your headset with the back camera uncovered: it watches your hands.", lab);
            GUILayout.Label("Hands: close your fist on a body to grab it, pull to rip. Hold the torso with one hand and pull a limb with the other to tear it off. " +
                            "Punch with a fast fist. Pinch your LEFT thumb and index finger to switch the right hand's tool (hands, knife, pistol, nail gun); " +
                            "with a gun, pinch your RIGHT hand to fire. Hold a finger on the screen (or the headset button) to walk where you look; " +
                            "double-tap to re-centre. Back button leaves VR.", lab);
            if (GUILayout.Button("ENTER VR", btn, GUILayout.Height(64))) Enter();
            GUILayout.Space(8);

            Slider("Lens distortion strength", ref K1, 0f, 0.8f, lab, v => K2 = v * 1.6f);
            Toggle("Lens correction", ref Distort, sm);
            Slider("Lens separation (mm)", ref LensSep, 0.055f, 0.075f, lab, null, 1000f);
            Slider("Eye separation (mm)", ref Ipd, 0.055f, 0.075f, lab, null, 1000f);
            Slider("Screen to lens (mm)", ref ScreenToLens, 0.03f, 0.06f, lab, null, 1000f);
            Slider("Camera field of view (deg)", ref CamFov, 50f, 90f, lab);
            Slider("Hand reach", ref Reach, 1f, 2f, lab);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Graphics", lab, GUILayout.Width(220));
            for (int q = 0; q < 3; q++)
                if (GUILayout.Toggle(Quality == q, new[] { "Low", "Medium", "High" }[q], sm, GUILayout.Height(40))) Quality = q;
            GUILayout.EndHorizontal();
            Toggle("Mirror camera image", ref FlipCam, sm);
            Toggle("Swap eyes", ref SwapEyes, sm);
            Toggle("Invert head roll", ref InvertRoll, sm);
            GUILayout.Label("Talking residents: run Ollama on your PC with OLLAMA_HOST=0.0.0.0 and type its address, e.g. http://192.168.1.20:11434", lab);
            OllamaHost = GUILayout.TextField(OllamaHost, new GUIStyle(GUI.skin.textField) { fontSize = 18 }, GUILayout.Height(40));
            if (OllamaClient.I) GUILayout.Label(OllamaClient.I.status, lab);
            if (HandTracker.I) GUILayout.Label("Hands: " + HandTracker.I.status + $"  ({HandTracker.I.fps:F0} fps)", lab);
            if (GUI.changed) Save();
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        static void Slider(string name, ref float v, float lo, float hi, GUIStyle lab, System.Action<float> after = null, float show = 1f)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{name}: {v * show:0.##}", lab, GUILayout.Width(300));
            float nv = GUILayout.HorizontalSlider(v, lo, hi, GUILayout.Height(36));
            GUILayout.EndHorizontal();
            if (nv != v) { v = nv; after?.Invoke(nv); }
        }

        static void Toggle(string name, ref bool v, GUIStyle st) => v = GUILayout.Toggle(v, (v ? "[x] " : "[ ] ") + name, st, GUILayout.Height(40));

        static void Load()
        {
            Ipd = PlayerPrefs.GetFloat("vr_ipd", Ipd);
            LensSep = PlayerPrefs.GetFloat("vr_lens", LensSep);
            ScreenToLens = PlayerPrefs.GetFloat("vr_s2l", ScreenToLens);
            K1 = PlayerPrefs.GetFloat("vr_k1", K1); K2 = PlayerPrefs.GetFloat("vr_k2", K2);
            Distort = PlayerPrefs.GetInt("vr_distort", Distort ? 1 : 0) == 1;
            CamFov = PlayerPrefs.GetFloat("vr_camfov", CamFov);
            Reach = PlayerPrefs.GetFloat("vr_reach", Reach);
            Quality = PlayerPrefs.GetInt("vr_quality", Quality);
            FlipCam = PlayerPrefs.GetInt("vr_flipcam", 0) == 1;
            SwapEyes = PlayerPrefs.GetInt("vr_swap", 0) == 1;
            InvertRoll = PlayerPrefs.GetInt("vr_invroll", 0) == 1;
            OllamaHost = PlayerPrefs.GetString("vr_ollama", OllamaHost);
        }

        static void Save()
        {
            PlayerPrefs.SetFloat("vr_ipd", Ipd); PlayerPrefs.SetFloat("vr_lens", LensSep); PlayerPrefs.SetFloat("vr_s2l", ScreenToLens);
            PlayerPrefs.SetFloat("vr_k1", K1); PlayerPrefs.SetFloat("vr_k2", K2); PlayerPrefs.SetInt("vr_distort", Distort ? 1 : 0);
            PlayerPrefs.SetFloat("vr_camfov", CamFov); PlayerPrefs.SetFloat("vr_reach", Reach); PlayerPrefs.SetInt("vr_quality", Quality);
            PlayerPrefs.SetInt("vr_flipcam", FlipCam ? 1 : 0); PlayerPrefs.SetInt("vr_swap", SwapEyes ? 1 : 0); PlayerPrefs.SetInt("vr_invroll", InvertRoll ? 1 : 0);
            PlayerPrefs.SetString("vr_ollama", OllamaHost);
            PlayerPrefs.Save();
        }
    }
}
