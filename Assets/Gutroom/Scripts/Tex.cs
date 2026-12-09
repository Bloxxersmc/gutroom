using System.Collections.Generic;
using UnityEngine;

namespace Gutroom
{
    /// <summary>Procedural textures (albedo + normal) so the project needs no imported art.</summary>
    public static class Tex
    {
        static float Fbm(float x, float y, int oct)
        {
            float s = 0, a = 0.5f, f = 1, norm = 0;
            for (int i = 0; i < oct; i++)
            {
                s += a * Mathf.PerlinNoise(x * f + i * 19.19f, y * f + i * 7.73f);
                norm += a; f *= 2.03f; a *= 0.5f;
            }
            return s / norm;
        }

        /// <summary>Tileable fbm over the unit square.</summary>
        public static float T(float u, float v, float scale, int oct, float seed)
        {
            float x = u * scale + seed, y = v * scale + seed * 1.7f, p = scale;
            float a = Fbm(x, y, oct), b = Fbm(x - p, y, oct), c = Fbm(x, y - p, oct), d = Fbm(x - p, y - p, oct);
            return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
        }

        /// <summary>GLSL-style smoothstep: 0 below e0, 1 above e1 (Mathf.SmoothStep is an interpolation, not this).</summary>
        public static float SS(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }

        public static float Hash(int x, int y, int s)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + s * 1442695041;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xffffff) / 16777215f;
            }
        }

        public delegate void Pixel(float u, float v, out Color c, out float h);

        public static Texture2D Make(int n, Pixel f, out Texture2D normal, float bump, string name, bool clamp = false)
        {
            var cols = new Color[n * n];
            var hs = new float[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int i = x + y * n;
                    f((x + 0.5f) / n, (y + 0.5f) / n, out cols[i], out hs[i]);
                }
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true, false)
            {
                name = name, wrapMode = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear, anisoLevel = 8
            };
            tex.SetPixels(cols);
            tex.Apply(true, false);
            normal = null;
            if (bump > 0)
            {
                var nc = new Color[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float l = hs[(x - 1 + n) % n + y * n], r = hs[(x + 1) % n + y * n];
                        float d = hs[x + ((y - 1 + n) % n) * n], u = hs[x + ((y + 1) % n) * n];
                        var nv = new Vector3((l - r) * bump, (d - u) * bump, 1f).normalized;
                        nc[x + y * n] = new Color(nv.x * 0.5f + 0.5f, nv.y * 0.5f + 0.5f, nv.z * 0.5f + 0.5f, 1f);
                    }
                normal = new Texture2D(n, n, TextureFormat.RGBA32, true, true)
                {
                    name = name + "_n", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8
                };
                normal.SetPixels(nc);
                normal.Apply(true, false);
            }
            return tex;
        }

        static Texture2D wallA, wallN, plankA, plankN, tileA, tileN, ceilA, ceilN, fabA, fabN, skinA, skinN, fleshA, fleshN, grungeA, grungeN, dot;
        static Texture2D[] splats;
        static Texture2D fatA, fatN;

        public static void Wallpaper(out Texture2D a, out Texture2D n)
        {
            if (!wallA) wallA = Make(256, (float u, float v, out Color c, out float h) =>
            {
                float stripe = Mathf.Sin(u * Mathf.PI * 2 * 6) * 0.5f + 0.5f;
                float pattern = Mathf.Abs(Mathf.Sin(u * Mathf.PI * 2 * 12 + Mathf.Sin(v * Mathf.PI * 2 * 8) * 1.5f));
                float stain = T(u, v, 3, 4, 11f), grime = T(u, v, 12, 3, 5f);
                Color b = Color.Lerp(new Color(0.50f, 0.47f, 0.33f), new Color(0.40f, 0.39f, 0.29f), stripe * 0.6f);
                if (pattern > 0.85f) b *= 0.85f;
                b = Color.Lerp(b, new Color(0.30f, 0.24f, 0.14f), SS(0.45f, 0.75f, stain) * 0.55f);
                float water = SS(0.35f, 0f, v) * (0.5f + 0.5f * grime);
                b = Color.Lerp(b, new Color(0.20f, 0.16f, 0.10f), water * 0.6f);
                c = b * (0.85f + 0.25f * grime); c.a = 1;
                h = grime * 0.6f + (pattern > 0.85f ? 0.1f : 0f);
            }, out wallN, 2.5f, "wallpaper");
            a = wallA; n = wallN;
        }

        public static void Planks(out Texture2D a, out Texture2D n)
        {
            if (!plankA) plankA = Make(512, (float u, float v, out Color c, out float h) =>
            {
                const int rows = 8;
                float rv = v * rows; int row = Mathf.FloorToInt(rv); float fv = rv - row;
                float uu = u * 2f + Hash(row, 0, 3); int seg = Mathf.FloorToInt(uu); float fu = uu - seg;
                float tone = Hash(row, seg & 1, 9);
                float rings = Mathf.Sin((v * rows * 5f + T(u, v, 5, 4, tone * 13f) * 6f) * Mathf.PI * 2f) * 0.5f + 0.5f;
                Color wood = Color.Lerp(new Color(0.34f, 0.21f, 0.11f), new Color(0.22f, 0.12f, 0.06f), tone);
                wood = Color.Lerp(wood, wood * 0.7f, rings * 0.5f);
                float dirt = T(u, v, 8, 4, 1f);
                wood *= 0.7f + 0.45f * dirt;
                float e = Mathf.Min(Mathf.Min(fv, 1 - fv) / rows, Mathf.Min(fu, 1 - fu) / 2f);
                float gap = SS(0.0012f, 0.0035f, e);
                c = Color.Lerp(new Color(0.03f, 0.02f, 0.01f), wood, gap); c.a = 1;
                h = gap * 0.8f + rings * 0.08f;
            }, out plankN, 6f, "planks");
            a = plankA; n = plankN;
        }

        public static void Tiles(out Texture2D a, out Texture2D n)
        {
            if (!tileA) tileA = Make(256, (float u, float v, out Color c, out float h) =>
            {
                const int nT = 4;
                float tu = u * nT, tv = v * nT; float fu = tu - Mathf.Floor(tu), fv = tv - Mathf.Floor(tv);
                float e = Mathf.Min(Mathf.Min(fu, 1 - fu), Mathf.Min(fv, 1 - fv)) / nT;
                float grout = SS(0.003f, 0.007f, e);
                float tone = Hash(Mathf.FloorToInt(tu), Mathf.FloorToInt(tv), 4);
                float dirt = T(u, v, 6, 4, 3f);
                Color tile = Color.Lerp(new Color(0.78f, 0.78f, 0.72f), new Color(0.66f, 0.70f, 0.64f), tone) * (0.75f + 0.35f * dirt);
                Color g = new Color(0.22f, 0.20f, 0.17f) * (0.5f + 0.7f * dirt);
                c = Color.Lerp(g, tile, grout); c.a = 1;
                h = grout * 0.7f;
            }, out tileN, 4f, "tiles");
            a = tileA; n = tileN;
        }

        public static void Plaster(out Texture2D a, out Texture2D n)
        {
            if (!ceilA) ceilA = Make(256, (float u, float v, out Color c, out float h) =>
            {
                float s = T(u, v, 4, 5, 2f), f = T(u, v, 24, 3, 9f);
                c = Color.Lerp(new Color(0.58f, 0.57f, 0.53f), new Color(0.36f, 0.33f, 0.27f), SS(0.5f, 0.8f, s) * 0.7f) * (0.9f + 0.15f * f);
                c.a = 1; h = f;
            }, out ceilN, 2f, "plaster");
            a = ceilA; n = ceilN;
        }

        public static void Fabric(out Texture2D a, out Texture2D n)
        {
            if (!fabA) fabA = Make(256, (float u, float v, out Color c, out float h) =>
            {
                float w = (Mathf.Sin(u * Mathf.PI * 2 * 96) * Mathf.Sin(v * Mathf.PI * 2 * 96)) * 0.5f + 0.5f;
                float dirt = T(u, v, 5, 4, 7f);
                float k = (0.8f + 0.12f * w) * (0.7f + 0.4f * dirt);
                c = new Color(k, k, k, 1); h = w * 0.5f;
            }, out fabN, 3f, "fabric");
            a = fabA; n = fabN;
        }

        public static void Grunge(out Texture2D a, out Texture2D n)
        {
            if (!grungeA) grungeA = Make(256, (float u, float v, out Color c, out float h) =>
            {
                float s = T(u, v, 6, 5, 4f), sc = T(u, v, 30, 2, 1f);
                float k = 0.65f + 0.4f * s - (sc > 0.7f ? 0.15f : 0f);
                c = new Color(k, k, k, 1); h = s * 0.5f + sc * 0.3f;
            }, out grungeN, 2f, "grunge");
            a = grungeA; n = grungeN;
        }

        public static void Skin(out Texture2D a, out Texture2D n)
        {
            if (!skinA) skinA = Make(128, (float u, float v, out Color c, out float h) =>
            {
                float b = T(u, v, 4, 4, 3f), p = T(u, v, 40, 2, 8f);
                float k = 0.88f + 0.14f * b;
                c = new Color(k, k * 0.97f, k * 0.95f, 1); h = p;
            }, out skinN, 1.2f, "skin");
            a = skinA; n = skinN;
        }

        public static void Flesh(out Texture2D a, out Texture2D n)
        {
            if (!fleshA) fleshA = Make(128, (float u, float v, out Color c, out float h) =>
            {
                float t = T(u, v, 6, 5, 2f);
                float ridge = 1f - Mathf.Abs(2f * t - 1f);
                ridge = Mathf.Pow(ridge, 6f);
                float spots = T(u, v, 14, 3, 5f);
                Color b = Color.Lerp(new Color(0.42f, 0.04f, 0.04f), new Color(0.80f, 0.42f, 0.40f), ridge * 0.8f);
                b = Color.Lerp(b, new Color(0.18f, 0.01f, 0.01f), SS(0.6f, 0.8f, spots) * 0.6f);
                c = b; c.a = 1; h = ridge * 0.7f + spots * 0.4f;
            }, out fleshN, 3f, "flesh");
            a = fleshA; n = fleshN;
        }

        static Texture2D muscleA, muscleN;
        /// <summary>Striated skeletal muscle: parallel fibre bundles, white fascia streaks, a few fat specks.</summary>
        /// <summary>
        /// Skeletal muscle in long section: parallel fascicles (~1 mm) wrapped in pale perimysium, fibre striations
        /// inside each, colour varying fascicle to fascicle (myoglobin / blood content), a translucent whitish
        /// epimysium sheet over parts, a few branching vessels and specks of intermuscular fat.
        /// </summary>
        public static void Muscle(out Texture2D a, out Texture2D n)
        {
            if (!muscleA) muscleA = Make(512, (float u, float v, out Color c, out float h) =>
            {
                float warp = T(u, v, 2, 3, 7f) * 1.6f + T(u, v, 6, 2, 8f) * 0.25f;
                float x = u * 26f + warp + T(u, v, 12, 2, 31f) * 0.8f;   // fascicle coordinate across the grain
                int fid = Mathf.FloorToInt(x);
                float fx = x - fid;
                float peri = 1f - SS(0.0f, 0.12f, Mathf.Min(fx, 1f - fx));
                float fib = 0.5f + 0.5f * Mathf.Sin(fx * Mathf.PI * 2f * 7f + T(u, v, 30, 1, 9f) * 2f);
                float tone = Hash(fid & 1023, 7, 51);
                Color m = Color.Lerp(new Color(0.36f, 0.035f, 0.035f), new Color(0.60f, 0.09f, 0.075f), tone * 0.7f + fib * 0.3f);
                m *= 0.85f + 0.2f * T(u, v, 40, 2, 13f);
                m = Color.Lerp(m, new Color(0.72f, 0.38f, 0.36f), peri * 0.3f);
                float epi = SS(0.58f, 0.75f, T(u, v, 3, 4, 9f));
                m = Color.Lerp(m, new Color(0.86f, 0.80f, 0.78f), epi * 0.45f);
                float vessel = TreeAt(Tree(907, 3, 0.004f), u, v);
                m = Color.Lerp(m, new Color(0.22f, 0.02f, 0.04f), vessel * 0.8f);
                float fat = SS(0.74f, 0.8f, T(u, v, 12, 2, 11f));
                m = Color.Lerp(m, new Color(0.92f, 0.78f, 0.42f), fat * 0.85f);
                c = m; c.a = 1;
                h = (1f - peri) * 0.6f + fib * 0.15f + epi * 0.1f + fat * 0.25f;
            }, out muscleN, 4f, "muscle");
            a = muscleA; n = muscleN;
        }

        /// <summary>
        /// Subcutaneous fat: yellow lobules a few mm across (Voronoi cells), bulging (height = distance from the cell
        /// wall), separated by thin pinkish connective-tissue septa that carry fine capillaries; individual lobules vary
        /// in tone, and some are blood-stained.
        /// </summary>
        public static void Fat(out Texture2D a, out Texture2D n)
        {
            if (!fatA)
            {
                const int G = 18;                       // lobules per tile side
                var pts = new Vector2[G * G];
                for (int y = 0; y < G; y++) for (int x = 0; x < G; x++)
                    pts[y * G + x] = new Vector2((x + 0.15f + 0.7f * Hash(x, y, 31)) / G, (y + 0.15f + 0.7f * Hash(x, y, 37)) / G);
                fatA = Make(512, (float u, float v, out Color c, out float h) =>
                {
                    // two nearest cell centres, wrapping so the tile repeats
                    int cx = Mathf.FloorToInt(u * G), cy = Mathf.FloorToInt(v * G);
                    float d1 = 9, d2 = 9; int id = 0;
                    for (int oy = -1; oy <= 1; oy++) for (int ox = -1; ox <= 1; ox++)
                    {
                        int gx = cx + ox, gy = cy + oy;
                        int wx = (gx % G + G) % G, wy = (gy % G + G) % G;
                        Vector2 pt = pts[wy * G + wx] + new Vector2(gx - wx, gy - wy) / G;
                        float d = Vector2.Distance(new Vector2(u, v), pt);
                        if (d < d1) { d2 = d1; d1 = d; id = wy * G + wx; } else if (d < d2) d2 = d;
                    }
                    float wall = (d2 - d1) * G;            // 0 on the septum, ~0.5 at the lobule's middle
                    float septum = 1f - SS(0.02f, 0.07f, wall);
                    float tone = Hash(id, 3, 41), stain = SS(0.9f, 0.98f, Hash(id, 5, 43));
                    float grain = T(u, v, 60, 2, 3f);
                    Color lob = Color.Lerp(new Color(0.95f, 0.84f, 0.50f), new Color(0.99f, 0.92f, 0.68f), tone);
                    lob *= 0.9f + 0.12f * grain;
                    lob = Color.Lerp(lob, new Color(0.78f, 0.34f, 0.22f), stain * 0.55f);
                    float cap = SS(0.55f, 0.62f, T(u, v, 14, 3, 47f)) * septum;
                    Color sep = Color.Lerp(new Color(0.92f, 0.78f, 0.70f), new Color(0.55f, 0.06f, 0.05f), cap);
                    c = Color.Lerp(lob, sep, septum); c.a = 1;
                    h = Mathf.Sqrt(Mathf.Clamp01(wall * 2f)) * 0.8f + grain * 0.1f;
                }, out fatN, 5f, "fat");
            }
            a = fatA; n = fatN;
        }

        /// <summary>Tileable Voronoi over the unit square: distances to the nearest two of G*G jittered points.</summary>
        public static void Voronoi(float u, float v, int G, int seed, out float f1, out float f2, out int id)
        {
            int cx = Mathf.FloorToInt(u * G), cy = Mathf.FloorToInt(v * G);
            f1 = 9; f2 = 9; id = 0;
            for (int oy = -1; oy <= 1; oy++) for (int ox = -1; ox <= 1; ox++)
            {
                int gx = cx + ox, gy = cy + oy, wx = (gx % G + G) % G, wy = (gy % G + G) % G;
                float px = (gx + 0.1f + 0.8f * Hash(wx, wy, seed)) / G, py = (gy + 0.1f + 0.8f * Hash(wx, wy, seed + 1)) / G;
                float d = Mathf.Sqrt((u - px) * (u - px) + (v - py) * (v - py)) * G;
                if (d < f1) { f2 = f1; f1 = d; id = wy * G + wx; } else if (d < f2) f2 = d;
            }
        }

        /// <summary>Thin branching lines (vessels): where a warped fbm crosses 0.5. w = line half-width in noise units.</summary>
        static readonly Dictionary<int, float[]> trees = new Dictionary<int, float[]>();
        const int TreeN = 512;

        /// <summary>
        /// A tileable mask of branching blood vessels: trunks enter, wander with small turns, fork (Murray's law:
        /// children ~0.79 of the parent's width) and taper until capillary-thin. Value = vessel coverage 0..1.
        /// </summary>
        static float[] Tree(int seed, int trunks, float w0)
        {
            int key = seed * 1000 + trunks * 10 + (int)(w0 * 1000);
            if (trees.TryGetValue(key, out var m)) return m;
            m = new float[TreeN * TreeN];
            var rnd = new System.Random(seed);
            var stack = new Stack<(Vector2 p, float ang, float w, int life)>();
            for (int i = 0; i < trunks; i++) stack.Push((new Vector2((float)rnd.NextDouble(), (float)rnd.NextDouble()), (float)(rnd.NextDouble() * Mathf.PI * 2), w0, 400));
            int guard = 0;
            while (stack.Count > 0 && guard++ < 4000)
            {
                var (p, ang, w, life) = stack.Pop();
                for (int step = 0; step < life && w > 0.0012f; step++)
                {
                    float r = w * TreeN;   // radius in pixels
                    int cx = Mathf.FloorToInt(p.x * TreeN), cy = Mathf.FloorToInt(p.y * TreeN), R = Mathf.CeilToInt(r + 1);
                    for (int y = -R; y <= R; y++) for (int x = -R; x <= R; x++)
                    {
                        float d = Mathf.Sqrt(x * x + y * y);
                        float cov = Mathf.Clamp01(r + 0.5f - d);
                        if (cov <= 0) continue;
                        int ix = ((cx + x) % TreeN + TreeN) % TreeN, iy = ((cy + y) % TreeN + TreeN) % TreeN;
                        int k = ix + iy * TreeN;
                        if (cov > m[k]) m[k] = cov;
                    }
                    ang += ((float)rnd.NextDouble() - 0.5f) * 0.35f;
                    p += new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * Mathf.Max(0.6f, r * 0.6f) / TreeN;
                    w *= 0.9985f;
                    if (rnd.NextDouble() < 0.012 + 0.002 / (w * 100))
                    {
                        float split = 0.35f + (float)rnd.NextDouble() * 0.5f;
                        stack.Push((p, ang + (rnd.NextDouble() < 0.5 ? split : -split), w * 0.72f, (int)(life * 0.7f)));
                        w *= 0.85f;
                    }
                }
            }
            trees[key] = m;
            return m;
        }

        static float TreeAt(float[] m, float u, float v)
        {
            int x = ((int)(u * TreeN) % TreeN + TreeN) % TreeN, y = ((int)(v * TreeN) % TreeN + TreeN) % TreeN;
            return m[x + y * TreeN];
        }

        static readonly Dictionary<string, Texture2D[]> organTex = new Dictionary<string, Texture2D[]>();

        /// <summary>
        /// Surface of each organ as it looks in surgery / dissection photos (texture tile = 4 cm on the piece):
        /// heart: dark red-brown myocardium seen through the glossy epicardium, yellow epicardial fat along the
        ///        grooves, branching coronary vessels; lung: pink-grey, polygonal secondary lobules outlined by
        ///        septa with black carbon specks; liver: deep red-brown with a fine lobular grain under a glossy
        ///        capsule; kidney: smooth dark red-brown capsule with a faint mottle; spleen: purple-red;
        ///        stomach / gut: pinkish-tan serosa crossed by branching vessels with fat tags; pancreas: lobulated
        ///        tan; brain: grey-pink with surface vessels; bladder: pale tan-pink with vessels; bone: ivory with
        ///        periosteum, small nutrient vessels and blood staining.
        /// </summary>
        public static void Organ(string key, out Texture2D a, out Texture2D n)
        {
            if (organTex.TryGetValue(key, out var tt)) { a = tt[0]; n = tt[1]; return; }
            float seed = key.GetHashCode() % 97;
            Pixel f;
            float bump = 3f;
            switch (key)
            {
                case "heart":
                    f = (float u, float v, out Color c, out float h) =>
                    {
                        float m = T(u, v, 6, 4, seed);
                        Color myo = Color.Lerp(new Color(0.32f, 0.05f, 0.05f), new Color(0.52f, 0.12f, 0.10f), m);
                        float fat = SS(0.55f, 0.68f, T(u, v, 2, 3, seed + 3));
                        Voronoi(u, v, 24, 7, out float f1, out float f2, out _);
                        Color fatC = Color.Lerp(new Color(0.95f, 0.80f, 0.42f), new Color(0.85f, 0.62f, 0.3f), Mathf.Clamp01(f1));
                        Color col = Color.Lerp(myo, fatC, fat);
                        float art = TreeAt(Tree(175, 4, 0.0096f), u, v), vein = TreeAt(Tree(216, 6, 0.0064f), u, v);
                        col = Color.Lerp(col, new Color(0.55f, 0.10f, 0.12f), art * 0.55f);
                        col = Color.Lerp(col, new Color(0.22f, 0.05f, 0.12f), vein * 0.4f);
                        c = col; c.a = 1; h = fat * (0.4f + 0.3f * (f2 - f1)) + art * 0.5f + vein * 0.3f + m * 0.15f;
                    };
                    break;
                case "lung":
                    f = (float u, float v, out Color c, out float h) =>
                    {
                        Voronoi(u + T(u, v, 4, 2, seed) * 0.04f, v, 4, 11, out float f1, out float f2, out int id);
                        float sept = 1f - SS(0.0f, 0.025f, f2 - f1);
                        float alv = T(u, v, 70, 2, seed + 1);
                        Color col = Color.Lerp(new Color(0.78f, 0.48f, 0.48f), new Color(0.90f, 0.62f, 0.60f), alv);
                        col *= 0.94f + 0.1f * Hash(id, 1, 13);
                        col = Color.Lerp(col, new Color(0.62f, 0.50f, 0.53f), sept * 0.45f);
                        col *= 0.9f + 0.2f * T(u, v, 120, 1, seed + 5);   // alveolar stipple
                        float carbon = SS(0.72f, 0.76f, T(u, v, 60, 1, seed + 2)) * (0.3f + sept) + SS(0.8f, 0.83f, Hash((int)(u * 300), (int)(v * 300), 7) * 0.9f + T(u, v, 20, 1, seed + 8) * 0.1f) * 0.5f;
                        col = Color.Lerp(col, new Color(0.08f, 0.07f, 0.08f), Mathf.Clamp01(carbon));
                        float blood = SS(0.6f, 0.8f, T(u, v, 3, 3, seed + 4));
                        col = Color.Lerp(col, new Color(0.45f, 0.10f, 0.12f), blood * 0.45f);
                        c = col; c.a = 1; h = alv * 0.3f - sept * 0.4f;
                    };
                    break;
                case "liver":
                    f = (float u, float v, out Color c, out float h) =>
                    {
                        Voronoi(u, v, 30, 17, out float f1, out float f2, out int id);
                        float lob = SS(0.0f, 0.12f, f2 - f1);
                        float centre = 1f - SS(0.0f, 0.25f, f1);
                        float m = T(u, v, 5, 4, seed);
                        Color col = Color.Lerp(new Color(0.30f, 0.07f, 0.05f), new Color(0.46f, 0.13f, 0.08f), m);
                        col = Color.Lerp(col, col * 0.7f, centre * 0.6f);
                        col = Color.Lerp(col * 1.15f, col, lob);
                        c = col; c.a = 1; h = m * 0.2f + lob * 0.1f;
                    };
                    bump = 1.5f;
                    break;
                case "kidney":
                case "spleen":
                    bool spl = key == "spleen";
                    f = (float u, float v, out Color c, out float h) =>
                    {
                        float m = T(u, v, 8, 4, seed), fine = T(u, v, 50, 2, seed + 1);
                        Color lo = spl ? new Color(0.28f, 0.06f, 0.12f) : new Color(0.32f, 0.08f, 0.06f);
                        Color hi = spl ? new Color(0.45f, 0.12f, 0.22f) : new Color(0.50f, 0.16f, 0.12f);
                        Color col = Color.Lerp(lo, hi, m * 0.8f + fine * 0.2f);
                        float vs = TreeAt(Tree(161, 4, 0.0048f), u, v);
                        col = Color.Lerp(col, new Color(0.5f, 0.12f, 0.14f), vs * 0.5f);
                        c = col; c.a = 1; h = m * 0.2f + vs * 0.2f;
                    };
                    bump = 1.5f;
                    break;
                case "pancreas":
                    f = (float u, float v, out Color c, out float h) =>
                    {
                        Voronoi(u, v, 14, 23, out float f1, out float f2, out int id);
                        float edge = 1f - SS(0.0f, 0.1f, f2 - f1);
                        Color col = Color.Lerp(new Color(0.86f, 0.66f, 0.50f), new Color(0.92f, 0.74f, 0.58f), Hash(id, 2, 5));
                        col = Color.Lerp(col, new Color(0.70f, 0.38f, 0.32f), edge * 0.6f);
                        c = col; c.a = 1; h = (1 - edge) * Mathf.Sqrt(Mathf.Clamp01(f2 - f1)) * 0.8f;
                    };
                    bump = 4f;
                    break;
                case "brain":
                    f = (float u, float v, out Color c, out float h) =>
                    {
                        float m = T(u, v, 10, 4, seed);
                        Color col = Color.Lerp(new Color(0.78f, 0.62f, 0.60f), new Color(0.88f, 0.74f, 0.70f), m);
                        float vs = TreeAt(Tree(160, 6, 0.0080f), u, v), vs2 = TreeAt(Tree(232, 13, 0.0048f), u, v);
                        col = Color.Lerp(col, new Color(0.45f, 0.06f, 0.08f), vs * 0.85f);
                        col = Color.Lerp(col, new Color(0.60f, 0.15f, 0.18f), vs2 * 0.5f);
                        c = col; c.a = 1; h = m * 0.3f + vs * 0.4f;
                    };
                    break;
                case "bone":
                    f = (float u, float v, out Color c, out float h) =>
                    {
                        float m = T(u, v, 8, 4, seed), fine = T(u, v, 60, 2, seed + 1);
                        Color col = Color.Lerp(new Color(0.80f, 0.72f, 0.58f), new Color(0.93f, 0.88f, 0.76f), m * 0.7f + fine * 0.3f);
                        float peri = SS(0.5f, 0.75f, T(u, v, 4, 3, seed + 2));
                        col = Color.Lerp(col, new Color(0.85f, 0.60f, 0.55f), peri * 0.4f);
                        float vs = TreeAt(Tree(187, 7, 0.0040f), u, v);
                        col = Color.Lerp(col, new Color(0.60f, 0.22f, 0.18f), vs * 0.35f);
                        float blood = SS(0.62f, 0.8f, T(u, v, 3, 3, seed + 4));
                        col = Color.Lerp(col, new Color(0.45f, 0.06f, 0.04f), blood * 0.6f);
                        c = col; c.a = 1; h = fine * 0.2f + m * 0.2f;
                    };
                    bump = 2f;
                    break;
                default:   // stomach, gut, bladder, windpipe, aorta, diaphragm...
                    bool bladder = key == "bladder";
                    f = (float u, float v, out Color c, out float h) =>
                    {
                        float m = T(u, v, 6, 4, seed);
                        Color col = bladder ? Color.Lerp(new Color(0.85f, 0.68f, 0.55f), new Color(0.92f, 0.78f, 0.66f), m)
                                            : Color.Lerp(new Color(0.72f, 0.38f, 0.36f), new Color(0.84f, 0.52f, 0.47f), m);
                        float art = TreeAt(Tree(140, 3, 0.0096f), u, v), cap = TreeAt(Tree(219, 12, 0.0048f), u, v);
                        col = Color.Lerp(col, new Color(0.62f, 0.08f, 0.08f), art * 0.85f);
                        col = Color.Lerp(col, new Color(0.75f, 0.30f, 0.28f), cap * 0.5f);
                        float fat = bladder ? 0 : SS(0.72f, 0.78f, T(u, v, 3, 3, seed + 3)) * 0.7f;
                        col = Color.Lerp(col, new Color(0.95f, 0.82f, 0.48f), fat);
                        c = col; c.a = 1; h = m * 0.2f + art * 0.5f + cap * 0.2f + fat * 0.5f;
                    };
                    break;
            }
            a = Make(512, f, out n, bump, "organ_" + key);
            organTex[key] = new[] { a, n };
        }

        // ------------------------------------------------------------------ limb cross-section (stumps)
        // Disc coordinates x,y in [-1,1] (1 = skin surface). Layout of a mid-limb section, as in anatomy atlases:
        // skin, subcutaneous fat, a deep fascia, several muscle bellies split by intermuscular septa, a long bone
        // (cortical ring + marrow), and a neurovascular bundle (artery, vein, nerve) in a septum.
        public static readonly Vector2 SecBone = new Vector2(0.08f, 0.04f);
        public const float SecBoneR = 0.24f;
        static readonly Vector2 secArt = new Vector2(-0.30f, 0.30f), secVein = new Vector2(-0.38f, 0.22f), secNerve = new Vector2(-0.22f, 0.38f);

        /// <summary>Which region a point of the section is in and how far it sticks out (units of the limb radius).</summary>
        public static float SectionHeight(float x, float y, out int region, out int belly)
        {
            float r = Mathf.Sqrt(x * x + y * y);
            belly = -1;
            if (r > 0.95f) { region = 0; return -0.02f; }                    // skin: its cut edge curls in a little
            if (r > 0.80f) { region = 1; return -0.05f; }                    // fat: soft, sags back
            Vector2 p = new Vector2(x, y);
            if ((p - SecBone).magnitude < SecBoneR) { region = 4; return 0f; }
            if ((p - secArt).magnitude < 0.06f || (p - secVein).magnitude < 0.07f || (p - secNerve).magnitude < 0.04f) { region = 5; return 0.02f; }
            region = 2;
            // muscle bellies: big Voronoi cells; torn muscle retracts unevenly, each belly to its own length,
            // and the fibre ends fray (mop-end tear)
            float u = x * 0.5f + 0.5f, v = y * 0.5f + 0.5f;
            Voronoi(u + 0.05f * T(u, v, 3, 2, 5f), v, 3, 61, out float f1, out float f2, out belly);
            float septum = 1f - SS(0.0f, 0.07f, f2 - f1);
            float len = 0.1f + 0.55f * Hash(belly, 9, 77);
            float fray = T(u, v, 40, 2, 19f) * 0.25f;
            float rim = SS(0.80f, 0.6f, r);                    // bellies taper back to the fascia
            if (septum > 0.5f) region = 3;
            return (len + fray) * (1f - septum) * rim;
        }

        static Texture2D secA, secN;
        public static void Section(out Texture2D a, out Texture2D n)
        {
            if (!secA) secA = Make(512, (float u, float v, out Color c, out float h) =>
            {
                float x = u * 2 - 1, y = v * 2 - 1, r = Mathf.Sqrt(x * x + y * y);
                h = SectionHeight(x, y, out int region, out int belly);
                Color col;
                switch (region)
                {
                    case 0:
                        col = r > 0.985f ? new Color(0.80f, 0.60f, 0.52f) : new Color(0.93f, 0.82f, 0.76f);   // epidermis / dermis
                        break;
                    case 1:
                    {
                        Voronoi(u, v, 60, 31, out float f1, out float f2, out int id);
                        float sep = 1f - SS(0.0f, 0.1f, f2 - f1);
                        col = Color.Lerp(new Color(0.96f, 0.84f, 0.50f), new Color(0.99f, 0.91f, 0.64f), Hash(id, 1, 3));
                        col = Color.Lerp(col, new Color(0.85f, 0.55f, 0.48f), sep * 0.7f);
                        if (r < 0.815f) col = new Color(0.88f, 0.84f, 0.82f);   // deep fascia
                        h += (1 - sep) * 0.02f;
                        break;
                    }
                    case 4:
                    {
                        float d = (new Vector2(x, y) - SecBone).magnitude / SecBoneR;
                        if (d > 0.72f) col = Color.Lerp(new Color(0.93f, 0.89f, 0.80f), new Color(0.85f, 0.78f, 0.66f), T(u, v, 50, 2, 3f));   // cortical bone
                        else
                        {
                            Voronoi(u, v, 90, 41, out float f1, out float f2, out _);
                            float trab = 1f - SS(0.0f, 0.15f, f2 - f1);
                            col = Color.Lerp(new Color(0.55f, 0.10f, 0.06f), new Color(0.80f, 0.55f, 0.30f), T(u, v, 12, 2, 7f) * 0.5f);   // red / yellow marrow
                            col = Color.Lerp(col, new Color(0.88f, 0.80f, 0.66f), trab * 0.6f);
                            h -= 0.04f;
                        }
                        break;
                    }
                    case 5:
                    {
                        Vector2 p = new Vector2(x, y);
                        float da = (p - secArt).magnitude, dv = (p - secVein).magnitude, dn = (p - secNerve).magnitude;
                        if (da < 0.06f) col = da < 0.035f ? new Color(0.45f, 0.02f, 0.02f) : new Color(0.90f, 0.78f, 0.74f);   // thick-walled artery
                        else if (dv < 0.07f) col = dv < 0.058f ? new Color(0.16f, 0.02f, 0.06f) : new Color(0.55f, 0.30f, 0.35f);   // thin-walled vein, dark blood
                        else col = Color.Lerp(new Color(0.95f, 0.92f, 0.85f), new Color(0.80f, 0.74f, 0.64f), Hash(Mathf.FloorToInt(u * 200), Mathf.FloorToInt(v * 200), 5));   // nerve fascicles
                        break;
                    }
                    default:
                    {
                        // muscle in cross-section: polygonal fascicles outlined by perimysium, colour by belly
                        Voronoi(u, v, 70, 51, out float f1, out float f2, out int fid);
                        float peri = 1f - SS(0.0f, 0.06f, f2 - f1);
                        float tone = Hash(belly, 4, 9);
                        col = Color.Lerp(new Color(0.40f, 0.04f, 0.04f), new Color(0.62f, 0.11f, 0.09f), tone * 0.6f + Hash(fid, 2, 7) * 0.4f);
                        col = Color.Lerp(col, new Color(0.70f, 0.32f, 0.30f), peri * 0.35f);
                        if (region == 3) col = new Color(0.86f, 0.80f, 0.78f);   // intermuscular septum
                        float blood = SS(0.55f, 0.75f, T(u, v, 6, 3, 13f));
                        col = Color.Lerp(col, new Color(0.30f, 0.01f, 0.01f), blood * 0.5f);
                        h -= peri * 0.02f;
                        break;
                    }
                }
                c = col; c.a = 1; h *= 6f;
            }, out secN, 2.5f, "section", true);
            a = secA; n = secN;
        }

        public static Texture2D Splat(int seed)
        {
            if (splats == null) splats = new Texture2D[6];
            int i = Mathf.Abs(seed) % splats.Length;
            if (splats[i]) return splats[i];
            float sd = i * 13.37f;
            var drops = new Vector3[12];
            for (int k = 0; k < drops.Length; k++)
            {
                float ang = Hash(k, i, 1) * Mathf.PI * 2, dist = 0.3f + Hash(k, i, 2) * 0.17f;
                drops[k] = new Vector3(0.5f + Mathf.Cos(ang) * dist, 0.5f + Mathf.Sin(ang) * dist, 0.01f + Hash(k, i, 3) * 0.035f);
            }
            splats[i] = Make(128, (float u, float v, out Color c, out float h) =>
            {
                float dx = u - 0.5f, dy = v - 0.5f, d = Mathf.Sqrt(dx * dx + dy * dy);
                float ang = Mathf.Atan2(dy, dx);
                float r = 0.2f + 0.16f * Fbm(Mathf.Cos(ang) * 1.5f + sd, Mathf.Sin(ang) * 1.5f + sd, 3);
                float alpha = SS(r + 0.015f, r - 0.015f, d);
                foreach (var dp in drops)
                {
                    float dd = Vector2.Distance(new Vector2(u, v), new Vector2(dp.x, dp.y));
                    alpha = Mathf.Max(alpha, SS(dp.z + 0.008f, dp.z - 0.008f, dd));
                }
                float shade = 0.75f + 0.25f * Fbm(u * 8 + sd, v * 8, 3);
                c = new Color(shade, shade, shade, alpha * 0.95f); h = 0;
            }, out _, 0, "splat" + i, true);
            return splats[i];
        }

        public static Texture2D Dot()
        {
            if (dot) return dot;
            dot = Make(32, (float u, float v, out Color c, out float h) =>
            {
                float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f;
                c = new Color(1, 1, 1, Mathf.Clamp01(1f - d * d)); h = 0;
            }, out _, 0, "dot", true);
            return dot;
        }
    }
}
