using System.Collections.Generic;
using UnityEngine;

namespace Gutroom
{
    public enum PartId { Pelvis, Abdomen, Chest, Head, UpperArmL, LowerArmL, UpperArmR, LowerArmR, ThighL, ShinL, ThighR, ShinR }
    public enum DamageType { Blunt, Cut, Bullet, Rip }

    public class BodyPart : MonoBehaviour
    {
        public Bot bot;
        public PartId id;
        public Rigidbody rb;
        public ConfigurableJoint joint;   // link to parentPart; null once severed
        public BodyPart parentPart;
        public BotSkin skin;
        public float hp, maxHp, boneHp;
        public bool severable, detached, broken, opened;
        public string label;
        public float radius;
        public readonly List<BodyPart> children = new List<BodyPart>();
        public readonly List<Organ> organs = new List<Organ>();
        readonly List<Tether> strands = new List<Tether>();
        bool stretching;

        public bool IsTorso => id == PartId.Abdomen || id == PartId.Chest;
        public bool IsLimb => !IsTorso && id != PartId.Pelvis && id != PartId.Head;

        public void Subtree(List<BodyPart> into)
        {
            into.Add(this);
            foreach (var c in children) if (c) c.Subtree(into);
        }

        /// <summary>Bind-pose position of a world point on this part (for cutting the skin mesh).</summary>
        public Vector3 ToBind(Vector3 world) => bot.rig.Pivot(id) + transform.InverseTransformPoint(world);
        public Vector3 ToBindDir(Vector3 dir) => transform.InverseTransformDirection(dir);

        /// <summary>Let the joint pull apart by up to s meters: the skin stretches and strands of meat form across the gap.</summary>
        // ------------------------------------------------------------------ tissue tearing model
        // A joint is held together by layers of tissue, each a spring with its own stiffness and failure strain
        // (strain = gap / tissue span). Under a pull the gap settles where the load is carried by the intact layers:
        //     gap = F / sum(k_i) ;  layer i fails once gap > e_i * span
        // so the stiff joint capsule goes first (the dislocation "pop"), the gap jumps, and the skin, fat and muscle
        // then stretch and fail in order of their own limits. Muscle fails bundle by bundle.
        // Values: per metre of tissue span, scaled by each joint's size and strength.
        struct Layer { public string name; public float k, e, dmg; public bool failed; }
        Layer[] layers;
        public float tearGap;        // current separation at the joint (m)
        float tearSpan;              // undeformed tissue span across the joint (m)
        int tearSlot = -1;
        public float TearProgress => layers == null ? 0 : Mathf.Clamp01(tearGap / (layers[layers.Length - 1].e * tearSpan));
        public bool Dislocated => layers != null && layers[0].failed;
        public int FailedLayers { get { int n = 0; if (layers != null) foreach (var l in layers) if (l.failed) n++; return n; } }

        float Strength => IsTorso ? 1.0f : id == PartId.Head ? 1.3f : id == PartId.ThighL || id == PartId.ThighR ? 1.7f
                        : id == PartId.ShinL || id == PartId.ShinR ? 1.1f : id == PartId.UpperArmL || id == PartId.UpperArmR ? 0.9f : 0.65f;

        void InitTissue()
        {
            tearSpan = (IsTorso ? 0.14f : id == PartId.Head ? 0.065f : radius) * 2f;
            float sMul = Strength * Mathf.Lerp(0.45f, 1f, Mathf.Clamp01(hp / Mathf.Max(1, maxHp)));   // wounded tissue is weaker
            layers = new[]
            {
                new Layer { name = "capsule",  k = 30000f * sMul, e = broken ? 0f : 0.12f },   // ligaments + joint capsule
                new Layer { name = "fat",      k =   700f * sMul, e = 0.35f },
                new Layer { name = "skin",     k =  7000f * sMul, e = 0.65f },
                new Layer { name = "muscle",   k = 11000f * sMul, e = 1.05f },
                new Layer { name = "tendon",   k =  6000f * sMul, e = 1.35f },                  // last tendons / vessels / nerves
            };
            if (broken) layers[0].failed = true;
        }

        /// <summary>
        /// Apply a pulling load (newtons, along the limb away from the joint) for one physics step.
        /// Returns true once every layer has failed and the part comes off.
        /// </summary>
        public bool ApplyTearLoad(float force, float dt)
        {
            if (!joint || !bot) return false;
            if (layers == null) InitTissue();
            float K = 0; foreach (var l in layers) if (!l.failed) K += l.k;
            float target = K > 0 ? Mathf.Max(0, force) / K : 1f;
            // failed tissue doesn't spring back: the gap can't close past what has torn
            float floor = 0; foreach (var l in layers) if (l.failed) floor = Mathf.Max(floor, l.e * tearSpan * 0.6f);
            target = Mathf.Max(target, floor);
            // tissue is viscoelastic: it creeps towards the new length rather than snapping to it
            tearGap = Mathf.Lerp(tearGap, target, 1f - Mathf.Exp(-dt / 0.3f));
            for (int i = 0; i < layers.Length; i++)
            {
                if (layers[i].failed) continue;
                // creep rupture: tissue held above ~45% of its failure strain accumulates micro-tears and weakens,
                // so a sustained pull tears what a short tug can't (failure strain drops by up to 60%)
                float ratio = tearGap / (layers[i].e * tearSpan);
                layers[i].dmg = Mathf.Min(1f, layers[i].dmg + Mathf.Max(0, ratio - 0.45f) * 0.9f * dt);
                if (tearGap <= layers[i].e * tearSpan * (1f - 0.6f * layers[i].dmg)) continue;
                layers[i].failed = true;
                OnLayerFailed(layers[i].name);
            }
            SetStretch(tearGap);
            if (strands.Count == 0 && tearGap > 0.004f) SpawnStrands();
            UpdateTearWound();
            return layers[layers.Length - 1].failed;
        }

        void OnLayerFailed(string layer)
        {
            Vector3 jp = transform.position;
            switch (layer)
            {
                case "capsule":
                    Sfx.Play(Sfx.Crunch(), jp, 1f, 0.12f);   // the joint pops out of its socket
                    boneHp = Mathf.Min(boneHp, 0); broken = true;
                    Blood.Burst(jp, Random.onUnitSphere, 10, 1f);
                    break;
                case "skin":
                    Sfx.Play(Sfx.Squelch, jp, 0.7f);
                    Blood.Burst(jp, (jp - (parentPart ? parentPart.transform.position : jp)).normalized, 25, 2f);
                    if (bot) bot.bleed += IsTorso ? 2f : 1f;
                    break;
                case "muscle":
                    Sfx.Play(Sfx.Squelch, jp, 1f);
                    Blood.Burst(jp, Random.onUnitSphere, 35, 2.5f);
                    if (bot) bot.bleed += IsTorso ? 3f : 1.5f;
                    break;
            }
        }

        /// <summary>The skin over the joint: intact (it only stretches) until it fails, then a ring-shaped split opens and widens with the gap.</summary>
        void UpdateTearWound()
        {
            if (!skin || skin.wounds == null || layers == null || !layers[2].failed) return;
            float limbR = tearSpan * 0.5f;
            float open = Mathf.Clamp01((tearGap - layers[2].e * tearSpan) / (tearSpan * 0.6f));
            float rr = limbR * Mathf.Lerp(1.0f, 1.3f, open);
            Vector3 c = bot.rig.Pivot(id);
            Vector3 axis = bot.rig.Pivot(id) - (parentPart ? bot.rig.Pivot(parentPart.id) : c);
            axis = axis.sqrMagnitude > 1e-6f ? axis.normalized * (0.004f + tearGap * 0.5f) : Vector3.zero;
            tearSlot = skin.SetWound(tearSlot, c - axis, c + axis, rr, 0.8f, layers[3].failed ? 2 : 1);
        }

        /// <summary>Let go: elastic tissue pulls the joint back together, but only as far as the torn layers allow.</summary>
        public void ReleaseTear()
        {
            if (layers == null) { SetStretch(0); return; }
            float floor = 0; foreach (var l in layers) if (l.failed) floor = Mathf.Max(floor, l.e * tearSpan * 0.6f);
            tearGap = floor;
            SetStretch(tearGap);
        }

        /// <summary>Old progress-only entry point (tests): drive the model with an equivalent load.</summary>
        public void TearOpen(float progress)
        {
            if (layers == null) InitTissue();
            float K = 0; foreach (var l in layers) K += l.k;
            tearGap = Mathf.Max(tearGap, progress * layers[layers.Length - 1].e * tearSpan);
            for (int i = 0; i < layers.Length; i++) if (!layers[i].failed && tearGap > layers[i].e * tearSpan) layers[i].failed = true;
            UpdateTearWound();
        }

        public void SetStretch(float s)
        {
            if (!joint) return;
            if (s <= 0.003f)
            {
                if (stretching)
                {
                    stretching = false;
                    joint.linearLimit = new SoftJointLimit { limit = 0.002f };
                }
                return;
            }
            if (!stretching)
            {
                stretching = true;
                joint.xMotion = joint.yMotion = joint.zMotion = ConfigurableJointMotion.Limited;
                joint.projectionMode = JointProjectionMode.None;
                if (strands.Count == 0) SpawnStrands();
            }
            joint.linearLimit = new SoftJointLimit { limit = s };
        }

        /// <summary>
        /// Strands bridging the gap: a skin sheet, fat, and muscle bundles. Each snaps at the gap where its own tissue
        /// fails; the muscle bundles have staggered failure strains (fibre length and cross-section differ round the limb).
        /// </summary>
        void SpawnStrands()
        {
            if (!parentPart) return;
            if (layers == null) InitTissue();
            Vector3 jp = transform.position;
            Vector3 axis = (rb.worldCenterOfMass - jp).normalized;
            Vector3 side = Vector3.Cross(axis, Vector3.up);
            if (side.sqrMagnitude < 0.01f) side = Vector3.right;
            side.Normalize();
            Vector3 up2 = Vector3.Cross(axis, side);
            float R = tearSpan * 0.5f;
            void Strand(float ang, float rFrac, float thick, float failStrain, Material m)
            {
                Vector3 off = (side * Mathf.Cos(ang) + up2 * Mathf.Sin(ang)) * R * rFrac;
                var t = Tether.Make(parentPart.transform, jp + off - axis * 0.004f, transform, jp + off + axis * 0.004f,
                    thick, failStrain * tearSpan, m);
                t.restLength = 0.008f;
                strands.Add(t);
            }
            int nm = IsTorso ? 9 : 6;
            for (int i = 0; i < nm; i++)   // muscle bundles, inner ones (shorter fibres) fail first
            {
                float frac = i / (float)(nm - 1);
                Strand(i * 2.399963f, Mathf.Lerp(0.35f, 0.8f, frac), R * Mathf.Lerp(0.16f, 0.26f, 1 - frac),
                       Mathf.Lerp(layers[3].e * 0.75f, layers[4].e, frac), Mats.Muscle());
            }
            for (int i = 0; i < 3; i++)   // fat and the skin sheet at the rim
                Strand(i * 2.1f + 0.7f, 0.95f, R * 0.12f, i == 0 ? layers[2].e * 1.1f : layers[1].e * 1.4f, i == 0 ? bot.SkinMaterial : Mats.Fat());
        }

        void OnCollisionEnter(Collision c)
        {
            if (!bot || rb.isKinematic) return;
            float imp = c.impulse.magnitude;
            bool dynamic = c.rigidbody != null;
            var other = c.collider.GetComponentInParent<BodyPart>();
            if (other && other.bot == bot) return;
            float threshold = dynamic ? 25f : 70f;
            if (imp < threshold) return;
            var cp = c.GetContact(0);
            bot.Hit(this, (imp - threshold) * 0.35f, DamageType.Blunt, cp.point, -cp.normal, 0f, cp.normal);
        }
    }
}
