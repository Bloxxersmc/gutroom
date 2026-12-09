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
            public int subCount;
            public const int SubSkin = 0, SubInner = 1;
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
            else { r.BuildOrgans(); r.BuildSkeleton(); }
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
                    T.subLayer.Add(L);          // 0: skin
                    T.subLayer.Add(null);       // 1: inner flesh
                    sIdx = 2;
                    for (int i = 0; i < L.tris.Length; i += 3)
                    {
                        int a = L.tris[i], b = L.tris[i + 1], c = L.tris[i + 2];
                        if (hidden.Contains(a) || hidden.Contains(b) || hidden.Contains(c)) continue;
                        tris.Add(baseV + a); tris.Add(baseV + b); tris.Add(baseV + c); sub.Add(Template.SubSkin);
                    }
                    // inner flesh shell: offset inward, flipped
                    int innerV = V.Count;
                    for (int i = 0; i < L.v.Length; i++) { V.Add(L.v[i] - ln[i] * 0.004f); N.Add(-ln[i]); UV.Add(L.uv[i] * 6f); W.Add(W[baseV + i]); }
                    for (int i = 0; i < L.tris.Length; i += 3)
                    {
                        // no flesh shell around the eyes and lips: it would peek through the lid / mouth gaps
                        Vector3 tc = (L.v[L.tris[i]] + L.v[L.tris[i + 1]] + L.v[L.tris[i + 2]]) / 3f;
                        if ((tc - eyeL).sqrMagnitude < 0.035f * 0.035f || (tc - eyeR).sqrMagnitude < 0.035f * 0.035f) continue;
                        if (tc.y > eyeL.y - 0.11f && tc.y < eyeL.y - 0.05f && tc.z > neck.z + 0.05f && Mathf.Abs(tc.x) < 0.035f) continue;
                        tris.Add(innerV + L.tris[i]); tris.Add(innerV + L.tris[i + 2]); tris.Add(innerV + L.tris[i + 1]); sub.Add(Template.SubInner);
                    }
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
            if (key == "bone")
            {
                Tex.Grunge(out var ga, out var gn);
                m = Mats.Textured(ga, gn, new Color(0.95f, 0.9f, 0.78f), 0.45f, 0.6f, 0, 4f);
            }
            else
            {
                Color c; float sm;
                switch (key)
                {
                    case "heart": c = new Color(1.3f, 0.35f, 0.35f); sm = 0.85f; break;
                    case "lung": c = new Color(1.9f, 1.15f, 1.15f); sm = 0.45f; break;
                    case "liver": c = new Color(0.75f, 0.22f, 0.18f); sm = 0.9f; break;
                    case "stomach": c = new Color(2.0f, 1.3f, 1.2f); sm = 0.8f; break;
                    case "spleen": c = new Color(0.9f, 0.25f, 0.45f); sm = 0.85f; break;
                    case "kidney": c = new Color(1.1f, 0.35f, 0.3f); sm = 0.85f; break;
                    case "pancreas": c = new Color(2.0f, 1.6f, 1.1f); sm = 0.7f; break;
                    case "gut": c = new Color(2.0f, 1.35f, 1.25f); sm = 0.88f; break;
                    case "bladder": c = new Color(2.0f, 1.7f, 1.3f); sm = 0.8f; break;
                    case "brain": c = new Color(2.1f, 1.6f, 1.55f); sm = 0.7f; break;
                    default: c = new Color(2.0f, 1.5f, 1.45f); sm = 0.6f; break;
                }
                Tex.Flesh(out var a, out var nrm);
                m = Mats.Textured(a, nrm, c, sm, 1f, 0, 3f);
            }
            organMats[key] = m;
            return m;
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
