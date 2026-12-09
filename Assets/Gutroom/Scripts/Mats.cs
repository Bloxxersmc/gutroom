using UnityEngine;
using UnityEngine.Rendering;

namespace Gutroom
{
    /// <summary>Runtime materials cloned from template assets in Resources (so builds keep the needed shader variants).</summary>
    public static class Mats
    {
        static Material tLit, tNormal, tEmissive, tTransparent, tParticle, tCutout, tWound, tWoundN;

        static Material Load(ref Material cache, string name)
        {
            if (cache) return cache;
            cache = Resources.Load<Material>("GutroomMats/" + name);
            if (!cache)
            {
                var sh = Shader.Find(name == "Particle" ? "Universal Render Pipeline/Particles/Unlit" : name.StartsWith("Wound") ? "Gutroom/Wound" : "Universal Render Pipeline/Lit");
                if (!sh) sh = Shader.Find("Standard");
                cache = new Material(sh);
                ConfigureTemplate(cache, name);
            }
            return cache;
        }

        public static void ConfigureTemplate(Material m, string name)
        {
            if (name == "Normal" || name == "WoundNormal") m.EnableKeyword("_NORMALMAP");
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

        /// <summary>Skin / clothing that wounds can be cut into (Gutroom/Wound shader).</summary>
        public static Material Wound(Texture2D albedo, Texture2D normal, Color tint, float smooth)
        {
            var m = new Material(normal ? Load(ref tWoundN, "WoundNormal") : Load(ref tWound, "Wound"));
            m.SetColor("_BaseColor", tint);
            m.SetTexture("_BaseMap", albedo);
            if (normal) { m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", 1f); }
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", 0);
            m.SetFloat("_WoundCount", 0);
            return m;
        }

        /// <summary>Subcutaneous fat shell of one bot: its holes are smaller than the skin's, so a ring of fat shows in every wound.</summary>
        public static Material FatLayer()
        {
            Tex.Fat(out var a, out var n);
            var m = Wound(a, n, Color.white, 0.62f);
            m.SetFloat("_WoundScale", 0.78f);
            m.SetFloat("_WoundLayer", 1f);
            return m;
        }
        /// <summary>Muscle shell of one bot (under the fat): holed only by wounds that go through the muscle.</summary>
        public static Material MuscleLayer()
        {
            Tex.Muscle(out var a, out var n);
            var m = Wound(a, n, Color.white, 0.72f);
            m.SetFloat("_WoundScale", 0.62f);
            m.SetFloat("_WoundLayer", 3f);
            m.SetFloat("_Cull", 0f);
            return m;
        }
        static Material fat;
        /// <summary>Fat for strands and loose bits (not wound-clipped).</summary>
        public static Material Fat() { if (!fat) { Tex.Fat(out var a, out var n); fat = Textured(a, n, Color.white, 0.62f, 1f, 0, 1f); fat.SetFloat("_Cull", 0); } return fat; }

        static Material muscle;
        public static Material Muscle() { if (!muscle) { Tex.Muscle(out var a, out var n); muscle = Textured(a, n, Color.white, 0.72f, 1.3f, 0, 1f); muscle.SetFloat("_Cull", 0); muscle.doubleSidedGI = true; } return muscle; }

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
