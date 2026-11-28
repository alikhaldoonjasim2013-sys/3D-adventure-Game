using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealisticDriving
{
    /// <summary>
    /// Creates URP materials at runtime. Each material is cloned from a "template" so that the
    /// required shader + keyword variants survive build stripping (the editor script saves the
    /// templates into a Resources folder). In the editor, missing templates are created on the fly.
    /// </summary>
    public static class MaterialLibrary
    {
        public const string ResourcesFolder = "RDShaderTemplates";

        public const string LitShader = "Universal Render Pipeline/Lit";
        public const string ComplexLitShader = "Universal Render Pipeline/Complex Lit";
        public const string ParticlesShader = "Universal Render Pipeline/Particles/Unlit";
        public const string SkyboxShader = "Skybox/Procedural";

        public enum Template
        {
            Lit,
            LitNormal,
            LitEmission,
            LitFacade,
            LitTransparent,
            CarPaint,
            Particles,
            Skybox
        }

        public struct TemplateDef
        {
            public Template id;
            public string name;
            public string shader;
            public string[] keywords;
            public bool transparent;
        }

        public static readonly TemplateDef[] Templates =
        {
            new TemplateDef { id = Template.Lit, name = "RD_Lit", shader = LitShader, keywords = new string[0] },
            new TemplateDef { id = Template.LitNormal, name = "RD_LitNormal", shader = LitShader, keywords = new[] { "_NORMALMAP" } },
            new TemplateDef { id = Template.LitEmission, name = "RD_LitEmission", shader = LitShader, keywords = new[] { "_EMISSION" } },
            new TemplateDef { id = Template.LitFacade, name = "RD_LitFacade", shader = LitShader, keywords = new[] { "_EMISSION", "_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A" } },
            new TemplateDef { id = Template.LitTransparent, name = "RD_LitTransparent", shader = LitShader, keywords = new[] { "_SURFACE_TYPE_TRANSPARENT", "_ALPHAPREMULTIPLY_ON" }, transparent = true },
            new TemplateDef { id = Template.CarPaint, name = "RD_CarPaint", shader = ComplexLitShader, keywords = new[] { "_CLEARCOAT" } },
            new TemplateDef { id = Template.Particles, name = "RD_Particles", shader = ParticlesShader, keywords = new[] { "_SURFACE_TYPE_TRANSPARENT" }, transparent = true },
            new TemplateDef { id = Template.Skybox, name = "RD_Skybox", shader = SkyboxShader, keywords = new string[0] },
        };

        static readonly Dictionary<Template, Material> cache = new Dictionary<Template, Material>();

        /// <summary>Builds a fresh template material (used at runtime as fallback and by the editor to save assets).</summary>
        public static Material CreateTemplateMaterial(TemplateDef def)
        {
            Shader shader = Shader.Find(def.shader);
            if (shader == null && def.shader == ComplexLitShader) shader = Shader.Find(LitShader);
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Simple Lit");
            if (shader == null) shader = Shader.Find("Standard");
            var m = new Material(shader) { name = def.name };
            foreach (var k in def.keywords) m.EnableKeyword(k);

            if (def.id == Template.CarPaint && m.HasProperty("_ClearCoatMask"))
            {
                m.SetFloat("_ClearCoat", 1f);
                m.SetFloat("_ClearCoatMask", 1f);
                m.SetFloat("_ClearCoatSmoothness", 0.96f);
            }
            if (def.id == Template.LitFacade)
            {
                m.SetFloat("_SmoothnessTextureChannel", 1f);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            if (def.id == Template.LitEmission) m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;

            if (def.transparent)
            {
                bool premultiply = def.id == Template.LitTransparent;
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                m.SetFloat("_SrcBlend", (float)(premultiply ? BlendMode.One : BlendMode.SrcAlpha));
                m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.renderQueue = (int)RenderQueue.Transparent;
                m.SetShaderPassEnabled("DepthOnly", false);
                m.SetShaderPassEnabled("ShadowCaster", false);
            }
            return m;
        }

        static Material GetTemplate(Template t)
        {
            if (cache.TryGetValue(t, out var m) && m != null) return m;
            TemplateDef def = Templates[(int)t];
            m = Resources.Load<Material>(ResourcesFolder + "/" + def.name);
            if (m == null) m = CreateTemplateMaterial(def);
            cache[t] = m;
            return m;
        }

        public static Material New(Template t, string name)
        {
            var m = new Material(GetTemplate(t)) { name = name };
            return m;
        }

        // ------------------------------------------------------------------ factories

        public static Material Lit(string name, Color color, float smoothness, float metallic = 0f)
        {
            var m = New(Template.Lit, name);
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
            return m;
        }

        public static Material LitTextured(string name, Texture2D albedo, Texture2D normal, float smoothness, float normalScale = 1f, Color? tint = null)
        {
            var m = New(normal != null ? Template.LitNormal : Template.Lit, name);
            m.SetTexture("_BaseMap", albedo);
            m.SetColor("_BaseColor", tint ?? Color.white);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", 0f);
            if (normal != null)
            {
                m.SetTexture("_BumpMap", normal);
                m.SetFloat("_BumpScale", normalScale);
            }
            return m;
        }

        public static Material Emissive(string name, Color color, Color emission, float smoothness = 0.5f)
        {
            var m = New(Template.LitEmission, name);
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smoothness);
            m.SetColor("_EmissionColor", emission);
            return m;
        }

        public static Material Facade(string name, Texture2D albedo, Texture2D emission)
        {
            var m = New(Template.LitFacade, name);
            m.SetTexture("_BaseMap", albedo);
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Smoothness", 1f);
            m.SetFloat("_Metallic", 0f);
            m.SetTexture("_EmissionMap", emission);
            m.SetColor("_EmissionColor", Color.black);
            return m;
        }

        public static Material Transparent(string name, Color color, float smoothness)
        {
            var m = New(Template.LitTransparent, name);
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", 0f);
            return m;
        }

        public static Material CarPaint(string name, Color color, float metallic, float smoothness, bool matte)
        {
            Material m;
            if (matte)
            {
                m = New(Template.Lit, name);
                m.SetFloat("_Smoothness", smoothness);
            }
            else
            {
                m = New(Template.CarPaint, name);
                m.SetFloat("_Smoothness", smoothness);
                if (m.HasProperty("_ClearCoatMask"))
                {
                    m.SetFloat("_ClearCoatMask", 1f);
                    m.SetFloat("_ClearCoatSmoothness", 0.96f);
                }
            }
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Metallic", metallic);
            return m;
        }

        public static Material Particles(string name, Texture2D tex, Color color)
        {
            var m = New(Template.Particles, name);
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", color);
            return m;
        }

        public static Material Skybox()
        {
            return New(Template.Skybox, "Sky");
        }

        public static void SetEmission(Material m, Color c)
        {
            if (m != null) m.SetColor("_EmissionColor", c);
        }
    }
}
