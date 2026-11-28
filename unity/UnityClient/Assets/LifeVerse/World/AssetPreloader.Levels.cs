using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using LifeVerse.Shared.Building;
using LifeVerse.Shared.Loading;

namespace LifeVerse.Unity.World
{
    public sealed partial class AssetPreloader
    {
        /// <summary>One stored level of a model as the island lists it: which (1 medium, 2 low, 3 lowest), the hash that proves its bytes and its size.</summary>
        public sealed class LevelFile
        {
            public readonly int Level; public readonly string Hash; public readonly long Size;
            public LevelFile(int level, string hash, long size) { Level = level; Hash = hash; Size = size; }
        }

        /// <summary>The seconds between two readings of the island's list made because of a model it had not listed.</summary>
        public const double RefreshSeconds = 10;

        private readonly Dictionary<Guid, IReadOnlyList<LevelFile>> _levels = new Dictionary<Guid, IReadOnlyList<LevelFile>>();
        private readonly Dictionary<(Guid, int), Task<byte[]>> _coming = new Dictionary<(Guid, int), Task<byte[]>>();
        private Task _refreshing; private DateTime _refreshed = DateTime.MinValue;
        /// <summary>Downloads one level of a model by its word ("medium"); without it the island's models have only their own file.</summary>
        public Func<Guid, string, Task<byte[]>> DownloadLevel;
        /// <summary>Reads the island's list again (the status and the body), for a model placed after the entry.</summary>
        public Func<Task<(int Status, string Body)>> ReadManifest;
        /// <summary>The time, replaced by the tests.</summary>
        public Func<DateTime> Now = () => DateTime.UtcNow;
        public int LevelDownloads { get; private set; }

        /// <summary>The levels each model of the island's list has (an empty list for a model that has none).</summary>
        public static Dictionary<Guid, IReadOnlyList<LevelFile>> ParseLevels(string json)
        {
            var found = new Dictionary<Guid, IReadOnlyList<LevelFile>>();
            try
            {
                using var document = JsonDocument.Parse(json);
                if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return found;
                foreach (var item in assets.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("assetId", out var id) || !Guid.TryParse(id.GetString(), out var asset) || !item.TryGetProperty("kind", out var kind) || kind.GetString() != "model") continue;
                    var levels = new List<LevelFile>();
                    if (item.TryGetProperty("levels", out var list) && list.ValueKind == JsonValueKind.Array)
                        foreach (var level in list.EnumerateArray())
                        {
                            if (level.ValueKind != JsonValueKind.Object) continue;
                            var index = level.TryGetProperty("role", out var role) && role.ValueKind == JsonValueKind.String ? ModelLevels.IndexOf(role.GetString()) : -1;
                            var hash = level.TryGetProperty("hash", out var h) && h.ValueKind == JsonValueKind.String ? h.GetString() ?? "" : "";
                            if (index < 0 || hash.Length != 64 || !hash.All(Uri.IsHexDigit) || levels.Any(l => l.Level == index + 1)) continue;
                            levels.Add(new LevelFile(index + 1, hash.ToLowerInvariant(), level.TryGetProperty("size", out var s) && s.ValueKind == JsonValueKind.Number ? s.GetInt64() : 0));
                        }
                    found[asset] = levels.OrderBy(l => l.Level).ToList();
                }
            }
            catch (Exception exception) when (exception is JsonException || exception is InvalidOperationException) { }
            return found;
        }

        private void KeepLevels(string manifest) { foreach (var pair in ParseLevels(manifest)) _levels[pair.Key] = pair.Value; }

        /// <summary>
        /// The stored levels of a model (1 medium, 2 low, 3 lowest): empty when it has none, null when the island has not said yet (a model placed a moment ago): ask again later.
        /// </summary>
        public async Task<IReadOnlyList<int>> LevelsOf(Guid asset)
        {
            if (!_levels.TryGetValue(asset, out var known))
            {
                if (DownloadLevel == null || ReadManifest == null) return Array.Empty<int>();
                if (_refreshing == null || _refreshing.IsCompleted && (Now() - _refreshed).TotalSeconds >= RefreshSeconds) _refreshing = Refresh();
                await _refreshing;
                if (!_levels.TryGetValue(asset, out known)) return null;
            }
            return DownloadLevel == null ? Array.Empty<int>() : known.Select(l => l.Level).ToList();
        }

        private async Task Refresh()
        {
            _refreshed = Now();
            try { var (status, body) = await ReadManifest(); if (status >= 200 && status < 300) KeepLevels(body); }
            catch (Exception exception) when (!(exception is OutOfMemoryException)) { LastError = "Não foi possível reler a lista de recursos da ilha."; }
        }

        /// <summary>The file of a stored level, from the disk when it is there and right, otherwise from the platform (one download however many ask). Null when it cannot be had.</summary>
        public Task<byte[]> LoadLevel(Guid asset, int level)
        {
            var file = _levels.TryGetValue(asset, out var list) ? list.FirstOrDefault(l => l.Level == level) : null;
            if (file == null || DownloadLevel == null) return Task.FromResult<byte[]>(null);
            var kept = TryRead(file.Hash); if (kept != null) { CacheHits++; return Task.FromResult(kept); }
            if (_coming.TryGetValue((asset, level), out var under) && !under.IsCompleted) return under;
            return _coming[(asset, level)] = Fetch(asset, file);
        }

        private async Task<byte[]> Fetch(Guid asset, LevelFile file)
        {
            byte[] bytes;
            try { bytes = await DownloadLevel(asset, ModelLevels.Names[file.Level - 1]); } catch (Exception exception) when (!(exception is OutOfMemoryException)) { return null; }
            if (bytes == null || bytes.Length == 0) return null;
            // bytes that are not what the island announced are not shown
            if (!AssetPlanner.HashMatches(file.Hash, bytes)) { Refused++; return null; }
            LevelDownloads++; Write(file.Hash, bytes); return bytes;
        }
    }
}
