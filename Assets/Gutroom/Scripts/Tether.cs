using System.Collections.Generic;
using UnityEngine;

namespace Gutroom
{
    /// <summary>A stretchy strand of flesh / blood vessel between two bodies. Thins as it stretches and snaps past its limit.</summary>
    public class Tether : MonoBehaviour
    {
        public Transform a, b;
        public Vector3 la, lb;
        public float radius = 0.006f, snapLength = 0.2f, restLength = 0.02f;
        public System.Action onSnap;
        Mesh mesh;
        const int Sides = 6, Steps = 10;
        readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
        readonly List<int> t = new List<int>();

        public static Tether Make(Transform a, Vector3 worldA, Transform b, Vector3 worldB, float radius, float snapLength, Material m)
        {
            var go = new GameObject("tether");
            var te = go.AddComponent<Tether>();
            te.a = a; te.b = b;
            te.la = a.InverseTransformPoint(worldA);
            te.lb = b.InverseTransformPoint(worldB);
            te.radius = radius; te.snapLength = snapLength;
            te.restLength = Mathf.Max(0.005f, Vector3.Distance(worldA, worldB));
            te.mesh = new Mesh();
            te.mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = te.mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return te;
        }

        public void Snap()
        {
            if (!this) return;
            Vector3 mid = Mid();
            Blood.Burst(mid, Random.onUnitSphere, 12, 1.5f);
            onSnap?.Invoke();
            Destroy(gameObject);
        }

        Vector3 Mid() => a && b ? (a.TransformPoint(la) + b.TransformPoint(lb)) * 0.5f : transform.position;

        void LateUpdate()
        {
            if (!a || !b) { Destroy(gameObject); return; }
            Vector3 pa = a.TransformPoint(la), pb = b.TransformPoint(lb);
            float len = Vector3.Distance(pa, pb);
            if (len > snapLength) { Snap(); return; }
            float slack = Mathf.Max(0, restLength * 1.4f - len);
            Vector3 sag = Vector3.down * slack * 0.6f;
            float thin = Mathf.Clamp(restLength / Mathf.Max(len, 0.001f), 0.25f, 1f);
            v.Clear(); n.Clear(); t.Clear();
            Vector3 prevN = Vector3.zero;
            for (int i = 0; i <= Steps; i++)
            {
                float u = i / (float)Steps;
                Vector3 p = Vector3.Lerp(pa, pb, u) + sag * 4f * u * (1 - u);
                Vector3 tan = (pb - pa).normalized;
                Vector3 nr = i == 0 ? Vector3.Cross(tan, Mathf.Abs(tan.y) < 0.9f ? Vector3.up : Vector3.right).normalized : (prevN - tan * Vector3.Dot(prevN, tan)).normalized;
                prevN = nr;
                Vector3 bn = Vector3.Cross(tan, nr);
                float r = radius * Mathf.Lerp(1f, thin, Mathf.Sin(u * Mathf.PI));
                for (int s = 0; s < Sides; s++)
                {
                    float ang = s * Mathf.PI * 2 / Sides;
                    Vector3 d = nr * Mathf.Cos(ang) + bn * Mathf.Sin(ang);
                    v.Add(p + d * r); n.Add(d);
                }
            }
            for (int i = 0; i < Steps; i++)
                for (int s = 0; s < Sides; s++)
                {
                    int i0 = i * Sides + s, i1 = i * Sides + (s + 1) % Sides, i2 = i0 + Sides, i3 = i1 + Sides;
                    t.Add(i0); t.Add(i1); t.Add(i2); t.Add(i1); t.Add(i3); t.Add(i2);
                }
            mesh.Clear();
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
        }
    }
}
