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

        /// <summary>Wound capsules (bind space) shared by every piece of one body; drawn by the Gutroom/Wound shader.</summary>
        public class WoundSet
        {
            public const int Max = 32;
            public readonly Vector4[] a = new Vector4[Max], b = new Vector4[Max];
            public int count;
            public readonly List<Material> mats = new List<Material>();
            public void Upload()
            {
                foreach (var m in mats)
                {
                    m.SetVectorArray("_WoundA", a); m.SetVectorArray("_WoundB", b); m.SetFloat("_WoundCount", count);
                }
            }
        }
        public WoundSet wounds;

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
            s.wounds = new WoundSet();
            foreach (var m in mats) if (m && m.HasProperty("_WoundCount")) s.wounds.mats.Add(m);
            s.wounds.Upload();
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
            mesh.SetUVs(3, WoundPositions(T));   // bind-space position for the wound shader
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
            if (skinLayer && wounds != null)
            {
                AddWound(a, b, r, 0.5f);
                if (!innerLayer) return 1;
                skinLayer = false;
            }
            return CutTris(a, b, r, skinLayer, innerLayer);
        }

        /// <summary>Open (or widen) a torn hole in the skin and clothes. rag 0 = clean cut, 1 = shredded.</summary>
        public const int Bruise = 9;

        /// <summary>
        /// Add a wound. depth: 0 through the skin, 1 through the fat, 2 through the muscle, Bruise = bruise.
        /// A cut landing on an existing cut deepens it one layer (repeated blows go skin, fat, muscle); a blow on a
        /// bruise darkens and spreads it.
        /// </summary>
        public void AddWound(Vector3 a, Vector3 b, float r, float rag, int depth = 0)
        {
            var W = wounds;
            bool bruise = depth == Bruise;
            Vector3 mid = (a + b) * 0.5f;
            for (int i = 0; i < W.count; i++)
            {
                int d0 = Mathf.FloorToInt(W.b[i].w / 10f);
                if ((d0 == Bruise) != bruise) continue;
                Vector3 m0 = ((Vector3)W.a[i] + (Vector3)W.b[i]) * 0.5f;
                float reach = Mathf.Max(W.a[i].w, r) + (bruise ? 0f : 0.012f);
                if ((m0 - mid).sqrMagnitude > reach * reach) continue;
                if (bruise)
                {
                    float rg = W.b[i].w - d0 * 10f;
                    W.a[i].w = Mathf.Min(0.09f, Mathf.Max(W.a[i].w, r) * 1.12f);
                    W.b[i].w = Bruise * 10f + Mathf.Min(1f, rg + rag * 0.5f);
                }
                else
                {
                    int nd = Mathf.Min(2, Mathf.Max(d0, depth) + (depth <= d0 ? 1 : 0));
                    // keep the longer segment, widen a little: the wound is chopped open further
                    float l0 = ((Vector3)W.b[i] - (Vector3)W.a[i]).sqrMagnitude, l1 = (b - a).sqrMagnitude;
                    if (l1 > l0) { W.a[i] = new Vector4(a.x, a.y, a.z, W.a[i].w); W.b[i] = new Vector4(b.x, b.y, b.z, W.b[i].w); }
                    W.a[i].w = Mathf.Max(W.a[i].w, r) * 1.1f;
                    W.b[i].w = nd * 10f + Mathf.Max(rag, W.b[i].w - d0 * 10f);
                }
                W.Upload();
                return;
            }
            if (W.count >= WoundSet.Max)
            {
                // out of slots: the oldest cut is baked into the mesh (bruises just fade)
                int d0 = Mathf.FloorToInt(W.b[0].w / 10f);
                if (d0 != Bruise) CutTris(W.a[0], W.b[0], W.a[0].w, true, d0 >= 1);
                for (int i = 1; i < W.count; i++) { W.a[i - 1] = W.a[i]; W.b[i - 1] = W.b[i]; }
                W.count--;
            }
            W.a[W.count] = new Vector4(a.x, a.y, a.z, r);
            W.b[W.count] = new Vector4(b.x, b.y, b.z, rag + depth * 10f);
            W.count++;
            W.Upload();
        }

        /// <summary>Change a wound's radius in place (used while a joint is being pulled apart).</summary>
        public int SetWound(int slot, Vector3 a, Vector3 b, float r, float rag, int depth = 0)
        {
            var W = wounds;
            if (slot < 0 || slot >= W.count)
            {
                if (W.count >= WoundSet.Max) { AddWound(a, b, r, rag, depth); return W.count - 1; }
                slot = W.count++;   // its own slot (no merging: it is resized every frame)
            }
            W.a[slot] = new Vector4(a.x, a.y, a.z, r); W.b[slot] = new Vector4(b.x, b.y, b.z, rag + depth * 10f);
            W.Upload();
            return slot;
        }

        int CutTris(Vector3 a, Vector3 b, float r, bool skinLayer, bool innerLayer)
        {
            float r2 = r * r;
            Vector3 ab = b - a;
            float ab2 = Mathf.Max(ab.sqrMagnitude, 1e-8f);
            int n = 0;
            for (int t = 0; t < alive.Length; t++)
            {
                if (!alive[t]) continue;
                bool inner = T.triSub[t] == Rig.Template.SubInner || T.triSub[t] == Rig.Template.SubFat;
                if (inner ? !innerLayer : !skinLayer) continue;
                Vector3 p = T.triCent[t] - a;
                float h = Mathf.Clamp01(Vector3.Dot(p, ab) / ab2);
                if ((p - ab * h).sqrMagnitude < r2) { alive[t] = false; n++; }
            }
            if (n > 0) Rebuild();
            return n;
        }

        static readonly Dictionary<Rig.Template, int[]> skinVerts = new Dictionary<Rig.Template, int[]>();
        static readonly Dictionary<Rig.Template, Vector3[]> woundPos = new Dictionary<Rig.Template, Vector3[]>();

        /// <summary>
        /// Positions the wound shader tests. Skin uses its own; clothes use the nearest skin point under them, so a
        /// hole in the skin always goes through the shirt or trousers on top of it, however loose they hang.
        /// </summary>
        static Vector3[] WoundPositions(Rig.Template T)
        {
            if (woundPos.TryGetValue(T, out var wp)) return wp;
            wp = (Vector3[])T.verts.Clone();
            var isSkin = new bool[T.verts.Length]; var isCloth = new bool[T.verts.Length];
            for (int t = 0; t < T.triSub.Length; t++)
            {
                int sub = T.triSub[t];
                var L = sub >= 3 ? T.subLayer[sub] : null;
                bool cloth = L != null && L.kind != "hair" && L.kind != "eyebrows" && L.kind != "eyelashes" && L.kind != "eyes" && L.kind != "teeth" && L.kind != "tongue";
                for (int k = 0; k < 3; k++)
                {
                    int v = T.tris[t * 3 + k];
                    if (sub == Rig.Template.SubSkin) isSkin[v] = true; else if (cloth) isCloth[v] = true;
                }
            }
            // include the skin hidden under clothes (it is in the mesh data even if its triangles were dropped)
            var grid = new Dictionary<Vector3Int, List<int>>();
            Vector3Int C(Vector3 p) => new Vector3Int(Mathf.FloorToInt(p.x / 0.04f), Mathf.FloorToInt(p.y / 0.04f), Mathf.FloorToInt(p.z / 0.04f));
            int bodyN = T.bodyVerts > 0 ? T.bodyVerts : T.verts.Length;
            for (int i = 0; i < bodyN; i++)
            {
                var c = C(T.verts[i]);
                if (!grid.TryGetValue(c, out var l)) grid[c] = l = new List<int>();
                l.Add(i);
            }
            for (int i = 0; i < wp.Length; i++)
            {
                if (!isCloth[i]) continue;
                var c = C(T.verts[i]); float bd = 1e9f; int best = -1;
                for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++)
                    if (grid.TryGetValue(c + new Vector3Int(x, y, z), out var l))
                        foreach (var j in l) { float d = (T.verts[j] - T.verts[i]).sqrMagnitude; if (d < bd) { bd = d; best = j; } }
                if (best >= 0) wp[i] = T.verts[best];
            }
            woundPos[T] = wp;
            return wp;
        }

        /// <summary>
        /// Where a ray (bind space) first meets the skin: hits land on the physics colliders, which sit under the
        /// skin, so wounds are moved out to the real surface before they are cut.
        /// </summary>
        public Vector3 ToSurface(Vector3 p, Vector3 dirIn)
        {
            if (!skinVerts.TryGetValue(T, out var sv))
            {
                // every body vertex, including skin under clothes (its triangles are dropped, its vertices are not)
                int n = T.bodyVerts > 0 ? T.bodyVerts : T.verts.Length;
                sv = new int[n]; for (int i = 0; i < n; i++) sv[i] = i;
                skinVerts[T] = sv;
            }
            dirIn = dirIn.sqrMagnitude > 1e-8f ? dirIn.normalized : Vector3.forward;
            Vector3 o = p - dirIn * 0.2f;
            float bestT = 1e9f; Vector3 best = p;
            foreach (int i in sv)
            {
                Vector3 d = T.verts[i] - o;
                float t = Vector3.Dot(d, dirIn);
                if (t < 0 || t > 0.45f || t >= bestT) continue;
                if ((d - dirIn * t).sqrMagnitude < 0.012f * 0.012f) { bestT = t; best = T.verts[i]; }
            }
            return best;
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
            piece.wounds = wounds;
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
