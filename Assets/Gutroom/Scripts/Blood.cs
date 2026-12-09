using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Gutroom
{
    public static class Blood
    {
        static Material pMat;
        static Material[] decalMats, holeMats;
        static Mesh quad;
        static readonly Queue<GameObject> decals = new Queue<GameObject>();
        const int MaxDecals = 800;
        static int frame, thisFrame;
        public static readonly Color Dark = new Color(0.22f, 0f, 0f), Bright = new Color(0.5f, 0.02f, 0.02f);

        static void Init()
        {
            if (pMat) return;
            pMat = Mats.Particle(Tex.Dot(), Color.white);
            decalMats = new Material[4];
            holeMats = new Material[2];
            for (int i = 0; i < 4; i++) decalMats[i] = Mats.Transparent(Tex.Splat(i), new Color(0.32f, 0.01f, 0.01f, 1f), 0.92f);
            for (int i = 0; i < 2; i++) holeMats[i] = Mats.Transparent(Tex.Splat(4 + i), new Color(0.03f, 0.03f, 0.03f, 1f), 0.2f);
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad = tmp.GetComponent<MeshFilter>().sharedMesh;
            Util.Kill(tmp);
        }

        static ParticleSystem Setup(GameObject go, float angle, float sMin, float sMax, float life, float sizeMin, float sizeMax, bool loop)
        {
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = loop ? 1f : 0.3f;
            main.loop = loop;
            main.playOnAwake = false;
            main.startLifetime = life;
            main.startSpeed = new ParticleSystem.MinMaxCurve(sMin, sMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startColor = new ParticleSystem.MinMaxGradient(Dark, Bright);
            main.gravityModifier = 1f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 400;
            var em = ps.emission;
            em.rateOverTime = 0;
            var sh = ps.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = angle;
            sh.radius = 0.015f;
            var col = ps.collision;
            col.enabled = true;
            col.type = ParticleSystemCollisionType.World;
            col.mode = ParticleSystemCollisionMode.Collision3D;
            col.dampen = 0.9f;
            col.bounce = 0f;
            col.lifetimeLoss = 1f;
            col.sendCollisionMessages = true;
            col.quality = ParticleSystemCollisionQuality.High;
            col.radiusScale = 0.5f;
            col.enableDynamicColliders = true;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = pMat;
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.03f;
            r.lengthScale = 1.2f;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            go.AddComponent<BloodHits>();
            return ps;
        }

        public static void Burst(Vector3 pos, Vector3 dir, int count, float speed)
        {
            Init();
            var go = new GameObject("BloodBurst");
            go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(dir.sqrMagnitude > 0.0001f ? dir : Vector3.up));
            var ps = Setup(go, 30f, speed * 0.3f, speed, 2.5f, 0.012f, 0.04f, false);
            var em = ps.emission;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
            ps.Play();
            Object.Destroy(go, 4f);
            var p = PlayerController.I;
            if (p && Hud.I)
            {
                float d = Vector3.Distance(p.CamT.position, pos);
                if (d < 1.5f && Vector3.Dot(p.CamT.forward, pos - p.CamT.position) > 0) Hud.I.Splatter(Mathf.Clamp01((1.5f - d) / 1.2f) * count / 60f);
            }
        }

        public static void Spurt(Transform on, Vector3 pos, Vector3 dir, Bot heart, float duration)
        {
            Init();
            var go = new GameObject("Spurt");
            go.transform.SetParent(on, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(dir.sqrMagnitude > 0.0001f ? dir : Vector3.up));
            var ps = Setup(go, 8f, 1.2f, 3.2f, 2f, 0.01f, 0.028f, true);
            var sc = go.AddComponent<SpurtControl>();
            sc.ps = ps; sc.heart = heart; sc.until = Time.time + duration;
            ps.Play();
        }

        public static void Decal(Vector3 pos, Vector3 normal, float size, Transform attach = null, bool force = false)
        {
            Init();
            if (frame != Time.frameCount) { frame = Time.frameCount; thisFrame = 0; }
            if (!force && ++thisFrame > 25) return;
            Place(pos, normal, size, attach, decalMats[Random.Range(0, decalMats.Length)]);
        }

        public static void Hole(Vector3 pos, Vector3 normal)
        {
            Init();
            Place(pos, normal, Random.Range(0.05f, 0.08f), null, holeMats[Random.Range(0, holeMats.Length)]);
        }

        static GameObject Place(Vector3 pos, Vector3 normal, float size, Transform attach, Material m)
        {
            if (normal.sqrMagnitude < 0.0001f) normal = Vector3.up;
            var q = new GameObject("decal");
            q.transform.SetPositionAndRotation(pos + normal * (0.003f + Random.value * 0.002f),
                Quaternion.LookRotation(-normal) * Quaternion.Euler(0, 0, Random.Range(0f, 360f)));
            q.transform.localScale = Vector3.one * size;
            q.AddComponent<MeshFilter>().sharedMesh = quad;
            var r = q.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            if (attach) q.transform.SetParent(attach, true);
            decals.Enqueue(q);
            while (decals.Count > MaxDecals) Util.Kill(decals.Dequeue());
            return q;
        }

        public static Transform Pool(Vector3 pos, Vector3 normal, float target)
        {
            Init();
            var q = Place(pos + normal * 0.002f, normal, 0.05f, null, decalMats[Random.Range(0, decalMats.Length)]);
            var bp = q.AddComponent<BloodPool>();
            bp.target = target;
            return q.transform;
        }
    }
}
