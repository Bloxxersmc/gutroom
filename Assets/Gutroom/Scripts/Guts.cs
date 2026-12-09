using System.Collections.Generic;
using UnityEngine;

namespace Gutroom
{
    /// <summary>
    /// Physics intestines: a chain of small rigidbodies joined by ball joints, skinned every frame with a
    /// smooth wet tube mesh. The first link is jointed to the body so the guts hang out of the wound;
    /// any link can be grabbed, yanked out or cut.
    /// </summary>
    public class Guts : MonoBehaviour
    {
        const int Sides = 8, Sub = 3;
        const float R = 0.03f;
        static readonly List<Guts> all = new List<Guts>();

        readonly List<Rigidbody> segs = new List<Rigidbody>();
        readonly List<ConfigurableJoint> joints = new List<ConfigurableJoint>();
        Rigidbody anchor;
        Vector3 anchorLocal;
        Mesh mesh;
        float phase;
        readonly List<Vector3> verts = new List<Vector3>(), norms = new List<Vector3>(), pts = new List<Vector3>(), sm = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<int> tris = new List<int>();

        public static Guts Spill(Bot bot, Rigidbody anchor, Vector3 pos, Vector3 dir, int count)
        {
            var go = new GameObject("Intestines");
            var g = go.AddComponent<Guts>();
            g.Build(bot, anchor, pos, dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.forward, count);
            all.Add(g);
            while (all.Count > 20) { var o = all[0]; all.RemoveAt(0); if (o) Util.Kill(o.gameObject); }
            return g;
        }

        void Build(Bot bot, Rigidbody anchorRb, Vector3 pos, Vector3 dir, int count)
        {
            anchor = anchorRb;
            anchorLocal = anchor.transform.InverseTransformPoint(pos);
            phase = Random.value * 10f;
            var botCols = bot ? bot.AllColliders() : new List<Collider>();
            Vector3 side = Vector3.Cross(dir, Vector3.up);
            if (side.sqrMagnitude < 0.01f) side = Vector3.right;
            side.Normalize();
            Vector3 up2 = Vector3.Cross(side, dir);
            Rigidbody prev = anchor;
            Vector3 baseVel = anchor.linearVelocity;

            for (int i = 0; i < count; i++)
            {
                float a = i * 0.9f, rad = 0.045f + 0.002f * i;
                Vector3 p = pos + dir * (0.02f + i * 0.011f) + (side * Mathf.Cos(a) + up2 * Mathf.Sin(a)) * rad;
                var s = new GameObject("gut" + i);
                s.transform.SetParent(transform, false);
                s.transform.position = p;
                var col = s.AddComponent<SphereCollider>();
                col.radius = R * 1.05f;
                var rb = s.AddComponent<Rigidbody>();
                rb.mass = 0.12f;
                rb.linearDamping = 0.6f;
                rb.angularDamping = 2f;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.solverIterations = 20;
                rb.maxDepenetrationVelocity = 1f;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                rb.linearVelocity = baseVel + dir * Random.Range(0.4f, 1.4f);
                foreach (var bc in botCols) if (bc) Physics.IgnoreCollision(col, bc);

                var j = s.AddComponent<ConfigurableJoint>();
                j.connectedBody = prev;
                j.anchor = Vector3.zero;
                j.autoConfigureConnectedAnchor = true;
                j.xMotion = j.yMotion = j.zMotion = ConfigurableJointMotion.Locked;
                j.angularXMotion = j.angularYMotion = j.angularZMotion = ConfigurableJointMotion.Free;
                j.enableCollision = false;
                j.breakForce = i == 0 ? 900f : 2500f;
                if (i == 0) j.connectedMassScale = 0.02f;
                segs.Add(rb);
                joints.Add(j);
                prev = rb;
            }

            mesh = new Mesh { name = "guts" };
            mesh.MarkDynamic();
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            gameObject.AddComponent<MeshRenderer>().sharedMaterial = Mats.Intestine();
        }

        void LateUpdate()
        {
            verts.Clear(); norms.Clear(); uvs.Clear(); tris.Clear(); pts.Clear();
            bool any = false;
            for (int i = 0; i < segs.Count; i++)
            {
                if (!segs[i]) { Flush(); continue; }
                any = true;
                bool linked = i == 0 ? joints[0] && anchor : joints[i] && segs[i - 1];
                if (!linked) Flush();
                if (i == 0 && linked) pts.Add(anchor.transform.TransformPoint(anchorLocal));
                pts.Add(segs[i].transform.position);
            }
            Flush();
            if (!any) { Destroy(gameObject); return; }
            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
        }

        void Flush()
        {
            if (pts.Count >= 2) Tube(pts);
            pts.Clear();
        }

        static Vector3 CR(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        void Tube(List<Vector3> p)
        {
            sm.Clear();
            for (int i = 0; i < p.Count - 1; i++)
            {
                Vector3 p0 = p[Mathf.Max(i - 1, 0)], p1 = p[i], p2 = p[i + 1], p3 = p[Mathf.Min(i + 2, p.Count - 1)];
                for (int k = 0; k < Sub; k++) sm.Add(CR(p0, p1, p2, p3, k / (float)Sub));
            }
            sm.Add(p[p.Count - 1]);
            int n = sm.Count, baseV = verts.Count;
            Vector3 prevN = Vector3.zero;
            for (int i = 0; i < n; i++)
            {
                Vector3 tan = sm[Mathf.Min(i + 1, n - 1)] - sm[Mathf.Max(i - 1, 0)];
                if (tan.sqrMagnitude < 1e-10f) tan = Vector3.forward;
                tan.Normalize();
                Vector3 nrm = i == 0 ? Vector3.Cross(tan, Mathf.Abs(tan.y) < 0.9f ? Vector3.up : Vector3.right) : prevN - tan * Vector3.Dot(prevN, tan);
                if (nrm.sqrMagnitude < 1e-8f) nrm = Vector3.Cross(tan, Vector3.right);
                nrm.Normalize();
                prevN = nrm;
                Vector3 bin = Vector3.Cross(tan, nrm);
                int end = Mathf.Min(i, n - 1 - i);
                float rr = R * (end == 0 ? 0.6f : end == 1 ? 0.88f : 1f) * (1f + 0.2f * Mathf.Sin(i * 1.3f + phase));
                for (int s = 0; s < Sides; s++)
                {
                    float a = s * Mathf.PI * 2f / Sides;
                    Vector3 d = nrm * Mathf.Cos(a) + bin * Mathf.Sin(a);
                    verts.Add(sm[i] + d * rr);
                    norms.Add(d);
                    uvs.Add(new Vector2(s / (float)Sides, i * 0.2f));
                }
            }
            for (int i = 0; i < n - 1; i++)
                for (int s = 0; s < Sides; s++)
                {
                    int a = baseV + i * Sides + s, b = baseV + i * Sides + (s + 1) % Sides, c = a + Sides, d = b + Sides;
                    tris.Add(a); tris.Add(b); tris.Add(c);
                    tris.Add(b); tris.Add(d); tris.Add(c);
                }
        }
    }
}
