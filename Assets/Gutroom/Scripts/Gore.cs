using System.Collections.Generic;
using UnityEngine;

namespace Gutroom
{
    public static class Gore
    {
        static readonly Queue<GameObject> gibs = new Queue<GameObject>();

        /// <summary>Raw meat cap + a bit of bone sticking out where a limb used to be.</summary>
        static Material secMat;
        static Mesh secMesh;

        /// <summary>
        /// The torn end of a limb or torso: a cross-section through skin, fat, muscle bellies (each retracted to its own
        /// length, frayed), the bone and the neurovascular bundle. The side that keeps the bone end gets the bone
        /// sticking out: a jagged hollow shaft with marrow if it snapped, the smooth cartilage-capped head if the joint
        /// came apart.
        /// </summary>
        public static void Stump(Transform on, Vector3 pos, float r, Vector3 outward, bool boneSide = false, bool snapped = false, bool hasBone = true)
        {
            if (outward.sqrMagnitude < 0.0001f) outward = Vector3.up;
            if (!secMat) { Tex.Section(out var a, out var n); secMat = Mats.Textured(a, n, Color.white, 0.8f, 1.2f, 0, 1f); secMat.SetFloat("_Cull", 0); }
            if (!secMesh) secMesh = BuildSection();
            var go = new GameObject("stump");
            go.transform.SetParent(on, false);
            go.transform.SetPositionAndRotation(pos - outward * r * 0.15f, Quaternion.LookRotation(outward) * Quaternion.Euler(0, 0, Random.Range(0f, 360f)));
            go.transform.localScale = Vector3.one * r * 1.02f;
            go.transform.localScale = new Vector3(go.transform.localScale.x / on.lossyScale.x, go.transform.localScale.y / on.lossyScale.y, go.transform.localScale.z / on.lossyScale.z);
            go.AddComponent<MeshFilter>().sharedMesh = secMesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = secMat;
            Util.NoShadows(go);
            if (!hasBone || !boneSide) return;

            // the bone end, from the section's bone circle
            var bone = new GameObject("bone end");
            bone.transform.SetParent(go.transform, false);
            bone.transform.localPosition = new Vector3(Tex.SecBone.x, Tex.SecBone.y, 0);
            bone.transform.localRotation = Quaternion.identity;
            bone.transform.localScale = Vector3.one;
            bone.AddComponent<MeshFilter>().sharedMesh = snapped ? BoneShard(Random.Range(0.35f, 0.8f), Random.Range(0, 9999)) : BoneHead(Random.Range(0.25f, 0.45f));
            bone.AddComponent<MeshRenderer>().sharedMaterials = snapped ? new[] { Rig.MatFor("bone"), secMat } : new[] { Rig.MatFor("bone"), Cartilage() };
            Util.NoShadows(bone);
        }

        static Material cartilage;
        static Material Cartilage()
        {
            if (!cartilage) { Tex.Flesh(out var a, out var n); cartilage = Mats.Textured(a, n, new Color(0.95f, 0.93f, 0.98f), 0.75f, 0.15f, 0, 2f); }
            return cartilage;
        }

        static Mesh BuildSection()
        {
            const int R = 40, S = 96;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            v.Add(new Vector3(0, 0, Tex.SectionHeight(0, 0, out _, out _))); uv.Add(new Vector2(0.5f, 0.5f));
            for (int i = 1; i <= R; i++)
                for (int j = 0; j < S; j++)
                {
                    float rr = i / (float)R, ang = j * Mathf.PI * 2f / S;
                    float x = Mathf.Cos(ang) * rr, y = Mathf.Sin(ang) * rr;
                    float h = Tex.SectionHeight(x, y, out _, out _);
                    v.Add(new Vector3(x, y, h)); uv.Add(new Vector2(x * 0.5f + 0.5f, y * 0.5f + 0.5f));
                }
            for (int j = 0; j < S; j++) { t.Add(0); t.Add(1 + (j + 1) % S); t.Add(1 + j); }
            for (int i = 1; i < R; i++)
                for (int j = 0; j < S; j++)
                {
                    int a0 = 1 + (i - 1) * S + j, a1 = 1 + (i - 1) * S + (j + 1) % S, b0 = a0 + S, b1 = a1 + S;
                    t.Add(a0); t.Add(a1); t.Add(b1); t.Add(a0); t.Add(b1); t.Add(b0);
                }
            // a short skin sleeve back into the limb, so the section has no gap to the skin's torn edge
            int ring = 1 + (R - 1) * S;
            int sv = v.Count;
            for (int j = 0; j < S; j++) { float ang = j * Mathf.PI * 2f / S; v.Add(new Vector3(Mathf.Cos(ang) * 0.97f, Mathf.Sin(ang) * 0.97f, -0.35f)); uv.Add(new Vector2(Mathf.Cos(ang) * 0.49f + 0.5f, Mathf.Sin(ang) * 0.49f + 0.5f)); }
            for (int j = 0; j < S; j++) { int a0 = ring + j, a1 = ring + (j + 1) % S, b0 = sv + j, b1 = sv + (j + 1) % S; t.Add(a0); t.Add(b1); t.Add(a1); t.Add(a0); t.Add(b0); t.Add(b1); }
            var m = new Mesh { name = "section" };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }

        /// <summary>Snapped shaft: a cortical tube with a jagged, splintered end (submesh 0, bone) and the marrow face (submesh 1, section texture).</summary>
        static Mesh BoneShard(float len, int seed)
        {
            const int S = 20;
            float br = Tex.SecBoneR;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t0 = new List<int>(); var t1 = new List<int>();
            float[] tip = new float[S];
            for (int j = 0; j < S; j++)   // splinter: long spikes on a few sides, a slanted break overall
            {
                float ang = j * Mathf.PI * 2f / S;
                float spike = Mathf.Pow(Tex.Hash(j, seed, 3), 3f) * 0.5f;
                tip[j] = len * (0.6f + 0.4f * Mathf.Cos(ang)) + spike * len;
            }
            for (int j = 0; j <= S; j++)
            {
                int jj = j % S; float ang = jj * Mathf.PI * 2f / S;
                Vector3 d = new Vector3(Mathf.Cos(ang), Mathf.Sin(ang), 0);
                v.Add(d * br + Vector3.forward * -0.1f); uv.Add(new Vector2(j / (float)S, 0));
                v.Add(d * br * 0.97f + Vector3.forward * tip[jj]); uv.Add(new Vector2(j / (float)S, tip[jj] * 3f));
                v.Add(d * br * 0.7f + Vector3.forward * (tip[jj] * 0.85f)); uv.Add(new Vector2(j / (float)S, tip[jj] * 3f + 0.1f));   // inner wall top
            }
            for (int j = 0; j < S; j++)
            {
                int a = j * 3, b = (j + 1) * 3;
                t0.Add(a); t0.Add(b + 1); t0.Add(b); t0.Add(a); t0.Add(a + 1); t0.Add(b + 1);          // outer wall
                t0.Add(a + 1); t0.Add(b + 2); t0.Add(b + 1); t0.Add(a + 1); t0.Add(a + 2); t0.Add(b + 2);  // broken rim
            }
            // marrow face, sunk inside the tube
            int c = v.Count;
            float mz = 0; for (int j = 0; j < S; j++) mz += tip[j]; mz = mz / S * 0.7f;
            v.Add(new Vector3(0, 0, mz)); uv.Add(new Vector2(0.5f + Tex.SecBone.x * 0.5f, 0.5f + Tex.SecBone.y * 0.5f));
            for (int j = 0; j <= S; j++)
            {
                float ang = (j % S) * Mathf.PI * 2f / S;
                v.Add(new Vector3(Mathf.Cos(ang) * br * 0.7f, Mathf.Sin(ang) * br * 0.7f, tip[j % S] * 0.85f));
                uv.Add(new Vector2(0.5f + (Tex.SecBone.x + Mathf.Cos(ang) * br * 0.6f) * 0.5f, 0.5f + (Tex.SecBone.y + Mathf.Sin(ang) * br * 0.6f) * 0.5f));
            }
            for (int j = 0; j < S; j++) { t1.Add(c); t1.Add(c + 1 + j); t1.Add(c + 2 + j); }
            var m = new Mesh { name = "bone shard", subMeshCount = 2 };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t0, 0); m.SetTriangles(t1, 1);
            m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }

        /// <summary>Joint pulled apart: a short neck of bone ending in a smooth cartilage-covered head (submesh 1).</summary>
        static Mesh BoneHead(float len)
        {
            const int S = 20, H = 8;
            float br = Tex.SecBoneR, hr = br * 1.5f;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t0 = new List<int>(); var t1 = new List<int>();
            for (int j = 0; j <= S; j++)
            {
                float ang = (j % S) * Mathf.PI * 2f / S; Vector3 d = new Vector3(Mathf.Cos(ang), Mathf.Sin(ang), 0);
                v.Add(d * br + Vector3.forward * -0.1f); uv.Add(new Vector2(j / (float)S, 0));
                v.Add(d * br * 1.15f + Vector3.forward * len); uv.Add(new Vector2(j / (float)S, len * 3));
            }
            for (int j = 0; j < S; j++) { int a = j * 2, b = (j + 1) * 2; t0.Add(a); t0.Add(b + 1); t0.Add(b); t0.Add(a); t0.Add(a + 1); t0.Add(b + 1); }
            int c0 = v.Count;
            for (int i = 0; i <= H; i++)
                for (int j = 0; j <= S; j++)
                {
                    float th = i / (float)H * Mathf.PI * 0.5f, ang = (j % S) * Mathf.PI * 2f / S;
                    v.Add(new Vector3(Mathf.Cos(ang) * Mathf.Cos(th) * hr, Mathf.Sin(ang) * Mathf.Cos(th) * hr, len + Mathf.Sin(th) * hr * 0.9f));
                    uv.Add(new Vector2(j / (float)S, i / (float)H));
                }
            for (int i = 0; i < H; i++)
                for (int j = 0; j < S; j++)
                {
                    int a = c0 + i * (S + 1) + j, b = a + S + 1;
                    t1.Add(a); t1.Add(b + 1); t1.Add(b); t1.Add(a); t1.Add(a + 1); t1.Add(b + 1);
                }
            var m = new Mesh { name = "bone head", subMeshCount = 2 };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t0, 0); m.SetTriangles(t1, 1);
            m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }

        public static void Wound(Transform on, Vector3 pos, Vector3 normal, float size)
        {
            var w = Util.Prim(PrimitiveType.Sphere, on, Vector3.zero, Vector3.one, Mats.Flesh(), false);
            w.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(normal));
            w.transform.localScale = new Vector3(size, size * 0.45f, 0.03f);
            Util.NoShadows(w);
        }

        public static void Gibs(Vector3 pos, int n, Vector3 dir, Material skin)
        {
            for (int i = 0; i < n; i++)
            {
                float roll = Random.value;
                var m = roll < 0.55f ? Mats.Flesh() : roll < 0.8f ? skin : Mats.Bone();
                var g = GameObject.CreatePrimitive(Random.value < 0.6f ? PrimitiveType.Sphere : PrimitiveType.Cube);
                g.name = "gib";
                g.transform.position = pos + Random.insideUnitSphere * 0.08f;
                g.transform.rotation = Random.rotation;
                g.transform.localScale = new Vector3(Random.Range(0.025f, 0.08f), Random.Range(0.02f, 0.06f), Random.Range(0.025f, 0.07f));
                g.GetComponent<Renderer>().sharedMaterial = m;
                var rb = g.AddComponent<Rigidbody>();
                rb.mass = 0.15f;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.linearVelocity = dir * Random.Range(2f, 5f) + Random.insideUnitSphere * 3f + Vector3.up * 2f;
                rb.angularVelocity = Random.insideUnitSphere * 15f;
                gibs.Enqueue(g);
                while (gibs.Count > 250) Util.Kill(gibs.Dequeue());
            }
        }

        /// <summary>Pink chunks of brain and skull shards.</summary>
        public static void BrainChunks(Vector3 pos, Vector3 dir)
        {
            Tex.Flesh(out var a, out var n);
            var brain = Mats.Textured(a, n, new Color(2.1f, 1.6f, 1.55f), 0.7f, 1f, 0, 3f);
            for (int i = 0; i < 9; i++)
            {
                bool bone = i % 3 == 0;
                var g = GameObject.CreatePrimitive(bone ? PrimitiveType.Cube : PrimitiveType.Sphere);
                g.name = "gib";
                g.transform.position = pos + Random.insideUnitSphere * 0.05f;
                g.transform.rotation = Random.rotation;
                g.transform.localScale = bone ? new Vector3(Random.Range(0.03f, 0.06f), 0.006f, Random.Range(0.02f, 0.05f)) : Vector3.one * Random.Range(0.025f, 0.05f);
                g.GetComponent<Renderer>().sharedMaterial = bone ? Mats.Bone() : brain;
                var rb = g.AddComponent<Rigidbody>();
                rb.mass = 0.08f;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.linearVelocity = dir * Random.Range(2f, 6f) + Random.insideUnitSphere * 2.5f + Vector3.up * 2f;
                gibs.Enqueue(g);
                while (gibs.Count > 250) Util.Kill(gibs.Dequeue());
            }
        }
    }
}
