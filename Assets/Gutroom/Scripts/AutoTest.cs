using System.Collections;
using System.IO;
using UnityEngine;

namespace Gutroom
{
    /// <summary>Scripted smoke test (run the build with -gutroomtest -shotdir PATH): stages gore, grabs screenshots, logs AI lines, quits.</summary>
    public class AutoTest : MonoBehaviour
    {
        public static bool Running, RipHeld;
        string dir;
        StreamWriter log;

        IEnumerator Start()
        {
            Running = true;
            var args = System.Environment.GetCommandLineArgs();
            dir = Application.persistentDataPath;
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-shotdir") dir = args[i + 1];
            Directory.CreateDirectory(dir);
            log = new StreamWriter(Path.Combine(dir, "test_log.txt")) { AutoFlush = true };
            ChatLog.OnLine += s => log.WriteLine($"[{Time.time:F1}] CHAT {s}");
            Application.logMessageReceived += (c, st, t) => { if (t == LogType.Exception || t == LogType.Error) log.WriteLine($"[{Time.time:F1}] {t}: {c}\n{st}"); };

            var pl = PlayerController.I;
            yield return new WaitForSeconds(2f);
            yield return Shot("01_spawn_hallway");

            // look at a living-room resident
            Bot bot = null;
            foreach (var b in Bot.All) if (b.room.name == "living room") { bot = b; break; }
            if (!bot) bot = Bot.All[0];
            Vector3 bp = bot.transform.position;
            pl.SetView(bot.room.Clamp(bp + bot.transform.forward * 2.2f, 0.5f), bp + Vector3.up * 1.4f);
            bot.brain.engagedUntil = Time.time + 60f;
            yield return new WaitForSeconds(1f);
            yield return Shot("02_resident");
            {
                Vector3 hp = bot.HeadPos;
                pl.SetView(hp + bot.transform.forward * 0.75f - Vector3.up * 1.55f, hp);
                yield return new WaitForSeconds(0.2f);
                yield return Shot("02b_face");
                pl.SetView(bot.room.Clamp(bp + bot.transform.forward * 2.2f, 0.5f), bp + Vector3.up * 1.4f);
            }

            log.WriteLine("AI status: " + OllamaClient.I.status);
            bot.brain.ForceAmbient();
            yield return WaitLine(bot, 25f);
            yield return Shot("03_talking");
            bot.brain.PlayerSays("Are we in a simulation?");
            yield return WaitLine(bot, 25f);
            yield return Shot("04_reply");

            // x-ray: hide one bot's skin to check organ + skeleton placement
            foreach (var sk in bot.skins) sk.smr.enabled = false;
            pl.SetView(bot.room.Clamp(bp + bot.transform.forward * 1.3f, 0.4f), bp + Vector3.up * 1.2f);
            yield return new WaitForSeconds(0.3f);
            yield return Shot("05a_xray");
            foreach (var sk in bot.skins) sk.smr.enabled = true;

            // knife the belly open
            var abd = bot.parts[PartId.Abdomen];
            pl.SetView(bot.room.Clamp(abd.transform.position + bot.transform.forward * 1.4f, 0.4f), abd.transform.position);
            bot.Hit(abd, 50, DamageType.Cut, abd.transform.position + bot.transform.forward * 0.13f, -bot.transform.forward, 5, bot.transform.forward);
            yield return new WaitForSeconds(2.5f);
            LookAt(pl, bot);
            yield return Shot("05_eviscerated");

            // reach in and pull an organ out
            {
                Organ target = null;
                foreach (var o in abd.organs) if (o && o.organ && !o.loose && o.gameObject.activeInHierarchy && (target == null || o.label == "liver")) target = o;
                log.WriteLine("organ target: " + (target ? target.label : "none"));
                if (target)
                {
                    pl.Grab(abd.rb, target.GetComponent<Renderer>().bounds.center, 1.0f);
                    log.WriteLine("organ grab: " + (pl.grabbed ? pl.grabbed.name : "nothing"));
                    RipHeld = true;
                    float t1 = Time.time;
                    while (pl.grabbed && pl.grabbed.GetComponent<Organ>() && !pl.grabbed.GetComponent<Organ>().free && Time.time - t1 < 5f)
                    {
                        if (Time.time - t1 > 0.6f && Time.time - t1 < 0.65f) yield return Shot("05b_organ_stretch");
                        yield return null;
                    }
                    RipHeld = false;
                    log.WriteLine("organ torn out after " + (Time.time - t1).ToString("F2") + "s");
                    yield return new WaitForSeconds(0.4f);
                    yield return Shot("05c_organ_out");
                    pl.Release();
                }
            }

            // crack the chest open
            var chest = bot.parts[PartId.Chest];
            for (int i = 0; i < 3 && !bot.chestOpen; i++)
                bot.Hit(chest, 30, DamageType.Cut, chest.transform.TransformPoint(0, 0.1f, 0.11f), -chest.transform.forward, 2, chest.transform.forward);
            yield return new WaitForSeconds(1.5f);
            {
                Vector3 c = chest.transform.position;
                pl.SetView(bot.room.Clamp(c + new Vector3(0.6f, 0, 0.5f), 0.3f), c);
            }
            yield return Shot("05d_chest_open");

            // grab the left forearm and rip it off: watch the skin stretch
            var arm = bot.parts[PartId.LowerArmL];
            LookAtPoint(pl, arm.transform.position);
            yield return new WaitForFixedUpdate();
            pl.Grab(arm.rb, arm.rb.worldCenterOfMass, 1.2f);
            log.WriteLine("grabbed: " + (pl.grabbed ? pl.grabbed.name : "nothing"));
            RipHeld = true;
            float t0 = Time.time;
            bool stretchShot = false;
            while (arm && arm.joint && Time.time - t0 < 5f)
            {
                if (!stretchShot && pl.ripProgress > 0.75f) { stretchShot = true; yield return Shot("06a_skin_stretch"); }
                yield return null;
            }
            RipHeld = false;
            log.WriteLine("rip done after " + (Time.time - t0).ToString("F2") + "s; joint left: " + (arm && arm.joint));
            yield return new WaitForSeconds(0.6f);
            yield return Shot("06_arm_ripped");
            pl.Release();
            LookAt(pl, bot);
            yield return Shot("07_reaction");

            // tear in half
            bot.Dismember(bot.parts[PartId.Abdomen], DamageType.Rip, Vector3.up);
            yield return new WaitForSeconds(2f);
            LookAt(pl, bot);
            yield return Shot("08_torn_in_half");

            // second victim: nail the leg down, pull the body away from it
            Bot b2 = null;
            foreach (var b in Bot.All) if (b != bot && b.alive) { b2 = b; break; }
            if (b2)
            {
                b2.GoRagdoll();
                yield return new WaitForSeconds(2.5f);
                var shin = b2.parts[PartId.ShinR];
                Vector3 sp = shin.rb.worldCenterOfMass;
                pl.SetView(b2.room.Clamp(sp + new Vector3(0.35f, 0, 0.35f), 0.3f), sp);
                yield return new WaitForSeconds(0.2f);
                LookAtPoint(pl, sp);
                yield return new WaitForFixedUpdate();
                pl.Nail();
                string nailedWhat = "";
                foreach (var p in b2.parts.Values) if (p && p.GetComponent<FixedJoint>()) nailedWhat += p.id + " ";
                log.WriteLine("nailed: " + nailedWhat + "(last nail hit " + pl.lastNailHit + ")");
                yield return new WaitForSeconds(0.5f);
                var ch2 = b2.parts[PartId.Chest];
                pl.SetView(b2.room.Clamp(ch2.transform.position + new Vector3(-1.2f, 0, -0.6f), 0.3f), ch2.transform.position);
                yield return new WaitForFixedUpdate();
                pl.Grab(ch2.rb, ch2.rb.worldCenterOfMass, 0.6f);
                RipHeld = true;
                float t2 = Time.time;
                bool s2 = false;
                int before = 0; foreach (var p in b2.parts.Values) if (p.joint) before++;
                while (Time.time - t2 < 6f)
                {
                    int now = 0; foreach (var p in b2.parts.Values) if (p.joint) now++;
                    if (now < before) break;
                    if (!s2 && pl.ripProgress > 0.7f) { s2 = true; yield return Shot("09a_nailed_stretch"); }
                    yield return null;
                }
                RipHeld = false;
                foreach (var p in b2.parts.Values) if (!p.joint && p.parentPart) log.WriteLine("b2 torn joint: " + p.id);
                yield return new WaitForSeconds(0.8f);
                yield return Shot("09_nailed_torn");
                pl.Release();

                // and a headshot
                yield return new WaitForSeconds(0.5f);
                var head = b2.parts[PartId.Head];
                Vector3 hp = head.transform.position;
                pl.SetView(b2.room.Clamp(hp + Vector3.right * 1.2f, 0.4f), hp);
                yield return new WaitForSeconds(0.3f);
                for (int i = 0; i < 2 && !b2.headGone; i++)
                {
                    LookAtPoint(pl, b2.parts[PartId.Head].transform.TransformPoint(0, 0.15f, 0));
                    yield return null;
                    pl.Shoot();
                    yield return new WaitForSeconds(0.25f);
                }
                yield return new WaitForSeconds(1.5f);
                yield return Shot("10_headshot");
            }

            // interiors
            pl.SetView(new Vector3(9.0f, 0, 0.6f), new Vector3(12.5f, 0.8f, 4f)); yield return new WaitForSeconds(0.5f); yield return Shot("11_kitchen");
            pl.SetView(new Vector3(5.3f, 0, 8.6f), new Vector3(0.5f, 0.6f, 12.5f)); yield return new WaitForSeconds(0.5f); yield return Shot("12_bedroom");
            pl.SetView(new Vector3(7.2f, 0, 3.8f), new Vector3(1f, 0.8f, 1.5f)); yield return new WaitForSeconds(0.5f); yield return Shot("13_living");

            log.WriteLine("fps estimate: " + (1f / Time.smoothDeltaTime).ToString("F0"));
            log.WriteLine("DONE");
            log.Close();
            Application.Quit();
        }

        static void LookAt(PlayerController pl, Bot b)
        {
            BodyPart core = b.parts.TryGetValue(PartId.Abdomen, out var a) && a ? a : b.parts[PartId.Pelvis];
            Vector3 c = core.transform.position;
            Vector3 from = c + new Vector3(1.3f, 0, 0.9f);
            from = b.room.Clamp(from, 0.4f);
            pl.SetView(new Vector3(from.x, 0, from.z), c);
        }

        static void LookAtPoint(PlayerController pl, Vector3 p) => pl.SetView(pl.transform.position, p);

        IEnumerator WaitLine(Bot b, float timeout)
        {
            float t = Time.time;
            string before = b.brain.line;
            float until = b.brain.lineUntil;
            while (Time.time - t < timeout && (b.brain.thinking || (b.brain.line == before && b.brain.lineUntil == until))) yield return null;
            yield return new WaitForSeconds(0.3f);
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
