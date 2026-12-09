using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Gutroom
{
    /// <summary>A person: skinned body over a jointed ragdoll, with organs and bones inside. Walks while healthy, comes apart when not.</summary>
    public class Bot : MonoBehaviour
    {
        public static readonly List<Bot> All = new List<Bot>();

        public Persona persona;
        public Rig rig;
        public BotBrain brain;
        public Room room;
        public readonly Dictionary<PartId, BodyPart> parts = new Dictionary<PartId, BodyPart>();
        public readonly List<BotSkin> skins = new List<BotSkin>();
        public Material SkinMaterial { get; private set; }

        public bool alive = true, ragdoll;
        public float blood = 100f, bleed;
        public float deathTime = -1;
        public string causeOfDeath;
        public bool eviscerated, chestOpen, tornInHalf, headGone;
        public float panicUntil;

        Vector3 target;
        float armHang;
        float idleUntil, walkPhase, speed, writheAt, poolAt, moanAt;
        Transform pool;
        Organ gutMass;
        readonly List<Collider> cols = new List<Collider>();
        static PhysicsMaterial bodyPhys;
        static readonly RaycastHit[] hits = new RaycastHit[16];

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        public static Bot Spawn(Persona p, Vector3 pos, float yaw, Room room)
        {
            Anatomy.Init();
            var go = new GameObject("Bot_" + p.name);
            go.transform.SetPositionAndRotation(new Vector3(pos.x, 0, pos.z), Quaternion.Euler(0, yaw, 0));
            var b = go.AddComponent<Bot>();
            b.persona = p; b.room = room;
            b.rig = Anatomy.Get(p.male);
            b.brain = go.AddComponent<BotBrain>();
            b.Build();
            b.brain.Init(b, p);
            return b;
        }

        // ------------------------------------------------------------------ construction
        void Build()
        {
            if (!bodyPhys) bodyPhys = new PhysicsMaterial("body") { dynamicFriction = 0.8f, staticFriction = 0.95f, bounciness = 0f, frictionCombine = PhysicsMaterialCombine.Maximum };

            Part(PartId.Pelvis, 12, 100, 60, false, "hips", 0.14f);
            Part(PartId.Abdomen, 10, 90, 50, true, "stomach", 0.13f);
            Part(PartId.Chest, 15, 130, 80, true, "chest", 0.16f);
            Part(PartId.Head, 5, 70, 70, true, "head", 0.055f);
            for (int s = 0; s < 2; s++)
            {
                string sn2 = s == 0 ? "left " : "right ";
                Part(s == 0 ? PartId.UpperArmL : PartId.UpperArmR, 3, 55, 40, true, sn2 + "arm", 0.045f);
                Part(s == 0 ? PartId.LowerArmL : PartId.LowerArmR, 2.5f, 45, 35, true, sn2 + "forearm", 0.035f);
                Part(s == 0 ? PartId.ThighL : PartId.ThighR, 8, 70, 55, true, sn2 + "thigh", 0.07f);
                Part(s == 0 ? PartId.ShinL : PartId.ShinR, 5, 55, 45, true, sn2 + "shin", 0.05f);
            }

            // physics shapes
            float ws = (rig.Warp(new Vector3(0.1f, 1.3f, 0)).x / 0.1f);
            BoxCol(PartId.Pelvis, rig.Warp(new Vector3(0, 0.95f, -0.01f)), new Vector3(0.3f * ws, 0.2f, 0.2f));
            CapCol(PartId.Abdomen, rig.Warp(new Vector3(0, 1.08f, 0.005f)), rig.Warp(new Vector3(0, 1.23f, 0.005f)), 0.115f * ws);
            BoxCol(PartId.Chest, rig.Warp(new Vector3(0, 1.37f, 0)), new Vector3(0.32f * ws, 0.3f, 0.2f));
            SphereCol(PartId.Head, rig.Warp(new Vector3(0, 1.7f, 0.01f)), 0.1f);
            CapCol(PartId.Head, rig.Warp(new Vector3(0, 1.55f, -0.01f)), rig.Warp(new Vector3(0, 1.62f, 0)), 0.05f);
            for (int i = 0; i < 2; i++)
            {
                float s = i == 0 ? -1 : 1;
                CapCol(i == 0 ? PartId.UpperArmL : PartId.UpperArmR, rig.Shoulder(s), rig.Elbow(s), 0.045f);
                CapCol(i == 0 ? PartId.LowerArmL : PartId.LowerArmR, rig.Elbow(s), rig.Fingertip(s) - (rig.Fingertip(s) - rig.Wrist(s)) * 0.3f, 0.035f);
                CapCol(i == 0 ? PartId.ThighL : PartId.ThighR, rig.Hip(s), rig.Knee(s), 0.07f);
                CapCol(i == 0 ? PartId.ShinL : PartId.ShinR, rig.Knee(s), rig.Ankle(s), 0.045f);
                BoxCol(i == 0 ? PartId.ShinL : PartId.ShinR, new Vector3(rig.Ankle(s).x, 0.045f, (rig.Ankle(s).z + rig.Toe(s).z) / 2 + 0.02f), new Vector3(0.09f, 0.08f, 0.26f));
            }

            foreach (var p in parts.Values) if (p.parentPart) MakeJoint(p);

            // skin: the MakeHuman body with clothes, hair and face, all one skinned mesh that can be cut and split
            var bones = new Transform[Anatomy.BoneCount];
            foreach (var p in parts.Values) bones[(int)p.id] = p.transform;
            var look = persona.look ?? Personas.DefaultLook(persona.male);
            var T = rig.GetTemplate(look);
            var mats = new Material[T.subCount];
            for (int i = 0; i < T.subCount; i++)
            {
                var L = T.subLayer[i];
                if (i == Rig.Template.SubSkin) mats[i] = SkinMaterial = Mats.Wound(MhTex(look.skin), null, Color.white, 0.32f);
                else if (i == Rig.Template.SubInner) mats[i] = Mats.MuscleLayer();
                else if (i == Rig.Template.SubFat) mats[i] = Mats.FatLayer();
                else if (L.kind == "hair" || L.kind == "eyebrows" || L.kind == "eyelashes") mats[i] = Mats.Cutout(MhTex(L.diffuse), L.kind == "hair" ? persona.hair : Color.white, 0.25f);
                else if (L.kind == "eyes") mats[i] = Mats.Textured(MhTex(look.eyes), null, Color.white, 0.7f);
                else if (L.kind == "teeth" || L.kind == "tongue") mats[i] = Mats.Textured(MhTex(L.diffuse), null, Color.white, 0.45f);
                else { mats[i] = Mats.Wound(MhTex(L.diffuse), MhTex(L.normal), Color.white, 0.18f); mats[i].SetFloat("_WoundLayer", 2f); }   // cloth
            }
            var skin = BotSkin.Create(this, T, bones, mats);
            skins.Add(skin);
            foreach (var p in parts.Values) p.skin = skin;

            // organs and skeleton
            foreach (var pc in rig.Pieces)
            {
                var host = parts[pc.bone];
                var go = new GameObject(pc.name);
                go.transform.SetParent(host.transform, false);
                go.transform.localPosition = pc.center - rig.Pivot(pc.bone);
                go.AddComponent<MeshFilter>().sharedMesh = pc.mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = pc.mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var o = go.AddComponent<Organ>();
                o.bot = this; o.host = host; o.label = pc.name; o.mass = pc.mass; o.organ = pc.organ; o.vital = pc.vital;
                host.organs.Add(o);
                if (pc.name == "intestines" || pc.name == "small intestine") gutMass = o;
            }

            GetComponentsInChildren(cols);
            foreach (var c in cols) c.sharedMaterial = bodyPhys;
            for (int i = 0; i < cols.Count; i++)
                for (int j = i + 1; j < cols.Count; j++)
                    Physics.IgnoreCollision(cols[i], cols[j]);
            Vector3 ad = rig.Elbow(-1) - rig.Shoulder(-1);
            armHang = Mathf.Atan2(Mathf.Abs(ad.x), -ad.y) * Mathf.Rad2Deg - 7f;
            target = transform.position;
            idleUntil = Time.time + Random.Range(0.5f, 3f);
        }

        static readonly Dictionary<string, Texture2D> texCache = new Dictionary<string, Texture2D>();
        static Texture2D MhTex(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (!texCache.TryGetValue(name, out var t)) texCache[name] = t = Resources.Load<Texture2D>("GutroomMH/tex/" + name);
            return t;
        }

        BodyPart Part(PartId id, float mass, float hp, float boneHp, bool sev, string label, float radius)
        {
            var parentId = Anatomy.Parent(id);
            var parent = parentId.HasValue ? parts[parentId.Value] : null;
            var go = new GameObject(id.ToString());
            go.transform.SetParent(parent ? parent.transform : transform, false);
            go.transform.localPosition = rig.Pivot(id) - (parentId.HasValue ? rig.Pivot(parentId.Value) : Vector3.zero);
            var bp = go.AddComponent<BodyPart>();
            bp.bot = this; bp.id = id; bp.parentPart = parent; bp.maxHp = bp.hp = hp; bp.boneHp = boneHp;
            bp.severable = sev; bp.label = label; bp.radius = radius;
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = mass; rb.isKinematic = true;
            rb.linearDamping = 0.05f; rb.angularDamping = 0.8f;
            rb.solverIterations = 16; rb.solverVelocityIterations = 4;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.maxDepenetrationVelocity = 3f;
            bp.rb = rb;
            if (parent) parent.children.Add(bp);
            parts[id] = bp;
            return bp;
        }

        void CapCol(PartId id, Vector3 a, Vector3 b, float r)
        {
            var p = parts[id];
            var go = new GameObject("col");
            go.transform.SetParent(p.transform, false);
            go.transform.localPosition = (a + b) / 2 - rig.Pivot(id);
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, b - a);
            var c = go.AddComponent<CapsuleCollider>();
            c.radius = r; c.height = (b - a).magnitude + r * 2;
        }

        void BoxCol(PartId id, Vector3 c, Vector3 size)
        {
            var go = new GameObject("col");
            go.transform.SetParent(parts[id].transform, false);
            go.transform.localPosition = c - rig.Pivot(id);
            go.AddComponent<BoxCollider>().size = size;
        }

        void SphereCol(PartId id, Vector3 c, float r)
        {
            var go = new GameObject("col");
            go.transform.SetParent(parts[id].transform, false);
            go.transform.localPosition = c - rig.Pivot(id);
            go.AddComponent<SphereCollider>().radius = r;
        }

        static void Limits(PartId id, out float lo, out float hi, out float s1, out float s2)
        {
            lo = -20; hi = 20; s1 = 20; s2 = 20;
            switch (id)
            {
                case PartId.Head: lo = -40; hi = 40; s1 = 35; s2 = 40; break;
                case PartId.UpperArmL: case PartId.UpperArmR: lo = -120; hi = 60; s1 = 80; s2 = 80; break;
                case PartId.LowerArmL: case PartId.LowerArmR: lo = -140; hi = 5; s1 = 10; s2 = 10; break;
                case PartId.ThighL: case PartId.ThighR: lo = -110; hi = 30; s1 = 35; s2 = 35; break;
                case PartId.ShinL: case PartId.ShinR: lo = -5; hi = 130; s1 = 5; s2 = 5; break;
            }
        }

        static void MakeJoint(BodyPart p)
        {
            var j = p.gameObject.AddComponent<ConfigurableJoint>();
            j.connectedBody = p.parentPart.rb;
            j.anchor = Vector3.zero;
            j.axis = Vector3.right;
            j.secondaryAxis = Vector3.up;
            j.xMotion = j.yMotion = j.zMotion = ConfigurableJointMotion.Locked;
            j.angularXMotion = j.angularYMotion = j.angularZMotion = ConfigurableJointMotion.Limited;
            Limits(p.id, out float lo, out float hi, out float s1, out float s2);
            j.lowAngularXLimit = new SoftJointLimit { limit = lo };
            j.highAngularXLimit = new SoftJointLimit { limit = hi };
            j.angularYLimit = new SoftJointLimit { limit = s1 };
            j.angularZLimit = new SoftJointLimit { limit = s2 };
            j.projectionMode = JointProjectionMode.PositionAndRotation;
            j.projectionDistance = 0.02f;
            j.projectionAngle = 8f;
            j.enablePreprocessing = false;
            p.joint = j;
        }

        public List<Collider> AllColliders() { cols.RemoveAll(c => !c); return cols; }

        // ------------------------------------------------------------------ per-frame
        void Update()
        {
            float dt = Time.deltaTime;
            if (alive && bleed > 0)
            {
                blood -= bleed * dt * 0.35f;   // slow enough that they stay conscious (and screaming) for a while
                if (blood <= 0) Die("bled out");
            }
            if (alive && !ragdoll) { Locomotion(dt); Animate(dt); }
            else if (alive) Writhe();
            if (ragdoll && (bleed > 0.5f || !alive && Time.time - deathTime < 8f)) Pool();
        }

        void Locomotion(float dt)
        {
            var player = PlayerController.I;
            Vector3 pos = transform.position;
            Vector3 toPlayer = player ? Util.Flat(player.transform.position - pos) : Vector3.forward;
            bool panic = Time.time < panicUntil && player;
            bool engaged = brain && brain.engagedUntil > Time.time && toPlayer.magnitude < 4.5f && !panic;
            float want = 0;
            Vector3 face = transform.forward;
            if (engaged) face = toPlayer;
            else
            {
                if (panic)
                {
                    if (Util.Flat(target - pos).magnitude < 0.5f || Time.time > idleUntil)
                    {
                        var flee = pos - toPlayer.normalized * 3f + new Vector3(Random.Range(-1.5f, 1.5f), 0, Random.Range(-1.5f, 1.5f));
                        target = room.Clamp(flee, 0.6f);
                        idleUntil = Time.time + 1.5f;
                    }
                    want = 2.6f;
                }
                else if (Time.time > idleUntil)
                {
                    if (Util.Flat(target - pos).magnitude < 0.3f)
                    {
                        idleUntil = Time.time + Random.Range(1.5f, 6f);
                        target = room.RandomPoint(0.7f);
                    }
                    else want = 0.9f;
                }
                Vector3 to = Util.Flat(target - pos);
                if (to.sqrMagnitude > 0.01f) face = to;
            }
            if (face.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(face.normalized), (panic ? 360f : 160f) * dt);
            if (Vector3.Angle(transform.forward, face) > 45f) want *= 0.2f;
            if (want > 0 && Blocked()) { want = 0; target = room.RandomPoint(0.7f); idleUntil = Time.time + 0.5f; }
            speed = Mathf.MoveTowards(speed, want, 3f * dt);
            Vector3 np = room.Clamp(pos + transform.forward * speed * dt, 0.35f);
            np.y = 0;
            transform.position = np;
        }

        bool Blocked()
        {
            Vector3 o = transform.position + Vector3.up * 0.9f;
            int n = Physics.SphereCastNonAlloc(o, 0.22f, transform.forward, hits, 0.55f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var h = hits[i];
                if (h.distance <= 0f) continue;
                var bp = h.collider.GetComponentInParent<BodyPart>();
                if (bp && bp.bot == this) continue;
                var arb = h.collider.attachedRigidbody;
                if (arb && !arb.isKinematic && arb.mass < 5f) continue;
                return true;
            }
            return false;
        }

        void Animate(float dt)
        {
            float k = Mathf.Clamp01(speed / 0.9f);
            bool running = speed > 1.5f;
            walkPhase += dt * (2.4f + speed * 3.4f);
            float s = Mathf.Sin(walkPhase), c = Mathf.Cos(walkPhase);
            float amp = 28f * k + (running ? 14f : 0f);
            SetRot(PartId.ThighL, -s * amp, 0);
            SetRot(PartId.ThighR, s * amp, 0);
            SetRot(PartId.ShinL, Mathf.Max(0, c) * amp * 1.4f + 3f, 0);
            SetRot(PartId.ShinR, Mathf.Max(0, -c) * amp * 1.4f + 3f, 0);
            if (running)
            {
                SetRot(PartId.UpperArmL, -140f + s * 25f, armHang - 25f);
                SetRot(PartId.UpperArmR, -140f - s * 25f, 25f - armHang);
                SetRot(PartId.LowerArmL, -30f, 0); SetRot(PartId.LowerArmR, -30f, 0);
            }
            else
            {
                // bind pose is a slight A-pose: bring the arms in to hang naturally
                SetRot(PartId.UpperArmL, s * amp * 0.7f, armHang);
                SetRot(PartId.UpperArmR, -s * amp * 0.7f, -armHang);
                SetRot(PartId.LowerArmL, -10f - k * 14f, 4f);
                SetRot(PartId.LowerArmR, -10f - k * 14f, -4f);
            }
            float breathe = Mathf.Sin(Time.time * 1.7f);
            SetRot(PartId.Chest, breathe * 1.2f + (running ? 12f : 0f), 0);
            if (parts.TryGetValue(PartId.Pelvis, out var pel))
                pel.transform.localPosition = rig.Pivot(PartId.Pelvis) + new Vector3(0, Mathf.Abs(s) * 0.022f * k, 0);

            if (parts.TryGetValue(PartId.Head, out var head) && head && PlayerController.I)
            {
                var cam = PlayerController.I.CamT;
                Quaternion want = Quaternion.identity;
                if (Vector3.Distance(cam.position, head.transform.position) < 5f)
                {
                    var local = Quaternion.Inverse(head.transform.parent.rotation) * Quaternion.LookRotation(cam.position - head.transform.position - Vector3.up * 0.15f);
                    var e = local.eulerAngles;
                    want = Quaternion.Euler(Mathf.Clamp(Mathf.DeltaAngle(0, e.x), -30, 30), Mathf.Clamp(Mathf.DeltaAngle(0, e.y), -70, 70), 0);
                }
                head.transform.localRotation = Quaternion.Slerp(head.transform.localRotation, want, dt * 5f);
            }
        }

        void SetRot(PartId id, float x, float z)
        {
            if (parts.TryGetValue(id, out var p) && p && !p.detached) p.transform.localRotation = Quaternion.Euler(x, 0, z);
        }

        void Writhe()
        {
            float vigor = Mathf.Clamp01(blood / 100f);
            if (Time.time > moanAt)
            {
                moanAt = Time.time + Random.Range(3.5f, 8f);
                if (Random.value < 0.8f) brain.Moan();
            }
            if (Time.time < writheAt) return;
            writheAt = Time.time + Random.Range(0.25f, 0.8f);
            var list = new List<BodyPart>();
            foreach (var p in parts.Values) if (p && p.id != PartId.Pelvis && !p.rb.isKinematic) list.Add(p);
            if (list.Count == 0) return;
            var pick = list[Random.Range(0, list.Count)];
            pick.rb.AddTorque(Random.onUnitSphere * vigor * 6f, ForceMode.VelocityChange);
            bool hasArm = Has(PartId.LowerArmL) || Has(PartId.LowerArmR);
            if (hasArm && parts.TryGetValue(PartId.Chest, out var chest) && chest && PlayerController.I && Random.value < 0.5f && !Pinned(chest))
            {
                Vector3 away = Util.Flat(chest.transform.position - PlayerController.I.transform.position).normalized;
                chest.rb.AddForce((away * 0.7f + Vector3.up * 0.35f) * vigor, ForceMode.VelocityChange);
            }
        }

        static bool Pinned(BodyPart p) => p.GetComponent<FixedJoint>();

        bool Has(PartId id) => parts.TryGetValue(id, out var p) && p && PieceWithHead().Contains(p);

        void Pool()
        {
            if (Time.time < poolAt) return;
            poolAt = Time.time + 1f;
            if (!parts.TryGetValue(PartId.Abdomen, out var core) || !core) parts.TryGetValue(PartId.Pelvis, out core);
            if (!core || core.rb.linearVelocity.magnitude > 0.3f) return;
            Vector3 p = core.transform.position;
            if (pool && Util.Flat(pool.position - p).magnitude < 0.5f) { pool.GetComponent<BloodPool>().target += 0.06f + bleed * 0.01f; return; }
            if (Physics.Raycast(p + Vector3.up * 0.1f, Vector3.down, out var h, 1.5f, ~0, QueryTriggerInteraction.Ignore) && h.collider.attachedRigidbody == null)
                pool = Blood.Pool(h.point, h.normal, 0.35f);
        }

        // ------------------------------------------------------------------ damage
        public void GoRagdoll()
        {
            if (ragdoll) return;
            ragdoll = true;
            Vector3 v = transform.forward * speed;
            speed = 0;
            foreach (var p in parts.Values)
            {
                if (!p) continue;
                p.rb.isKinematic = false;
                p.rb.interpolation = RigidbodyInterpolation.Interpolate;
                p.rb.linearVelocity = v;
            }
            writheAt = Time.time + 0.6f;
            moanAt = Time.time + 2f;
        }

        public void Hit(BodyPart part, float dmg, DamageType type, Vector3 point, Vector3 dir, float impulse, Vector3 normal)
        {
            if (!part) return;
            dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.forward;
            if (type != DamageType.Blunt || dmg >= 8) GoRagdoll();
            if (!part.rb.isKinematic && impulse > 0) part.rb.AddForceAtPosition(dir * impulse, point, ForceMode.Impulse);
            Vector3 bp = part.ToBind(point), bd = part.ToBindDir(dir);

            // wounds in the skin
            if (type == DamageType.Bullet)
            {
                Vector3 entry = part.skin.ToSurface(bp, bd);
                Vector3 exit = part.skin.ToSurface(bp + bd * 0.5f, -bd);
                part.skin.AddWound(entry - bd * 0.01f, entry + bd * 0.015f, 0.006f, 0.2f, 2);    // small neat entry, through everything
                part.skin.AddWound(exit + bd * 0.01f, exit - bd * 0.02f, 0.02f, 1f, 2);           // big torn exit
                part.skin.Cut(entry, entry + bd * 0.03f, 0.005f, false, true);
                Blood.Burst(point, (normal - dir * 0.5f).normalized, 30, 2.5f);
                Blood.Burst(point + dir * 0.12f, dir, 35, 5f);
            }
            else if (type == DamageType.Cut)
            {
                Vector3 slash = Vector3.Cross(bd, Vector3.forward).normalized;
                if (slash.sqrMagnitude < 0.1f) slash = Vector3.right;
                Vector3 s1 = part.skin.ToSurface(bp - slash * 0.05f, bd), s2 = part.skin.ToSurface(bp + slash * 0.05f, bd);
                part.skin.AddWound(s1, s2, 0.007f, 0.35f, 0);   // lands on an earlier cut -> one layer deeper
                if (part.hp < part.maxHp * 0.6f) part.skin.Cut(s1 + bd * 0.006f, s2 + bd * 0.006f, 0.008f, false, true);
                Blood.Burst(point, (normal - dir * 0.5f).normalized, 26, 2.5f);
            }
            else if (type == DamageType.Blunt && dmg > 3)
            {
                // blunt trauma: bruising under the skin; a hard blow splits the skin (laceration), worst over bone
                Vector3 sp = part.skin.ToSurface(bp, bd);
                part.skin.AddWound(sp, sp, Mathf.Clamp(0.025f + dmg * 0.0015f, 0.025f, 0.07f), Mathf.Clamp01(dmg / 40f), BotSkin.Bruise);
                if (dmg > 28)
                {
                    Vector3 sl = Vector3.Cross(bd, Random.onUnitSphere).normalized * Mathf.Clamp(dmg * 0.0008f, 0.01f, 0.035f);
                    part.skin.AddWound(sp - sl, sp + sl, 0.005f, 1f, dmg > 55 ? 1 : 0);
                }
            }
            if (type != DamageType.Blunt || dmg > 12) Blood.Decal(point, normal, Random.Range(0.06f, 0.11f), part.transform, true);
            Sfx.Play(type == DamageType.Bullet ? Sfx.Splat : type == DamageType.Cut ? Sfx.Slice : Sfx.Thud, point, 0.9f);

            part.hp -= dmg;
            part.boneHp -= type == DamageType.Blunt ? dmg * 1.6f : type == DamageType.Bullet ? dmg * 0.6f : dmg * 0.15f;
            bool attached = PieceWithHead().Contains(part);
            if (alive && attached)
            {
                blood -= dmg * 0.22f;
                bleed += type == DamageType.Cut ? 0.6f : type == DamageType.Bullet ? 0.8f : 0f;
            }

            if (part.id == PartId.Head && type == DamageType.Bullet)
            {
                if (part.hp <= 0 && !headGone) { ExplodeHead(dir); return; }
                if (alive) Die("shot in the head");
                return;
            }

            if (part.boneHp <= 0 && !part.broken) BreakBone(part, dir);
            if (part.id == PartId.Abdomen && !eviscerated && part.hp <= part.maxHp * 0.5f && type != DamageType.Blunt) { Eviscerate(); return; }
            if (part.id == PartId.Chest && !chestOpen && part.hp <= part.maxHp * 0.45f && type != DamageType.Blunt) { CrackChest(); return; }
            if (part.hp <= 0 && part.severable && part.joint && (type != DamageType.Blunt || part.broken)) { Dismember(part, type, dir); return; }

            if (alive && attached)
            {
                string desc = type == DamageType.Bullet ? $"the player shot you in the {part.label}"
                            : type == DamageType.Cut ? $"the player stabbed you in the {part.label}"
                            : $"the player hit you in the {part.label}";
                brain.OnHurt(desc, type == DamageType.Blunt && dmg < 15 ? BotBrain.Severity.Minor : BotBrain.Severity.Hurt);
                foreach (var o in All) if (o != this && o.alive && Vector3.Distance(o.transform.position, transform.position) < 10f) o.panicUntil = Time.time + 10f;
            }
            if (alive && blood <= 0) Die("blood loss");
        }

        /// <summary>Snap the bone in a part: crunch, floppy joint, and on limbs often a bone end through the skin.</summary>
        public void BreakBone(BodyPart part, Vector3 dir)
        {
            if (part.broken) return;
            part.broken = true;
            Vector3 at = part.rb.worldCenterOfMass;
            Sfx.Play(Sfx.Crunch(), at, 1f, 0.15f);
            if (part.joint)
            {
                part.joint.lowAngularXLimit = new SoftJointLimit { limit = -170 };
                part.joint.highAngularXLimit = new SoftJointLimit { limit = 170 };
                part.joint.angularYLimit = new SoftJointLimit { limit = 120 };
                part.joint.angularZLimit = new SoftJointLimit { limit = 120 };
            }
            if (part.IsLimb && Random.value < 0.65f) CompoundFracture(part, dir);
            if (part.id == PartId.Head)
            {
                Vector3 top = part.ToBind(part.transform.TransformPoint(new Vector3(0, 0.2f, 0)));
                part.skin.Cut(top + new Vector3(0, 0, 0.02f), top + new Vector3(0, -0.02f, -0.04f), 0.03f, true, true);
                Blood.Burst(at, Vector3.up, 60, 3f);
                if (alive) Die("skull crushed");
                return;
            }
            if (alive && PieceWithHead().Contains(part))
            {
                bleed += 0.5f;
                brain.OnHurt(part.id == PartId.Chest ? "the player cracked your ribs, you heard them crunch" : $"the player snapped the bone in your {part.label} with a loud crunch", BotBrain.Severity.Extreme);
            }
        }

        void CompoundFracture(BodyPart part, Vector3 dir)
        {
            Vector3 a = rig.Pivot(part.id), b = a;
            foreach (var c in part.children) if (c) b = rig.Pivot(c.id);
            if (part.id == PartId.LowerArmL || part.id == PartId.LowerArmR) b = rig.Wrist(part.id == PartId.LowerArmL ? -1 : 1);
            if (part.id == PartId.ShinL || part.id == PartId.ShinR) b = rig.Ankle(part.id == PartId.ShinL ? -1 : 1);
            Vector3 mid = Vector3.Lerp(a, b, Random.Range(0.4f, 0.6f));
            Vector3 axis = (b - a).normalized;
            Vector3 outDir = Vector3.Cross(axis, Random.value < 0.5f ? Vector3.forward : Vector3.right).normalized;
            if (Random.value < 0.5f) outDir = -outDir;
            Vector3 exit = part.skin.ToSurface(mid + outDir * 0.3f, -outDir);
            part.skin.AddWound(exit, exit - outDir * 0.02f, 0.022f, 1f);
            part.skin.Cut(exit, exit, 0.012f, false, true);
            var shard = Util.Prim(PrimitiveType.Cylinder, part.transform, mid - rig.Pivot(part.id) + outDir * part.radius * 0.6f, new Vector3(0.016f, part.radius * 0.9f, 0.016f), Mats.Bone(), false);
            shard.transform.localRotation = Quaternion.FromToRotation(Vector3.up, (outDir + axis * 0.6f).normalized);
            shard.name = "bone shard";
            var tip = Util.Prim(PrimitiveType.Cube, shard.transform, new Vector3(0, 1f, 0), new Vector3(0.8f, 0.5f, 0.8f), Mats.Bone(), false);
            tip.transform.localRotation = Quaternion.Euler(35, 20, 10);
            Vector3 w = part.transform.TransformPoint(exit - rig.Pivot(part.id));
            Blood.Burst(w, part.transform.TransformDirection(outDir), 30, 2f);
            Blood.Spurt(part.transform, w, part.transform.TransformDirection(outDir), alive ? this : null, 5f);
        }

        public void Dismember(BodyPart part, DamageType type, Vector3 dir)
        {
            if (!part || !part.joint) return;
            GoRagdoll();
            var parent = part.parentPart;
            Vector3 jp = part.transform.position;
            bool wasAttached = PieceWithHead().Contains(part) || part.id == PartId.Head || part.IsTorso && !tornInHalf;
            Destroy(part.joint);
            part.joint = null;
            part.transform.SetParent(null, true);
            var sub = new List<BodyPart>();
            part.Subtree(sub);
            var subBones = new HashSet<int>();
            foreach (var s in sub) { s.detached = true; subBones.Add((int)s.id); }
            parent.children.Remove(part);

            // split the skin so the torn-off piece takes its own skin with it
            var skin = part.skin;
            if (skin)
            {
                var piece = skin.Split(subBones, (int)part.id, (int)parent.id);
                skins.Add(piece);
                foreach (var s in sub) s.skin = piece;
            }
            part.rb.AddForce(dir.normalized * 1.5f + Vector3.up * 0.8f, ForceMode.VelocityChange);

            Vector3 outP = (jp - parent.rb.worldCenterOfMass).normalized;
            Vector3 outC = (jp - part.rb.worldCenterOfMass).normalized;
            float capR = part.IsTorso ? 0.12f : part.radius;
            // which end keeps the bone: a snapped shaft splinters out of either end; a pulled joint leaves the
            // bone's head on the torn-off piece and an empty socket on the body
            bool snapped = part.broken && part.tearGap <= 0 && type != DamageType.Rip;
            bool childKeeps = !snapped || Random.value < 0.5f;
            bool bony = true;
            Gore.Stump(parent.transform, jp, capR, outP, !childKeeps, snapped, bony);
            Gore.Stump(part.transform, jp, capR, outC, childKeeps, snapped, bony);
            Blood.Burst(jp, outP + Vector3.up * 0.3f, 70, 4f);
            Blood.Burst(jp, outC, 30, 3f);
            Blood.Spurt(parent.transform, jp, outP, alive ? this : null, alive ? 30f : 4f);
            Blood.Spurt(part.transform, jp, outC, null, 3.5f);
            Sfx.Play(Sfx.Rip, jp, 1f);
            Sfx.Play(Sfx.Squelch, jp, 0.8f);
            if (!part.broken) Sfx.Play(Sfx.Crunch(), jp, 0.9f);

            if (part.IsTorso)
            {
                tornInHalf = true;
                SpillGuts(parent.rb, jp, outP);
                Guts.Spill(this, part.rb, jp, outC, 12);
                foreach (var o in part.organs) if (o) o.Loosen(outC * 0.6f);
                foreach (var o in parent.organs) if (o) o.Loosen(outP * 0.6f);
                if (part.id == PartId.Chest) foreach (var o in parts[PartId.Abdomen].organs) if (o) o.Loosen(outP * 0.5f);
            }

            if (!alive || !wasAttached) return;
            string how = type == DamageType.Rip ? "ripped off" : type == DamageType.Cut ? "cut off" : type == DamageType.Bullet ? "shot off" : "torn off";
            if (part.id == PartId.Head) { Die("decapitated"); return; }
            if (part.IsTorso)
            {
                bleed += 22f;
                brain.OnHurt("the player tore your body in half! Your hips and legs are gone and your guts are hanging out", BotBrain.Severity.Extreme);
            }
            else
            {
                bleed += part.id == PartId.ThighL || part.id == PartId.ThighR ? 4f : part.id == PartId.UpperArmL || part.id == PartId.UpperArmR ? 3f : 2f;
                brain.OnHurt($"the player {how} your {part.label}", BotBrain.Severity.Extreme);
            }
            foreach (var o in All)
                if (o != this && o.alive && Vector3.Distance(o.transform.position, transform.position) < 10f)
                {
                    o.panicUntil = Time.time + 12f;
                    o.brain.Witness($"You just watched the player rip {persona.name}'s {part.label} clean off.");
                }
        }

        void SpillGuts(Rigidbody anchor, Vector3 at, Vector3 dir)
        {
            if (gutMass && !gutMass.loose) { gutMass.gameObject.SetActive(false); }
            Guts.Spill(this, anchor, at, dir, 30);
        }

        void Eviscerate()
        {
            eviscerated = true;
            var abd = parts[PartId.Abdomen];
            // open the belly: skin and the flesh wall under it
            abd.skin.Cut(rig.Warp(new Vector3(-0.085f, 1.13f, 0.1f)), rig.Warp(new Vector3(0.085f, 1.13f, 0.1f)), 0.05f, true, false);
            abd.skin.Cut(rig.Warp(new Vector3(-0.075f, 1.13f, 0.1f)), rig.Warp(new Vector3(0.075f, 1.13f, 0.1f)), 0.042f, false, true);
            Vector3 front = abd.transform.TransformPoint(new Vector3(0, 0.08f, 0.09f));
            Vector3 fwd = abd.transform.forward;
            SpillGuts(abd.rb, front, fwd);
            foreach (var o in abd.organs) if (o && o.organ && o != gutMass && Random.value < 0.6f) o.Loosen(fwd * 0.5f);
            Blood.Burst(front, fwd, 60, 3f);
            Blood.Spurt(abd.transform, front, fwd, this, 10f);
            bleed += 1.5f;
            Sfx.Play(Sfx.Squelch, front, 1f);
            if (alive) brain.OnHurt("the player sliced your belly open and your intestines are spilling out onto the floor", BotBrain.Severity.Extreme);
        }

        void CrackChest()
        {
            chestOpen = true;
            var chest = parts[PartId.Chest];
            chest.skin.Cut(rig.Warp(new Vector3(0, 1.45f, 0.1f)), rig.Warp(new Vector3(0, 1.27f, 0.1f)), 0.065f, true, false);
            chest.skin.Cut(rig.Warp(new Vector3(0, 1.44f, 0.1f)), rig.Warp(new Vector3(0, 1.29f, 0.1f)), 0.055f, false, true);
            Vector3 front = chest.transform.TransformPoint(new Vector3(0, 0.1f, 0.1f));
            Sfx.Play(Sfx.Crunch(), front, 1f);
            Sfx.Play(Sfx.Crunch(), front, 0.8f);
            foreach (var o in chest.organs)
                if (o && (o.label.Contains("rib") || o.organ)) o.Loosen(chest.transform.forward * 0.4f);
            Blood.Burst(front, chest.transform.forward, 70, 3f);
            bleed += 3f;
            if (alive) brain.OnHurt("the player cracked your ribcage open, you can see your own heart beating", BotBrain.Severity.Extreme);
        }

        void ExplodeHead(Vector3 dir)
        {
            if (!parts.TryGetValue(PartId.Head, out var head) || !head) return;
            headGone = true;
            Vector3 hp = head.transform.TransformPoint(new Vector3(0, 0.16f, 0));
            head.skin.RemoveBone((int)PartId.Head);
            Gore.Gibs(hp, 14, dir, SkinMaterial);
            Gore.BrainChunks(hp, dir);
            foreach (Transform c in head.transform)
            {
                if (c.name == "eye")
                {
                    c.SetParent(null, true);
                    var rb = c.gameObject.AddComponent<Rigidbody>();
                    rb.mass = 0.02f;
                    c.gameObject.AddComponent<SphereCollider>();
                    rb.linearVelocity = (dir + Random.insideUnitSphere) * 3f;
                }
            }
            foreach (Transform c in head.transform) if (c.name != "col") c.gameObject.SetActive(false);
            foreach (var col in head.GetComponentsInChildren<Collider>()) col.enabled = false;
            Blood.Burst(hp, (dir + Vector3.up * 0.5f).normalized, 120, 6f);
            Blood.Burst(hp, Vector3.up, 60, 3f);
            if (parts.TryGetValue(PartId.Chest, out var chest))
            {
                Gore.Stump(chest.transform, head.transform.position, 0.05f, chest.transform.up);
                Blood.Spurt(chest.transform, head.transform.position, chest.transform.up, this, 12f);
            }
            Sfx.Play(Sfx.Squelch, hp, 1f);
            Sfx.Play(Sfx.Crunch(), hp, 1f);
            Die("head exploded");
        }

        public void Die(string cause)
        {
            if (!alive) return;
            alive = false;
            causeOfDeath = cause;
            deathTime = Time.time;
            GoRagdoll();
            foreach (var p in parts.Values) if (p) p.rb.angularDamping = 1.5f;
            brain.OnDeath(cause);
            foreach (var o in All)
                if (o != this && o.alive && Vector3.Distance(o.transform.position, transform.position) < 12f)
                {
                    o.panicUntil = Time.time + 15f;
                    o.brain.Witness($"{persona.name} just died right in front of you ({cause}).");
                }
        }

        // ------------------------------------------------------------------ queries
        public HashSet<BodyPart> PieceWithHead()
        {
            var set = new HashSet<BodyPart>();
            if (!parts.TryGetValue(PartId.Head, out var p) || !p || headGone) parts.TryGetValue(PartId.Pelvis, out p);
            if (!p) return set;
            while (p.joint && p.parentPart) p = p.parentPart;
            var l = new List<BodyPart>();
            p.Subtree(l);
            foreach (var x in l) set.Add(x);
            return set;
        }

        public Vector3 HeadPos
        {
            get
            {
                if (parts.TryGetValue(PartId.Head, out var h) && h) return h.transform.TransformPoint(new Vector3(0, 0.15f, 0));
                return transform.position + Vector3.up * 1.6f;
            }
        }

        public Vector3 SpeechPos => HeadPos + Vector3.up * 0.3f;

        public string StateText()
        {
            var sb = new StringBuilder();
            if (!ragdoll) sb.Append(Time.time < panicUntil ? "You are running around in blind panic. " : "You are standing up. ");
            else sb.Append("You are lying on the floor and cannot stand up. ");
            var piece = PieceWithHead();
            var missing = new List<string>();
            var brokenL = new List<string>();
            foreach (var p in parts.Values)
            {
                if (!p) continue;
                if (piece.Contains(p)) { if (p.broken) brokenL.Add(p.label); continue; }
                if (p.parentPart && piece.Contains(p.parentPart)) missing.Add(p.label);
            }
            if (tornInHalf) sb.Append("You have been TORN IN HALF. ");
            if (missing.Count > 0) sb.Append("You are missing your " + string.Join(", ", missing) + ". ");
            if (brokenL.Count > 0) sb.Append("Broken bones: " + string.Join(", ", brokenL) + ". ");
            if (eviscerated) sb.Append("Your belly is slit open and your guts are hanging out. ");
            if (chestOpen) sb.Append("Your ribcage is cracked open. ");
            if (blood < 25) sb.Append("You are dying. ");
            else if (blood < 60) sb.Append("You are bleeding heavily. ");
            return sb.ToString();
        }
    }
}
