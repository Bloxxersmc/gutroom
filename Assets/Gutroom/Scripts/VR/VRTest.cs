using System.Collections;
using System.IO;
using UnityEngine;

namespace Gutroom.VR
{
    /// <summary>
    /// PC smoke test of the headset build (-vrsim -gutroomtest -shotdir PATH [-handimg photo.jpg]):
    /// runs the hand models on a photo, then drives scripted hands through a two-handed limb tear,
    /// a punch, a knife slash and a pistol shot, taking stereo screenshots.
    /// </summary>
    public class VRTest : MonoBehaviour
    {
        string dir, handImg;
        StreamWriter log;
        PlayerController pl;
        VRRig rig;

        IEnumerator Start()
        {
            AutoTest.Running = true;
            var args = System.Environment.GetCommandLineArgs();
            dir = Application.persistentDataPath;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-shotdir") dir = args[i + 1];
                if (args[i] == "-handimg") handImg = args[i + 1];
            }
            Directory.CreateDirectory(dir);
            log = new StreamWriter(Path.Combine(dir, "test_log.txt")) { AutoFlush = true };
            Application.logMessageReceived += (c, st, t) => { if (t == LogType.Exception || t == LogType.Error || c.StartsWith("[hands]")) log.WriteLine($"[{Time.time:F1}] {t}: {c}\n{st}"); };
            pl = PlayerController.I;
            yield return new WaitForSeconds(1.5f);
            rig = pl.GetComponent<VRRig>();
            HandRig.SimOn = false;
            yield return Shot("v01_stereo");

            if (!string.IsNullOrEmpty(handImg) && File.Exists(handImg)) yield return PhotoTest();

            // ---------------------------------------------------------------- two-handed tear
            Bot bot = null;
            foreach (var b in Bot.All) if (b.room.name == "living room") { bot = b; break; }
            if (!bot) bot = Bot.All[0];
            var chest = bot.parts[PartId.Chest];
            var arm = bot.parts[PartId.LowerArmL];
            Vector3 c0 = chest.transform.position;
            Vector3 stand = bot.room.Clamp(c0 + bot.transform.forward * 0.75f, 0.3f);
            stand.y = bot.transform.position.y;
            pl.SetView(stand, c0);
            rig.SimLook(c0 + Vector3.down * 0.15f);
            yield return new WaitForSeconds(0.3f);
            HandRig.SimOn = true;
            HandRig.SimL = Local(chest.rb.worldCenterOfMass, false);
            HandRig.SimR = Local(arm.rb.worldCenterOfMass, true);
            HandRig.SimCloseL = HandRig.SimCloseR = 0;
            yield return new WaitForSeconds(0.4f);
            yield return Shot("v02_hands_out");
            HandRig.SimCloseL = 1;
            yield return new WaitForSeconds(0.15f);
            HandRig.SimR = Local(arm.rb.worldCenterOfMass, true);
            HandRig.SimCloseR = 1;
            yield return new WaitForSeconds(0.3f);
            var hr = HandRig.I;
            log.WriteLine($"left holds {(hr.L.grip.rb ? hr.L.grip.rb.name : "nothing")}, right holds {(hr.R.grip.rb ? hr.R.grip.rb.name : "nothing")}");
            yield return Shot("v03_two_hand_grab");

            // yank the right hand back and out, as you would to tear an arm off
            float t0 = Time.time;
            bool mid = false;
            Vector3 start = HandRig.SimR;
            while (arm && bot.PieceWithHead().Contains(arm) && Time.time - t0 < 6f)
            {
                float k = Mathf.Clamp01((Time.time - t0) / 0.8f);
                HandRig.SimR = start + new Vector3(0.28f, -0.05f, -0.3f) * k + new Vector3(0.05f, 0, -0.05f) * Mathf.Sin(Time.time * 9f) * (k >= 1 ? 1 : 0);
                if (Time.frameCount % 15 == 0) log.WriteLine($"[{Time.time - t0:F2}] tearing {(hr.R.grip.tearPart ? hr.R.grip.tearPart.id.ToString() : "-")} load {hr.R.grip.load:F0}N progress {hr.R.grip.ripProgress:F2} heldL {(bool)hr.L.grip.rb} heldR {(bool)hr.R.grip.rb}");
                if (!mid && hr.R.grip.ripProgress > 0.6f) { mid = true; yield return Shot("v04_tearing"); }
                yield return null;
            }
            log.WriteLine($"two-hand tear: {(arm && bot.PieceWithHead().Contains(arm) ? "FAILED, still attached" : "arm off")} after {Time.time - t0:F2}s");
            yield return new WaitForSeconds(0.5f);
            yield return Shot("v05_torn");
            HandRig.SimCloseL = HandRig.SimCloseR = 0;
            yield return new WaitForSeconds(0.3f);

            // ---------------------------------------------------------------- punch
            var head = bot.parts[PartId.Head];
            rig.SimLook(head.transform.position);
            yield return new WaitForSeconds(0.2f);
            int hp0 = Wounds(bot);
            HandRig.SimCloseR = 1;
            Vector3 hl = Local(head.transform.position, true);
            HandRig.SimR = hl + new Vector3(0.05f, 0, -0.3f);
            yield return new WaitForSeconds(0.3f);
            for (int i = 0; i < 6; i++) { HandRig.SimR += new Vector3(-0.01f, 0, 0.08f); yield return null; }
            yield return new WaitForSeconds(0.2f);
            log.WriteLine($"punch: wounds {hp0} -> {Wounds(bot)} (a hard punch bruises)");
            yield return Shot("v06_punch");

            // ---------------------------------------------------------------- knife (left pinch switches tool)
            HandRig.SimCloseR = 0;
            HandRig.SimPinchL = 1; yield return new WaitForSeconds(0.15f); HandRig.SimPinchL = 0; yield return new WaitForSeconds(0.15f);
            log.WriteLine("tool after left pinch: " + pl.tool);
            HandRig.SimCloseR = 1;
            var tgt = bot.parts[PartId.Abdomen];
            rig.SimLook(tgt.transform.position);
            yield return new WaitForSeconds(0.2f);
            int w0 = Wounds(bot);
            Vector3 kl = Local(tgt.transform.position, true);
            HandRig.SimR = kl + new Vector3(0.25f, 0.05f, -0.12f);
            yield return new WaitForSeconds(0.3f);
            for (int i = 0; i < 8; i++) { HandRig.SimR += new Vector3(-0.07f, -0.01f, 0.02f); yield return null; }
            yield return new WaitForSeconds(0.3f);
            log.WriteLine($"knife: wounds {w0} -> {Wounds(bot)}");
            yield return Shot("v07_knife");

            // ---------------------------------------------------------------- pistol
            HandRig.SimPinchL = 1; yield return new WaitForSeconds(0.15f); HandRig.SimPinchL = 0; yield return new WaitForSeconds(0.15f);
            log.WriteLine("tool after second pinch: " + pl.tool);
            HandRig.SimCloseR = 0;
            HandRig.SimR = new Vector3(0.12f, -0.12f, 0.4f);
            yield return new WaitForSeconds(0.3f);
            HandRig.SimPinchR = 1; yield return new WaitForSeconds(0.1f);
            yield return Shot("v08_pistol");
            HandRig.SimPinchR = 0;
            yield return new WaitForSeconds(0.3f);
            log.WriteLine("frame time " + (Time.smoothDeltaTime * 1000f).ToString("F1") + " ms");
            log.WriteLine("done");
            Application.Quit();
        }

        static int Wounds(Bot b) { int n = 0; foreach (var s in b.skins) if (s) n += s.wounds.count; return n; }

        /// <summary>World point -> the simulated palm position (head space, before reach gain) that puts the hand there.</summary>
        Vector3 Local(Vector3 world, bool right)
        {
            Vector3 shoulder = new Vector3(right ? 0.17f : -0.17f, -0.22f, 0);
            Vector3 p = pl.CamT.InverseTransformPoint(world);
            return shoulder + (p - shoulder) / VRMode.Reach;
        }

        IEnumerator PhotoTest()
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.LoadImage(File.ReadAllBytes(handImg));
            var tr = HandTracker.Create(tex);
            float t0 = Time.time;
            while (Time.time - t0 < 4f && tr.frames < 6) yield return null;
            int n = 0;
            var draw = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false);
            draw.SetPixels32(tex.GetPixels32());
            foreach (var h in tr.hands)
            {
                if (!h.present) continue;
                n++;
                log.WriteLine($"photo hand {h.id}: score {h.score:F2} handedness {h.handedness:F2} wrist depth {h.cam[0].z:F2} m, wrist->middle MCP {(h.cam[9] - h.cam[0]).magnitude * 100:F1} cm, index tip px {h.img[8]}");
                foreach (var p in h.img)
                    for (int dy = -4; dy <= 4; dy++) for (int dx = -4; dx <= 4; dx++)
                    {
                        int x = (int)p.x + dx, y = (int)p.y + dy;
                        if (x >= 0 && y >= 0 && x < draw.width && y < draw.height) draw.SetPixel(x, y, n == 1 ? Color.red : Color.cyan);
                    }
            }
            log.WriteLine($"photo test: {n} hand(s) after {tr.frames} frames, status '{tr.status}'");
            draw.Apply();
            File.WriteAllBytes(Path.Combine(dir, "v00_handtrack.png"), draw.EncodeToPNG());
            Destroy(tr.gameObject);
        }

        IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
            log.WriteLine($"[{Time.time:F1}] shot {name}");
            yield return null;
        }
    }
}
