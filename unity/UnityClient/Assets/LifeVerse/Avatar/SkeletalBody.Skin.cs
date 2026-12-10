using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using LifeVerse.Shared.Avatar;
using UnityEngine;

namespace LifeVerse.Unity.Avatar
{
    /// <summary>
    /// The pictures of the skin, downloaded once per picture and shared by everybody who wears them (an avatar never owns them: they are dropped when nobody has used them for a while and
    /// more than <see cref="Kept"/> are in memory). A relief picture (normal map) is read as linear data.
    /// </summary>
    public static class SkinPictures
    {
        public const int Kept = 48;
        private static readonly Dictionary<(Guid, bool), Task<Texture2D>> Loading = new Dictionary<(Guid, bool), Task<Texture2D>>();
        private static readonly Dictionary<(Guid, bool), float> Used = new Dictionary<(Guid, bool), float>();
        /// <summary>Gives the bytes of a picture (the game sets it: the platform's route for pictures worn on a skin). Null leaves skins plain.</summary>
        public static Func<Guid, Task<byte[]>> Loader = id => AvatarWardrobe.Files != null ? AvatarWardrobe.Files("skin-pictures", id) : Task.FromResult<byte[]>(null);
        public static int Downloads { get; private set; }

        public static Task<Texture2D> Get(Guid id, bool relief)
        {
            var key = (id, relief); Used[key] = Time.realtimeSinceStartup;
            if (Loading.TryGetValue(key, out var known) && !(known.IsCompleted && known.Result == null)) return known;
            Trim(); return Loading[key] = Load(id, relief);
        }

        private static async Task<Texture2D> Load(Guid id, bool relief)
        {
            var loader = Loader; if (loader == null) return null; byte[] bytes;
            try { bytes = await loader(id); } catch (Exception exception) when (!(exception is OutOfMemoryException)) { Debug.LogWarning("[LifeVerse] pele: " + exception.Message); return null; }
            if (bytes == null || bytes.Length < 8) return null; Downloads++;
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true, relief) { name = (relief ? "Relevo da pele " : "Pele ") + id.ToString("N").Substring(0, 8), wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            if (!LifeVerse.Unity.World.Pictures.Load(texture, bytes)) { UnityEngine.Object.Destroy(texture); return null; }
            return texture;
        }

        private static void Trim()
        {
            if (Loading.Count < Kept) return; var oldest = default((Guid, bool)); var at = float.MaxValue;
            foreach (var pair in Used) if (pair.Value < at && Loading.TryGetValue(pair.Key, out var t) && t.IsCompleted) { at = pair.Value; oldest = pair.Key; }
            if (at == float.MaxValue) return;
            if (Loading.TryGetValue(oldest, out var gone) && gone.IsCompleted && gone.Result != null) UnityEngine.Object.Destroy(gone.Result);
            Loading.Remove(oldest); Used.Remove(oldest);
        }

        /// <summary>Forgets every picture (for the tests).</summary>
        public static void Forget() { foreach (var t in Loading.Values) if (t.IsCompleted && t.Result != null) UnityEngine.Object.Destroy(t.Result); Loading.Clear(); Used.Clear(); }
    }

    public sealed partial class SkeletalBody
    {
        private static readonly string[] BaseMaps = { "baseColorTexture", "_BaseColorMap", "_MainTex" }, NormalMaps = { "normalTexture", "_NormalMap", "_BumpMap" };
        // what each skin material had before a skin of the person's own changed it (per material copy of this person)
        private readonly Dictionary<Material, (Texture Base, Texture Normal, float Roughness, float Smoothness)> _skinWas = new Dictionary<Material, (Texture, Texture, float, float)>();
        private int _skinGeneration;
        /// <summary>The skin last put on, and how many of its pictures show now (for the tests and the editor's words).</summary>
        public SkinSettings Skin { get; private set; } = SkinSettings.Plain;
        public int SkinPicturesShown { get; private set; }
        /// <summary>Whether the pictures of the skin were made for this body (otherwise only its colour and gloss show).</summary>
        public bool SkinFits { get; private set; } = true;

        private static bool IsSkinMaterial(string materialName) { var name = materialName.ToLowerInvariant(); return name.Contains("skin") || name.Contains("body") || name.Contains("face") || name.Contains("head"); }

        /// <summary>The skin materials of this body, with the region each one is (this person's own copies).</summary>
        public List<(Material Material, string Region)> SkinMaterials()
        {
            var found = new List<(Material, string)>();
            foreach (var renderer in _renderers)
            {
                if (renderer == null) continue; var materials = renderer.materials;   // this person's copies (made once)
                foreach (var material in materials) if (material != null && IsSkinMaterial(material.name)) found.Add((material, SkinRules.RegionOfMaterial(material.name)));
            }
            return found;
        }

        /// <summary>
        /// Puts the skin beyond its colour on the body: the gloss on every skin material, and the pictures of each region when they were made for this body (<paramref name="customModel"/> is
        /// the person's own model, null for the man of LifeVerse). Regions without a picture keep what the body came with. The pictures arrive when downloaded; a newer skin wins.
        /// </summary>
        public void ApplySkin(SkinSettings skin, Guid? customModel) => _skinTask = ApplySkinAsync(skin, customModel);

        private async Task ApplySkinAsync(SkinSettings skin, Guid? customModel)
        {
            try { await PutSkinAsync(skin, customModel); }
            catch (Exception exception) when (!(exception is OutOfMemoryException)) { Debug.LogWarning("[LifeVerse] pele: " + exception.Message); }
        }

        private async Task PutSkinAsync(SkinSettings skin, Guid? customModel)
        {
            skin ??= SkinSettings.Plain; Skin = skin; var generation = ++_skinGeneration; SkinFits = !skin.HasPictures || SkinRules.Fits(skin, customModel); SkinPicturesShown = 0;
            var materials = SkinMaterials(); var glossy = Mathf.Abs(skin.Gloss - SkinRules.DefaultGloss) > .05f; var smooth = SkinRules.Smoothness(skin.Gloss);
            foreach (var (material, region) in materials)
            {
                if (!_skinWas.ContainsKey(material)) _skinWas[material] = (First(material, BaseMaps), First(material, NormalMaps), material.HasProperty("roughnessFactor") ? material.GetFloat("roughnessFactor") : -1f, material.HasProperty("_Smoothness") ? material.GetFloat("_Smoothness") : -1f);
                var was = _skinWas[material];
                if (material.HasProperty("roughnessFactor")) material.SetFloat("roughnessFactor", glossy ? 1f - smooth : was.Roughness);
                if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", glossy ? smooth : was.Smoothness);
                SetBase(material, was.Base); Set(material, NormalMaps, was.Normal); if (_tint is { } colour) SetColour(material, colour);   // painted layers come back after
            }
            var painted = _painted.Count > 0 || Layers.Count > 0; foreach (var old in _painted.Values) if (old != null) Destroy(old); _painted.Clear();
            if (!skin.HasPictures || !SkinFits) { if (painted) LayersReady = RepaintAsync(); return; }
            foreach (var (material, region) in materials)
            {
                if (!skin.Regions.TryGetValue(region, out var layer)) continue;
                if (layer.Texture is { } picture) { var texture = await SkinPictures.Get(picture, false); if (generation != _skinGeneration || material == null) return; if (texture != null) { SetBase(material, texture); SkinPicturesShown++; } }
                if (layer.Normal is { } relief) { var texture = await SkinPictures.Get(relief, true); if (generation != _skinGeneration || material == null) return; if (texture != null) { Set(material, NormalMaps, texture); SkinPicturesShown++; } }
            }
            if (painted) LayersReady = RepaintAsync();
        }

        private void SetBase(Material material, Texture texture) { _skinBase[material] = texture; Set(material, BaseMaps, texture); }

        private static Texture First(Material material, string[] names) { foreach (var n in names) if (material.HasProperty(n)) return material.GetTexture(n); return null; }
        private static void Set(Material material, string[] names, Texture texture) { foreach (var n in names) if (material.HasProperty(n)) { material.SetTexture(n, texture); return; } }
    }
}
