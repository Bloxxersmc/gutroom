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

        void SpawnStrands()
        {
            if (!parentPart) return;
            Vector3 jp = transform.position;
            Vector3 axis = (rb.worldCenterOfMass - jp).normalized;
            Vector3 side = Vector3.Cross(axis, Vector3.up);
            if (side.sqrMagnitude < 0.01f) side = Vector3.right;
            side.Normalize();
            Vector3 up2 = Vector3.Cross(axis, side);
            int n = IsTorso ? 7 : 5;
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n + Random.value * 0.5f;
                Vector3 off = (side * Mathf.Cos(a) + up2 * Mathf.Sin(a)) * radius * Random.Range(0.4f, 0.9f);
                var m = i == 0 ? bot.SkinMaterial : i % 2 == 0 ? Mats.Flesh() : Mats.Intestine();
                var t = Tether.Make(parentPart.transform, jp + off - axis * 0.005f, transform, jp + off + axis * 0.005f,
                    radius * Random.Range(0.12f, 0.3f), Random.Range(0.04f, 0.16f) * (IsTorso ? 1.5f : 1f), m);
                t.restLength = 0.008f;
                strands.Add(t);
            }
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
