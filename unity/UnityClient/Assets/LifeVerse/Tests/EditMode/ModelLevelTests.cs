using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using LifeVerse.Unity.World;
using NUnit.Framework;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>The stored levels of detail in the world: which one a distance asks for, what the island lists and how their files are had.</summary>
    public sealed class ModelLevelTests
    {
        [Test]
        public void TheDistanceChoosesTheLevel()
        {
            foreach (var (share, level) in new[] { (0f, 0), (.3f, 0), (.31f, 1), (.53f, 1), (.54f, 2), (.76f, 2), (.77f, 3), (1f, 3), (4f, 3) }) Assert.AreEqual(level, WorldObjects.LevelAt(share, .3f), "share " + share);
            Assert.AreEqual(1, WorldObjects.LevelAt(.15f, .1f), "the sooner the less detail is asked for");
            var all = new[] { 1, 2, 3 };
            Assert.AreEqual(3, WorldObjects.LevelFor(.9f, .3f, 0, all)); Assert.AreEqual(3, WorldObjects.LevelFor(.75f, .3f, 3, all), "a step back keeps the level"); Assert.AreEqual(2, WorldObjects.LevelFor(.6f, .3f, 3, all));
            Assert.AreEqual(2, WorldObjects.LevelFor(.75f, .3f, 0, all), "coming from near it is not held back"); Assert.AreEqual(1, WorldObjects.LevelFor(.29f, .3f, 1, all)); Assert.AreEqual(0, WorldObjects.LevelFor(.2f, .3f, 1, all));
            // of the stored ones, the nearest above what the distance asks for
            Assert.AreEqual(0, WorldObjects.LevelFor(.4f, .3f, 0, new[] { 3 })); Assert.AreEqual(0, WorldObjects.LevelFor(.65f, .3f, 0, new[] { 3 })); Assert.AreEqual(3, WorldObjects.LevelFor(.9f, .3f, 0, new[] { 3 }));
            Assert.AreEqual(1, WorldObjects.LevelFor(.9f, .3f, 0, new[] { 1 })); Assert.AreEqual(0, WorldObjects.LevelFor(.9f, .3f, 0, new int[0]));
        }

        private static string Hash(byte[] bytes) { using var sha = SHA256.Create(); return string.Concat(sha.ComputeHash(bytes).Select(x => x.ToString("x2"))); }

        private static string Manifest(Guid asset, params (string Role, byte[] Bytes)[] levels) =>
            "{\"assets\":[{\"assetId\":\"" + asset + "\",\"kind\":\"model\",\"hash\":\"" + Hash(new byte[] { 9 }) + "\",\"size\":1,\"mime\":\"model/gltf-binary\",\"distance\":500,\"levels\":["
            + string.Join(",", levels.Select(l => "{\"role\":\"" + l.Role + "\",\"hash\":\"" + Hash(l.Bytes) + "\",\"size\":" + l.Bytes.Length + "}")) + "]}]}";

        private static T Wait<T>(Func<Task<T>> start) => Task.Run(start).GetAwaiter().GetResult();

        [Test]
        public void TheListOfTheIslandSaysWhichLevelsThereAre()
        {
            var asset = Guid.NewGuid(); var low = Encoding.ASCII.GetBytes("low"); var medium = Encoding.ASCII.GetBytes("medium");
            var found = AssetPreloader.ParseLevels(Manifest(asset, ("lod_low", low), ("lod_medium", medium)));
            CollectionAssert.AreEqual(new[] { 1, 2 }, found[asset].Select(l => l.Level)); Assert.AreEqual(Hash(low), found[asset][1].Hash); Assert.AreEqual(3, found[asset][1].Size);
            Assert.AreEqual(0, AssetPreloader.ParseLevels(Manifest(asset))[asset].Count);
            var odd = AssetPreloader.ParseLevels("{\"assets\":[{\"assetId\":\"" + asset + "\",\"kind\":\"model\",\"levels\":[{\"role\":\"lod_high\",\"hash\":\"" + Hash(low) + "\"},{\"role\":\"lod_low\",\"hash\":\"../x\"},7]},{\"assetId\":\"x\"},{\"assetId\":\"" + Guid.NewGuid() + "\",\"kind\":\"texture\"}]}");
            Assert.AreEqual(1, odd.Count); Assert.AreEqual(0, odd[asset].Count, "what is not a level is not taken");
            foreach (var bad in new[] { "", "[]", "{}", "nada" }) Assert.AreEqual(0, AssetPreloader.ParseLevels(bad).Count);
        }

        [Test]
        public void ALevelIsAskedOnceCheckedAndKeptOnDisk()
        {
            var folder = Path.Combine(Path.GetTempPath(), "lv-levels-" + Guid.NewGuid().ToString("N"));
            try
            {
                var asset = Guid.NewGuid(); var low = Encoding.ASCII.GetBytes("the low level"); var asked = new List<string>(); var gate = new TaskCompletionSource<byte[]>();
                var preload = new AssetPreloader(folder, a => Task.FromResult<byte[]>(null)) { DownloadLevel = (a, level) => { asked.Add(level); return gate.Task; }, ReadManifest = () => Task.FromResult((200, "{}")) };
                Wait(() => preload.Essentials(200, Manifest(asset, ("lod_low", low))));
                CollectionAssert.AreEqual(new[] { 2 }, Wait(() => preload.LevelsOf(asset)));
                var first = preload.LoadLevel(asset, 2); var second = preload.LoadLevel(asset, 2); Assert.AreSame(first, second, "one download however many ask"); gate.SetResult(low);
                CollectionAssert.AreEqual(low, Wait(() => first)); CollectionAssert.AreEqual(new[] { "low" }, asked);
                CollectionAssert.AreEqual(low, Wait(() => preload.LoadLevel(asset, 2))); Assert.AreEqual(1, asked.Count, "from the disk now"); Assert.IsTrue(File.Exists(Path.Combine(folder, Hash(low) + ".bin")));
                Assert.IsNull(Wait(() => preload.LoadLevel(asset, 3))); Assert.IsNull(Wait(() => preload.LoadLevel(Guid.NewGuid(), 2)));
                var liar = new AssetPreloader(folder, a => Task.FromResult<byte[]>(null)) { DownloadLevel = (a, level) => Task.FromResult(Encoding.ASCII.GetBytes("something else")), ReadManifest = () => Task.FromResult((200, "{}")) };
                var other = Encoding.ASCII.GetBytes("never kept"); Wait(() => liar.Essentials(200, Manifest(asset, ("lod_medium", other))));
                Assert.IsNull(Wait(() => liar.LoadLevel(asset, 1)), "bytes that are not the ones announced"); Assert.AreEqual(1, liar.Refused); Assert.IsFalse(File.Exists(Path.Combine(folder, Hash(other) + ".bin")));
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        }

        [Test]
        public void AModelPlacedAfterTheEntryMakesTheListBeReadAgainButNotAllTheTime()
        {
            var asset = Guid.NewGuid(); var late = Guid.NewGuid(); var reads = 0; var listed = "{\"assets\":[]}"; var now = new DateTime(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc);
            var preload = new AssetPreloader(Path.GetTempPath(), a => Task.FromResult<byte[]>(null)) { DownloadLevel = (a, level) => Task.FromResult<byte[]>(null), ReadManifest = () => { reads++; return Task.FromResult((200, listed)); }, Now = () => now };
            Wait(() => preload.Essentials(200, Manifest(asset, ("lod_medium", new byte[] { 1 }))));
            CollectionAssert.AreEqual(new[] { 1 }, Wait(() => preload.LevelsOf(asset))); Assert.AreEqual(0, reads);
            Assert.IsNull(Wait(() => preload.LevelsOf(late)), "not listed yet: unknown"); Assert.AreEqual(1, reads);
            Assert.IsNull(Wait(() => preload.LevelsOf(late))); Assert.AreEqual(1, reads, "not again so soon");
            listed = Manifest(late, ("lod_lowest", new byte[] { 2 })); now = now.AddSeconds(AssetPreloader.RefreshSeconds + 1);
            CollectionAssert.AreEqual(new[] { 3 }, Wait(() => preload.LevelsOf(late))); Assert.AreEqual(2, reads);
            var without = new AssetPreloader(Path.GetTempPath(), a => Task.FromResult<byte[]>(null));
            Assert.AreEqual(0, Wait(() => without.LevelsOf(late)).Count, "with no way to have them there are none");
        }
    }
}
