using UnityEngine;
using UnityEngine.Rendering;

namespace Gutroom
{
    /// <summary>Runtime materials cloned from template assets in Resources (so builds keep the needed shader variants).</summary>
    public static class Mats
    {
        static Material tLit, tNormal, tEmissive, tTransparent, tParticle, tCutout;

        static Material Load(ref Material cache, string name)
        {
            if (cache) return cache;
            cache = Resources.Load<Material>("GutroomMats/" + name);
            if (!cache)
            {
                var sh = Shader.Find(name == "Particle" ? "Universal Render Pipeline/Particles/Unlit" : "Universal Render Pipeline/Lit");
                if (!sh) sh = Shader.Find("Standard");
                cache = new Material(sh);
                ConfigureTemplate(cache, name);
            }
            return cache;
        }

        public static void ConfigureTemplate(Material m, string name)
        {
            if (name == "Normal") m.EnableKeyword("_NORMALMAP");
            if (name == "Emissive") { m.EnableKeyword("_EMISSION"); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
            if (name == "Transparent" || name == "Particle") SetupTransparent(m);
            if (name == "Cutout")
            {
                m.SetFloat("_AlphaClip", 1);
                m.SetFloat("_Cutoff", 0.45f);
                m.EnableKeyword("_ALPHATEST_ON");
                m.SetFloat("_Cull", 0);
                m.doubleSidedGI = true;
                m.renderQueue = (int)RenderQueue.AlphaTest;
                m.SetOverrideTag("RenderType", "TransparentCutout");
            }
        }

        public static void SetupTransparent(Material m)
        {
            m.SetFloat("_Surface", 1);
            m.SetFloat("_Blend", 0);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.SetShaderPassEnabled("DepthOnly", false);
            m.SetShaderPassEnabled("ShadowCaster", false);
        }

        public static Material Lit(Color c, float smooth = 0.3f, float metal = 0f)
        {
            var m = new Material(Load(ref tLit, "Lit"));
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metal);
            return m;
        }

        public static Material Textured(Texture2D albedo, Texture2D normal, Color tint, float smooth, float bump = 1f, float metal = 0f, float tiling = 1f)
        {
            var m = new Material(normal ? Load(ref tNormal, "Normal") : Load(ref tLit, "Lit"));
            m.SetColor("_BaseColor", tint);
            m.SetTexture("_BaseMap", albedo);
            m.SetTextureScale("_BaseMap", Vector2.one * tiling);
            if (normal) { m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", bump); }
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metal);
            return m;
        }

        public static Material Cutout(Texture2D albedo, Color tint, float smooth)
        {
            var m = new Material(Load(ref tCutout, "Cutout"));
            m.SetColor("_BaseColor", tint);
            m.SetTexture("_BaseMap", albedo);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", 0);
            return m;
        }

        public static Material Emissive(Color baseC, Color emission)
        {
            var m = new Material(Load(ref tEmissive, "Emissive"));
            m.SetColor("_BaseColor", baseC);
            m.SetColor("_EmissionColor", emission);
            m.SetFloat("_Smoothness", 0.6f);
            return m;
        }

        public static Material Transparent(Texture2D tex, Color c, float smooth)
        {
            var m = new Material(Load(ref tTransparent, "Transparent"));
            m.SetColor("_BaseColor", c);
            m.SetTexture("_BaseMap", tex);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", 0);
            return m;
        }

        public static Material Particle(Texture2D tex, Color c)
        {
            var m = new Material(Load(ref tParticle, "Particle"));
            m.SetColor("_BaseColor", c);
            m.SetTexture("_BaseMap", tex);
            return m;
        }

        // ---- specific looks ----
        static Material flesh, intestine, bone, eye;

        public static Material Skin(Color tint) { Tex.Skin(out var a, out var n); return Textured(a, n, tint, 0.38f, 0.4f, 0, 3f); }
        public static Material Cloth(Color tint) { Tex.Fabric(out var a, out var n); return Textured(a, n, tint, 0.12f, 0.6f, 0, 2f); }
        public static Material Flesh() { if (!flesh) { Tex.Flesh(out var a, out var n); flesh = Textured(a, n, Color.white, 0.78f, 1f, 0, 2f); } return flesh; }
        public static Material Intestine() { if (!intestine) { Tex.Flesh(out var a, out var n); intestine = Textured(a, n, new Color(1f, 0.72f, 0.70f), 0.86f, 1.2f, 0, 4f); } return intestine; }
        public static Material Bone() { if (!bone) bone = Lit(new Color(0.88f, 0.84f, 0.74f), 0.45f); return bone; }
        public static Material Eye() { if (!eye) eye = Lit(new Color(0.02f, 0.02f, 0.02f), 0.95f); return eye; }
    }
}
