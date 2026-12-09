using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace Gutroom
{
    /// <summary>What a bot looks like: which MakeHuman skin, hair, clothes etc.</summary>
    public class Look
    {
        public string skin, hair, brows, lashes, suit, shoes, eyes;
        public string Key => $"{skin}|{hair}|{brows}|{lashes}|{suit}|{shoes}";
    }

    /// <summary>
    /// One body type (male / female) made from the CC0 MakeHuman base mesh: skeleton from its joint helpers,
    /// skinned body + clothes templates, and the organs and bones warped from the reference anatomy to fit inside it.
    /// </summary>
    public class Rig
    {
        public bool male;
        public readonly Dictionary<string, Vector3> J = new Dictionary<string, Vector3>();
        public readonly Dictionary<string, Layer> layers = new Dictionary<string, Layer>();
        Layer body;
        Vector3 pelvis, abd, chest, neck;
        readonly Vector3[] shoulder = new Vector3[2], elbow = new Vector3[2], wrist = new Vector3[2], tip = new Vector3[2],
                           hip = new Vector3[2], knee = new Vector3[2], ankle = new Vector3[2], toe = new Vector3[2];
        public float top;
        public Vector3 eyeL, eyeR;

        public class Layer
        {
            public string name, kind, diffuse, normal;
            public bool alpha;
            public Vector3[] v;
            public Vector2[] uv;
            public int[] tris;
            public int[] hidden;
        }

        public class Template
        {
            public Vector3[] verts, norms;
            public Vector2[] uvs;
            public Vector4[] tangents;
            public BoneWeight[] weights;
            public int[] tris;
            public byte[] triSub, triBone;
            public Vector3[] triCent;
            public Matrix4x4[] bindposes;
            public int subCount, bodyVerts;
            public const int SubSkin = 0, SubInner = 1, SubFat = 2;   // skin, muscle layer, subcutaneous fat layer
            public readonly List<Layer> subLayer = new List<Layer>();
        }

        public class Piece { public string name, matKey; public PartId bone; public Mesh mesh; public Vector3 center; public float mass; public bool organ, vital; public Material mat => MatFor(matKey); }
        public readonly List<Piece> Pieces = new List<Piece>();
        readonly Dictionary<string, Template> templates = new Dictionary<string, Template>();

        // ---------------------------------------------------------------- loading
        public static Rig Load(string gender, bool forBake = false)
        {
            float t0 = Time.realtimeSinceStartup;
            var ta = Resources.Load<TextAsset>("GutroomMH/" + gender);
            var r = new Rig { male = gender == "male" };
            using (var br = new BinaryReader(new MemoryStream(ta.bytes)))
            {
                string S() { int n = br.ReadInt32(); return Encoding.UTF8.GetString(br.ReadBytes(n)); }
                if (Encoding.ASCII.GetString(br.ReadBytes(4)) != "GMH2") throw new Exception("bad GMH file");
                int nl = br.ReadInt32();
                for (int l = 0; l < nl; l++)
                {
                    var L = new Layer { name = S(), kind = S(), diffuse = S(), normal = S(), alpha = br.ReadInt32() != 0 };
                    int nv = br.ReadInt32();
                    L.v = new Vector3[nv]; L.uv = new Vector2[nv];
                    for (int i = 0; i < nv; i++)
                    {
                        L.v[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                        L.uv[i] = new Vector2(br.ReadSingle(), br.ReadSingle());
                    }
                    int nt = br.ReadInt32();
                    L.tris = new int[nt * 3];
                    for (int i = 0; i < nt * 3; i++) L.tris[i] = br.ReadInt32();
                    for (int i = 0; i < nt * 3; i += 3) { int tmp = L.tris[i + 1]; L.tris[i + 1] = L.tris[i + 2]; L.tris[i + 2] = tmp; }   // to Unity's clockwise winding
                    int nd = br.ReadInt32();
                    L.hidden = new int[nd];
                    for (int i = 0; i < nd; i++) L.hidden[i] = br.ReadInt32();
                    r.layers[L.name] = L;
                    if (L.kind == "body") r.body = L;
                }
                int nj = br.ReadInt32();
                for (int i = 0; i < nj; i++) { string n = S(); r.J[n] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle()); }
            }
            r.Setup();
            var baked = forBake ? null : Resources.Load<TextAsset>("GutroomMH/" + gender + "_pieces");
            if (baked) r.ReadPieces(baked.bytes);
            else
            {
                byte[] bp = null;
#if UNITY_EDITOR
                if (File.Exists("Tools/data/bp3d.bytes")) bp = File.ReadAllBytes("Tools/data/bp3d.bytes");
#endif
                if (bp != null) r.BuildFromBp3d(bp);
                else { r.BuildOrgans(); r.BuildSkeleton(); }
            }
            Debug.Log($"[Gutroom] {gender} rig ready in {Time.realtimeSinceStartup - t0:F2}s: {r.body.v.Length} body verts, {r.layers.Count} layers, {r.Pieces.Count} organs/bones");
            return r;
        }

        Vector3 Jt(string n, Vector3 fallback) => J.TryGetValue(n, out var v) ? v : fallback;

        void Setup()
        {
            top = 0;
            foreach (var p in body.v) top = Mathf.Max(top, p.y);
            pelvis = J["joint-pelvis"];
            Vector3 s4 = J["joint-spine-4"], s3 = J["joint-spine-3"], s2 = J["joint-spine-2"], s1 = J["joint-spine-1"];
            abd = Vector3.Lerp(s4, s3, 0.6f);
            chest = Vector3.Lerp(s2, s1, 0.7f);
            neck = J["joint-neck"];
            for (int i = 0; i < 2; i++)
            {
                string side = i == 0 ? "-l-" : "-r-";
                shoulder[i] = J["joint" + side + "shoulder"];
                elbow[i] = J["joint" + side + "elbow"];
                wrist[i] = J["joint" + side + "hand"];
                Vector3 fd = (wrist[i] - elbow[i]).normalized;
                tip[i] = Jt("joint" + side + "finger-3-4", wrist[i] + fd * 0.18f);
                hip[i] = J["joint" + side + "upper-leg"];
                knee[i] = J["joint" + side + "knee"];
                ankle[i] = J["joint" + side + "ankle"];
                toe[i] = Jt("joint" + side + "foot-2", ankle[i] + new Vector3(0, -0.06f, 0.15f));
            }
            eyeL = Jt("helper-l-eye", neck + new Vector3(-0.03f, 0.18f, 0.08f));
            eyeR = Jt("helper-r-eye", neck + new Vector3(0.03f, 0.18f, 0.08f));
            MeasureWarp();
            BuildSegs();
        }

        static int I(float s) => s < 0 ? 0 : 1;
        public Vector3 Shoulder(float s) => shoulder[I(s)];
        public Vector3 Elbow(float s) => elbow[I(s)];
        public Vector3 Wrist(float s) => wrist[I(s)];
        public Vector3 Fingertip(float s) => tip[I(s)];
        public Vector3 Hip(float s) => hip[I(s)];
        public Vector3 Knee(float s) => knee[I(s)];
        public Vector3 Ankle(float s) => ankle[I(s)];
        public Vector3 Toe(float s) => toe[I(s)];
        public Vector3 HeadTop => new Vector3(0, top, neck.z);

        public Vector3 Pivot(PartId id)
        {
            switch (id)
            {
                case PartId.Pelvis: return pelvis;
                case PartId.Abdomen: return abd;
                case PartId.Chest: return chest;
                case PartId.Head: return neck;
                case PartId.UpperArmL: return shoulder[0];
                case PartId.UpperArmR: return shoulder[1];
                case PartId.LowerArmL: return elbow[0];
                case PartId.LowerArmR: return elbow[1];
                case PartId.ThighL: return hip[0];
                case PartId.ThighR: return hip[1];
                case PartId.ShinL: return knee[0];
                default: return knee[1];
            }
        }

        // ---------------------------------------------------------------- reference -> real body warp
        float[] refY, rigY, refW, rigW, refZ, rigZ, refD, rigD;

        void MeasureWarp()
        {
            var L = Anatomy.RefLevels;
            int n = L.Length;
            refY = (float[])L.Clone();
            rigY = new float[n]; refW = new float[n]; rigW = new float[n]; refZ = new float[n]; rigZ = new float[n]; refD = new float[n]; rigD = new float[n];
            float sh = shoulder[1].y;
            for (int k = 0; k < n; k++)
            {
                float y = L[k];
                rigY[k] = y <= 0.95f ? pelvis.y
                        : y <= 1.05f ? abd.y
                        : y <= 1.17f ? Mathf.Lerp(abd.y, chest.y, 0.52f)
                        : y <= 1.28f ? chest.y
                        : y <= 1.38f ? Mathf.Lerp(chest.y, sh, 0.526f)
                        : y <= 1.47f ? sh
                        : y <= 1.55f ? neck.y
                        : y <= 1.70f ? Mathf.Lerp(neck.y, top, 0.564f)
                        : top;
                // reference: march the trunk SDF
                float zf = 0, zb = 0;
                while (zf < 0.3f && Anatomy.RefTrunk(new Vector3(0, y, zf)) < 0) zf += 0.002f;
                while (zb > -0.3f && Anatomy.RefTrunk(new Vector3(0, y, zb)) < 0) zb -= 0.002f;
                if (k == n - 1) { zf = 0.09f; zb = -0.1f; }
                refZ[k] = (zf + zb) / 2; refD[k] = Mathf.Max(0.02f, (zf - zb) / 2);
                float xw = 0;
                while (xw < 0.4f && Anatomy.RefTrunk(new Vector3(xw, y, refZ[k])) < 0) xw += 0.002f;
                refW[k] = Mathf.Max(0.02f, k == n - 1 ? 0.075f : xw);
                // real body: slice the mesh
                float yy = rigY[k];
                float fmax = -1, bmin = 1;
                var xs = new List<float>();
                foreach (var p in body.v)
                {
                    if (Mathf.Abs(p.y - yy) > 0.012f) continue;
                    if (Mathf.Abs(p.x) < 0.035f) { fmax = Mathf.Max(fmax, p.z); bmin = Mathf.Min(bmin, p.z); }
                    xs.Add(Mathf.Abs(p.x));
                }
                if (k == n - 1 || fmax < bmin) { fmax = refZ[k] + refD[k]; bmin = refZ[k] - refD[k]; }
                rigZ[k] = (fmax + bmin) / 2; rigD[k] = Mathf.Max(0.02f, (fmax - bmin) / 2);
                xs.Sort();
                float edge = xs.Count > 0 ? xs[0] : refW[k];
                for (int i = 1; i < xs.Count; i++) { if (xs[i] - xs[i - 1] > 0.02f) break; edge = xs[i]; }
                rigW[k] = k == n - 1 ? refW[k] * (rigD[k - 1] / refD[k - 1]) : Mathf.Max(0.02f, edge);
            }
        }

        void Level(float y, float[] ys, out int k, out float t)
        {
            int n = ys.Length;
            if (y <= ys[0]) { k = 0; t = 0; return; }
            if (y >= ys[n - 1]) { k = n - 2; t = 1; return; }
            k = 0;
            while (k < n - 2 && y > ys[k + 1]) k++;
            t = (y - ys[k]) / Mathf.Max(1e-5f, ys[k + 1] - ys[k]);
        }

        float Lp(float[] a, int k, float t) => Mathf.Lerp(a[k], a[k + 1], t);
        static float Cl(float r) => Mathf.Clamp(r, 0.75f, 1.35f);

        public Vector3 Warp(Vector3 p)
        {
            Level(p.y, refY, out int k, out float t);
            float y = p.y <= refY[0] ? rigY[0] + (p.y - refY[0]) : p.y >= refY[refY.Length - 1] ? rigY[rigY.Length - 1] + (p.y - refY[refY.Length - 1]) : Lp(rigY, k, t);
            float sx = Cl(Lp(rigW, k, t) / Lp(refW, k, t)), sd = Cl(Lp(rigD, k, t) / Lp(refD, k, t));
            return new Vector3(p.x * sx, y, Lp(rigZ, k, t) + (p.z - Lp(refZ, k, t)) * sd);
        }

        public Vector3 Unwarp(Vector3 q)
        {
            Level(q.y, rigY, out int k, out float t);
            float y = q.y <= rigY[0] ? refY[0] + (q.y - rigY[0]) : q.y >= rigY[rigY.Length - 1] ? refY[refY.Length - 1] + (q.y - rigY[rigY.Length - 1]) : Lp(refY, k, t);
            float sx = Cl(Lp(rigW, k, t) / Lp(refW, k, t)), sd = Cl(Lp(rigD, k, t) / Lp(refD, k, t));
            return new Vector3(q.x / sx, y, Lp(refZ, k, t) + (q.z - Lp(rigZ, k, t)) / sd);
        }

        // ---------------------------------------------------------------- bones for skin weights
        struct Seg { public int bone; public Vector3 a, b; public float r; }
        readonly List<Seg> segs = new List<Seg>();

        void BuildSegs()
        {
            void S(PartId b, Vector3 a, Vector3 c, float r) => segs.Add(new Seg { bone = (int)b, a = a, b = c, r = r });
            S(PartId.Pelvis, Warp(new Vector3(0, 0.86f, 0)), Warp(new Vector3(0, 1.0f, 0)), 0.13f);
            S(PartId.Abdomen, Warp(new Vector3(0, 1.06f, 0)), Warp(new Vector3(0, 1.24f, 0)), 0.12f);
            S(PartId.Chest, Warp(new Vector3(0, 1.29f, 0)), Warp(new Vector3(0, 1.46f, 0)), 0.15f);
            S(PartId.Chest, Warp(new Vector3(-0.12f, 1.47f, 0)), Warp(new Vector3(0.12f, 1.47f, 0)), 0.05f);
            S(PartId.Head, neck + new Vector3(0, 0.02f, 0), HeadTop - new Vector3(0, 0.08f, 0), 0.07f);
            for (int i = 0; i < 2; i++)
            {
                S(i == 0 ? PartId.UpperArmL : PartId.UpperArmR, shoulder[i], elbow[i], 0.045f);
                S(i == 0 ? PartId.LowerArmL : PartId.LowerArmR, elbow[i], tip[i], 0.032f);
                S(i == 0 ? PartId.ThighL : PartId.ThighR, hip[i], knee[i], 0.07f);
                S(i == 0 ? PartId.ShinL : PartId.ShinR, knee[i], ankle[i], 0.045f);
                S(i == 0 ? PartId.ShinL : PartId.ShinR, ankle[i], toe[i], 0.035f);
            }
        }

        static float SegDist(Vector3 p, Seg s)
        {
            Vector3 pa = p - s.a, ba = s.b - s.a;
            float h = Mathf.Clamp01(Vector3.Dot(pa, ba) / ba.sqrMagnitude);
            return (pa - ba * h).magnitude - s.r;
        }

        void BoneDists(Vector3 p, float[] d)
        {
            for (int i = 0; i < d.Length; i++) d[i] = 1e9f;
            foreach (var s in segs) d[s.bone] = Mathf.Min(d[s.bone], SegDist(p, s));
        }

        readonly float[] tmpD = new float[Anatomy.BoneCount];

        public int DominantBone(Vector3 p)
        {
            BoneDists(p, tmpD);
            int best = 0;
            for (int i = 1; i < Anatomy.BoneCount; i++) if (tmpD[i] < tmpD[best]) best = i;
            return best;
        }

        BoneWeight Weight(Vector3 p, string kind)
        {
            if (kind == "hair" || kind == "eyebrows" || kind == "eyelashes" || kind == "eyes" || kind == "teeth" || kind == "tongue")
                return new BoneWeight { boneIndex0 = (int)PartId.Head, weight0 = 1 };
            BoneDists(p, tmpD);
            int b1 = 0, b2 = -1;
            for (int k = 1; k < Anatomy.BoneCount; k++) if (tmpD[k] < tmpD[b1]) b1 = k;
            for (int k = 0; k < Anatomy.BoneCount; k++) if (k != b1 && (b2 < 0 || tmpD[k] < tmpD[b2])) b2 = k;
            float w2 = Anatomy.Adjacent(b1, b2) ? 0.5f * Mathf.Clamp01(1f - (tmpD[b2] - tmpD[b1]) / 0.05f) : 0f;
            return new BoneWeight { boneIndex0 = b1, weight0 = 1f - w2, boneIndex1 = w2 > 0 ? b2 : 0, weight1 = w2 };
        }

        // ---------------------------------------------------------------- skinned templates
        public Template GetTemplate(Look look)
        {
            if (templates.TryGetValue(look.Key, out var t)) return t;
            t = BuildTemplate(look);
            templates[look.Key] = t;
            return t;
        }

        static Vector3[] WeldedNormals(Vector3[] v, int[] tris)
        {
            var acc = new Dictionary<Vector3Int, Vector3>();
            Vector3Int K(Vector3 p) => new Vector3Int(Mathf.RoundToInt(p.x * 20000), Mathf.RoundToInt(p.y * 20000), Mathf.RoundToInt(p.z * 20000));
            for (int i = 0; i < tris.Length; i += 3)
            {
                Vector3 a = v[tris[i]], b = v[tris[i + 1]], c = v[tris[i + 2]];
                Vector3 n = Vector3.Cross(b - a, c - a);
                for (int j = 0; j < 3; j++)
                {
                    var k = K(v[tris[i + j]]);
                    acc[k] = acc.TryGetValue(k, out var o) ? o + n : n;
                }
            }
            var r = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++) r[i] = acc.TryGetValue(K(v[i]), out var n) && n.sqrMagnitude > 1e-20f ? n.normalized : Vector3.up;
            return r;
        }

        Template BuildTemplate(Look look)
        {
            var T = new Template();
            var parts = new List<Layer> { body };
            foreach (var n in new[] { look.suit, look.shoes, look.hair, look.brows, look.lashes, "low-poly", "teeth_base", "tongue01" })
                if (n != null && layers.TryGetValue(n, out var L)) parts.Add(L);

            var hidden = new HashSet<int>();
            foreach (var L in parts) foreach (var h in L.hidden) hidden.Add(h);

            var V = new List<Vector3>(); var N = new List<Vector3>(); var UV = new List<Vector2>(); var W = new List<BoneWeight>();
            var tris = new List<int>(); var sub = new List<byte>();
            int sIdx = 0;
            foreach (var L in parts)
            {
                bool isBody = L == body;
                int baseV = V.Count;
                var ln = WeldedNormals(L.v, L.tris);
                for (int i = 0; i < L.v.Length; i++) { V.Add(L.v[i]); N.Add(ln[i]); UV.Add(L.uv[i]); W.Add(Weight(L.v[i], L.kind)); }
                byte mySub = (byte)(isBody ? Template.SubSkin : sIdx);
                if (isBody)
                {
                    T.bodyVerts = L.v.Length;
                    T.subLayer.Add(L);          // 0: skin
                    T.subLayer.Add(null);       // 1: muscle (under the fat)
                    T.subLayer.Add(null);       // 2: subcutaneous fat
                    sIdx = 3;
                    for (int i = 0; i < L.tris.Length; i += 3)
                    {
                        int a = L.tris[i], b = L.tris[i + 1], c = L.tris[i + 2];
                        if (hidden.Contains(a) || hidden.Contains(b) || hidden.Contains(c)) continue;
                        tris.Add(baseV + a); tris.Add(baseV + b); tris.Add(baseV + c); sub.Add(Template.SubSkin);
                    }
                    // tissue shells under the skin: fat at 3 mm, muscle at 9 mm (skin + subcutaneous fat thickness)
                    void Shell(float depth, float uvScale, byte s2)
                    {
                        int sv = V.Count;
                        for (int i = 0; i < L.v.Length; i++) { V.Add(L.v[i] - ln[i] * depth); N.Add(ln[i]); UV.Add(L.uv[i] * uvScale); W.Add(W[baseV + i]); }
                        for (int i = 0; i < L.tris.Length; i += 3)
                        {
                            // none around the eyes and lips: it would peek through the lid / mouth gaps
                            Vector3 tc = (L.v[L.tris[i]] + L.v[L.tris[i + 1]] + L.v[L.tris[i + 2]]) / 3f;
                            if ((tc - eyeL).sqrMagnitude < 0.035f * 0.035f || (tc - eyeR).sqrMagnitude < 0.035f * 0.035f) continue;
                            if (tc.y > eyeL.y - 0.11f && tc.y < eyeL.y - 0.05f && tc.z > neck.z + 0.05f && Mathf.Abs(tc.x) < 0.035f) continue;
                            tris.Add(sv + L.tris[i]); tris.Add(sv + L.tris[i + 1]); tris.Add(sv + L.tris[i + 2]); sub.Add(s2);
                        }
                    }
                    Shell(0.009f, 14f, Template.SubInner);
                    Shell(0.003f, 30f, Template.SubFat);
                }
                else
                {
                    T.subLayer.Add(L);
                    mySub = (byte)sIdx++;
                    for (int i = 0; i < L.tris.Length; i += 3)
                    {
                        tris.Add(baseV + L.tris[i]); tris.Add(baseV + L.tris[i + 1]); tris.Add(baseV + L.tris[i + 2]); sub.Add(mySub);
                    }
                }
            }
            T.subCount = sIdx;
            T.verts = V.ToArray(); T.norms = N.ToArray(); T.uvs = UV.ToArray(); T.weights = W.ToArray();
            T.tris = tris.ToArray(); T.triSub = sub.ToArray();
            int nt = T.triSub.Length;
            T.triBone = new byte[nt]; T.triCent = new Vector3[nt];
            for (int t2 = 0; t2 < nt; t2++)
            {
                Vector3 c = (T.verts[T.tris[t2 * 3]] + T.verts[T.tris[t2 * 3 + 1]] + T.verts[T.tris[t2 * 3 + 2]]) / 3f;
                T.triCent[t2] = c;
                var w = T.weights[T.tris[t2 * 3]];
                T.triBone[t2] = (byte)w.boneIndex0;
            }
            T.bindposes = new Matrix4x4[Anatomy.BoneCount];
            for (int i = 0; i < Anatomy.BoneCount; i++) T.bindposes[i] = Matrix4x4.Translate(-Pivot((PartId)i));
            var tmp = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            tmp.vertices = T.verts; tmp.normals = T.norms; tmp.uv = T.uvs; tmp.triangles = T.tris;
            tmp.RecalculateTangents();
            T.tangents = tmp.tangents;
            for (int i = 0; i < T.tangents.Length; i++)
            {
                var t = T.tangents[i];
                if (float.IsNaN(t.x) || float.IsNaN(t.y) || float.IsNaN(t.z) || float.IsInfinity(t.x) || new Vector3(t.x, t.y, t.z).sqrMagnitude < 1e-8f)
                    T.tangents[i] = new Vector4(1, 0, 0, 1);
            }
            UnityEngine.Object.Destroy(tmp);
            return T;
        }

        // ---------------------------------------------------------------- organs (sculpted in reference space, warped into this body)
        static readonly Dictionary<string, Material> organMats = new Dictionary<string, Material>();

        /// <summary>Organ / bone materials, made on first use (pieces may be baked, so they only carry a key).</summary>
        public static Material MatFor(string key)
        {
            if (organMats.TryGetValue(key, out var m)) return m;
            float sm;
            switch (key)
            {
                case "bone": sm = 0.5f; break;
                case "lung": sm = 0.55f; break;
                case "pancreas": sm = 0.6f; break;
                case "brain": sm = 0.72f; break;
                default: sm = 0.86f; break;   // wet serosa / capsule
            }
            Tex.Organ(key, out var a, out var nrm);
            m = Mats.Textured(a, nrm, Color.white, sm, 1f, 0, 1f);
            organMats[key] = m;
            return m;
        }

        // ---------------------------------------------------------------- real anatomy (BodyParts3D, CC BY 4.0)
        /// <summary>
        /// Fit the BodyParts3D organ and bone meshes (exported by Tools/bp3d_export.py) into this body:
        /// trunk and head pieces are mapped into the reference anatomy space by landmarks and then warped like the
        /// rest of the anatomy; limb bones are mapped joint-to-joint onto this rig's arms and legs.
        /// </summary>
        void BuildFromBp3d(byte[] data)
        {
            var lm = new Dictionary<string, Vector3>();
            var bpLevels = new List<Vector4>();   // y, back z, front z, half width of the BP3D skin
            var raw = new List<(string name, string bone, string mat, bool organ, bool vital, float mass, Vector3[] v, int[] t)>();
            using (var r = new BinaryReader(new MemoryStream(data)))
            {
                string S() { int n = r.ReadInt32(); return Encoding.UTF8.GetString(r.ReadBytes(n)); }
                if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "BP3D") throw new Exception("bad bp3d data");
                int ver = r.ReadInt32();
                int nl = r.ReadInt32();
                for (int i = 0; i < nl; i++) { string n = S(); lm[n] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); }
                if (ver >= 2)
                {
                    int nlev = r.ReadInt32();
                    for (int i = 0; i < nlev; i++) bpLevels.Add(new Vector4(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()));
                }
                int np = r.ReadInt32();
                for (int k = 0; k < np; k++)
                {
                    string name = S(), bone = S(), mat = S();
                    bool organ = r.ReadByte() != 0, vital = r.ReadByte() != 0; float mass = r.ReadSingle();
                    int nv = r.ReadInt32(); var v = new Vector3[nv];
                    for (int i = 0; i < nv; i++) v[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    int nt = r.ReadInt32(); var t = new int[nt];
                    for (int i = 0; i < nt; i++) t[i] = r.ReadInt32();
                    raw.Add((name, bone, mat, organ, vital, mass, v, t));
                }
            }

            // ---- BP3D -> reference space
            float bpHipY = (lm["left hip"].y + lm["right hip"].y) / 2, bpShY = (lm["left shoulder"].y + lm["right shoulder"].y) / 2;
            float bpHipW = (lm["right hip"].x - lm["left hip"].x) / 2, bpShW = (lm["right shoulder"].x - lm["left shoulder"].x) / 2;
            float refHipY = Anatomy.Hip(1).y, refShY = Anatomy.Shoulder(1).y;
            float refHipW = Anatomy.Hip(1).x, refShW = Anatomy.Shoulder(1).x;
            float spineZ = 0; int ns = 0;
            foreach (var kv in lm) if (kv.Key.StartsWith("spine")) { spineZ += kv.Value.z; ns++; }
            spineZ /= Mathf.Max(1, ns);
            // trunk: match the BP3D skin cross-section to this body's skin cross-section at every height
            float rigHipY = (Hip(-1).y + Hip(1).y) / 2, rigShY = (Shoulder(-1).y + Shoulder(1).y) / 2;
            float sy = (rigShY - rigHipY) / (bpShY - bpHipY);
            float Ymap(float y) => rigHipY + (y - bpHipY) * sy;
            bool Section(float y, out float back, out float front, out float halfW)
            {
                back = 1e9f; front = -1e9f; halfW = 0;
                foreach (var v in body.v) if (Mathf.Abs(v.y - y) < 0.016f && Mathf.Abs(v.x) < 0.04f) { back = Mathf.Min(back, v.z); front = Mathf.Max(front, v.z); }
                if (front - back < 0.09f) return false;
                float zc = (back + front) / 2, rmin = 1e9f, lmax = -1e9f;
                foreach (var v in body.v)
                    if (Mathf.Abs(v.y - y) < 0.016f && Mathf.Abs(v.z - zc) < 0.04f)
                    { if (v.x > 0.02f) rmin = Mathf.Min(rmin, v.x); else if (v.x < -0.02f) lmax = Mathf.Max(lmax, v.x); }
                if (rmin > 1e8f || lmax < -1e8f) return false;
                halfW = (rmin - lmax) / 2;
                return halfW > 0.07f && halfW < 0.24f;
            }
            int NL = bpLevels.Count;
            var lvY = new float[NL]; var lvSx = new float[NL]; var lvZa = new float[NL]; var lvZb = new float[NL];
            float shoulderRatio = Shoulder(1).x / lm["right shoulder"].x;
            for (int i = 0; i < NL; i++)
            {
                var L = bpLevels[i];
                lvY[i] = L.x;
                if (Section(Ymap(L.x), out float mb, out float mf, out float mw))
                {
                    lvZa[i] = (mf - mb) / Mathf.Max(0.02f, L.z - L.y);
                    lvZb[i] = mb - L.y * lvZa[i];
                    // widths around the armpits merge with the arms in one model or the other: use the shoulder ratio there
                    lvSx[i] = L.x > bpShY - 0.1f ? Mathf.Lerp(mw / Mathf.Max(0.02f, L.w), shoulderRatio, Mathf.InverseLerp(bpShY - 0.1f, bpShY - 0.04f, L.x))
                                                 : mw / Mathf.Max(0.02f, L.w);
                    if (L.x > bpShY + 0.02f) lvSx[i] = i > 0 ? lvSx[i - 1] : shoulderRatio;
                }
                else { lvZa[i] = i > 0 ? lvZa[i - 1] : 1; lvZb[i] = i > 0 ? lvZb[i - 1] : 0; lvSx[i] = i > 0 ? lvSx[i - 1] : 1; }
                lvSx[i] = Mathf.Clamp(lvSx[i], 0.7f, 1.4f); lvZa[i] = Mathf.Clamp(lvZa[i], 0.7f, 1.4f);
            }
            // levels below the first valid one copy it
            { int first = -1; for (int i = 0; i < NL; i++) if (Section(Ymap(lvY[i]), out _, out _, out _)) { first = i; break; }
              for (int i = 0; i < first; i++) { lvSx[i] = lvSx[first]; lvZa[i] = lvZa[first]; lvZb[i] = lvZb[first]; } }
            // smooth the per-level fit a little so the ribcage doesn't ripple
            for (int pass = 0; pass < 2; pass++)
                for (int i = 1; i < NL - 1; i++)
                {
                    lvSx[i] = (lvSx[i - 1] + 2 * lvSx[i] + lvSx[i + 1]) / 4;
                    lvZa[i] = (lvZa[i - 1] + 2 * lvZa[i] + lvZa[i + 1]) / 4;
                    lvZb[i] = (lvZb[i - 1] + 2 * lvZb[i] + lvZb[i + 1]) / 4;
                }
            Vector3 Trunk(Vector3 p)
            {
                if (NL == 0) return Warp(p);
                int k = 0; float t = 0;
                if (p.y <= lvY[0]) k = 0;
                else if (p.y >= lvY[NL - 1]) { k = NL - 2; t = 1; }
                else { while (k < NL - 2 && lvY[k + 1] < p.y) k++; t = (p.y - lvY[k]) / Mathf.Max(1e-5f, lvY[k + 1] - lvY[k]); }
                k = Mathf.Clamp(k, 0, Mathf.Max(0, NL - 2));
                int k1 = Mathf.Min(k + 1, NL - 1);
                float sx = Mathf.Lerp(lvSx[k], lvSx[k1], t), za = Mathf.Lerp(lvZa[k], lvZa[k1], t), zb = Mathf.Lerp(lvZb[k], lvZb[k1], t);
                return new Vector3(p.x * sx, Ymap(p.y), p.z * za + zb);
            }
            Debug.Log($"[Gutroom] trunk fit: {NL} skin levels, y scale {sy:F3}, x scale {lvSx[NL / 2]:F3}, z scale {lvZa[NL / 2]:F3}");
            // head: fit the skull inside this head's skin (measured from the body mesh), scalp and face tissue as margin
            Vector3 bpTop = lm["head top"];
            Vector3 smn = Vector3.one * 1e9f, smx = -smn;
            foreach (var pc in raw) if (pc.name == "skull") foreach (var v in pc.v) { if (v.y > bpTop.y - 0.11f) { smn = Vector3.Min(smn, v); smx = Vector3.Max(smx, v); } }
            float eyeY = (eyeL.y + eyeR.y) / 2;
            float hw = 0, hBack = 1e9f, hFront = -1e9f;
            foreach (var v in body.v)
            {
                if (v.y < eyeY - 0.01f || v.y > top) continue;
                if (v.y > eyeY + 0.03f && v.y < top - 0.03f) hw = Mathf.Max(hw, Mathf.Abs(v.x - neck.x));   // above the ears
                hBack = Mathf.Min(hBack, v.z);
                if (v.y > eyeY + 0.015f && v.y < eyeY + 0.06f) hFront = Mathf.Max(hFront, v.z);   // forehead, above the brow
            }
            float hk = Mathf.Min((hw - 0.008f) / ((smx.x - smn.x) / 2), (hFront - hBack - 0.016f) / (smx.z - smn.z));
            hk = Mathf.Min(hk, (top - 0.008f - (eyeY - 0.03f)) / (bpTop.y - (smn.y + 0.035f)));
            float headZ = (hBack + 0.007f) - smn.z * hk;
            Vector3 HeadReal(Vector3 p) => new Vector3(neck.x + p.x * hk, top - 0.008f + (p.y - bpTop.y) * hk, headZ + p.z * hk);
            Debug.Log($"[Gutroom] skull fit k={hk:F3} head half-width {hw:F3} depth {hFront - hBack:F3}");

            // limb bones: similarity transform from a BP3D joint segment onto the rig's segment
            // second axis (u0 in BP3D, u1 on the rig) fixes the roll around the bone, e.g. which way the palm faces;
            // bones are stretched to the new length but only thickened a little
            Func<Vector3, Vector3> Seg(Vector3 a0, Vector3 b0, Vector3 a1, Vector3 b1, Vector3 u0, Vector3 u1)
            {
                var f0 = Quaternion.LookRotation(b0 - a0, u0);
                var f1 = Quaternion.LookRotation(b1 - a1, u1);
                var inv0 = Quaternion.Inverse(f0);
                float k = (b1 - a1).magnitude / Mathf.Max(1e-4f, (b0 - a0).magnitude);
                float kt = Mathf.Clamp(Mathf.Sqrt(k), 0.85f, 1.08f);
                return p =>
                {
                    var l = inv0 * (p - a0);   // local: z along the bone
                    return a1 + f1 * new Vector3(l.x * kt, l.y * kt, l.z * k);
                };
            }

            // skin lookup for the containment pass: body verts + normals hashed on a 3 cm grid
            var bn = WeldedNormals(body.v, body.tris);
            var grid = new Dictionary<Vector3Int, List<int>>();
            Vector3Int Cell(Vector3 p) => new Vector3Int(Mathf.FloorToInt(p.x / 0.03f), Mathf.FloorToInt(p.y / 0.03f), Mathf.FloorToInt(p.z / 0.03f));
            for (int i = 0; i < body.v.Length; i++)
            {
                var c = Cell(body.v[i]);
                if (!grid.TryGetValue(c, out var l)) grid[c] = l = new List<int>();
                l.Add(i);
            }
            int Nearest(Vector3 p)
            {
                var c = Cell(p); int best = -1; float bd = 1e9f;
                for (int r = 1; r <= 3 && best < 0; r++)
                    for (int x = -r; x <= r; x++) for (int y = -r; y <= r; y++) for (int z = -r; z <= r; z++)
                        if (grid.TryGetValue(c + new Vector3Int(x, y, z), out var l))
                            foreach (var i in l) { float d = (body.v[i] - p).sqrMagnitude; if (d < bd) { bd = d; best = i; } }
                return best;
            }
            int pushed = 0, total = 0;
            { Vector3 bc = Vector3.zero; foreach (var v in body.v) bc += v; bc /= body.v.Length; float sgn = 0; for (int i = 0; i < body.v.Length; i++) sgn += Vector3.Dot(bn[i], body.v[i] - bc); Debug.Log($"[Gutroom] skin normal orientation {(sgn > 0 ? "outward" : "INWARD")}"); }

            foreach (var pc in raw)
            {
                PartId bone = (PartId)Enum.Parse(typeof(PartId), pc.bone);
                Func<Vector3, Vector3> map = null;
                bool left = pc.name.StartsWith("left "), limb = bone >= PartId.UpperArmL;
                float s = left ? -1 : 1; string sd = left ? "left " : "right ";
                if (!limb) map = bone == PartId.Head && pc.name != "neck spine" ? (Func<Vector3, Vector3>)HeadReal : Trunk;
                // hand "width" axis, index knuckle -> little-finger knuckle. BP3D stands palms forward, thumbs out,
                // so it points towards the body's midline.
                string jl = left ? "joint-l-" : "joint-r-";
                Vector3 bpWidth = new Vector3(-s, 0, 0);
                Vector3 rigWidth = J.TryGetValue(jl + "finger-2-1", out var k2) && J.TryGetValue(jl + "finger-5-1", out var k5) ? k5 - k2 : bpWidth;
                Vector3 fwd = Vector3.forward;
                if (!limb) { }
                else if (pc.name.EndsWith("humerus")) map = Seg(lm[sd + "shoulder"], lm[sd + "elbow"], Shoulder(s), Elbow(s), fwd, fwd);
                else if (pc.name.EndsWith("forearm bones")) map = Seg(lm[sd + "elbow"], lm[sd + "wrist"], Elbow(s), Wrist(s), bpWidth, rigWidth);
                else if (pc.name.EndsWith("hand bones")) map = Seg(lm[sd + "wrist"], lm[sd + "fingertip"], Wrist(s), Fingertip(s), bpWidth, rigWidth);
                else if (pc.name.EndsWith("femur") || pc.name.EndsWith("kneecap")) map = Seg(lm[sd + "hip"], lm[sd + "knee"], Hip(s), Knee(s), fwd, fwd);
                else if (pc.name.EndsWith("shin bones")) map = Seg(lm[sd + "knee"], lm[sd + "ankle"], Knee(s), Ankle(s), fwd, fwd);
                else map = Seg(lm[sd + "ankle"], lm[sd + "toe"], Ankle(s), Toe(s), Vector3.up, Vector3.up);

                var w = new Vector3[pc.v.Length];
                Vector3 c = Vector3.zero;
                // organs sit under the muscle layer, bones a little less deep
                float margin = pc.organ ? 0.016f : limb ? 0.005f : 0.008f;
                int pp = 0; float maxPush = 0;
                for (int i = 0; i < w.Length; i++)
                {
                    w[i] = map(pc.v[i]);
                    int q = Nearest(w[i]);
                    if (q >= 0)
                    {
                        float o = Vector3.Dot(w[i] - body.v[q], bn[q]) + margin;
                        if (o > 0) { w[i] -= bn[q] * o; pushed++; pp++; maxPush = Mathf.Max(maxPush, o); }
                    }
                    total++;
                    c += w[i];
                }
                c /= Mathf.Max(1, w.Length);
                if (pp > w.Length / 20) Debug.Log($"[Gutroom]   {pc.name}: {100f * pp / w.Length:F0}% pushed, max {maxPush * 100:F1} cm");
                if (pc.name == "heart" || pc.name == "liver" || pc.name == "upper spine" || pc.name == "small intestine")
                {
                    Vector3 rc = Vector3.zero; foreach (var v in pc.v) rc += v; rc /= pc.v.Length;
                    Vector3 mc = Trunk(rc);
                    Section(mc.y, out float sb, out float sf, out float sw);
                    Debug.Log($"[Gutroom]   {pc.name}: bp {rc} -> {mc}; skin there back {sb:F3} front {sf:F3} halfw {sw:F3}");
                }
                var uv = new Vector2[w.Length];
                for (int i = 0; i < w.Length; i++)
                {
                    var d = w[i] - c;
                    uv[i] = new Vector2(d.x + d.z, d.y + d.z * 0.5f) * 25f;
                    w[i] = d;
                }
                var tris = (int[])pc.t.Clone();
                var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, name = pc.name };
                mesh.vertices = w; mesh.uv = uv; mesh.triangles = tris;
                mesh.RecalculateNormals();
                // make sure faces point outwards (closed meshes: normals should point away from the centre on average)
                var nrm = mesh.normals; float dot = 0;
                for (int i = 0; i < w.Length; i++) dot += Vector3.Dot(nrm[i], w[i]);
                if (dot < 0)
                {
                    for (int i = 0; i < tris.Length; i += 3) { int x = tris[i + 1]; tris[i + 1] = tris[i + 2]; tris[i + 2] = x; }
                    mesh.triangles = tris; mesh.RecalculateNormals();
                }
                mesh.RecalculateTangents(); mesh.RecalculateBounds();
                Pieces.Add(new Piece { name = pc.name, bone = bone, mesh = mesh, center = c, matKey = pc.mat, mass = pc.mass, organ = pc.organ, vital = pc.vital });
            }

            Debug.Log($"[Gutroom] anatomy fit: pushed {pushed} of {total} vertices back under the skin");
            // BodyParts3D has no spleen: keep the sculpted one
            AddRef("spleen", PartId.Abdomen, p => Sdf.Ellipsoid(p, new Vector3(-0.1f, 1.215f, -0.035f), new Vector3(0.022f, 0.045f, 0.032f)),
                new Vector3(-0.1f, 1.215f, -0.035f), new Vector3(0.04f, 0.06f, 0.05f), 0.004f, "spleen", 0.15f, true);
        }

        // ---------------------------------------------------------------- baking
        public byte[] WritePieces()
        {
            var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms))
            {
                void S(string x) { var b = Encoding.UTF8.GetBytes(x); w.Write(b.Length); w.Write(b); }
                void V3(Vector3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
                w.Write(Pieces.Count);
                foreach (var p in Pieces)
                {
                    S(p.name); S(p.matKey); w.Write((int)p.bone); V3(p.center); w.Write(p.mass); w.Write(p.organ); w.Write(p.vital);
                    var v = p.mesh.vertices; var n = p.mesh.normals; var uv = p.mesh.uv; var t = p.mesh.triangles;
                    w.Write(v.Length);
                    for (int i = 0; i < v.Length; i++) { V3(v[i]); V3(n[i]); w.Write(uv[i].x); w.Write(uv[i].y); }
                    w.Write(t.Length);
                    foreach (var x in t) w.Write(x);
                }
            }
            return ms.ToArray();
        }

        void ReadPieces(byte[] data)
        {
            using (var r = new BinaryReader(new MemoryStream(data)))
            {
                string S() { int n = r.ReadInt32(); return Encoding.UTF8.GetString(r.ReadBytes(n)); }
                Vector3 V3() => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                int count = r.ReadInt32();
                for (int k = 0; k < count; k++)
                {
                    var p = new Piece { name = S(), matKey = S(), bone = (PartId)r.ReadInt32(), center = V3(), mass = r.ReadSingle(), organ = r.ReadBoolean(), vital = r.ReadBoolean() };
                    int nv = r.ReadInt32();
                    var v = new Vector3[nv]; var n = new Vector3[nv]; var uv = new Vector2[nv];
                    for (int i = 0; i < nv; i++) { v[i] = V3(); n[i] = V3(); uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle()); }
                    int nt = r.ReadInt32();
                    var t = new int[nt];
                    for (int i = 0; i < nt; i++) t[i] = r.ReadInt32();
                    var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, name = p.name };
                    m.vertices = v; m.normals = n; m.uv = uv; m.triangles = t;
                    m.RecalculateTangents(); m.RecalculateBounds();
                    p.mesh = m;
                    Pieces.Add(p);
                }
            }
        }

        /// <summary>Add a piece defined in reference space (torso / head): sampled through the warp.</summary>
        void AddRef(string name, PartId bone, Func<Vector3, float> f, Vector3 c, Vector3 ext, float h, string m, float mass, bool organ, bool vital = false)
        {
            Vector3 mn = Vector3.one * 1e9f, mx = -mn;
            for (int i = 0; i < 8; i++)
            {
                var corner = Warp(c + Vector3.Scale(ext, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                mn = Vector3.Min(mn, corner); mx = Vector3.Max(mx, corner);
            }
            Vector3 wc = Warp(c);
            var mesh = Sdf.Mesh(p => f(Unwarp(p)), mn, mx, h, wc, 25f);
            if (mesh.vertexCount == 0) return;
            Pieces.Add(new Piece { name = name, bone = bone, mesh = mesh, center = wc, matKey = m, mass = mass, organ = organ, vital = vital });
        }

        /// <summary>Add a piece defined directly in this body's space (limb bones).</summary>
        void AddReal(string name, PartId bone, Func<Vector3, float> f, Vector3 c, Vector3 ext, float h, string m, float mass)
        {
            var mesh = Sdf.Mesh(f, c - ext, c + ext, h, c, 25f);
            if (mesh.vertexCount == 0) return;
            Pieces.Add(new Piece { name = name, bone = bone, mesh = mesh, center = c, matKey = m, mass = mass, organ = false });
        }

        static float Wrinkle(Vector3 p, float freq, float amp) =>
            amp * Mathf.Abs(Mathf.Sin(p.x * freq + Mathf.Sin(p.z * freq * 0.7f) * 2f) * Mathf.Sin(p.y * freq * 0.9f + p.z * freq * 0.5f));

        void BuildOrgans()
        {
            var heartM = "heart";
            var lungM = "lung";
            var liverM = "liver";
            var stomachM = "stomach";
            var spleenM = "spleen";
            var kidneyM = "kidney";
            var pancM = "pancreas";
            var gutM = "gut";
            var bladderM = "bladder";
            var brainM = "brain";
            var tracheaM = "trachea";

            Vector3 hc = new Vector3(-0.022f, 1.35f, 0.035f);   // heart sits on the character's left
            AddRef("heart", PartId.Chest, p =>
            {
                Vector3 q = Quaternion.Euler(0, 0, 25f) * (p - hc);
                float d = Sdf.Ellipsoid(q, Vector3.zero, new Vector3(0.042f, 0.058f, 0.04f));
                d = Sdf.SMin(d, Sdf.Sphere(q, new Vector3(0.015f, 0.03f, 0f), 0.035f), 0.02f);
                d = Sdf.SMin(d, Sdf.Capsule(p, hc + new Vector3(0.01f, 0.04f, -0.01f), new Vector3(0.0f, 1.45f, 0.0f), 0.011f), 0.01f);
                d = Mathf.Min(d, Sdf.Capsule(p, new Vector3(0.0f, 1.45f, 0.0f), new Vector3(0.03f, 1.43f, -0.04f), 0.01f));
                return d;
            }, hc, new Vector3(0.08f, 0.1f, 0.07f), 0.004f, heartM, 0.3f, true, true);

            for (int i = 0; i < 2; i++)
            {
                float s = i == 0 ? -1 : 1;
                Vector3 lc = new Vector3(0.072f * s, 1.375f, -0.005f);
                AddRef(i == 0 ? "left lung" : "right lung", PartId.Chest, p =>
                {
                    float d = Sdf.Ellipsoid(p, lc, new Vector3(0.055f, 0.1f, 0.068f));
                    d = Sdf.SMax(d, -Sdf.Ellipsoid(p, hc, new Vector3(0.05f, 0.065f, 0.05f)), 0.01f);
                    return d + Wrinkle(p, 220f, 0.0015f);
                }, lc, new Vector3(0.07f, 0.12f, 0.085f), 0.005f, lungM, 0.5f, true);
            }
            AddRef("windpipe", PartId.Chest, p => Sdf.Capsule(p, new Vector3(0, 1.42f, 0.02f), new Vector3(0, 1.56f, 0.03f), 0.011f) + 0.0015f * Mathf.Abs(Mathf.Sin(p.y * 500f)),
                new Vector3(0, 1.49f, 0.025f), new Vector3(0.02f, 0.085f, 0.02f), 0.003f, tracheaM, 0.05f, true);

            Vector3 lv = new Vector3(0.045f, 1.215f, 0.03f);
            AddRef("liver", PartId.Abdomen, p =>
            {
                float d = Sdf.Ellipsoid(p, lv, new Vector3(0.095f, 0.05f, 0.065f));
                d = Sdf.SMax(d, (p.y - lv.y) - 0.25f * (lv.x + 0.06f - p.x) * 0.3f - 0.02f, 0.01f);
                return d;
            }, lv, new Vector3(0.11f, 0.06f, 0.08f), 0.005f, liverM, 1.4f, true);
            Vector3 st = new Vector3(-0.055f, 1.2f, 0.04f);
            AddRef("stomach", PartId.Abdomen, p =>
                Sdf.SMin(Sdf.Ellipsoid(p, st, new Vector3(0.05f, 0.042f, 0.036f)), Sdf.Ellipsoid(p, st + new Vector3(0.045f, -0.03f, 0.01f), new Vector3(0.035f, 0.022f, 0.024f)), 0.02f) + Wrinkle(p, 260f, 0.001f),
                st, new Vector3(0.09f, 0.07f, 0.06f), 0.0045f, stomachM, 0.4f, true);
            AddRef("spleen", PartId.Abdomen, p => Sdf.Ellipsoid(p, new Vector3(-0.1f, 1.215f, -0.035f), new Vector3(0.022f, 0.045f, 0.032f)),
                new Vector3(-0.1f, 1.215f, -0.035f), new Vector3(0.03f, 0.055f, 0.04f), 0.004f, spleenM, 0.15f, true);
            for (int i = 0; i < 2; i++)
            {
                float s = i == 0 ? -1 : 1;
                Vector3 kc = new Vector3(0.058f * s, 1.13f, -0.058f);
                AddRef(i == 0 ? "left kidney" : "right kidney", PartId.Abdomen, p =>
                    Sdf.SMax(Sdf.Ellipsoid(p, kc, new Vector3(0.024f, 0.043f, 0.02f)), -Sdf.Sphere(p, kc + new Vector3(-0.028f * s, 0, 0), 0.014f), 0.006f),
                    kc, new Vector3(0.03f, 0.05f, 0.028f), 0.003f, kidneyM, 0.15f, true);
            }
            AddRef("pancreas", PartId.Abdomen, p => Sdf.Capsule(p, new Vector3(-0.07f, 1.155f, 0.0f), new Vector3(0.035f, 1.165f, 0.005f), 0.013f) + Wrinkle(p, 400f, 0.002f),
                new Vector3(-0.018f, 1.16f, 0.003f), new Vector3(0.07f, 0.025f, 0.025f), 0.0035f, pancM, 0.1f, true);
            Vector3 ic = new Vector3(0, 1.085f, 0.035f);
            AddRef("intestines", PartId.Abdomen, p =>
            {
                float d = Sdf.Ellipsoid(p, ic, new Vector3(0.095f, 0.062f, 0.058f));
                return d + 0.006f * (Mathf.Sin(p.x * 160f) * Mathf.Sin(p.y * 150f + p.z * 90f) * Mathf.Sin(p.z * 140f + p.x * 40f) + 1f) * 0.5f;
            }, ic, new Vector3(0.11f, 0.075f, 0.07f), 0.0045f, gutM, 0.8f, true);
            AddRef("bladder", PartId.Pelvis, p => Sdf.Ellipsoid(p, new Vector3(0, 0.935f, 0.045f), new Vector3(0.032f, 0.028f, 0.03f)),
                new Vector3(0, 0.935f, 0.045f), new Vector3(0.04f, 0.035f, 0.04f), 0.0035f, bladderM, 0.1f, true);

            Vector3 bc = new Vector3(0, 1.735f, -0.014f);
            AddRef("brain", PartId.Head, p =>
            {
                float d = Sdf.Ellipsoid(p, bc, new Vector3(0.053f, 0.05f, 0.066f));
                d += 0.0035f * Mathf.Abs(Mathf.Sin(p.x * 130f + Mathf.Sin(p.z * 95f) * 2.5f) * Mathf.Sin(p.y * 120f + p.z * 70f));
                d = Mathf.Max(d, 0.0025f - Mathf.Abs(p.x));
                d = Sdf.SMin(d, Sdf.Ellipsoid(p, bc + new Vector3(0, -0.04f, -0.05f), new Vector3(0.04f, 0.022f, 0.03f)), 0.01f);
                return d;
            }, bc, new Vector3(0.075f, 0.075f, 0.09f), 0.0035f, brainM, 1.3f, true, true);
        }

        // ---------------------------------------------------------------- skeleton
        void BuildSkeleton()
        {
            var boneM = "bone";
            const float h = 0.0032f;

            AddRef("skull", PartId.Head, p =>
            {
                float e = Sdf.Ellipsoid(p, new Vector3(0, 1.722f, -0.012f), new Vector3(0.06f, 0.08f, 0.076f));
                float shell = Mathf.Abs(e) - 0.004f;
                shell = Sdf.SMin(shell, Sdf.Ellipsoid(p, new Vector3(0, 1.652f, 0.012f), new Vector3(0.04f, 0.024f, 0.038f)), 0.01f);
                shell = Mathf.Max(shell, -Sdf.Sphere(p, new Vector3(-0.03f, 1.71f, 0.065f), 0.017f));
                return Mathf.Max(shell, -Sdf.Sphere(p, new Vector3(0.03f, 1.71f, 0.065f), 0.017f));
            }, new Vector3(0, 1.7f, 0), new Vector3(0.085f, 0.12f, 0.1f), 0.0035f, boneM, 0.6f, false);

            void Spine(string name, PartId bone, float y0, float y1, float size)
            {
                AddRef(name, bone, p =>
                {
                    float d = 1f;
                    for (float y = y0; y < y1; y += size * 1.9f)
                    {
                        d = Mathf.Min(d, Sdf.Ellipsoid(p, new Vector3(0, y, -0.064f), new Vector3(size * 1.3f, size * 0.7f, size)));
                        d = Mathf.Min(d, Sdf.Capsule(p, new Vector3(0, y, -0.064f), new Vector3(0, y - size * 0.6f, -0.064f - size * 1.5f), size * 0.35f));
                    }
                    return d;
                }, new Vector3(0, (y0 + y1) / 2, -0.075f), new Vector3(0.04f, (y1 - y0) / 2 + 0.03f, 0.05f), h, boneM, 0.2f, false);
            }
            Spine("lumbar spine", PartId.Abdomen, 1.06f, 1.27f, 0.018f);
            Spine("thoracic spine", PartId.Chest, 1.29f, 1.5f, 0.014f);
            Spine("neck bones", PartId.Head, 1.53f, 1.62f, 0.011f);

            for (int i = 0; i < 2; i++)
            {
                float s = i == 0 ? -1 : 1;
                AddRef(i == 0 ? "left ribs" : "right ribs", PartId.Chest, p =>
                {
                    if (p.x * s < -0.01f) return 1f;
                    float d = 1f;
                    for (int r = 0; r < 10; r++)
                    {
                        float y = 1.46f - r * 0.022f;
                        float w = 0.1f + 0.028f * Mathf.Sin(Mathf.PI * (r + 1) / 11f) - Mathf.Max(0, r - 6) * 0.008f;
                        Vector3 a = new Vector3(0.018f * s, y, -0.064f), b = new Vector3((w + 0.008f) * s, y - 0.015f, -0.04f),
                                c = new Vector3(w * s, y - 0.035f, 0.03f), e = new Vector3(0.025f * s, y - 0.06f - r * 0.004f, 0.082f);
                        float rr = 0.0052f;
                        d = Mathf.Min(d, Sdf.Capsule(p, a, b, rr));
                        d = Mathf.Min(d, Sdf.Capsule(p, b, c, rr));
                        if (r < 7) d = Mathf.Min(d, Sdf.Capsule(p, c, e, rr * 0.8f));
                    }
                    if (s < 0) d = Mathf.Min(d, Sdf.Ellipsoid(p, new Vector3(0, 1.38f, 0.086f), new Vector3(0.015f, 0.08f, 0.007f)));
                    d = Mathf.Min(d, Sdf.Capsule(p, new Vector3(0.02f * s, 1.468f, 0.055f), new Vector3(0.16f * s, 1.476f, -0.005f), 0.0072f));
                    d = Mathf.Min(d, Sdf.Ellipsoid(p, new Vector3(0.095f * s, 1.39f, -0.078f), new Vector3(0.045f, 0.06f, 0.008f)));
                    return d;
                }, new Vector3(0.085f * s, 1.36f, 0.0f), new Vector3(0.095f, 0.15f, 0.11f), h, boneM, 0.5f, false);
            }

            AddRef("pelvis bone", PartId.Pelvis, p =>
            {
                float d = Sdf.Ellipsoid(p, new Vector3(0, 0.96f, -0.062f), new Vector3(0.03f, 0.048f, 0.02f));
                for (int i = 0; i < 2; i++)
                {
                    float s = i == 0 ? -1 : 1;
                    d = Mathf.Min(d, Sdf.Ellipsoid(p, new Vector3(0.08f * s, 1.0f, -0.025f), new Vector3(0.048f, 0.052f, 0.02f)));
                    d = Mathf.Min(d, Sdf.Capsule(p, new Vector3(0.068f * s, 0.95f, -0.01f), new Vector3(0.02f * s, 0.89f, 0.05f), 0.01f));
                    d = Mathf.Min(d, Sdf.Sphere(p, Anatomy.Hip(s), 0.024f));
                }
                return d;
            }, new Vector3(0, 0.96f, -0.01f), new Vector3(0.14f, 0.09f, 0.09f), h, boneM, 0.8f, false);

            for (int i = 0; i < 2; i++)
            {
                float s = i == 0 ? -1 : 1;
                string side = i == 0 ? "left " : "right ";
                Vector3 S = Shoulder(s), E = Elbow(s), W = Wrist(s), fd = (W - E).normalized, T = Fingertip(s);
                Vector3 side3 = Vector3.Cross(fd, Vector3.up).normalized;
                AddReal(side + "humerus", i == 0 ? PartId.UpperArmL : PartId.UpperArmR, p =>
                    Mathf.Min(Sdf.Capsule(p, S, E, 0.011f), Mathf.Min(Sdf.Sphere(p, S, 0.02f), Sdf.Ellipsoid(p, E, new Vector3(0.02f, 0.012f, 0.014f)))),
                    (S + E) / 2, Abs(E - S) / 2 + Vector3.one * 0.03f, h, boneM, 0.3f);
                AddReal(side + "forearm and hand bones", i == 0 ? PartId.LowerArmL : PartId.LowerArmR, p =>
                {
                    float d = Mathf.Min(Sdf.Capsule(p, E + side3 * 0.008f, W + side3 * 0.01f, 0.0072f), Sdf.Capsule(p, E - side3 * 0.008f, W - side3 * 0.012f, 0.0072f));
                    for (int f = 0; f < 4; f++)
                    {
                        Vector3 o = side3 * (-0.02f + f * 0.013f);
                        d = Mathf.Min(d, Sdf.Capsule(p, W + fd * 0.02f + o, Vector3.Lerp(W, T, 1f - Mathf.Abs(f - 1.5f) * 0.08f) + o, 0.0045f));
                    }
                    return d;
                }, (E + T) / 2, Abs(T - E) / 2 + Vector3.one * 0.035f, h, boneM, 0.25f);
                Vector3 H = Hip(s), K = Knee(s), A = Ankle(s), Tt = Toe(s);
                AddReal(side + "femur", i == 0 ? PartId.ThighL : PartId.ThighR, p =>
                    Mathf.Min(Sdf.Capsule(p, H, K, 0.013f), Mathf.Min(Sdf.Sphere(p, H, 0.021f), Sdf.Ellipsoid(p, K + new Vector3(0, 0.012f, -0.004f), new Vector3(0.028f, 0.016f, 0.021f)))),
                    (H + K) / 2, Abs(K - H) / 2 + Vector3.one * 0.035f, h, boneM, 0.6f);
                AddReal(side + "tibia and foot bones", i == 0 ? PartId.ShinL : PartId.ShinR, p =>
                {
                    float d = Sdf.Capsule(p, K + new Vector3(0, -0.015f, 0.002f), A + new Vector3(0, 0.01f, 0.004f), 0.0115f);
                    d = Mathf.Min(d, Sdf.Ellipsoid(p, K + new Vector3(0, -0.012f, 0), new Vector3(0.027f, 0.012f, 0.021f)));
                    d = Mathf.Min(d, Sdf.Capsule(p, K + new Vector3(0.02f * s, -0.035f, -0.01f), A + new Vector3(0.02f * s, 0.015f, -0.008f), 0.0052f));
                    d = Mathf.Min(d, Sdf.Ellipsoid(p, K + new Vector3(0, 0.01f, 0.044f), new Vector3(0.017f, 0.021f, 0.008f)));
                    for (int f = 0; f < 4; f++)
                        d = Mathf.Min(d, Sdf.Capsule(p, A + new Vector3((-0.015f + f * 0.01f) * s, -0.03f, 0.0f), Tt + new Vector3((-0.02f + f * 0.012f) * s, 0.0f, -0.01f - Mathf.Abs(f - 1.5f) * 0.01f), 0.0048f));
                    d = Mathf.Min(d, Sdf.Ellipsoid(p, A + new Vector3(0, -0.03f, -0.03f), new Vector3(0.017f, 0.02f, 0.028f)));
                    return d;
                }, (K + Tt) / 2, Abs(Tt - K) / 2 + Vector3.one * 0.04f, h, boneM, 0.4f);
            }
        }

        static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
    }
}
