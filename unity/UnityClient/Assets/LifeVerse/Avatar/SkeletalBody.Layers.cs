using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using LifeVerse.Shared.Avatar;
using UnityEngine;
using UnityEngine.Rendering;

namespace LifeVerse.Unity.Avatar
{
    /// <summary>
    /// The layers worn on the skin (<see cref="BodyLayerRules"/>): tattoos and universal layers are painted over the skin of each region into a picture of this body alone (the skin,
    /// in its colour, then each layer in order), and alpha masks hide the skin of a region, whole or where their picture is see-through, the same way clothes hide what they cover.
    /// Pictures made for the UVs of another body are not painted; hiding a whole region works on any body.
    /// </summary>
    public sealed partial class SkeletalBody
    {
        public const int MaxPaintSize = 2048, PlainPaintSize = 1024, MaskSize = 256;

        /// <summary>The layers last put on, in order.</summary>
        public IReadOnlyList<BodyLayer> Layers { get; private set; } = Array.Empty<BodyLayer>();
        /// <summary>How many pictures of the layers show now, how many skin materials are painted, and the triangles the alpha masks hide (for the tests and the logs).</summary>
        public int LayerPicturesShown { get; private set; }
        public int PaintedMaterials => _painted.Count;
        public int AlphaHiddenTriangles { get; private set; }
        /// <summary>Whether every picture of the layers was made for this body (otherwise those pictures are left out).</summary>
        public bool LayersFit { get; private set; } = true;
        /// <summary>Done when the last change of layers, skin or skin colour shows.</summary>
        public Task LayersReady { get; private set; } = Task.CompletedTask;

        private Guid? _layerModel; private int _layerGeneration; private string _layersJson = "[]"; private Color? _tint; private Task _skinTask = Task.CompletedTask;
        // the pictures painted for this body, and what the skin shows under them (set by ApplySkin)
        private readonly Dictionary<Material, Texture2D> _painted = new Dictionary<Material, Texture2D>();
        private readonly Dictionary<Material, Texture> _skinBase = new Dictionary<Material, Texture>();
        private HashSet<string> _alphaRegions = new HashSet<string>();
        private Dictionary<string, AlphaMask> _alphaMasks = new Dictionary<string, AlphaMask>();

        /// <summary>The see-through parts of the alpha masks of a region (the least opaque of them all, per pixel).</summary>
        public sealed class AlphaMask
        {
            public readonly byte[] Alpha; public readonly int Width, Height;
            public AlphaMask(byte[] alpha, int width, int height) { Alpha = alpha; Width = width; Height = height; }
            public float At(Vector2 uv)
            {
                var u = uv.x - Mathf.Floor(uv.x); var v = uv.y - Mathf.Floor(uv.y);
                var x = Mathf.Clamp((int)(u * Width), 0, Width - 1); var y = Mathf.Clamp((int)(v * Height), 0, Height - 1); return Alpha[y * Width + x] / 255f;
            }
            public static AlphaMask Of(Color32[] pixels, int width, int height, AlphaMask with = null)
            {
                var alpha = new byte[width * height]; for (var i = 0; i < alpha.Length; i++) alpha[i] = with != null && with.Width == width && with.Height == height ? Math.Min(pixels[i].a, with.Alpha[i]) : pixels[i].a;
                return new AlphaMask(alpha, width, height);
            }
        }

        /// <summary>Puts the layers on (<paramref name="customModel"/> is the person's own body, null for the man of LifeVerse). The pictures arrive when downloaded; a newer change wins.</summary>
        public void ApplyLayers(IReadOnlyList<BodyLayer> layers, Guid? customModel)
        {
            var next = layers ?? Array.Empty<BodyLayer>(); var json = BodyLayerRules.WriteWorn(next);
            if (json == _layersJson && _layerModel == customModel) return;   // the same layers (the skin and its colour repaint by themselves when they change)
            Layers = next; _layersJson = json; _layerModel = customModel; LayersReady = RepaintAsync();
        }

        private Texture BaseUnder(Material material) =>
            _skinBase.TryGetValue(material, out var under) ? under : _skinWas.TryGetValue(material, out var was) ? was.Base : _painted.ContainsKey(material) ? null : First(material, BaseMaps);

        private static void SetColour(Material material, Color colour) { foreach (var property in new[] { "baseColorFactor", "_BaseColor", "_Color" }) if (material.HasProperty(property)) { material.SetColor(property, colour); return; } }

        /// <summary>Takes the painted pictures off (the skin shows as ApplySkin left it, in its colour) and forgets them.</summary>
        private void Unpaint()
        {
            foreach (var pair in _painted)
            {
                if (pair.Key != null) { Set(pair.Key, BaseMaps, BaseUnder(pair.Key)); if (_tint is { } colour) SetColour(pair.Key, colour); }
                if (pair.Value != null) { if (Application.isPlaying) Destroy(pair.Value); else DestroyImmediate(pair.Value); }
            }
            _painted.Clear(); LayerPicturesShown = 0;
        }

        private async Task RepaintAsync()
        {
            var generation = ++_layerGeneration;
            try
            {
                await _skinTask; if (this == null || generation != _layerGeneration) return;
                LayersFit = Layers.All(l => l.Regions.Values.All(r => r.Texture == null) || BodyLayerRules.Fits(l, _layerModel));
                var shown = 0;

                // what the alpha masks hide: whole regions on any body, see-through parts only on the body their pictures were made for
                var hidden = new HashSet<string>(BodyLayerRules.HiddenRegions(Layers)); var masks = new Dictionary<string, AlphaMask>();
                foreach (var layer in Layers.Where(l => l.Kind == BodyLayerRules.Alpha && BodyLayerRules.Fits(l, _layerModel)))
                    foreach (var pair in layer.Regions)
                    {
                        if (pair.Value.Texture is not { } id || hidden.Contains(pair.Key)) continue;
                        var picture = await SkinPictures.Get(id, false); if (this == null || generation != _layerGeneration) return; if (picture == null) continue;
                        var pixels = Pixels(picture, MaskSize, MaskSize); if (pixels == null) continue;
                        masks[pair.Key] = AlphaMask.Of(pixels, MaskSize, MaskSize, masks.TryGetValue(pair.Key, out var had) ? had : null); shown++;
                    }

                // the pictures painted over the skin of each region
                var paint = BodyLayerRules.PaintOrder(Layers).Where(l => BodyLayerRules.Fits(l, _layerModel)).ToList(); var made = new Dictionary<Material, Texture2D>();
                foreach (var (material, region) in SkinMaterials())
                {
                    var over = paint.Select(l => l.Regions.TryGetValue(region, out var r) ? r : null).Where(r => r?.Texture != null).ToList(); if (over.Count == 0 || made.ContainsKey(material)) continue;
                    var under = BaseUnder(material); var width = under != null ? Mathf.Clamp(under.width, 64, MaxPaintSize) : PlainPaintSize; var height = under != null ? Mathf.Clamp(under.height, 64, MaxPaintSize) : PlainPaintSize;
                    var skin = under != null ? Pixels(under, width, height) : Enumerable.Repeat(new Color32(255, 255, 255, 255), width * height).ToArray(); if (skin == null) continue;
                    var pictures = new List<(Color32[] Pixels, BodyLayerRegion Region)>();
                    foreach (var region2 in over)
                    {
                        var picture = await SkinPictures.Get(region2.Texture.Value, false); if (this == null || generation != _layerGeneration) { foreach (var t in made.Values) Destroy(t); return; }
                        var pixels = picture != null ? Pixels(picture, width, height) : null; if (pixels != null) { pictures.Add((pixels, region2)); shown++; }
                    }
                    if (pictures.Count == 0) continue;
                    var result = Composite(skin, _tint ?? Color.white, pictures.Select(p => (p.Pixels, Rgb(p.Region.Tint), p.Region.Opacity)).ToList());
                    var texture = new Texture2D(width, height, TextureFormat.RGBA32, true, false) { name = "Pele com camadas", wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
                    texture.SetPixels32(result); texture.Apply(true, true); made[material] = texture;
                }
                if (this == null || generation != _layerGeneration) { foreach (var t in made.Values) Destroy(t); return; }

                Unpaint();
                foreach (var pair in made) { _painted[pair.Key] = pair.Value; Set(pair.Key, BaseMaps, pair.Value); if (_tint != null) SetColour(pair.Key, Color.white); }   // the colour is in the picture
                LayerPicturesShown = shown;
                var alphaChanged = !hidden.SetEquals(_alphaRegions) || masks.Count > 0 || _alphaMasks.Count > 0;
                _alphaRegions = hidden; _alphaMasks = masks;
                if (alphaChanged) { RebuildHidden(); ShapeDeformer.For(this).Rescan(); }
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException)) { Debug.LogWarning("[LifeVerse] camadas da pele: " + exception.Message); }
        }

        private static Color Rgb(string hex) { var (r, g, b) = BodyLayerRules.Rgb(hex); return new Color(r, g, b, 1f); }

        /// <summary>
        /// The skin with the layers over it, pixel by pixel (the same sum as <see cref="BodyLayerRules.Paint"/>): the skin in its colour, then each picture times its tint, laid over by
        /// its alpha times its opacity. Every array is the same size.
        /// </summary>
        public static Color32[] Composite(Color32[] skin, Color tint, IReadOnlyList<(Color32[] Pixels, Color Tint, float Opacity)> layers)
        {
            var result = new Color32[skin.Length];
            for (var i = 0; i < skin.Length; i++)
            {
                float r = skin[i].r / 255f * tint.r, g = skin[i].g / 255f * tint.g, b = skin[i].b / 255f * tint.b;
                foreach (var layer in layers)
                {
                    var p = layer.Pixels[i]; var a = Mathf.Clamp01(p.a / 255f * layer.Opacity); if (a <= 0f) continue;
                    r += (p.r / 255f * layer.Tint.r - r) * a; g += (p.g / 255f * layer.Tint.g - g) * a; b += (p.b / 255f * layer.Tint.b - b) * a;
                }
                result[i] = new Color32((byte)Mathf.RoundToInt(Mathf.Clamp01(r) * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(g) * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(b) * 255f), 255);
            }
            return result;
        }

        /// <summary>
        /// The pixels of any picture at a size: read directly when it can be and is that size, else drawn on the graphics card and read back (null without a graphics card: the layers
        /// then do not paint, and the alpha masks hide only whole regions).
        /// </summary>
        public static Color32[] Pixels(Texture source, int width, int height)
        {
            if (source == null) return null;
            if (source is Texture2D readable && readable.isReadable && readable.width == width && readable.height == height) { try { return readable.GetPixels32(); } catch (Exception) { } }
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return null;
            var target = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); var active = RenderTexture.active; Texture2D copy = null;
            try
            {
                Graphics.Blit(source, target); RenderTexture.active = target;
                copy = new Texture2D(width, height, TextureFormat.RGBA32, false, false); copy.ReadPixels(new Rect(0, 0, width, height), 0, 0, false); copy.Apply(false);
                return copy.GetPixels32();
            }
            finally { RenderTexture.active = active; RenderTexture.ReleaseTemporary(target); if (copy != null) { if (Application.isPlaying) Destroy(copy); else DestroyImmediate(copy); } }
        }

        /// <summary>Which triangles of a part of the skin the alpha masks hide (by the region of its material, and the UVs of its corners where a mask is see-through).</summary>
        public bool[] HiddenByAlpha(string materialName, int[] triangles, Vector2[] uvs)
        {
            var hidden = new bool[triangles.Length / 3]; if (!IsSkinMaterial(materialName ?? string.Empty)) return hidden;
            var region = SkinRules.RegionOfMaterial(materialName);
            if (_alphaRegions.Contains(region)) { for (var t = 0; t < hidden.Length; t++) hidden[t] = true; return hidden; }
            if (!_alphaMasks.TryGetValue(region, out var mask) || uvs == null || uvs.Length == 0) return hidden;
            for (var t = 0; t < hidden.Length; t++)
            {
                var a = triangles[t * 3]; var b = triangles[t * 3 + 1]; var c = triangles[t * 3 + 2]; if (a >= uvs.Length || b >= uvs.Length || c >= uvs.Length) continue;
                hidden[t] = mask.At(uvs[a]) < BodyLayerRules.AlphaCut && mask.At(uvs[b]) < BodyLayerRules.AlphaCut && mask.At(uvs[c]) < BodyLayerRules.AlphaCut;
            }
            return hidden;
        }

        /// <summary>Sets what the alpha masks hide without pictures (for the tests).</summary>
        public void SetAlphaForTests(IEnumerable<string> regions, Dictionary<string, AlphaMask> masks = null) { _alphaRegions = new HashSet<string>(regions ?? Array.Empty<string>()); _alphaMasks = masks ?? new Dictionary<string, AlphaMask>(); RebuildHidden(); }
    }
}
