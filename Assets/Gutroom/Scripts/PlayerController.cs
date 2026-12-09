using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Gutroom
{
    public class PlayerController : MonoBehaviour
    {
        public static PlayerController I;
        public const int Mask = ~(1 << 2);   // everything except the player (Ignore Raycast layer)
        public enum Tool { Hands, Knife, Pistol, Nails }

        public Camera cam;
        public Tool tool = Tool.Hands;
        public float sensitivity = 2f;
        public Transform CamT => cam.transform;

        // grabbing / ripping
        public Rigidbody grabbed;
        public float ripProgress, tension;
        Vector3 grabLocal;
        float grabDist;
        bool screamed, crunched;
        BodyPart tearPart;   // the part whose joint is being torn
        Organ tearOrgan;
        Transform nailVm;

        CharacterController cc;
        float yaw, pitch, vy, recoil, nextFire, swingT = 1f, bob, knifeBlood, muzzleOff;
        bool crouched;
        Transform vmRoot, knifeVm, pistolVm;
        Light muzzle;
        Material bladeM;

        void Awake() => I = this;

        public static PlayerController Spawn(Vector3 pos, float yaw)
        {
            var go = new GameObject("Player");
            go.layer = 2;
            go.transform.position = pos;
            var p = go.AddComponent<PlayerController>();
            p.cc = go.AddComponent<CharacterController>();
            p.cc.height = 1.8f; p.cc.radius = 0.3f; p.cc.center = new Vector3(0, 0.9f, 0);
            p.cc.stepOffset = 0.35f; p.cc.skinWidth = 0.03f; p.cc.slopeLimit = 50;
            var camGo = new GameObject("Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(go.transform, false);
            camGo.transform.localPosition = new Vector3(0, 1.65f, 0);
            p.cam = camGo.AddComponent<Camera>();
            p.cam.fieldOfView = 75; p.cam.nearClipPlane = 0.03f; p.cam.farClipPlane = 200f;
            p.cam.clearFlags = CameraClearFlags.SolidColor; p.cam.backgroundColor = Color.black;
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<AudioReverbFilter>().reverbPreset = AudioReverbPreset.Livingroom;
            var data = p.cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.stopNaN = true;   // one bad pixel must never bloom into a white-out
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
            p.yaw = yaw;
            p.BuildViewmodels();
            p.Select(Tool.Hands);
            return p;
        }

        public void SetView(Vector3 pos, Vector3 lookAt)
        {
            cc.enabled = false;
            transform.position = pos;
            cc.enabled = true;
            Vector3 d = lookAt - (pos + Vector3.up * 1.65f);
            yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            pitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
            ApplyLook();
        }

        void BuildViewmodels()
        {
            vmRoot = new GameObject("Viewmodel").transform;
            vmRoot.SetParent(CamT, false);
            vmRoot.localPosition = new Vector3(0.22f, -0.22f, 0.42f);

            var dark = Mats.Lit(new Color(0.05f, 0.05f, 0.05f), 0.35f);
            bladeM = Mats.Lit(new Color(0.75f, 0.75f, 0.78f), 0.9f, 1f);
            knifeVm = new GameObject("Knife").transform;
            knifeVm.SetParent(vmRoot, false);
            Util.Prim(PrimitiveType.Cube, knifeVm, new Vector3(0, 0, -0.06f), new Vector3(0.028f, 0.032f, 0.12f), dark, false);
            Util.Prim(PrimitiveType.Cube, knifeVm, new Vector3(0, 0.005f, 0.005f), new Vector3(0.05f, 0.012f, 0.012f), dark, false);
            Util.Prim(PrimitiveType.Cube, knifeVm, new Vector3(0, 0.008f, 0.11f), new Vector3(0.006f, 0.035f, 0.2f), bladeM, false);
            Util.NoShadows(knifeVm.gameObject);

            var gun = Mats.Lit(new Color(0.08f, 0.08f, 0.09f), 0.6f, 0.8f);
            pistolVm = new GameObject("Pistol").transform;
            pistolVm.SetParent(vmRoot, false);
            Util.Prim(PrimitiveType.Cube, pistolVm, new Vector3(0, 0.03f, 0.05f), new Vector3(0.035f, 0.04f, 0.2f), gun, false);
            var grip = Util.Prim(PrimitiveType.Cube, pistolVm, new Vector3(0, -0.035f, -0.025f), new Vector3(0.03f, 0.1f, 0.045f), dark, false);
            grip.transform.localRotation = Quaternion.Euler(15, 0, 0);
            Util.Prim(PrimitiveType.Cube, pistolVm, new Vector3(0, 0.055f, 0.14f), new Vector3(0.006f, 0.01f, 0.006f), gun, false);
            var ml = new GameObject("Muzzle");
            ml.transform.SetParent(pistolVm, false);
            ml.transform.localPosition = new Vector3(0, 0.03f, 0.2f);
            muzzle = ml.AddComponent<Light>();
            muzzle.type = LightType.Point; muzzle.range = 6f; muzzle.intensity = 6f; muzzle.color = new Color(1f, 0.75f, 0.4f);
            muzzle.enabled = false;
            Util.NoShadows(pistolVm.gameObject);

            var metal = Mats.Lit(new Color(0.55f, 0.55f, 0.58f), 0.7f, 1f);
            var wood = Mats.Lit(new Color(0.35f, 0.22f, 0.12f), 0.3f);
            nailVm = new GameObject("NailGun").transform;
            nailVm.SetParent(vmRoot, false);
            Util.Prim(PrimitiveType.Cube, nailVm, new Vector3(0, 0.03f, 0.06f), new Vector3(0.05f, 0.07f, 0.22f), Mats.Lit(new Color(0.75f, 0.45f, 0.05f), 0.4f), false);
            var ng = Util.Prim(PrimitiveType.Cube, nailVm, new Vector3(0, -0.04f, -0.02f), new Vector3(0.035f, 0.11f, 0.05f), dark, false);
            ng.transform.localRotation = Quaternion.Euler(15, 0, 0);
            Util.Prim(PrimitiveType.Cylinder, nailVm, new Vector3(0, 0.02f, 0.18f), new Vector3(0.02f, 0.02f, 0.02f), metal, false).transform.localRotation = Quaternion.Euler(90, 0, 0);
            Util.Prim(PrimitiveType.Cube, nailVm, new Vector3(0, -0.01f, 0.1f), new Vector3(0.03f, 0.03f, 0.12f), wood, false);
            Util.NoShadows(nailVm.gameObject);
        }

        void Select(Tool t)
        {
            if (grabbed && t != Tool.Hands) Release();
            tool = t;
            knifeVm.gameObject.SetActive(t == Tool.Knife);
            pistolVm.gameObject.SetActive(t == Tool.Pistol);
            nailVm.gameObject.SetActive(t == Tool.Nails);
        }

        void Update()
        {
            bool typing = Hud.I && Hud.I.typing;
            if (!typing)
            {
                if (Input.GetKeyDown(KeyCode.Escape)) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
                else if (Input.GetMouseButtonDown(0) && Cursor.lockState != CursorLockMode.Locked && !AutoTest.Running)
                {
                    Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
                    return;
                }
            }
            bool locked = Cursor.lockState == CursorLockMode.Locked;
            if (!typing && locked) { Look(); Tools(); }
            Move(typing);
            Viewmodel();
        }

        void Look()
        {
            yaw += Input.GetAxisRaw("Mouse X") * sensitivity;
            pitch -= Input.GetAxisRaw("Mouse Y") * sensitivity;
            pitch = Mathf.Clamp(pitch, -88f, 88f);
            ApplyLook();
        }

        void ApplyLook()
        {
            transform.rotation = Quaternion.Euler(0, yaw, 0);
            CamT.localRotation = Quaternion.Euler(pitch - recoil, 0, 0);
        }

        void Move(bool typing)
        {
            Vector3 input = Vector3.zero;
            if (!typing)
            {
                if (Input.GetKey(KeyCode.W)) input.z += 1;
                if (Input.GetKey(KeyCode.S)) input.z -= 1;
                if (Input.GetKey(KeyCode.D)) input.x += 1;
                if (Input.GetKey(KeyCode.A)) input.x -= 1;
            }
            crouched = !typing && (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.C));
            cc.height = Mathf.MoveTowards(cc.height, crouched ? 1.1f : 1.8f, Time.deltaTime * 5f);
            cc.center = new Vector3(0, cc.height / 2f, 0);
            float speed = crouched ? 1.8f : (!typing && Input.GetKey(KeyCode.LeftShift)) ? 5.5f : 3.2f;
            Vector3 move = transform.TransformDirection(Vector3.ClampMagnitude(input, 1f)) * speed;
            if (cc.isGrounded)
            {
                vy = -1f;
                if (!typing && Input.GetKeyDown(KeyCode.Space)) vy = 4.8f;
            }
            else vy -= 18f * Time.deltaTime;
            move.y = vy;
            cc.Move(move * Time.deltaTime);
            float camH = cc.height - 0.15f;
            bob += input.sqrMagnitude > 0 && cc.isGrounded ? Time.deltaTime * speed * 2.2f : 0;
            CamT.localPosition = new Vector3(0, camH + Mathf.Sin(bob * 2f) * 0.025f, 0);
            recoil = Mathf.MoveTowards(recoil, 0, Time.deltaTime * 25f);
            ApplyLook();
        }

        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            var rb = hit.rigidbody;
            if (rb && !rb.isKinematic && rb.mass < 40f && hit.moveDirection.y > -0.5f)
                rb.AddForceAtPosition(hit.moveDirection * 1.2f, hit.point, ForceMode.VelocityChange);
        }

        // -------------------------------------------------------------- tools
        void Tools()
        {
            if (Input.GetKeyDown(KeyCode.Alpha1)) Select(Tool.Hands);
            if (Input.GetKeyDown(KeyCode.Alpha2)) Select(Tool.Knife);
            if (Input.GetKeyDown(KeyCode.Alpha3)) Select(Tool.Pistol);
            if (Input.GetKeyDown(KeyCode.Alpha4)) Select(Tool.Nails);
            float wheel = Input.mouseScrollDelta.y;
            if (grabbed) grabDist = Mathf.Clamp(grabDist + wheel * 0.2f, 0.5f, 3.5f);
            else if (wheel != 0) Select((Tool)(((int)tool + (wheel < 0 ? 1 : 3)) % 4));

            switch (tool)
            {
                case Tool.Hands:
                    if (Input.GetMouseButtonDown(0)) TryGrab();
                    if (Input.GetMouseButtonUp(0)) Release();
                    if (Input.GetMouseButtonDown(1)) { if (grabbed) Throw(); else Punch(); }
                    break;
                case Tool.Knife:
                    if (Input.GetMouseButton(0) && Time.time >= nextFire) Slash();
                    break;
                case Tool.Pistol:
                    if (Input.GetMouseButtonDown(0) && Time.time >= nextFire) Shoot();
                    break;
                case Tool.Nails:
                    if (Input.GetMouseButtonDown(0) && Time.time >= nextFire) Nail();
                    if (Input.GetMouseButtonDown(1)) Unnail();
                    break;
            }
            if (Input.GetKeyDown(KeyCode.G)) SpawnBotHere();
        }

        public BodyPart Aimed(float range, out RaycastHit hit)
        {
            if (Physics.Raycast(CamT.position, CamT.forward, out hit, range, Mask, QueryTriggerInteraction.Ignore) && hit.rigidbody)
                return hit.rigidbody.GetComponent<BodyPart>();
            return null;
        }

        public void TryGrab()
        {
            if (!Physics.Raycast(CamT.position, CamT.forward, out var hit, 3.2f, Mask, QueryTriggerInteraction.Ignore) || !hit.rigidbody) return;
            Grab(hit.rigidbody, hit.point, hit.distance);
        }

        public void Grab(Rigidbody rb, Vector3 point, float dist)
        {
            var bp = rb.GetComponent<BodyPart>();
            if (bp && bp.bot && !bp.bot.ragdoll) bp.bot.GoRagdoll();
            // reaching into an opened body pulls an organ out instead
            if (bp && bp.bot)
            {
                var o = ExposedOrganNear(bp, point);
                if (o)
                {
                    o.Loosen((CamT.position - o.transform.position).normalized * 0.8f);
                    rb = o.rb;
                    point = o.transform.position;
                    bp = null;
                    Sfx.Play(Sfx.Squelch, point, 0.7f);
                }
            }
            if (!rb || rb.isKinematic) return;
            grabbed = rb;
            grabLocal = grabbed.transform.InverseTransformPoint(point);
            grabDist = Mathf.Max(0.6f, dist);
            ripProgress = 0; screamed = false; crunched = false;
            if (bp && bp.bot && bp.bot.alive && bp.bot.PieceWithHead().Contains(bp)) bp.bot.brain.OnGrabbed(bp);
        }

        /// <summary>An organ/bone of this part that a wound has exposed and that lies close to where we reached in.</summary>
        static Organ ExposedOrganNear(BodyPart bp, Vector3 p)
        {
            bool open = bp.id == PartId.Abdomen && (bp.bot.eviscerated || bp.bot.tornInHalf)
                     || bp.id == PartId.Chest && (bp.bot.chestOpen || bp.bot.tornInHalf)
                     || bp.id == PartId.Pelvis && bp.bot.tornInHalf
                     || bp.id == PartId.Head && bp.broken;
            if (!open) return null;
            Organ best = null; float bd = 0.16f;
            foreach (var o in bp.organs)
            {
                if (!o || o.free || o.loose || !o.gameObject.activeInHierarchy) continue;
                var r = o.GetComponent<Renderer>();
                float d = r ? Vector3.Distance(r.bounds.ClosestPoint(p), p) : Vector3.Distance(o.transform.position, p);
                if (!o.organ) d += 0.03f;   // prefer soft organs over bones
                if (d < bd) { bd = d; best = o; }
            }
            return best;
        }

        public void Release()
        {
            if (tearPart) tearPart.SetStretch(0);
            grabbed = null; ripProgress = 0; tearPart = null; tearOrgan = null;
        }

        void Throw()
        {
            if (!grabbed) return;
            grabbed.AddForce(CamT.forward * Mathf.Clamp(grabbed.mass * 14f, 2f, 260f), ForceMode.Impulse);
            Sfx.Play(Sfx.Whoosh, CamT.position, 0.5f, 0.1f, false);
            Release();
        }

        /// <summary>Which joint gives when you pull: with a pinned body, the joint between your hand and the nail under the most strain.</summary>
        static BodyPart TearTarget(BodyPart grabbedPart)
        {
            var bot = grabbedPart.bot;
            BodyPart pinned = null;
            foreach (var p in bot.parts.Values)
                if (p && p != grabbedPart && p.GetComponent<FixedJoint>() && Connected(grabbedPart, p)) { pinned = p; break; }
            if (!pinned) return grabbedPart.joint && grabbedPart.severable ? grabbedPart : null;
            // path grabbed -> pinned through the joint tree
            var a = Ancestors(grabbedPart); var b = Ancestors(pinned);
            BodyPart common = null;
            foreach (var x in a) if (b.Contains(x)) { common = x; break; }
            BodyPart best = null; float bf = -1;
            void Consider(BodyPart x)
            {
                if (!x.joint || !x.severable) return;
                float f = x.joint.currentForce.magnitude + 0.001f;
                if (x.IsLimb) f *= 1.5f;   // limbs give before the spine
                if (f > bf) { bf = f; best = x; }
            }
            // the nailed limb stays behind: tear along its chain (knee, hip, elbow, shoulder...)
            foreach (var x in b) { if (x == common) break; Consider(x); }
            if (!best) foreach (var x in a) { if (x == common) break; Consider(x); }
            return best;
        }

        static List<BodyPart> Ancestors(BodyPart p)
        {
            var l = new List<BodyPart>();
            while (p) { l.Add(p); p = p.joint ? p.parentPart : null; }
            return l;
        }

        static bool Connected(BodyPart a, BodyPart b)
        {
            var ra = Ancestors(a); var rb = Ancestors(b);
            return ra[ra.Count - 1] == rb[rb.Count - 1];
        }

        void FixedUpdate()
        {
            if (!grabbed) { tension = 0; return; }
            Vector3 target = CamT.position + CamT.forward * grabDist;
            Vector3 p = grabbed.transform.TransformPoint(grabLocal);
            Vector3 err = target - p;
            tension = err.magnitude;
            if (tension > 3f) { Release(); return; }
            float m = Mathf.Clamp(grabbed.mass, 0.2f, 6f);
            Vector3 f = (err * 350f - grabbed.GetPointVelocity(p) * 35f) * m;
            grabbed.AddForceAtPosition(Vector3.ClampMagnitude(f, 2200f), p, ForceMode.Force);
            if (grabbed.mass < 2f) grabbed.angularVelocity *= 0.9f;

            bool ripKey = Input.GetKey(KeyCode.R) || AutoTest.RipHeld;
            var bp = grabbed.GetComponent<BodyPart>();
            var organ = grabbed.GetComponent<Organ>();
            float rate = Mathf.Max(0, tension - 0.25f) * 1.6f + (ripKey ? 0.9f : 0f);

            if (organ && organ.joint && !organ.free)
            {
                tearOrgan = organ;
                ripProgress += rate * 0.8f * Time.fixedDeltaTime;
                organ.SetStretch(ripProgress * 0.35f);
                if (organ.bot && organ.host) organ.bot.brain.Agony(organ.host, ripProgress);
                if (ripProgress >= 1f) { organ.TearOut(err.normalized); ripProgress = 0; }
                return;
            }

            var tp = bp && bp.bot ? TearTarget(bp) : null;
            if (tp != tearPart) { if (tearPart) tearPart.SetStretch(0); tearPart = tp; ripProgress = 0; crunched = false; screamed = false; }
            if (tp)
            {
                // torsos and broken limbs are easier to pull apart once they are already damaged
                float ease = (tp.broken ? 1.5f : 1f) * Mathf.Lerp(1.6f, 1f, Mathf.Clamp01(tp.hp / tp.maxHp)) * (tp.IsTorso ? 0.6f : 1f);
                ripProgress += rate * ease * Time.fixedDeltaTime;
                float maxStretch = tp.IsTorso ? 0.2f : tp.id == PartId.Head ? 0.1f : 0.13f;
                tp.SetStretch(Mathf.SmoothStep(0, maxStretch, ripProgress));
                var bot = tp.bot;
                if (ripProgress > 0.15f && bot.alive && bot.PieceWithHead().Contains(tp)) bot.brain.Agony(tp, ripProgress);
                if (ripProgress > 0.45f && !crunched)
                {
                    crunched = true;
                    Sfx.Play(Sfx.Crunch(), tp.transform.position, 1f, 0.12f);   // the joint pops out of its socket
                    tp.boneHp = Mathf.Min(tp.boneHp, 0);
                    tp.broken = true;
                    Blood.Burst(tp.transform.position, -err.normalized, 15, 1.5f);
                }
                if (ripProgress > 0.3f && !screamed) { screamed = true; Sfx.Play(Sfx.Squelch, p, 0.5f); }
                if (ripProgress >= 1f)
                {
                    tp.bot.Dismember(tp, DamageType.Rip, err.normalized);
                    tearPart = null; ripProgress = 0; screamed = false; crunched = false;
                }
                return;
            }

            Joint joint = !bp ? grabbed.GetComponent<ConfigurableJoint>() : null;
            if (joint)
            {
                ripProgress += rate * Time.fixedDeltaTime;
                if (ripProgress >= 1f)
                {
                    Util.Kill(joint);
                    Blood.Burst(p, err.normalized, 25, 2f);
                    Sfx.Play(Sfx.Squelch, p, 0.8f);
                    ripProgress = 0;
                }
            }
            else ripProgress = Mathf.MoveTowards(ripProgress, 0, Time.fixedDeltaTime);
        }

        // -------------------------------------------------------------- nails
        /// <summary>Drive a long nail through whatever you aim at and into the floor/wall behind it.</summary>
        public string lastNailHit = "";

        public void Nail()
        {
            nextFire = Time.time + 0.25f;
            recoil += 1.5f;
            if (!Physics.Raycast(CamT.position, CamT.forward, out var hit, 4f, Mask, QueryTriggerInteraction.Ignore)) { lastNailHit = "nothing"; return; }
            lastNailHit = hit.collider.name + "/" + (hit.rigidbody ? hit.rigidbody.name : "static");
            Sfx.Play(Sfx.Gunshot, CamT.position, 0.35f, 0.1f, false);
            var rb = hit.rigidbody;
            if (!rb) { Sfx.Play(Sfx.Thud, hit.point, 0.6f); MakeNailMesh(hit.point, CamT.forward, null); return; }
            var bp = rb.GetComponent<BodyPart>();
            if (bp && bp.bot) bp.bot.GoRagdoll();
            if (rb.isKinematic) return;
            // find the surface behind it, so the nail actually goes into something
            Vector3 dir = CamT.forward;
            Vector3 anchor = hit.point;
            var hits = Physics.RaycastAll(hit.point - dir * 0.01f, dir, 0.9f, Mask, QueryTriggerInteraction.Ignore);
            float best = 1e9f;
            foreach (var h in hits)
                if (!h.rigidbody && h.distance < best) { best = h.distance; anchor = h.point; }
            if (best > 1e8f)
            {
                // nothing behind: shove it down onto the floor below
                if (Physics.Raycast(hit.point, Vector3.down, out var fl, 1.2f, ~0, QueryTriggerInteraction.Ignore) && !fl.rigidbody) { anchor = fl.point; dir = Vector3.down; }
            }
            // drag the body onto the anchor and fix it there
            var fj = rb.gameObject.AddComponent<FixedJoint>();
            fj.anchor = rb.transform.InverseTransformPoint(hit.point);
            fj.autoConfigureConnectedAnchor = false;
            fj.connectedAnchor = anchor + (hit.point - anchor) * 0.0f;
            fj.breakForce = 9000f;
            fj.breakTorque = 9000f;
            rb.position += anchor - hit.point;
            MakeNailMesh(hit.point, dir, rb.transform);
            Sfx.Play(Sfx.Thud, hit.point, 1f);
            Sfx.Play(Sfx.Splat, hit.point, 0.8f);
            if (bp && bp.bot)
            {
                Blood.Burst(hit.point, hit.normal, 30, 2f);
                bp.bot.Hit(bp, 8, DamageType.Bullet, hit.point, dir, 0, hit.normal);
                if (bp.bot.alive && bp.bot.PieceWithHead().Contains(bp))
                    bp.bot.brain.OnHurt($"the player nailed your {bp.label} to the {(dir.y < -0.5f ? "floor" : "wall")} with a nail gun", BotBrain.Severity.Extreme);
            }
        }

        void MakeNailMesh(Vector3 at, Vector3 dir, Transform parent)
        {
            var n = new GameObject("nail");
            n.transform.position = at - dir * 0.04f;
            n.transform.rotation = Quaternion.FromToRotation(Vector3.up, -dir);
            if (parent) n.transform.SetParent(parent, true);
            var metal = Mats.Lit(new Color(0.6f, 0.6f, 0.62f), 0.75f, 1f);
            Util.Prim(PrimitiveType.Cylinder, n.transform, new Vector3(0, -0.05f, 0), new Vector3(0.008f, 0.09f, 0.008f), metal, false);
            Util.Prim(PrimitiveType.Cylinder, n.transform, Vector3.zero, new Vector3(0.024f, 0.003f, 0.024f), metal, false);
            Util.NoShadows(n);
        }

        void Unnail()
        {
            if (!Physics.Raycast(CamT.position, CamT.forward, out var hit, 4f, Mask, QueryTriggerInteraction.Ignore) || !hit.rigidbody) return;
            foreach (var fj in hit.rigidbody.GetComponents<FixedJoint>()) Destroy(fj);
            foreach (Transform c in hit.rigidbody.transform) if (c.name == "nail") Destroy(c.gameObject);
            Sfx.Play(Sfx.Squelch, hit.point, 0.6f);
        }

        void Punch()
        {
            swingT = 0;
            if (!Physics.Raycast(CamT.position, CamT.forward, out var hit, 2f, Mask, QueryTriggerInteraction.Ignore)) return;
            var bp = hit.rigidbody ? hit.rigidbody.GetComponent<BodyPart>() : null;
            if (bp) bp.bot.Hit(bp, 9, DamageType.Blunt, hit.point, CamT.forward, 40, hit.normal);
            else if (hit.rigidbody) hit.rigidbody.AddForceAtPosition(CamT.forward * 8f, hit.point, ForceMode.Impulse);
            Sfx.Play(Sfx.Thud, hit.point, 0.7f);
        }

        public void Slash()
        {
            nextFire = Time.time + 0.32f;
            swingT = 0;
            Sfx.Play(Sfx.Whoosh, CamT.position, 0.4f, 0.15f, false);
            if (!Physics.SphereCast(CamT.position, 0.07f, CamT.forward, out var hit, 2.1f, Mask, QueryTriggerInteraction.Ignore)) return;
            var bp = hit.rigidbody ? hit.rigidbody.GetComponent<BodyPart>() : null;
            Vector3 dir = (CamT.forward + CamT.right * 0.4f).normalized;
            if (bp)
            {
                bp.bot.Hit(bp, 30, DamageType.Cut, hit.point, dir, 12, hit.normal);
                knifeBlood = Mathf.Min(1f, knifeBlood + 0.25f);
            }
            else if (hit.rigidbody)
            {
                var gj = hit.rigidbody.GetComponent<ConfigurableJoint>();
                if (gj && hit.rigidbody.name.StartsWith("gut")) { Util.Kill(gj); Blood.Burst(hit.point, hit.normal, 20, 2f); Sfx.Play(Sfx.Squelch, hit.point, 0.7f); }
                hit.rigidbody.AddForceAtPosition(dir * 3f, hit.point, ForceMode.Impulse);
            }
        }

        public void Shoot()
        {
            nextFire = Time.time + 0.16f;
            recoil += 3.5f;
            muzzle.enabled = true; muzzleOff = Time.time + 0.05f;
            Sfx.Play(Sfx.Gunshot, CamT.position, 0.9f, 0.06f, false);
            if (!Physics.Raycast(CamT.position, CamT.forward, out var hit, 100f, Mask, QueryTriggerInteraction.Ignore)) return;
            var bp = hit.rigidbody ? hit.rigidbody.GetComponent<BodyPart>() : null;
            if (bp) bp.bot.Hit(bp, 34, DamageType.Bullet, hit.point, CamT.forward, 22, hit.normal);
            else if (hit.rigidbody)
            {
                hit.rigidbody.AddForceAtPosition(CamT.forward * 12f, hit.point, ForceMode.Impulse);
                var gj = hit.rigidbody.GetComponent<ConfigurableJoint>();
                if (gj && hit.rigidbody.name.StartsWith("gut") && Random.value < 0.6f) { Util.Kill(gj); Blood.Burst(hit.point, hit.normal, 25, 3f); }
            }
            else Blood.Hole(hit.point, hit.normal);
        }

        void SpawnBotHere()
        {
            Vector3 p = transform.position + transform.forward * 2f;
            var room = GameBootstrap.I.RoomAt(p);
            Bot.Spawn(Personas.Random(), room.Clamp(p, 0.4f), yaw + 180f, room);
        }

        void Viewmodel()
        {
            if (Time.time > muzzleOff) muzzle.enabled = false;
            swingT = Mathf.Min(1f, swingT + Time.deltaTime / 0.25f);
            float e = swingT;
            float sway = Mathf.Sin(bob * 2f) * 0.01f;
            if (tool == Tool.Knife)
            {
                vmRoot.localPosition = new Vector3(0.22f + Mathf.Lerp(0.05f, -0.3f, Mathf.Sin(e * Mathf.PI * 0.5f)) * (e < 1 ? 1 : 0), -0.22f + sway, 0.42f + Mathf.Sin(e * Mathf.PI) * 0.15f);
                vmRoot.localRotation = e < 1 ? Quaternion.Euler(Mathf.Sin(e * Mathf.PI) * 30f, Mathf.Lerp(30, -50, e), Mathf.Lerp(-40, 30, e)) : Quaternion.Euler(-10, -10, 0);
                bladeM.SetColor("_BaseColor", Color.Lerp(new Color(0.75f, 0.75f, 0.78f), new Color(0.35f, 0.02f, 0.02f), knifeBlood));
            }
            else
            {
                vmRoot.localPosition = new Vector3(0.22f, -0.22f + sway, 0.42f - recoil * 0.01f);
                vmRoot.localRotation = Quaternion.Euler(-recoil * 2f, 0, 0);
            }
        }
    }
}
