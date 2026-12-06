using System;
using System.IO;
using LifeVerse.Unity.World;
using UnityEditor;
using UnityEditor.Rendering.HighDefinition;
using UnityEngine;

namespace LifeVerse.Unity.EditorTools
{
    /// <summary>
    /// Creates the HDRP materials of the world (ground and ocean) under Assets/LifeVerse/World/Resources, where the runtime loads them. They are assets, not
    /// materials made in code, because HDRP turns features on with shader keywords that only the editor sets (HDShaderUtils.ResetMaterialKeywords).
    ///   Unity.exe -batchmode -nographics -quit -projectPath unity/UnityClient -executeMethod LifeVerse.Unity.EditorTools.WorldAssets.BuildBatch
    /// </summary>
    public static class WorldAssets
    {
        private const string Folder = "Assets/LifeVerse/World/Resources/LifeVerse";

        [MenuItem("LifeVerse/Criar materiais do mundo")]
        public static void Build()
        {
            Directory.CreateDirectory(Folder);
            var shader = Shader.Find("HDRP/Lit") ?? throw new InvalidOperationException("O shader HDRP/Lit não foi encontrado: o HDRP está instalado e ativo?");
            BuildTerrain(shader); BuildOcean(); BuildRain(); BuildWeather(shader); BuildEffects(); BuildObjects(shader);
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            Debug.Log("[LifeVerse] Materiais do mundo criados em " + Folder);
        }

        /// <summary>Only the materials of the ground and of the sea (building them all again reorders the other files for nothing).</summary>
        public static void BuildSurfacesBatch()
        {
            try { BuildTerrain(Shader.Find("HDRP/Lit")); BuildOcean(); AssetDatabase.SaveAssets(); AssetDatabase.Refresh(); EditorApplication.Exit(0); }
            catch (Exception exception) { Debug.LogException(exception); EditorApplication.Exit(1); }
        }

        /// <summary>Only the materials of the rain: the drops, the rings where they land and the puddles.</summary>
        public static void BuildWeatherBatch()
        {
            try { BuildRain(); BuildWeather(Shader.Find("HDRP/Lit")); AssetDatabase.SaveAssets(); AssetDatabase.Refresh(); EditorApplication.Exit(0); }
            catch (Exception exception) { Debug.LogException(exception); EditorApplication.Exit(1); }
        }

        public static void BuildBatch()
        {
            try { Build(); EditorApplication.Exit(0); }
            catch (Exception exception) { Debug.LogException(exception); EditorApplication.Exit(1); }
        }

        private static Material Fresh(string name, Shader shader)
        {
            var path = $"{Folder}/{name}.mat";
            if (File.Exists(path)) AssetDatabase.DeleteAsset(path);
            var material = new Material(shader) { name = name };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static Texture2D Attach(Material material, Texture2D texture, string name) { texture.name = name; AssetDatabase.AddObjectToAsset(texture, material); return texture; }

        private static void BuildTerrain(Shader shader)
        {
            var material = Fresh("TerrainMaterial", shader);
            material.SetColor("_BaseColor", Color.white); material.SetFloat("_Metallic", 0f); material.SetFloat("_Smoothness", .06f);
            // the ground barely shines, as in Godot (SPECULAR 0.15, a base reflection of 0.0036): HDRP's usual 0.04 washes it with the blue of the sky
            material.SetFloat("_MaterialID", 4f); material.SetColor("_SpecularColor", new Color(.0036f, .0036f, .0036f, 1f).gamma);
            material.SetTexture("_DetailMap", Attach(material, ProceduralTextures.DetailGrain(256, 41), "GroundDetail"));
            material.SetFloat("_DetailAlbedoScale", 1.1f); material.SetFloat("_DetailNormalScale", 0f); material.SetFloat("_DetailSmoothnessScale", 0f);
            HDShaderUtils.ResetMaterialKeywords(material); EditorUtility.SetDirty(material);
        }

        /// <summary>The two looks every object starts from (opaque, and see-through for objects with transparency); WorldObjects copies one and sets colour, glow, roughness and metal.</summary>
        private static void BuildObjects(Shader shader)
        {
            BuildObject(shader, "ObjectMaterial", false, false); BuildObject(shader, "ObjectMaterialBlend", true, false);
            BuildObject(shader, "ObjectMaterialDouble", false, true); BuildObject(shader, "ObjectMaterialBlendDouble", true, true);
        }

        /// <summary>
        /// HDRP only draws a map when the material has its keyword on, and the keywords are set here, in the editor. So every prototype already carries neutral maps (white colour,
        /// flat normal, a mask of ones, black-times-white glow): a picture put in at run time then just replaces the neutral one, and the numbers (colour, remap range) keep working.
        /// </summary>
        private static void BuildObject(Shader shader, string name, bool blended, bool doubleSided)
        {
            var material = Fresh(name, shader);
            if (blended) { material.SetFloat("_SurfaceType", 1f); material.SetFloat("_BlendMode", 0f); material.SetFloat("_ZWrite", 0f); material.SetFloat("_TransparentZWrite", 0f); }
            if (doubleSided) { material.SetFloat("_DoubleSidedEnable", 1f); material.SetFloat("_DoubleSidedNormalMode", 1f); }
            material.SetColor("_BaseColor", Color.white); material.SetFloat("_Metallic", 0f); material.SetFloat("_Smoothness", .3f); material.SetColor("_EmissiveColor", Color.black);
            material.SetTexture("_BaseColorMap", Attach(material, Flat(new Color32(255, 255, 255, 255), false), "NeutralBase"));
            material.SetTexture("_NormalMap", Attach(material, Flat(new Color32(128, 128, 255, 255), true), "NeutralNormal"));
            material.SetTexture("_MaskMap", Attach(material, Flat(new Color32(255, 255, 255, 255), true), "NeutralMask"));
            material.SetTexture("_EmissiveColorMap", Attach(material, Flat(new Color32(255, 255, 255, 255), false), "NeutralGlow"));
            material.SetFloat("_MetallicRemapMin", 0f); material.SetFloat("_MetallicRemapMax", 0f); material.SetFloat("_SmoothnessRemapMin", .7f); material.SetFloat("_SmoothnessRemapMax", .7f);
            HDShaderUtils.ResetMaterialKeywords(material); EditorUtility.SetDirty(material);
        }

        private static Texture2D Flat(Color32 colour, bool linear)
        {
            var texture = new Texture2D(4, 4, TextureFormat.RGBA32, false, linear) { wrapMode = TextureWrapMode.Repeat };
            var pixels = new Color32[16]; for (var i = 0; i < pixels.Length; i++) pixels[i] = colour; texture.SetPixels32(pixels); texture.Apply(); return texture;
        }

        /// <summary>The two materials of the particles scripts put on objects: soft puffs that blend (smoke, dust, rain) and that add light (fire, sparks, explosions).</summary>
        private static void BuildEffects()
        {
            var shader = Shader.Find("HDRP/Unlit") ?? throw new InvalidOperationException("O shader HDRP/Unlit não foi encontrado.");
            foreach (var (name, blend) in new[] { ("EffectMaterial", 0f), ("EffectMaterialAdd", 1f) })
            {
                var material = Fresh(name, shader); material.SetColor("_UnlitColor", Color.white); material.SetFloat("_SurfaceType", 1f); material.SetFloat("_BlendMode", blend); material.SetFloat("_ZWrite", 0f); material.SetFloat("_DoubleSidedEnable", 1f);
                HDShaderUtils.ResetMaterialKeywords(material); EditorUtility.SetDirty(material);
            }
        }

        private static void BuildRain()
        {
            var shader = Shader.Find("HDRP/Unlit") ?? throw new InvalidOperationException("O shader HDRP/Unlit não foi encontrado.");
            var material = Fresh("RainMaterial", shader);
            material.SetColor("_UnlitColor", new Color(.78f, .85f, .96f, .55f)); material.SetFloat("_SurfaceType", 1f); material.SetFloat("_BlendMode", 0f); material.SetFloat("_ZWrite", 0f);
            material.SetTexture("_UnlitColorMap", Attach(material, ProceduralTextures.RainStreak(), "RainStreak"));   // a drop with a head and a fading tail, not a flat bar
            HDShaderUtils.ResetMaterialKeywords(material); EditorUtility.SetDirty(material);
        }

        /// <summary>
        /// The rest of the rain. RainSplashMaterial: the ring a drop leaves on the ground or on a puddle (unlit, see-through). PuddleMaterial: the water that gathers on flat ground,
        /// a dark, almost mirror-smooth see-through surface whose shape comes from the alpha of four puddle pictures (IslandEnvironment fades it in as the ground gets wet).
        /// </summary>
        private static void BuildWeather(Shader lit)
        {
            var unlit = Shader.Find("HDRP/Unlit") ?? throw new InvalidOperationException("O shader HDRP/Unlit não foi encontrado.");
            var splash = Fresh("RainSplashMaterial", unlit);
            splash.SetColor("_UnlitColor", new Color(.85f, .9f, .97f, .6f)); splash.SetFloat("_SurfaceType", 1f); splash.SetFloat("_BlendMode", 0f); splash.SetFloat("_ZWrite", 0f); splash.SetFloat("_DoubleSidedEnable", 1f);
            splash.SetTexture("_UnlitColorMap", Attach(splash, ProceduralTextures.SplashRing(), "SplashRing"));
            HDShaderUtils.ResetMaterialKeywords(splash); EditorUtility.SetDirty(splash);

            var puddle = Fresh("PuddleMaterial", lit);
            puddle.SetFloat("_SurfaceType", 1f); puddle.SetFloat("_BlendMode", 0f); puddle.SetFloat("_ZWrite", 0f); puddle.SetFloat("_TransparentZWrite", 0f); puddle.SetFloat("_EnableFogOnTransparent", 1f);
            puddle.SetFloat("_EnableBlendModePreserveSpecularLighting", 0f);   // the reflection fades with the shape too: with HDRP's default the sky shone over the whole square
            puddle.SetColor("_BaseColor", new Color(.035f, .045f, .055f, .9f)); puddle.SetFloat("_Metallic", 0f); puddle.SetFloat("_Smoothness", .96f);
            puddle.SetTexture("_BaseColorMap", Attach(puddle, ProceduralTextures.PuddleShapes(), "PuddleShapes"));
            HDShaderUtils.ResetMaterialKeywords(puddle); EditorUtility.SetDirty(puddle);
        }

        private static void BuildOcean()
        {
            var shader = Shader.Find("LifeVerse/Ocean") ?? throw new InvalidOperationException("O shader LifeVerse/Ocean não foi encontrado (erro de compilação do shader?).");
            var material = Fresh("OceanMaterial", shader); EditorUtility.SetDirty(material);   // the textures are made by OceanView when the game runs
        }
    }
}
