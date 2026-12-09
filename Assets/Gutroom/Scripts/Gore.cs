using System.Collections.Generic;
using UnityEngine;

namespace Gutroom
{
    public static class Gore
    {
        static readonly Queue<GameObject> gibs = new Queue<GameObject>();

        /// <summary>Raw meat cap + a bit of bone sticking out where a limb used to be.</summary>
        public static void Stump(Transform on, Vector3 pos, float r, Vector3 outward)
        {
            if (outward.sqrMagnitude < 0.0001f) outward = Vector3.up;
            var cap = Util.Prim(PrimitiveType.Sphere, on, Vector3.zero, Vector3.one, Mats.Flesh(), false);
            cap.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(outward));
            cap.transform.localScale = new Vector3(r * 2.1f, r * 2.1f, r * 1.1f);
            var bone = Util.Prim(PrimitiveType.Cylinder, on, Vector3.zero, Vector3.one, Mats.Bone(), false);
            bone.transform.SetPositionAndRotation(pos + outward * r * 0.45f, Quaternion.FromToRotation(Vector3.up, outward));
            bone.transform.localScale = new Vector3(r * 0.65f, r * 0.55f, r * 0.65f);
            Util.NoShadows(cap); Util.NoShadows(bone);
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
