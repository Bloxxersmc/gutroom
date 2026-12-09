using UnityEngine;

namespace Gutroom
{
    public static class MeshUtil
    {
        static readonly Vector3[] N = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };

        /// <summary>Box mesh with planar UVs measured in meters (continuous across separate boxes when uvOrigin is world-relative).</summary>
        public static Mesh Box(Vector3 c, Vector3 s, float uvScale, Vector3 uvOrigin)
        {
            var verts = new Vector3[24]; var norms = new Vector3[24]; var uvs = new Vector2[24]; var tris = new int[36];
            Vector3 h = s * 0.5f;
            for (int f = 0; f < 6; f++)
            {
                Vector3 n = N[f];
                Vector3 v = (f == 2 || f == 3) ? Vector3.forward : Vector3.up;
                Vector3 u = Vector3.Cross(n, v);
                float hn = Mathf.Abs(Vector3.Dot(h, n)), hu = Mathf.Abs(Vector3.Dot(h, u)), hv = Mathf.Abs(Vector3.Dot(h, v));
                Vector3 fc = c + n * hn;
                Vector3 c0 = fc - u * hu - v * hv, c1 = fc - u * hu + v * hv, c2 = fc + u * hu + v * hv, c3 = fc + u * hu - v * hv;
                Vector3[] corners = { c0, c1, c2, c3 };
                for (int k = 0; k < 4; k++)
                {
                    int i = f * 4 + k;
                    verts[i] = corners[k]; norms[i] = n;
                    Vector3 w = corners[k] + uvOrigin;
                    uvs[i] = new Vector2(Vector3.Dot(w, u), Vector3.Dot(w, v)) / uvScale;
                }
                int t = f * 6, b = f * 4;
                tris[t] = b; tris[t + 1] = b + 1; tris[t + 2] = b + 2; tris[t + 3] = b; tris[t + 4] = b + 2; tris[t + 5] = b + 3;
            }
            var m = new Mesh { name = "box" };
            m.vertices = verts; m.normals = norms; m.uv = uvs; m.triangles = tris;
            m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }

        /// <summary>Static world-space box (parent must sit at the origin).</summary>
        public static GameObject Static(string name, Vector3 center, Vector3 size, Material m, float uvScale, Transform parent, bool collider = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = Box(center, size, uvScale, Vector3.zero);
            go.AddComponent<MeshRenderer>().sharedMaterial = m;
            if (collider) { var bc = go.AddComponent<BoxCollider>(); bc.center = center; bc.size = size; }
            go.isStatic = true;
            return go;
        }

        static PhysicsMaterial propPhys;

        public static GameObject NewProp(string name, Vector3 pos, float yaw, float mass, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = mass; rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            return go;
        }

        public static GameObject PropPart(GameObject prop, Vector3 localCenter, Vector3 size, Material m, float uvScale = 1f, bool collider = true)
        {
            var go = new GameObject("part");
            go.transform.SetParent(prop.transform, false);
            go.transform.localPosition = localCenter;
            go.AddComponent<MeshFilter>().sharedMesh = Box(Vector3.zero, size, uvScale, localCenter);
            go.AddComponent<MeshRenderer>().sharedMaterial = m;
            if (collider)
            {
                if (!propPhys) propPhys = new PhysicsMaterial("prop") { dynamicFriction = 0.55f, staticFriction = 0.7f, bounciness = 0.05f };
                var bc = go.AddComponent<BoxCollider>(); bc.size = size; bc.sharedMaterial = propPhys;
            }
            return go;
        }
    }
}
