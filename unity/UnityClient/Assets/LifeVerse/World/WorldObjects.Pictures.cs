using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using LifeVerse.Unity.World.Webp;
using UnityEngine;
using UnityEngine.Networking;

namespace LifeVerse.Unity.World
{
    /// <summary>
    /// The pictures of the objects (LIRSS, texture streaming). Each picture file is read once, away from the game's thread (Unity's own decoder of web requests for PNG and JPEG, ours for
    /// WebP), shrunk to at most <see cref="MaxTextureSize"/>, given its mipmaps and, for colours, compressed (BC1/BC3), also away from the game's thread. It is kept twice: a small copy
    /// (at most 256 pixels, always there once read) and the full one, only while some object shows it large on screen. A full picture nobody looked at closely for
    /// <see cref="KeepFullSeconds"/> goes back to its small copy, and when the full ones pass <see cref="PictureBudgetMb"/> the least seen go back first. Faces that use the same file share it.
    /// </summary>
    public sealed partial class WorldObjects
    {
        public enum PictureKind { Colour, Data, Mask }

        /// <summary>From this share of the screen's height an object asks for the full pictures of its faces.</summary>
        public static float FullShare = .05f;
        /// <summary>Seconds a full picture stays after it was last needed.</summary>
        public static float KeepFullSeconds = 15f;
        /// <summary>What the full pictures may take in memory (megabytes), by the graphics preset.</summary>
        public static float PictureBudgetMb = 1536f;
        public static float PictureBudgetOf(int preset) => preset <= 0 ? 512f : preset == 1 ? 1024f : preset == 2 ? 1536f : 2048f;
        /// <summary>Colours compressed (BC1/BC3): four to eight times lighter; normal maps are kept as they are.</summary>
        public static bool CompressPictures = true;
        /// <summary>How many pictures may be read at once, and how many may be handed to the graphics card in one frame.</summary>
        public const int PicturesReadAtOnce = 3, PicturesUploadedPerFrame = 2;

        private sealed class Picture
        {
            public Guid Asset; public PictureKind Kind; public Texture2D Small, Full; public bool Reading, Failed; public PictureWork.Result Ready;
            public float Want, WantedFullAt = float.NegativeInfinity, WantedAt, RetryAt; public bool Keep; public long FullBytes, SmallBytes;
            /// <summary>The world that asked for it last: its loader reads the file (another world, say a closed preview, may no longer reach it). A destroyed one counts as none.</summary>
            public WorldObjects Owner;
            public readonly List<(Material Material, Action<Texture> Apply)> Slots = new List<(Material, Action<Texture>)>();
            public Texture2D Best => Full != null ? Full : Small;
        }

        private static readonly Dictionary<(Guid, PictureKind), Picture> Pictures_ = new Dictionary<(Guid, PictureKind), Picture>();
        private static readonly Dictionary<Material, List<Picture>> PicturesOfMaterial = new Dictionary<Material, List<Picture>>();
        private int _picturesReading;
        public int TexturesApplied { get; private set; }

        // ---- what the panel shows ----
        public static int PicturesKnown => Pictures_.Count;
        public static int PicturesFull => Pictures_.Values.Count(p => p.Full != null);
        public static int PicturesReading => Pictures_.Values.Count(p => p.Reading);
        public static int PicturesWaiting => Pictures_.Values.Count(p => !p.Reading && p.Ready == null && p.Best == null && !p.Failed);
        public static double PictureMegabytes => Pictures_.Values.Sum(p => p.FullBytes + p.SmallBytes) / 1048576.0;
        public static double FullPictureMegabytes => Pictures_.Values.Sum(p => p.FullBytes) / 1048576.0;
        /// <summary>The full size (in pixels) the picture of an asset is shown with now, 0 when only the small copy (tests).</summary>
        public static int ShownSizeOf(Guid asset, PictureKind kind = PictureKind.Colour) => Pictures_.TryGetValue((asset, kind), out var p) && p.Best != null ? Mathf.Max(p.Best.width, p.Best.height) : 0;
        public static bool HasFull(Guid asset, PictureKind kind = PictureKind.Colour) => Pictures_.TryGetValue((asset, kind), out var p) && p.Full != null;

        /// <summary>A picture for a light (a projector): always full, given once it arrives.</summary>
        private void Fetch(Guid asset, bool srgb, Action<Texture2D> apply) => Use(asset, srgb ? PictureKind.Colour : PictureKind.Data, null, texture => apply(texture as Texture2D), true);

        /// <summary>A material shows a picture: what is there now is given at once (small or full), the rest when it arrives or changes.</summary>
        private void Use(Guid asset, PictureKind kind, Material material, Action<Texture> apply, bool keep = false)
        {
            keep |= _buildingPackage;   // the parts of a package (worn on the body or on the screen) are not objects of the world: nothing would ever ask for their pictures
            if (!Pictures_.TryGetValue((asset, kind), out var picture)) Pictures_[(asset, kind)] = picture = new Picture { Asset = asset, Kind = kind };
            picture.Slots.Add((material, apply)); picture.Keep |= keep;
            if (picture.Owner != this) { picture.Owner = this; picture.RetryAt = 0f; picture.Failed = false; }   // another world may have failed to reach the file: this one tries with its own loader
            if (material != null) { if (!PicturesOfMaterial.TryGetValue(material, out var list)) PicturesOfMaterial[material] = list = new List<Picture>(); if (!list.Contains(picture)) list.Add(picture); }
            if (picture.Best != null) { apply(picture.Best); TexturesApplied++; }
            if (keep) picture.WantedFullAt = float.PositiveInfinity;
        }

        /// <summary>The objects in view say how large their pictures are on screen (called with the culling, four times a second).</summary>
        private void WantPictures(Entry entry, float share, bool pinned)
        {
            foreach (var renderer in entry.Renderers)
            {
                if (renderer == null || !renderer.enabled) continue;
                foreach (var material in renderer.sharedMaterials)
                    if (material != null && PicturesOfMaterial.TryGetValue(material, out var list))
                        foreach (var picture in list) { picture.Want = Mathf.Max(picture.Want, pinned ? 1f : share); picture.WantedAt = Time.realtimeSinceStartup; if (pinned || share >= FullShare) picture.WantedFullAt = Time.realtimeSinceStartup; }
            }
        }

        /// <summary>Starts the reads the pictures need (the largest on screen first), hands what was read to the graphics card a few per frame and sends back to the small copy what is no longer seen closely.</summary>
        private void TickPictures()
        {
            if (Pictures_.Count == 0 || AssetLoader == null) return;
            var now = Time.realtimeSinceStartup; var uploaded = 0;
            if (now >= _slotsPrunedAt) { _slotsPrunedAt = now + 2f; PruneSlots(); }
            foreach (var picture in Pictures_.Values) if (picture.Ready != null && uploaded < PicturesUploadedPerFrame) { Upload(picture); uploaded++; }
            if (_picturesReading < PicturesReadAtOnce)
            {
                // nothing yet: read; small only but asked for closely: read again for the full one
                var next = Pictures_.Values.Where(p => (p.Owner == this || p.Owner == null) && !p.Reading && !p.Failed && p.Ready == null && p.Slots.Count > 0 && now >= p.RetryAt && (p.Best == null || p.Full == null && now - p.WantedFullAt < 1f))
                    .OrderByDescending(p => p.Best == null ? 2f + p.Want : p.Want).Take(PicturesReadAtOnce - _picturesReading).ToList();
                foreach (var picture in next) _ = ReadPicture(picture);
            }
            // full ones no longer looked at closely, and the least seen when over the budget, go back to their small copy
            var budget = (long)(PictureBudgetMb * 1048576f); long total = 0;
            foreach (var picture in Pictures_.Values) total += picture.FullBytes;
            foreach (var picture in Pictures_.Values.Where(p => p.Full != null && !p.Keep).OrderBy(p => p.WantedFullAt).ToList())
            {
                var stale = now - picture.WantedFullAt > KeepFullSeconds;
                if (!stale && total <= budget) break;
                if (picture.Small == null) continue;   // without a small copy the full one is all there is
                total -= picture.FullBytes; DropFull(picture);
            }
            foreach (var picture in Pictures_.Values) picture.Want = 0f;
        }

        /// <summary>Leaving the island: every full picture goes back to its small copy (the next island may never show it).</summary>
        private static float _slotsPrunedAt;

        /// <summary>Faces whose material is gone (the object was removed, the world closed) stop being given pictures; a picture nobody shows any more is let go.</summary>
        private static void PruneSlots()
        {
            foreach (var material in PicturesOfMaterial.Keys.Where(m => m == null).ToList()) PicturesOfMaterial.Remove(material);
            foreach (var pair in Pictures_.ToList())
            {
                var picture = pair.Value; picture.Slots.RemoveAll(s => !ReferenceEquals(s.Material, null) && s.Material == null);
                if (picture.Slots.Count > 0 || picture.Keep || picture.Reading || picture.Ready != null) continue;
                Pictures_.Remove(pair.Key); var full = picture.Full; if (full != null && full != picture.Small) Discard(full); if (picture.Small != null) Discard(picture.Small);
            }
        }

        private void ForgetFullPictures() { foreach (var picture in Pictures_.Values.ToList()) if (picture.Full != null && !picture.Keep && picture.Small != null) DropFull(picture); }

        private void DropFull(Picture picture)
        {
            var full = picture.Full; picture.Full = null; picture.FullBytes = 0;
            foreach (var (_, apply) in picture.Slots) apply(picture.Small);
            if (full != null && full != picture.Small) Discard(full);
        }

        private async Task ReadPicture(Picture picture)
        {
            picture.Reading = true; _picturesReading++;
            try
            {
                var loader = AssetLoader; if (loader == null) return; var bytes = await loader(picture.Asset); if (bytes == null || bytes.Length < 12) { picture.Failed = picture.Best == null; return; }
                var (rgba, width, height) = await Decode(picture.Asset, bytes);
                if (rgba == null) { picture.Failed = picture.Best == null; return; }
                var orm = picture.Kind == PictureKind.Mask; var compress = CompressPictures && picture.Kind == PictureKind.Colour;
                picture.Ready = await Task.Run(() => PictureWork.Prepare(rgba, width, height, MaxTextureSize, orm, compress));
            }
            catch (Exception exception) { Debug.LogWarning("[LifeVerse] textura " + picture.Asset + ": " + exception.Message); picture.Failed = picture.Best == null; }
            finally { picture.Reading = false; _picturesReading--; if (picture.Ready == null) picture.RetryAt = Time.realtimeSinceStartup + 30f; }   // a failed read is not tried again every frame
        }

        /// <summary>The pixels of a picture file (RGBA, the bottom row first), read away from the game's thread; null when it is not a picture that can be read.</summary>
        private static async Task<(byte[] Rgba, int Width, int Height)> Decode(Guid asset, byte[] bytes)
        {
            if (WebpDecoder.IsWebp(bytes))
            {
                var picture = await Task.Run(() => WebpDecoder.Decode(bytes)); if (picture == null) return (null, 0, 0);
                return (await Task.Run(() => PictureWork.Flip(picture.Pixels, picture.Width, picture.Height)), picture.Width, picture.Height);
            }
            // PNG and JPEG: Unity's reader of web requests works outside the game's thread; it reads a file, so the bytes go to one first
            var folder = Path.Combine(WorldJoin.CacheFolder, "pictures"); var path = Path.Combine(folder, asset.ToString("N") + ".img");
            await Task.Run(() => { Directory.CreateDirectory(folder); if (!File.Exists(path) || new FileInfo(path).Length != bytes.Length) { var part = path + ".part"; File.WriteAllBytes(part, bytes); if (File.Exists(path)) File.Delete(path); File.Move(part, path); } });
            using var request = UnityWebRequestTexture.GetTexture(new Uri(path).AbsoluteUri, new DownloadedTextureParams { mipmapChain = false, readable = true, linearColorSpace = false });
            var operation = request.SendWebRequest(); while (!operation.isDone) await Task.Yield();
            if (request.result != UnityWebRequest.Result.Success) return (null, 0, 0);
            var texture = DownloadHandlerTexture.GetContent(request); if (texture == null) return (null, 0, 0);
            try
            {
                var raw = texture.GetRawTextureData<byte>().ToArray(); var format = texture.format.ToString(); int w = texture.width, h = texture.height;
                var rgba = await Task.Run(() => PictureWork.ToRgba(raw, w, h, format));
                if (rgba == null) { var pixels = texture.GetPixels32(); rgba = new byte[pixels.Length * 4]; for (var i = 0; i < pixels.Length; i++) { rgba[i * 4] = pixels[i].r; rgba[i * 4 + 1] = pixels[i].g; rgba[i * 4 + 2] = pixels[i].b; rgba[i * 4 + 3] = pixels[i].a; } }
                return (rgba, w, h);
            }
            finally { Discard(texture); }
        }

        private static TextureFormat FormatOf(PictureWork.Packing packing) => packing == PictureWork.Packing.Bc1 ? TextureFormat.DXT1 : packing == PictureWork.Packing.Bc3 ? TextureFormat.DXT5 : TextureFormat.RGBA32;

        private static Texture2D Make(PictureWork.Result ready, int fromLevel, bool linear)
        {
            var levels = ready.Levels - fromLevel; var start = ready.Offsets[fromLevel];
            var texture = new Texture2D(ready.LevelWidths[fromLevel], ready.LevelHeights[fromLevel], FormatOf(ready.Packing), levels, linear) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            var data = new byte[ready.Data.Length - start]; Buffer.BlockCopy(ready.Data, start, data, 0, data.Length);
            texture.LoadRawTextureData(data); texture.Apply(false, true);   // no copy kept on the processor
            return texture;
        }

        /// <summary>Hands a read picture to the graphics card: the small copy always, the full one when it is wanted closely now.</summary>
        private void Upload(Picture picture)
        {
            var ready = picture.Ready; picture.Ready = null; var linear = picture.Kind != PictureKind.Colour; var now = Time.realtimeSinceStartup;
            try
            {
                var wantFull = picture.Keep || now - picture.WantedFullAt < KeepFullSeconds || ready.SmallLevel == 0;
                if (picture.Small == null)
                {
                    if (ready.SmallLevel == 0) { picture.Small = Make(ready, 0, linear); picture.SmallBytes = ready.Data.Length; }   // a small picture: one copy is both
                    else { picture.Small = Make(ready, ready.SmallLevel, linear); picture.SmallBytes = ready.Data.Length - ready.Offsets[ready.SmallLevel]; }
                }
                if (wantFull && ready.SmallLevel > 0 && picture.Full == null) { picture.Full = Make(ready, 0, linear); picture.FullBytes = ready.Data.Length; }
                foreach (var (_, apply) in picture.Slots) { apply(picture.Best); TexturesApplied++; }
            }
            catch (Exception exception) { Debug.LogWarning("[LifeVerse] textura " + picture.Asset + ": " + exception.Message); }
        }

        /// <summary>Reads every picture still missing right away and hands them over (tests and photos).</summary>
        public async Task PicturesSettled(float seconds = 20f)
        {
            var end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end && Pictures_.Values.Any(p => p.Reading || p.Ready != null || p.Slots.Count > 0 && p.Best == null && !p.Failed)) { TickPictures(); await Task.Yield(); }
        }
    }
}
