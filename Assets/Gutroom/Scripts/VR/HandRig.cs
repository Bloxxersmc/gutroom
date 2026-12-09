using UnityEngine;

namespace Gutroom.VR
{
    /// <summary>
    /// Your tracked hands in the world. Landmarks from the camera are filtered, placed in front of the head
    /// (with a little extra reach), drawn as hands, read as gestures and turned into grabs, tears, punches,
    /// knife cuts and shots. Each hand owns a Grip; holding one body with both makes the joints between them tear.
    /// </summary>
    public class HandRig : MonoBehaviour
    {
        public static HandRig I;
        public class Hand
        {
            public bool right;
            public int trackId = -1;
            public bool visible;
            public float lastSeen = -10;
            public readonly Vector3[] local = new Vector3[21];     // filtered, head space
            public readonly Vector3[] world = new Vector3[21];
            public readonly OneEuro[] filt = new OneEuro[21];
            public Vector3 palm, palmPrev, vel, grabPoint;
            public float closed, pinchDist, indexClosed, othersClosed;
            public bool fist, pinch, trigger;
            public bool fistEdge, pinchEdge, triggerEdge;
            public readonly Grip grip = new Grip();
            public Vector3 holdLocal;                            // grab offset in head space
            public float punchCd, cutCd, fireCd;
            public Vector3 tipPrev, midPrev;
            public Transform root;
            public Transform[] joints, bones;
            public Transform knife, gun, nailgun;
            public Light flash;
            public float flashOff;
            public Hand() { for (int i = 0; i < 21; i++) filt[i] = new OneEuro(); }
        }

        public readonly Hand L = new Hand { right = false }, R = new Hand { right = true };
        public Hand[] Both => new[] { L, R };
        PlayerController pl;
        Material skin, nailM;

        // camera position on the phone relative to the eyes (head space)
        public static Vector3 CamOffset = new Vector3(0, 0, 0.07f);
        static readonly int[] Bones = { 0, 1, 1, 2, 2, 3, 3, 4, 0, 5, 5, 6, 6, 7, 7, 8, 5, 9, 9, 10, 10, 11, 11, 12, 9, 13, 13, 14, 14, 15, 15, 16, 13, 17, 0, 17, 17, 18, 18, 19, 19, 20 };
        static readonly float[] JointR = { 0.022f, 0.016f, 0.013f, 0.011f, 0.0095f, 0.012f, 0.0105f, 0.0095f, 0.0085f, 0.012f, 0.011f, 0.0098f, 0.0088f, 0.0115f, 0.0102f, 0.0092f, 0.0082f, 0.011f, 0.0092f, 0.0084f, 0.0076f };

        void Awake()
        {
            I = this;
            pl = GetComponent<PlayerController>();
            L.grip.other = R.grip; R.grip.other = L.grip;
            skin = Mats.Lit(new Color(0.74f, 0.53f, 0.43f), 0.42f);
            nailM = Mats.Lit(new Color(0.85f, 0.68f, 0.62f), 0.7f);
            Build(L); Build(R);
        }

        void Build(Hand h)
        {
            h.root = new GameObject(h.right ? "HandR" : "HandL").transform;
            h.joints = new Transform[21];
            for (int i = 0; i < 21; i++)
            {
                var j = Util.Prim(PrimitiveType.Sphere, h.root, Vector3.zero, Vector3.one * JointR[i] * 2f, i == 4 || i == 8 || i == 12 || i == 16 || i == 20 ? nailM : skin, false);
                h.joints[i] = j.transform;
            }
            h.bones = new Transform[Bones.Length / 2];
            for (int b = 0; b < h.bones.Length; b++)
                h.bones[b] = Util.Prim(PrimitiveType.Capsule, h.root, Vector3.zero, Vector3.one * 0.02f, skin, false).transform;
            // palm: a flattened capsule filling the space between the knuckles and the wrist
            var palm = Util.Prim(PrimitiveType.Sphere, h.root, Vector3.zero, Vector3.one, skin, false);
            palm.name = "palm";

            var dark = Mats.Lit(new Color(0.05f, 0.05f, 0.05f), 0.35f);
            var steel = Mats.Lit(new Color(0.75f, 0.75f, 0.78f), 0.9f, 1f);
            h.knife = new GameObject("knife").transform; h.knife.SetParent(h.root, false);
            Util.Prim(PrimitiveType.Cube, h.knife, new Vector3(0, 0, 0.0f), new Vector3(0.026f, 0.03f, 0.11f), dark, false);
            Util.Prim(PrimitiveType.Cube, h.knife, new Vector3(0, 0.004f, 0.16f), new Vector3(0.005f, 0.034f, 0.2f), steel, false);
            var gunM = Mats.Lit(new Color(0.08f, 0.08f, 0.09f), 0.6f, 0.8f);
            h.gun = new GameObject("pistol").transform; h.gun.SetParent(h.root, false);
            Util.Prim(PrimitiveType.Cube, h.gun, new Vector3(0, 0.035f, 0.05f), new Vector3(0.032f, 0.038f, 0.19f), gunM, false);
            Util.Prim(PrimitiveType.Cube, h.gun, new Vector3(0, -0.02f, -0.02f), new Vector3(0.028f, 0.09f, 0.04f), dark, false).transform.localRotation = Quaternion.Euler(15, 0, 0);
            h.nailgun = new GameObject("nailgun").transform; h.nailgun.SetParent(h.root, false);
            Util.Prim(PrimitiveType.Cube, h.nailgun, new Vector3(0, 0.04f, 0.06f), new Vector3(0.05f, 0.07f, 0.22f), Mats.Lit(new Color(0.75f, 0.45f, 0.05f), 0.4f), false);
            var fl = new GameObject("flash"); fl.transform.SetParent(h.gun, false); fl.transform.localPosition = new Vector3(0, 0.035f, 0.17f);
            h.flash = fl.AddComponent<Light>(); h.flash.type = LightType.Point; h.flash.range = 6; h.flash.intensity = 6; h.flash.color = new Color(1f, 0.75f, 0.4f); h.flash.enabled = false;
            Util.NoShadows(h.root.gameObject);
            h.root.gameObject.SetActive(false);
        }

        public void ReleaseAll() { L.grip.Release(); R.grip.Release(); }

        // ------------------------------------------------------------------ tracking -> world
        void Update()
        {
            if (!VRMode.On) { L.root.gameObject.SetActive(false); R.root.gameObject.SetActive(false); return; }
            var cam = pl.CamT;
            if (VRMode.Sim) SimHands();
            else if (HandTracker.I) Feed(HandTracker.I);

            foreach (var h in Both)
            {
                bool vis = Time.time - h.lastSeen < 0.25f;
                if (!vis && h.visible && h.grip.Held) h.grip.Release();
                h.visible = vis;
                h.root.gameObject.SetActive(vis);
                if (!vis) { h.trackId = -1; continue; }

                // head space -> world, with reach gain from the shoulder
                Vector3 shoulder = new Vector3(h.right ? 0.17f : -0.17f, -0.22f, 0);
                for (int i = 0; i < 21; i++)
                {
                    var p = h.local[i];
                    p = shoulder + (p - shoulder) * VRMode.Reach;
                    h.world[i] = cam.TransformPoint(p);
                }
                h.palmPrev = h.palm;
                h.palm = (h.world[0] + h.world[5] + h.world[9] + h.world[13] + h.world[17]) / 5f;
                var v = (h.palm - h.palmPrev) / Mathf.Max(1e-3f, Time.deltaTime);
                h.vel = Vector3.Lerp(h.vel, v.magnitude < 12f ? v : Vector3.zero, 0.5f);
                h.grabPoint = h.palm + (h.world[9] - h.world[0]).normalized * 0.02f;
                Gestures(h);
                Draw(h);
                Act(h);
            }
        }

        void Feed(HandTracker t)
        {
            var rot = Quaternion.identity;
            if (t.webcam) rot = Quaternion.Euler(0, 0, -t.webcam.videoRotationAngle);
            foreach (var th in t.hands)
            {
                if (!th.present || Time.time - th.time > 0.2f) continue;
                // which of our hands is this? keep the assignment while it is tracked, else go by side of the view
                Hand h = L.trackId == th.id ? L : R.trackId == th.id ? R : null;
                if (h == null)
                {
                    float x = (rot * th.cam[0]).x;
                    h = x < 0 ? L : R;
                    var o = h == L ? R : L;
                    if (h.trackId >= 0 && Time.time - h.lastSeen < 0.2f) { if (o.trackId < 0 || Time.time - o.lastSeen > 0.2f) h = o; else continue; }
                    h.trackId = th.id;
                    for (int i = 0; i < 21; i++) h.filt[i].Reset();
                }
                for (int i = 0; i < 21; i++)
                {
                    var p = rot * th.cam[i] + CamOffset;
                    h.local[i] = h.filt[i].Filter(p, Time.time);
                }
                h.lastSeen = Time.time;
            }
        }

        void Gestures(Hand h)
        {
            var w = h.local;   // head space, metres: gestures are about shape, not where the hand is
            Vector3 palmC = (w[0] + w[5] + w[9] + w[13] + w[17]) / 5f;
            float scale = Mathf.Max(0.04f, (w[9] - w[0]).magnitude);
            float Curl(int tip, float open) => 1f - Mathf.Clamp01(((w[tip] - palmC).magnitude / scale - 0.45f) / (open - 0.45f));
            h.indexClosed = Curl(8, 1.15f);
            float m = Curl(12, 1.22f), r = Curl(16, 1.12f), p = Curl(20, 0.95f);
            h.othersClosed = (m + r + p) / 3f;
            h.closed = (h.indexClosed + m + r + p) / 4f;
            h.pinchDist = (w[4] - w[8]).magnitude / scale;

            bool fist = h.fist ? h.closed > 0.35f : h.closed > 0.62f;
            bool pinch = h.othersClosed < 0.55f && h.indexClosed < 0.75f && (h.pinch ? h.pinchDist < 0.55f : h.pinchDist < 0.32f);
            bool trig = h.othersClosed > 0.5f && (h.trigger ? h.indexClosed > 0.4f : h.indexClosed > 0.65f);
            h.fistEdge = fist && !h.fist; h.pinchEdge = pinch && !h.pinch; h.triggerEdge = trig && !h.trigger;
            h.fist = fist; h.pinch = pinch; h.trigger = trig;
        }

        void Draw(Hand h)
        {
            for (int i = 0; i < 21; i++) h.joints[i].position = h.world[i];
            for (int b = 0; b < h.bones.Length; b++)
            {
                Vector3 a = h.world[Bones[2 * b]], c = h.world[Bones[2 * b + 1]];
                var t = h.bones[b];
                Vector3 d = c - a;
                float len = d.magnitude;
                float rad = Mathf.Min(JointR[Bones[2 * b]], JointR[Bones[2 * b + 1]]) * 2f;
                t.position = (a + c) * 0.5f;
                t.rotation = len > 1e-5f ? Quaternion.FromToRotation(Vector3.up, d) : Quaternion.identity;
                t.localScale = new Vector3(rad, len * 0.5f + rad * 0.5f, rad);
            }
            var palm = h.root.Find("palm");
            Vector3 across = h.world[17] - h.world[5], along = (h.world[9] - h.world[0]);
            Vector3 n = Vector3.Cross(along, across).normalized;
            palm.position = (h.world[0] * 0.8f + h.world[5] + h.world[9] + h.world[13] + h.world[17] * 1.2f) / 5f;
            if (n.sqrMagnitude > 0.5f) palm.rotation = Quaternion.LookRotation(n, along);
            palm.localScale = new Vector3(across.magnitude * 1.25f, along.magnitude * 1.05f, 0.032f);

            var tool = h.right ? pl.tool : PlayerController.Tool.Hands;
            h.knife.gameObject.SetActive(tool == PlayerController.Tool.Knife);
            h.gun.gameObject.SetActive(tool == PlayerController.Tool.Pistol);
            h.nailgun.gameObject.SetActive(tool == PlayerController.Tool.Nails);
            if (tool == PlayerController.Tool.Knife) { h.knife.position = h.palm; h.knife.rotation = Quaternion.LookRotation(BladeDir(h), -n); }
            else if (tool != PlayerController.Tool.Hands)
            {
                var aim = Aim(h);
                var t = tool == PlayerController.Tool.Pistol ? h.gun : h.nailgun;
                t.position = h.palm - aim * 0.03f; t.rotation = Quaternion.LookRotation(aim, -along);
            }
            if (h.flash.enabled && Time.time > h.flashOff) h.flash.enabled = false;
        }

        static Vector3 BladeDir(Hand h) => (h.world[5] - h.world[17]).normalized;   // hammer grip: the blade leaves the fist by the thumb
        static Vector3 Aim(Hand h)
        {
            Vector3 a = (h.world[9] - h.world[0]).normalized;
            if (h.indexClosed < 0.4f) a = (a + (h.world[8] - h.world[5]).normalized * 2f).normalized;
            return a;
        }

        // ------------------------------------------------------------------ actions
        void Act(Hand h)
        {
            var tool = h.right ? pl.tool : PlayerController.Tool.Hands;
            h.punchCd -= Time.deltaTime; h.cutCd -= Time.deltaTime; h.fireCd -= Time.deltaTime;

            // left-hand pinch cycles the right hand's tool
            if (!h.right && h.pinchEdge && !h.grip.Held)
            {
                pl.SelectTool((PlayerController.Tool)(((int)pl.tool + 1) % 4));
                if (R.grip.Held && pl.tool != PlayerController.Tool.Hands) R.grip.Release();
                Haptics.Pulse(25, 120);
            }

            switch (tool)
            {
                case PlayerController.Tool.Hands:
                    if (h.fistEdge && !h.grip.Held) TryGrab(h);
                    if (h.grip.Held && !h.fist)
                    {
                        var rb = h.grip.rb;
                        h.grip.Release();
                        if (rb && h.vel.magnitude > 1.5f) rb.AddForce(h.vel * 1.1f, ForceMode.VelocityChange);
                    }
                    if (!h.grip.Held) Strike(h);
                    break;
                case PlayerController.Tool.Knife:
                    Cut(h);
                    break;
                case PlayerController.Tool.Pistol:
                case PlayerController.Tool.Nails:
                    if ((h.triggerEdge || h.pinchEdge) && h.fireCd <= 0)
                    {
                        var aim = Aim(h);
                        var from = h.palm + aim * 0.12f;
                        bool hit = tool == PlayerController.Tool.Pistol ? pl.Shoot(from, aim) : pl.Nail(from, aim);
                        h.fireCd = tool == PlayerController.Tool.Pistol ? 0.16f : 0.25f;
                        if (tool == PlayerController.Tool.Pistol) { h.flash.enabled = true; h.flashOff = Time.time + 0.05f; }
                        Haptics.Pulse(tool == PlayerController.Tool.Pistol ? 45 : 30, 255);
                    }
                    break;
            }
        }

        void TryGrab(Hand h)
        {
            var eye = pl.CamT.position;
            // 1: anything solid right in your hand
            Rigidbody best = null; Vector3 bp = default; float bd = 0.13f;
            foreach (var c in Physics.OverlapSphere(h.grabPoint, 0.13f, PlayerController.Mask, QueryTriggerInteraction.Ignore))
            {
                var rb = c.attachedRigidbody;
                if (!Grabbable(rb)) continue;
                var cp = c.ClosestPoint(h.grabPoint);
                float d = (cp - h.grabPoint).magnitude;
                if (d < bd) { bd = d; best = rb; bp = cp; }
            }
            Vector3 offset = Vector3.zero;
            // 2: what your hand covers in your view, a little beyond it (depth from one camera is never exact)
            if (!best)
            {
                Vector3 dir = (h.grabPoint - eye).normalized;
                float reach = (h.grabPoint - eye).magnitude + 0.7f;
                if (Physics.SphereCast(eye, 0.04f, dir, out var hit, reach, PlayerController.Mask, QueryTriggerInteraction.Ignore) && Grabbable(hit.rigidbody))
                {
                    best = hit.rigidbody; bp = hit.point;
                    offset = hit.point - h.grabPoint;
                }
            }
            if (!best) return;
            if (h.grip.Grab(best, bp, eye))
            {
                h.holdLocal = pl.CamT.InverseTransformVector(offset);
                Haptics.Pulse(30, 160);
                Sfx.Play(Sfx.Squelch, bp, 0.25f);
            }
        }

        /// <summary>Loose objects, and bot parts even while the bot is still standing (grabbing knocks it into ragdoll).</summary>
        static bool Grabbable(Rigidbody rb)
        {
            if (!rb) return false;
            if (!rb.isKinematic) return true;
            var bp = rb.GetComponent<BodyPart>();
            return bp && bp.bot;
        }

        void Strike(Hand h)
        {
            float speed = h.vel.magnitude;
            bool punch = h.closed > 0.5f && speed > 2.0f, slap = h.closed < 0.3f && speed > 2.6f;
            if ((!punch && !slap) || h.punchCd > 0) return;
            Vector3 d = h.palm - h.palmPrev;
            if (d.sqrMagnitude < 1e-6f) return;
            if (!Physics.SphereCast(h.palmPrev - d.normalized * 0.05f, 0.06f, d.normalized, out var hit, d.magnitude + 0.08f, PlayerController.Mask, QueryTriggerInteraction.Ignore)) return;
            var bp = hit.rigidbody ? hit.rigidbody.GetComponent<BodyPart>() : null;
            Vector3 dir = h.vel / speed;
            if (bp && bp.bot)
            {
                float dmg = punch ? Mathf.Clamp(speed * 7f, 8f, 40f) : Mathf.Clamp(speed * 2.5f, 3f, 10f);
                bp.bot.Hit(bp, dmg, DamageType.Blunt, hit.point, dir, punch ? speed * 14f : speed * 6f, hit.normal);
            }
            else if (hit.rigidbody) hit.rigidbody.AddForceAtPosition(dir * speed * 3f, hit.point, ForceMode.Impulse);
            Sfx.Play(Sfx.Thud, hit.point, Mathf.Clamp01(speed / 5f));
            Haptics.Pulse(punch ? 50 : 30, punch ? 255 : 150);
            h.punchCd = 0.3f;
        }

        void Cut(Hand h)
        {
            var dir = BladeDir(h);
            Vector3 tip = h.palm + dir * 0.26f, mid = h.palm + dir * 0.14f;
            Vector3 dv = tip - h.tipPrev;
            float speed = dv.magnitude / Mathf.Max(1e-3f, Time.deltaTime);
            if (speed > 1.3f && h.cutCd <= 0 && h.tipPrev != Vector3.zero)
            {
                foreach (var (a, b) in new[] { (h.tipPrev, tip), (h.midPrev, mid) })
                {
                    Vector3 s = b - a;
                    if (s.sqrMagnitude < 1e-6f) continue;
                    if (!Physics.SphereCast(a, 0.02f, s.normalized, out var hit, s.magnitude, PlayerController.Mask, QueryTriggerInteraction.Ignore)) continue;
                    var bp = hit.rigidbody ? hit.rigidbody.GetComponent<BodyPart>() : null;
                    if (bp && bp.bot)
                    {
                        bp.bot.Hit(bp, Mathf.Clamp(speed * 14f, 15f, 45f), DamageType.Cut, hit.point, s.normalized, 10, hit.normal);
                        Haptics.Pulse(35, 200);
                        h.cutCd = 0.15f;
                    }
                    else if (hit.rigidbody)
                    {
                        var gj = hit.rigidbody.GetComponent<ConfigurableJoint>();
                        if (gj && hit.rigidbody.name.StartsWith("gut")) { Util.Kill(gj); Blood.Burst(hit.point, hit.normal, 20, 2f); Sfx.Play(Sfx.Squelch, hit.point, 0.7f); }
                        hit.rigidbody.AddForceAtPosition(s.normalized * 3f, hit.point, ForceMode.Impulse);
                        h.cutCd = 0.15f;
                    }
                    break;
                }
            }
            h.tipPrev = tip; h.midPrev = mid;
        }

        void FixedUpdate()
        {
            if (!VRMode.On) return;
            foreach (var h in Both)
            {
                if (!h.grip.Held) continue;
                Vector3 target = h.grabPoint + pl.CamT.TransformVector(h.holdLocal);
                // the offset from grabbing at a distance shrinks as you pull the thing in
                h.holdLocal = Vector3.MoveTowards(h.holdLocal, Vector3.zero, Time.fixedDeltaTime * 0.25f);
                // a yank: the hand moving fast away from the joint it is tearing
                float heave = 0;
                if (h.grip.tearPart)
                {
                    // you can't feel the resistance, so how far your hand has gone past where the limb can follow
                    // stands for how hard you are pulling (a 25 cm overreach ~ a full-body heave), plus a yank bonus
                    Vector3 away = (h.grip.Point - h.grip.tearPart.transform.position).normalized;
                    float over = Mathf.Max(0, Vector3.Dot(target - h.grip.Point, away) - 0.03f);
                    heave = Mathf.Min(2200f, over * 8000f) + 1100f * Mathf.Clamp01((Vector3.Dot(h.vel, away) - 0.35f) / 1.2f);
                }
                else if (h.grip.tearOrgan) heave = 900f * Mathf.Clamp01((h.vel.magnitude - 0.4f) / 1.2f);
                int before = h.grip.layersFailed;
                h.grip.Step(target, heave, Time.fixedDeltaTime);
                if (h.grip.layersFailed > before) Haptics.Pulse(90, 255);
                else if (h.grip.tearPart && h.grip.ripProgress > 0.05f) Haptics.Strain(h.grip.ripProgress);
            }
        }

        // ------------------------------------------------------------------ PC test: scripted hands
        public static Vector3 SimL = new Vector3(-0.2f, -0.2f, 0.45f), SimR = new Vector3(0.2f, -0.2f, 0.45f);   // head space
        public static float SimCloseL, SimCloseR, SimPinchL, SimPinchR;
        public static bool SimOn = true;

        void SimHands()
        {
            if (!SimOn) return;
            SimHand(L, SimL, SimCloseL, SimPinchL);
            SimHand(R, SimR, SimCloseR, SimPinchR);
        }

        void SimHand(Hand h, Vector3 palmLocal, float close, float pinch)
        {
            var open = HandPoses.Open; var fist = HandPoses.Fist; var pin = HandPoses.Pinch;
            // the hand stands up in front of you, palm away, tilted forward a bit
            var rot = Quaternion.Euler(-35, 0, h.right ? -10 : 10);
            for (int i = 0; i < 21; i++)
            {
                var p = Vector3.Lerp(Vector3.Lerp(open[i], fist[i], close), pin[i], pinch * (1 - close));
                if (!h.right) p.x = -p.x;
                h.local[i] = palmLocal + rot * (p - new Vector3(0, 0.07f, 0));
            }
            h.lastSeen = Time.time;
        }
    }

    /// <summary>Reference hand shapes (right hand, metres, wrist at origin, fingers up, palm facing +z).</summary>
    public static class HandPoses
    {
        public static readonly Vector3[] Open =
        {
            new Vector3(0,0,0),
            new Vector3(-0.025f,0.02f,0), new Vector3(-0.045f,0.045f,0), new Vector3(-0.06f,0.07f,0), new Vector3(-0.07f,0.09f,0),
            new Vector3(-0.022f,0.09f,0), new Vector3(-0.026f,0.13f,0), new Vector3(-0.028f,0.155f,0), new Vector3(-0.03f,0.175f,0),
            new Vector3(0,0.092f,0), new Vector3(0,0.135f,0), new Vector3(0,0.163f,0), new Vector3(0,0.185f,0),
            new Vector3(0.02f,0.087f,0), new Vector3(0.024f,0.125f,0), new Vector3(0.026f,0.15f,0), new Vector3(0.028f,0.17f,0),
            new Vector3(0.038f,0.078f,0), new Vector3(0.045f,0.105f,0), new Vector3(0.05f,0.122f,0), new Vector3(0.054f,0.138f,0),
        };
        public static readonly Vector3[] Fist =
        {
            new Vector3(0,0,0),
            new Vector3(-0.025f,0.02f,0.005f), new Vector3(-0.04f,0.04f,0.02f), new Vector3(-0.03f,0.06f,0.04f), new Vector3(-0.015f,0.075f,0.045f),
            new Vector3(-0.022f,0.09f,0), new Vector3(-0.024f,0.11f,0.03f), new Vector3(-0.024f,0.09f,0.045f), new Vector3(-0.022f,0.075f,0.03f),
            new Vector3(0,0.092f,0), new Vector3(0,0.112f,0.032f), new Vector3(0,0.09f,0.048f), new Vector3(0,0.075f,0.032f),
            new Vector3(0.02f,0.087f,0), new Vector3(0.02f,0.105f,0.03f), new Vector3(0.02f,0.085f,0.045f), new Vector3(0.02f,0.07f,0.03f),
            new Vector3(0.038f,0.078f,0), new Vector3(0.038f,0.095f,0.025f), new Vector3(0.038f,0.08f,0.035f), new Vector3(0.036f,0.068f,0.025f),
        };
        public static readonly Vector3[] Pinch =
        {
            new Vector3(0,0,0),
            new Vector3(-0.025f,0.02f,0.005f), new Vector3(-0.042f,0.05f,0.02f), new Vector3(-0.042f,0.085f,0.04f), new Vector3(-0.036f,0.115f,0.05f),
            new Vector3(-0.022f,0.09f,0), new Vector3(-0.027f,0.122f,0.02f), new Vector3(-0.032f,0.132f,0.042f), new Vector3(-0.035f,0.12f,0.052f),
            new Vector3(0,0.092f,0), new Vector3(0,0.135f,0.005f), new Vector3(0,0.163f,0.01f), new Vector3(0,0.185f,0.012f),
            new Vector3(0.02f,0.087f,0), new Vector3(0.024f,0.125f,0.005f), new Vector3(0.026f,0.15f,0.01f), new Vector3(0.028f,0.17f,0.012f),
            new Vector3(0.038f,0.078f,0), new Vector3(0.045f,0.105f,0.005f), new Vector3(0.05f,0.122f,0.01f), new Vector3(0.054f,0.138f,0.012f),
        };
    }

    /// <summary>One-euro filter (Casiez et al. 2012): heavy smoothing when still, little lag when moving fast.</summary>
    public class OneEuro
    {
        public float minCutoff = 1.2f, beta = 8f, dCutoff = 1f;
        Vector3 x, dx; float t = -1;
        public void Reset() => t = -1;
        public Vector3 Filter(Vector3 v, float now)
        {
            if (t < 0) { x = v; dx = Vector3.zero; t = now; return v; }
            float dt = Mathf.Max(1e-3f, now - t); t = now;
            Vector3 d = (v - x) / dt;
            dx = Vector3.Lerp(dx, d, Alpha(dCutoff, dt));
            float cutoff = minCutoff + beta * dx.magnitude;
            x = Vector3.Lerp(x, v, Alpha(cutoff, dt));
            return x;
        }
        static float Alpha(float cutoff, float dt) { float tau = 1f / (2 * Mathf.PI * cutoff); return 1f / (1f + tau / dt); }
    }
}
