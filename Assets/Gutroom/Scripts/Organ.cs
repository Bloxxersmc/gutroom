using UnityEngine;

namespace Gutroom
{
    /// <summary>
    /// An organ or bone sitting inside a body part. Hidden by the skin until a wound opens it up;
    /// then it hangs loose on stretchy vessels, can be grabbed, pulled out and torn free.
    /// </summary>
    public class Organ : MonoBehaviour
    {
        public Bot bot;
        public BodyPart host;
        public string label;
        public float mass;
        public bool organ, vital, loose, free;
        public Rigidbody rb;
        public ConfigurableJoint joint;
        Tether vessel, vessel2;
        float baseLimit = 0.05f;

        public void Loosen(Vector3 push)
        {
            if (loose || !host) return;
            loose = true;
            transform.SetParent(null, true);
            var col = gameObject.AddComponent<BoxCollider>();
            col.size *= 0.85f;
            rb = gameObject.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.linearDamping = 0.4f;
            rb.angularDamping = 1.5f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.maxDepenetrationVelocity = 1f;
            if (bot) foreach (var c in bot.AllColliders()) if (c) Physics.IgnoreCollision(col, c);
            foreach (var o in host.organs) if (o && o != this && o.loose) { var oc = o.GetComponent<Collider>(); if (oc) Physics.IgnoreCollision(col, oc); }
            rb.linearVelocity = host.rb.linearVelocity + push;
            Vector3 attach = transform.position;
            joint = gameObject.AddComponent<ConfigurableJoint>();
            joint.connectedBody = host.rb;
            joint.anchor = Vector3.zero;
            joint.xMotion = joint.yMotion = joint.zMotion = ConfigurableJointMotion.Limited;
            joint.angularXMotion = joint.angularYMotion = joint.angularZMotion = ConfigurableJointMotion.Free;
            joint.linearLimit = new SoftJointLimit { limit = baseLimit };
            joint.linearLimitSpring = new SoftJointLimitSpring { spring = 60f * Mathf.Max(mass, 0.2f), damper = 3f };
            joint.connectedMassScale = 0.2f;
            if (organ)
            {
                vessel = Tether.Make(host.transform, attach, transform, transform.position, 0.007f, 0.45f, Mats.Intestine());
                vessel.restLength = 0.04f;
                vessel2 = Tether.Make(host.transform, attach + Random.insideUnitSphere * 0.02f, transform, transform.position + Random.insideUnitSphere * 0.015f, 0.004f, 0.4f, Mats.Flesh());
                vessel2.restLength = 0.04f;
            }
        }

        public void SetStretch(float s)
        {
            if (!joint) return;
            joint.linearLimit = new SoftJointLimit { limit = baseLimit + s };
        }

        /// <summary>Tear the organ completely free.</summary>
        public void TearOut(Vector3 dir)
        {
            if (free) return;
            if (!loose) Loosen(dir);
            free = true;
            if (joint) Destroy(joint);
            if (vessel) vessel.Snap();
            if (vessel2) vessel2.Snap();
            Blood.Burst(transform.position, dir, 40, 2.5f);
            Sfx.Play(Sfx.Squelch, transform.position, 1f);
            if (bot && bot.alive && host && bot.PieceWithHead().Contains(host))
            {
                if (vital) bot.Die("had their " + label + " ripped out");
                else
                {
                    bot.bleed += 3f;
                    bot.brain.OnHurt($"the player ripped your {label} out of your body and is holding it in front of you", BotBrain.Severity.Extreme);
                }
            }
        }
    }
}
