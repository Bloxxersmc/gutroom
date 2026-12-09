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

        public static void Wallpaper(out Texture2D a, out Texture2D n)
        {
            if (!wallA) wallA = Make(256, (float u, float v, out Color c, out float h) =>
            {
                float stripe = Mathf.Sin(u * Mathf.PI * 2 * 6) * 0.5f + 0.5f;
                float pattern = Mathf.Abs(Mathf.Sin(u * Mathf.PI * 2 * 12 + Mathf.Sin(v * Mathf.PI * 2 * 8) * 1.5f));
                float stain = T(u, v, 3, 4, 11f), grime = T(u, v, 12, 3, 5f);
                Color b = Color.Lerp(new Color(0.50f, 0.47f, 0.33f), new Color(0.40f, 0.39f, 0.29f), stripe * 0.6f);
                if (pattern > 0.85f) b *= 0.85f;
                b = Color.Lerp(b, new Color(0.30f, 0.24f, 0.14f), Mathf.SmoothStep(0.45f, 0.75f, stain) * 0.55f);
                float water = Mathf.SmoothStep(0.35f, 0f, v) * (0.5f + 0.5f * grime);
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
                float gap = Mathf.SmoothStep(0.0012f, 0.0035f, e);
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
                float grout = Mathf.SmoothStep(0.003f, 0.007f, e);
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
                c = Color.Lerp(new Color(0.58f, 0.57f, 0.53f), new Color(0.36f, 0.33f, 0.27f), Mathf.SmoothStep(0.5f, 0.8f, s) * 0.7f) * (0.9f + 0.15f * f);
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
                b = Color.Lerp(b, new Color(0.18f, 0.01f, 0.01f), Mathf.SmoothStep(0.6f, 0.8f, spots) * 0.6f);
                c = b; c.a = 1; h = ridge * 0.7f + spots * 0.4f;
            }, out fleshN, 3f, "flesh");
            a = fleshA; n = fleshN;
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
                float alpha = Mathf.SmoothStep(r + 0.015f, r - 0.015f, d);
                foreach (var dp in drops)
                {
                    float dd = Vector2.Distance(new Vector2(u, v), new Vector2(dp.x, dp.y));
                    alpha = Mathf.Max(alpha, Mathf.SmoothStep(dp.z + 0.008f, dp.z - 0.008f, dd));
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
