using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Gutroom
{
    /// <summary>
    /// One skinned piece of a body. Starts as the whole body; tearing a part off splits it in two.
    /// Wounds delete skin (and flesh) triangles so the meat, bones and organs underneath show through.
    /// </summary>
    public class BotSkin : MonoBehaviour
    {
        public Bot bot;
        public SkinnedMeshRenderer smr;
        Mesh mesh;
        bool[] alive;
        BoneWeight[] weights;
        List<int>[] subs;
        public Rig.Template T;
        public HashSet<int> boneSet = new HashSet<int>();

        public static BotSkin Create(Bot bot, Rig.Template T, Transform[] bones, Material[] mats)
        {
            var go = new GameObject("Skin");
            go.transform.SetParent(bot.transform, false);
            var s = go.AddComponent<BotSkin>();
            s.bot = bot;
            s.T = T;
            s.alive = new bool[T.triSub.Length];
            for (int i = 0; i < s.alive.Length; i++) s.alive[i] = true;
            s.weights = (BoneWeight[])T.weights.Clone();
            for (int i = 0; i < Anatomy.BoneCount; i++) s.boneSet.Add(i);
            s.Setup(bones, mats, bones[0]);
            return s;
        }

        void Setup(Transform[] bones, Material[] mats, Transform rootBone)
        {
            subs = new List<int>[T.subCount];
            for (int i = 0; i < subs.Length; i++) subs[i] = new List<int>();
            mesh = new Mesh { name = "body", indexFormat = IndexFormat.UInt32 };
            mesh.MarkDynamic();
            mesh.vertices = T.verts;
            mesh.normals = T.norms;
            mesh.tangents = T.tangents;
            mesh.uv = T.uvs;
            mesh.boneWeights = weights;
            mesh.bindposes = T.bindposes;
            mesh.subMeshCount = T.subCount;
            smr = gameObject.AddComponent<SkinnedMeshRenderer>();
            smr.bones = bones;
            smr.rootBone = rootBone;
            smr.sharedMaterials = mats;
            smr.updateWhenOffscreen = true;
            smr.quality = SkinQuality.Bone2;
            Rebuild();
            smr.sharedMesh = mesh;
        }

        public void Rebuild()
        {
            foreach (var l in subs) l.Clear();
            for (int t = 0; t < alive.Length; t++)
            {
                if (!alive[t]) continue;
                var l = subs[T.triSub[t]];
                l.Add(T.tris[t * 3]); l.Add(T.tris[t * 3 + 1]); l.Add(T.tris[t * 3 + 2]);
            }
            for (int i = 0; i < subs.Length; i++) mesh.SetTriangles(subs[i], i, false);
            mesh.RecalculateBounds();
        }

        /// <summary>Remove triangles whose centroid lies within r of the segment a-b (bind space).</summary>
        public int Cut(Vector3 a, Vector3 b, float r, bool skinLayer, bool innerLayer)
        {
            float r2 = r * r;
            Vector3 ab = b - a;
            float ab2 = Mathf.Max(ab.sqrMagnitude, 1e-8f);
            int n = 0;
            for (int t = 0; t < alive.Length; t++)
            {
                if (!alive[t]) continue;
                bool inner = T.triSub[t] == Rig.Template.SubInner;
                if (inner ? !innerLayer : !skinLayer) continue;
                Vector3 p = T.triCent[t] - a;
                float h = Mathf.Clamp01(Vector3.Dot(p, ab) / ab2);
                if ((p - ab * h).sqrMagnitude < r2) { alive[t] = false; n++; }
            }
            if (n > 0) Rebuild();
            return n;
        }

        public void RemoveBone(int bone)
        {
            for (int t = 0; t < alive.Length; t++) if (T.triBone[t] == bone) alive[t] = false;
            Rebuild();
        }

        public bool HasBone(int bone) => boneSet.Contains(bone);

        /// <summary>Split off the triangles of the given bones into a new skin.</summary>
        public BotSkin Split(HashSet<int> sub, int subRoot, int parentBone)
        {
            var go = new GameObject("Skin piece");
            go.transform.SetParent(transform.parent, false);
            var piece = go.AddComponent<BotSkin>();
            piece.bot = bot;
            piece.T = T;
            piece.alive = new bool[alive.Length];
            piece.weights = (BoneWeight[])weights.Clone();
            for (int t = 0; t < alive.Length; t++)
            {
                if (!alive[t] || !sub.Contains(T.triBone[t])) continue;
                piece.alive[t] = true;
                alive[t] = false;
            }
            // remap weights so neither piece is pulled by bones it no longer owns
            for (int i = 0; i < weights.Length; i++)
            {
                piece.weights[i] = Remap(piece.weights[i], b => sub.Contains(b) ? b : subRoot);
                weights[i] = Remap(weights[i], b => sub.Contains(b) ? parentBone : b);
            }
            foreach (var b in sub) { piece.boneSet.Add(b); boneSet.Remove(b); }
            mesh.boneWeights = weights;
            Rebuild();
            piece.Setup(smr.bones, smr.sharedMaterials, smr.bones[subRoot]);
            return piece;
        }

        static BoneWeight Remap(BoneWeight w, System.Func<int, int> f)
        {
            int a = f(w.boneIndex0), b = f(w.boneIndex1);
            if (a == b) return new BoneWeight { boneIndex0 = a, weight0 = 1f };
            return new BoneWeight { boneIndex0 = a, weight0 = w.weight0, boneIndex1 = b, weight1 = w.weight1 };
        }
    }
}
