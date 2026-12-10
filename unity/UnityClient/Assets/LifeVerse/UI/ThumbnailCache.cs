using System;
using System.Collections.Generic;
using LifeVerse.Unity.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>A small cache that keeps the last <see cref="Capacity"/> values used and lets go of the oldest (with <see cref="Evicted"/>, to free what it holds).</summary>
    public sealed class LruCache<TKey, TValue>
    {
        private readonly Dictionary<TKey, LinkedListNode<(TKey Key, TValue Value)>> _map = new Dictionary<TKey, LinkedListNode<(TKey, TValue)>>();
        private readonly LinkedList<(TKey Key, TValue Value)> _order = new LinkedList<(TKey, TValue)>();
        public readonly int Capacity; public Action<TValue> Evicted;
        public LruCache(int capacity) { Capacity = Math.Max(1, capacity); }
        public int Count => _map.Count;

        public bool TryGet(TKey key, out TValue value)
        {
            if (_map.TryGetValue(key, out var node)) { _order.Remove(node); _order.AddFirst(node); value = node.Value.Value; return true; }
            value = default; return false;
        }

        public void Put(TKey key, TValue value)
        {
            if (_map.TryGetValue(key, out var old)) { _order.Remove(old); _map.Remove(key); if (!Equals(old.Value.Value, value)) Evicted?.Invoke(old.Value.Value); }
            _map[key] = _order.AddFirst((key, value));
            while (_map.Count > Capacity) { var last = _order.Last; _order.RemoveLast(); _map.Remove(last.Value.Key); Evicted?.Invoke(last.Value.Value); }
        }

        public void Clear() { foreach (var entry in _order) Evicted?.Invoke(entry.Value); _order.Clear(); _map.Clear(); }
    }

    /// <summary>
    /// The small pictures of the textures and photos of the inventory: read once from <c>/api/v1/assets/{id}/download</c>, made small (at most <see cref="Side"/> pixels) and kept for the next time
    /// the item is picked, in this window or another one. Several asks for the same picture while it is on its way make one download.
    /// </summary>
    public static class ThumbnailCache
    {
        public const int Side = 128, Capacity = 64; public const long MaxBytes = 8L * 1024 * 1024;
        private static readonly LruCache<Guid, Texture2D> Kept = new LruCache<Guid, Texture2D>(Capacity) { Evicted = t => { if (t != null) UnityEngine.Object.Destroy(t); } };
        private static readonly Dictionary<Guid, List<Action<Texture2D>>> Coming = new Dictionary<Guid, List<Action<Texture2D>>>();
        private static readonly Dictionary<Guid, float> Since = new Dictionary<Guid, float>();
        private static readonly HashSet<Guid> Failed = new HashSet<Guid>();
        /// <summary>How many pictures were downloaded and how many came from the cache (for the checks).</summary>
        public static int Downloads { get; private set; }
        public static int Hits { get; private set; }
        public static int Count => Kept.Count;

        /// <summary>Whether an item has a picture worth showing small: a texture or a photo, not too heavy.</summary>
        public static bool Wanted(string category, string mime, long size) => (category is "textures" or "photos" || (mime ?? "").StartsWith("image/", StringComparison.Ordinal)) && size <= MaxBytes;

        /// <summary>Gives the small picture of an asset (null when it cannot be read); from the cache when it is there.</summary>
        public static void Get(VisualElement host, IslandEntryClient api, Guid asset, Action<Texture2D> then)
        {
            if (asset == Guid.Empty || api == null || host == null) { then(null); return; }
            if (Kept.TryGet(asset, out var kept) && kept != null) { Hits++; then(kept); return; }
            if (Failed.Contains(asset)) { then(null); return; }
            if (Coming.TryGetValue(asset, out var waiting) && Time.realtimeSinceStartup - Since[asset] < 30f) { waiting.Add(then); return; }   // a download whose window closed before it arrived is asked again
            Coming[asset] = waiting ?? new List<Action<Texture2D>>(); Coming[asset].Add(then); Since[asset] = Time.realtimeSinceStartup; Downloads++;
            var download = api.GetBytesAsync("/api/v1/assets/" + asset + "/download").ContinueWith(task => task.Status == System.Threading.Tasks.TaskStatus.RanToCompletion && task.Result.Status == 200 ? task.Result.Bytes : null);
            host.Then(download, bytes => Arrived(asset, bytes));
        }

        private static void Arrived(Guid asset, byte[] bytes)
        {
            Texture2D small = null;
            if (bytes != null && bytes.Length > 0)
            {
                var full = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (Pictures.Load(full, bytes)) small = Shrink(full, Side); if (small != full) UnityEngine.Object.Destroy(full);
            }
            if (small != null) Kept.Put(asset, small); else Failed.Add(asset);
            if (!Coming.TryGetValue(asset, out var waiting)) return; Coming.Remove(asset); Since.Remove(asset);
            foreach (var then in waiting) { try { then(small); } catch (Exception e) { Debug.LogException(e); } }
        }

        /// <summary>A copy at most <paramref name="side"/> pixels wide and high (the same texture when it is already small).</summary>
        public static Texture2D Shrink(Texture2D full, int side)
        {
            if (full.width <= side && full.height <= side) return full;
            var scale = Mathf.Min((float)side / full.width, (float)side / full.height); int w = Mathf.Max(1, Mathf.RoundToInt(full.width * scale)), h = Mathf.Max(1, Mathf.RoundToInt(full.height * scale));
            var pixels = new Color32[w * h];   // on the processor: a picture just read is readable, and this needs no graphics card (the self-check and the tests run without one)
            for (var y = 0; y < h; y++) for (var x = 0; x < w; x++) pixels[y * w + x] = full.GetPixelBilinear((x + .5f) / w, (y + .5f) / h);
            var small = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp }; small.SetPixels32(pixels); small.Apply(false, true); return small;
        }

        /// <summary>Lets go of every picture (leaving the account).</summary>
        public static void Clear() { Kept.Clear(); Failed.Clear(); }
    }
}
