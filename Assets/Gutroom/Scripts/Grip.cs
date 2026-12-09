using System.Collections.Generic;
using UnityEngine;

namespace Gutroom
{
    /// <summary>
    /// One hand's hold on a rigidbody: a stiff damped spring from the hand to the held point, and the tearing
    /// it causes. The mouse player has one; tracked hands have one each. When both hands hold the same body
    /// the joints between them take the strain (as a nail does), so you can pin a torso with one hand and
    /// tear the arm off with the other.
    /// </summary>
    public class Grip
    {
        public Rigidbody rb;
        public Vector3 local;            // held point in rb space
        public float ripProgress, tension, load;
        public BodyPart tearPart;        // joint being torn by this grip
        public Organ tearOrgan;
        public Grip other;               // the other hand, if any
        public int layersFailed;         // bumps whenever a tissue layer gives (haptics)
        public Vector3 lastForce;
        BodyPart lastAnchor;

        public bool Held => rb;
        public Vector3 Point => rb ? rb.transform.TransformPoint(local) : Vector3.zero;
        public BodyPart Part => rb ? rb.GetComponent<BodyPart>() : null;

        /// <summary>Take hold. Reaching into an opened body takes the exposed organ nearest the hand instead.</summary>
        public bool Grab(Rigidbody body, Vector3 point, Vector3 from)
        {
            Release();
            if (!body) return false;
            var bp = body.GetComponent<BodyPart>();
            if (bp && bp.bot && !bp.bot.ragdoll) bp.bot.GoRagdoll();
            if (bp && bp.bot)
            {
                var o = ExposedOrganNear(bp, point);
                if (o)
                {
                    o.Loosen((from - o.transform.position).normalized * 0.8f);
                    body = o.rb;
                    point = o.transform.position;
                    bp = null;
                    Sfx.Play(Sfx.Squelch, point, 0.7f);
                }
            }
            if (!body || body.isKinematic) return false;
            rb = body;
            local = rb.transform.InverseTransformPoint(point);
            ripProgress = 0;
            if (bp && bp.bot && bp.bot.alive && bp.bot.PieceWithHead().Contains(bp)) bp.bot.brain.OnGrabbed(bp);
            return true;
        }

        public void Release()
        {
            if (tearPart && (other == null || other.tearPart != tearPart)) tearPart.ReleaseTear();
            rb = null; ripProgress = 0; tearPart = null; tearOrgan = null; tension = 0; load = 0; lastAnchor = null;
        }

        /// <summary>Pull the held point toward target. heave: extra newtons of deliberate yank along the limb.</summary>
        public void Step(Vector3 target, float heave, float dt, float stiffness = 350f, float maxForce = 2200f, float breakDist = 3f)
        {
            if (!rb) { tension = 0; return; }
            Vector3 p = Point;
            Vector3 err = target - p;
            tension = err.magnitude;
            if (tension > breakDist) { Release(); return; }
            float m = Mathf.Clamp(rb.mass, 0.2f, 6f);
            Vector3 f = (err * stiffness - rb.GetPointVelocity(p) * stiffness * 0.1f) * m;
            f = Vector3.ClampMagnitude(f, maxForce);
            lastForce = f;
            rb.AddForceAtPosition(f, p, ForceMode.Force);
            if (rb.mass < 2f) rb.angularVelocity *= 0.9f;

            var bp = rb.GetComponent<BodyPart>();
            var organ = rb.GetComponent<Organ>();
            float rate = Mathf.Max(0, tension - 0.25f) * 1.6f + heave / 1000f;

            if (organ && organ.joint && !organ.free)
            {
                tearOrgan = organ;
                ripProgress += rate * 0.8f * dt;
                organ.SetStretch(ripProgress * 0.35f);
                if (organ.bot && organ.host) organ.bot.brain.Agony(organ.host, ripProgress);
                if (ripProgress >= 1f) { organ.TearOut(err.normalized); ripProgress = 0; layersFailed++; }
                return;
            }

            BodyPart anchor = other != null && other.rb ? other.Part : null;
            // once a joint starts to give it stays the one tearing (re-picking each step reset the damage)
            bool keep = tearPart && tearPart.joint && bp && tearPart.bot == bp.bot && anchor == lastAnchor;
            var tp = keep ? tearPart : bp && bp.bot ? TearTarget(bp, anchor) : null;
            lastAnchor = anchor;
            if (tp != tearPart)
            {
                if (tearPart && (other == null || other.tearPart != tearPart)) tearPart.ReleaseTear();
                tearPart = tp; ripProgress = 0;
            }
            if (tp)
            {
                // both hands on the same joint: only the hand on the limb's side drives it, with the other hand's pull added
                if (other != null && other.tearPart == tp && !OnChildSide(bp, tp)) { ripProgress = tp.TearProgress; load = other.load; return; }
                Vector3 jw = tp.transform.position;
                Vector3 pullDir = (p - jw).sqrMagnitude > 1e-6f ? (p - jw).normalized : err.normalized;
                load = Mathf.Max(0, Vector3.Dot(f, pullDir)) + heave;
                if (other != null && other.rb && other.Part && other.Part.bot == tp.bot && !OnChildSide(other.Part, tp))
                    load += Mathf.Max(0, Vector3.Dot(other.lastForce, -pullDir));
                int before = tp.FailedLayers;
                bool off = tp.ApplyTearLoad(load, dt);
                if (tp.FailedLayers > before) layersFailed++;
                ripProgress = tp.TearProgress;
                var bot = tp.bot;
                if (tp.tearGap > 0.01f && bot.alive && bot.PieceWithHead().Contains(tp)) bot.brain.Agony(tp, ripProgress);
                if (off)
                {
                    layersFailed++;
                    tp.bot.Dismember(tp, DamageType.Rip, err.normalized);
                    tearPart = null; ripProgress = 0;
                    if (other != null && other.tearPart == tp) other.tearPart = null;
                }
                return;
            }

            Joint joint = !bp ? rb.GetComponent<ConfigurableJoint>() : null;
            if (joint)
            {
                ripProgress += rate * dt;
                if (ripProgress >= 1f)
                {
                    Util.Kill(joint);
                    Blood.Burst(p, err.normalized, 25, 2f);
                    Sfx.Play(Sfx.Squelch, p, 0.8f);
                    ripProgress = 0; layersFailed++;
                }
            }
            else ripProgress = Mathf.MoveTowards(ripProgress, 0, dt);
        }

        /// <summary>Is part on the far (limb) side of tp's joint, i.e. tp or one of its descendants?</summary>
        static bool OnChildSide(BodyPart part, BodyPart tp)
        {
            for (var x = part; x; x = x.joint ? x.parentPart : null) if (x == tp) return true;
            return false;
        }

        /// <summary>
        /// Which joint gives when you pull: with the body pinned (a nail, or your other hand) the joint on the path
        /// between your hand and the pin that is under the most strain; otherwise the held part's own joint.
        /// </summary>
        public static BodyPart TearTarget(BodyPart grabbedPart, BodyPart heldByOther = null)
        {
            var bot = grabbedPart.bot;
            BodyPart pinned = null;
            if (heldByOther && heldByOther != grabbedPart && heldByOther.bot == bot && Connected(grabbedPart, heldByOther)) pinned = heldByOther;
            if (!pinned)
                foreach (var p in bot.parts.Values)
                    if (p && p != grabbedPart && p.GetComponent<FixedJoint>() && Connected(grabbedPart, p)) { pinned = p; break; }
            if (!pinned) return grabbedPart.joint && grabbedPart.severable ? grabbedPart : null;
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
            if (heldByOther == pinned)
            {
                // two hands: the limb you are pulling comes off, along its own chain first
                foreach (var x in a) { if (x == common) break; Consider(x); }
                if (!best) foreach (var x in b) { if (x == common) break; Consider(x); }
            }
            else
            {
                // the nailed limb stays behind: tear along its chain (knee, hip, elbow, shoulder...)
                foreach (var x in b) { if (x == common) break; Consider(x); }
                if (!best) foreach (var x in a) { if (x == common) break; Consider(x); }
            }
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

        /// <summary>An organ/bone of this part that a wound has exposed and that lies close to where we reached in.</summary>
        public static Organ ExposedOrganNear(BodyPart bp, Vector3 p)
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
    }
}
