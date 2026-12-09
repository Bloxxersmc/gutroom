using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gutroom
{
    /// <summary>Signed distance primitives + a Surface Nets mesher, used to sculpt bodies, organs and bones in code.</summary>
    public static class Sdf
    {
        public static float Sphere(Vector3 p, Vector3 c, float r) => (p - c).magnitude - r;

        public static float Ellipsoid(Vector3 p, Vector3 c, Vector3 r)
        {
            Vector3 q = p - c;
            float k0 = new Vector3(q.x / r.x, q.y / r.y, q.z / r.z).magnitude;
            float k1 = new Vector3(q.x / (r.x * r.x), q.y / (r.y * r.y), q.z / (r.z * r.z)).magnitude;
            return k1 < 1e-6f ? -Mathf.Min(r.x, Mathf.Min(r.y, r.z)) : k0 * (k0 - 1f) / k1;
        }

        public static float Capsule(Vector3 p, Vector3 a, Vector3 b, float r)
        {
            Vector3 pa = p - a, ba = b - a;
            float h = Mathf.Clamp01(Vector3.Dot(pa, ba) / ba.sqrMagnitude);
            return (pa - ba * h).magnitude - r;
        }

        /// <summary>Capsule whose radius tapers from ra to rb.</summary>
        public static float Cone(Vector3 p, Vector3 a, Vector3 b, float ra, float rb)
        {
            Vector3 pa = p - a, ba = b - a;
            float h = Mathf.Clamp01(Vector3.Dot(pa, ba) / ba.sqrMagnitude);
            return (pa - ba * h).magnitude - Mathf.Lerp(ra, rb, h);
        }

        public static float SMin(float a, float b, float k)
        {
            if (k <= 0) return Mathf.Min(a, b);
            float h = Mathf.Max(k - Mathf.Abs(a - b), 0) / k;
            return Mathf.Min(a, b) - h * h * k * 0.25f;
        }

        public static float SMax(float a, float b, float k) => -SMin(-a, -b, k);

        /// <summary>Naive Surface Nets. Inside is negative. Vertices are offset by -origin.</summary>
        public static Mesh Mesh(Func<Vector3, float> f, Vector3 min, Vector3 max, float h, Vector3 origin, float uvScale = 8f)
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var tris = new List<int>();
            Nets(f, min, max, h, verts, norms, tris);
            for (int i = 0; i < verts.Count; i++) verts[i] -= origin;
            var uvs = new List<Vector2>(verts.Count);
            for (int i = 0; i < verts.Count; i++) uvs.Add(TriUV(verts[i], norms[i], uvScale));
            var m = new UnityEngine.Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.SetVertices(verts); m.SetNormals(norms); m.SetUVs(0, uvs); m.SetTriangles(tris, 0);
            m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }

        public static Vector2 TriUV(Vector3 p, Vector3 n, float s)
        {
            n = new Vector3(Mathf.Abs(n.x), Mathf.Abs(n.y), Mathf.Abs(n.z));
            if (n.x >= n.y && n.x >= n.z) return new Vector2(p.z, p.y) * s;
            if (n.y >= n.z) return new Vector2(p.x, p.z) * s;
            return new Vector2(p.x, p.y) * s;
        }

        static readonly int[,] Edges = { { 0, 1 }, { 2, 3 }, { 4, 5 }, { 6, 7 }, { 0, 2 }, { 1, 3 }, { 4, 6 }, { 5, 7 }, { 0, 4 }, { 1, 5 }, { 2, 6 }, { 3, 7 } };

        public static void Nets(Func<Vector3, float> f, Vector3 min, Vector3 max, float h, List<Vector3> verts, List<Vector3> norms, List<int> tris)
        {
            int nx = Mathf.CeilToInt((max.x - min.x) / h) + 1, ny = Mathf.CeilToInt((max.y - min.y) / h) + 1, nz = Mathf.CeilToInt((max.z - min.z) / h) + 1;
            var v = new float[nx * ny * nz];
            for (int k = 0; k < nz; k++)
                for (int j = 0; j < ny; j++)
                    for (int i = 0; i < nx; i++)
                        v[i + nx * (j + ny * k)] = f(min + new Vector3(i, j, k) * h);
            int cx = nx - 1, cy = ny - 1, cz = nz - 1;
            var cell = new int[cx * cy * cz];
            var c = new float[8];
            for (int k = 0; k < cz; k++)
                for (int j = 0; j < cy; j++)
                    for (int i = 0; i < cx; i++)
                    {
                        int ci = i + cx * (j + cy * k);
                        cell[ci] = -1;
                        bool neg = false, pos = false;
                        for (int q = 0; q < 8; q++)
                        {
                            c[q] = v[(i + (q & 1)) + nx * ((j + ((q >> 1) & 1)) + ny * (k + ((q >> 2) & 1)))];
                            if (c[q] < 0) neg = true; else pos = true;
                        }
                        if (!neg || !pos) continue;
                        Vector3 sum = Vector3.zero; int cnt = 0;
                        for (int e = 0; e < 12; e++)
                        {
                            int a = Edges[e, 0], b = Edges[e, 1];
                            if ((c[a] < 0) == (c[b] < 0)) continue;
                            float t = c[a] / (c[a] - c[b]);
                            Vector3 pa = new Vector3(a & 1, (a >> 1) & 1, (a >> 2) & 1), pb = new Vector3(b & 1, (b >> 1) & 1, (b >> 2) & 1);
                            sum += Vector3.Lerp(pa, pb, t); cnt++;
                        }
                        Vector3 p = min + (new Vector3(i, j, k) + sum / cnt) * h;
                        float e2 = h * 0.5f;
                        var g = new Vector3(f(p + new Vector3(e2, 0, 0)) - f(p - new Vector3(e2, 0, 0)),
                                            f(p + new Vector3(0, e2, 0)) - f(p - new Vector3(0, e2, 0)),
                                            f(p + new Vector3(0, 0, e2)) - f(p - new Vector3(0, 0, e2)));
                        cell[ci] = verts.Count;
                        verts.Add(p);
                        norms.Add(g.sqrMagnitude > 1e-12f ? g.normalized : Vector3.up);
                    }

            int Cell(int i, int j, int k) => (i < 0 || j < 0 || k < 0 || i >= cx || j >= cy || k >= cz) ? -1 : cell[i + cx * (j + cy * k)];
            void Quad(int a, int b, int cc, int d, Vector3 outward)
            {
                if (a < 0 || b < 0 || cc < 0 || d < 0) return;
                Vector3 n = Vector3.Cross(verts[b] - verts[a], verts[cc] - verts[a]);
                if (Vector3.Dot(n, outward) >= 0) { tris.Add(a); tris.Add(b); tris.Add(cc); tris.Add(a); tris.Add(cc); tris.Add(d); }
                else { tris.Add(a); tris.Add(cc); tris.Add(b); tris.Add(a); tris.Add(d); tris.Add(cc); }
            }
            for (int k = 0; k < nz; k++)
                for (int j = 0; j < ny; j++)
                    for (int i = 0; i < nx; i++)
                    {
                        float v0 = v[i + nx * (j + ny * k)];
                        if (i + 1 < nx && j > 0 && k > 0)
                        {
                            float v1 = v[i + 1 + nx * (j + ny * k)];
                            if ((v0 < 0) != (v1 < 0))
                                Quad(Cell(i, j - 1, k - 1), Cell(i, j, k - 1), Cell(i, j, k), Cell(i, j - 1, k), v0 < 0 ? Vector3.right : Vector3.left);
                        }
                        if (j + 1 < ny && i > 0 && k > 0)
                        {
                            float v1 = v[i + nx * (j + 1 + ny * k)];
                            if ((v0 < 0) != (v1 < 0))
                                Quad(Cell(i - 1, j, k - 1), Cell(i - 1, j, k), Cell(i, j, k), Cell(i, j, k - 1), v0 < 0 ? Vector3.up : Vector3.down);
                        }
                        if (k + 1 < nz && i > 0 && j > 0)
                        {
                            float v1 = v[i + nx * (j + ny * (k + 1))];
                            if ((v0 < 0) != (v1 < 0))
                                Quad(Cell(i - 1, j - 1, k), Cell(i, j - 1, k), Cell(i, j, k), Cell(i - 1, j, k), v0 < 0 ? Vector3.forward : Vector3.back);
                        }
                    }
        }
    }
}
