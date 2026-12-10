using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using LifeVerse.Unity.UI;
using NUnit.Framework;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>Phase 6 of the inventory: the tree as data (a list draws only the lines on screen), its speed with thousands of items, and the cache of small pictures.</summary>
    public sealed class InventoryTreePerformanceTests
    {
        private static TreeLine Row(Guid id, string kind = "item") => new TreeLine { Id = id, Kind = kind, Label = "x" };

        [Test]
        public void TheLinesComeInTheOrderTheyAreSeen_FoldersBeforeWhatTheyHold()
        {
            var model = new TreeModel(); Guid a = Guid.NewGuid(), b = Guid.NewGuid(), inA = Guid.NewGuid(), loose = Guid.NewGuid();
            model.Root.Add(Row(a, "folder")); var underA = model.Root.Part(); model.Root.Add(Row(b, "folder")); model.Root.Part(); var rest = model.Root.Part();
            rest.Add(Row(loose)); underA.Add(Row(inA));   // answers arrive in any order; the place is kept by the part
            var flat = new List<TreeLine>(); model.Flatten(flat);
            CollectionAssert.AreEqual(new[] { a, inA, b, loose }, flat.Select(l => l.Id).ToArray());
        }

        [Test]
        public void AClosedFolderForgetsItsRows_AndAnAnswerStillComingForItLandsNowhere()
        {
            var model = new TreeModel(); var folder = Guid.NewGuid(); model.Root.Add(Row(folder, "folder")); var under = model.Root.Part();
            var item = Guid.NewGuid(); under.Add(Row(item)); model.Kinds[item] = "item"; model.Kinds[folder] = "folder";
            var gone = model.Forget(under); var fresh = under.Renew();
            CollectionAssert.AreEqual(new[] { item }, gone); Assert.IsFalse(model.Kinds.ContainsKey(item)); Assert.IsTrue(model.Kinds.ContainsKey(folder));
            Assert.IsFalse(under.Alive); Assert.IsTrue(fresh.Alive); under.Add(Row(Guid.NewGuid()));   // late answer for the closed folder
            var flat = new List<TreeLine>(); model.Flatten(flat); Assert.AreEqual(1, flat.Count);
            model.Dead = true; Assert.IsFalse(fresh.Alive, "a model drawn again stops taking answers");
        }

        [Test]
        public void ClosingRoupaAtualKeepsTheSameItemInItsFolder()
        {
            var model = new TreeModel(); var layer = Guid.NewGuid(); var folder = model.Root.Part(); var outfit = model.Root.Part();
            folder.Add(Row(layer, "item")); model.Kinds[layer] = "item";   // the tattoo in its folder, and the same tattoo worn, listed in «Roupa atual»
            outfit.Add(Row(layer, "worn"));
            CollectionAssert.IsEmpty(model.Forget(outfit)); Assert.AreEqual("item", model.Kinds[layer], "closing «Roupa atual» does not forget the item that stays in its folder");
            CollectionAssert.AreEqual(new[] { layer }, model.Forget(folder)); Assert.IsFalse(model.Kinds.ContainsKey(layer));
        }

        [Test]
        public void ThousandsOfItemsBecomeLinesQuickly_AndChangesAreCounted()
        {
            var model = new TreeModel(); var before = model.Version; var watch = Stopwatch.StartNew();
            for (var f = 0; f < 50; f++)
            {
                model.Root.Add(Row(Guid.NewGuid(), "folder")); var part = model.Root.Part();
                for (var i = 0; i < 200; i++) part.Add(Row(Guid.NewGuid()));   // 50 open folders of 200 items: 10 050 lines
            }
            var flat = new List<TreeLine>(); model.Flatten(flat); watch.Stop();
            Assert.AreEqual(50 * 201, flat.Count); Assert.Greater(model.Version, before);
            Assert.Less(watch.ElapsedMilliseconds, 500, "10 mil linhas se ordenam em menos de meio segundo: " + watch.ElapsedMilliseconds + " ms");
            watch.Restart(); for (var i = 0; i < 20; i++) model.Flatten(flat); watch.Stop();
            Assert.Less(watch.ElapsedMilliseconds / 20.0, 25.0, "ordenar de novo as 10 mil linhas leva menos de 25 ms: " + watch.ElapsedMilliseconds / 20.0 + " ms");
        }

        [Test]
        public void ALineThatIsNotARowMakesItsElementOnceAndKeepsIt()
        {
            var made = 0; var line = new TreeLine { Custom = () => { made++; return new UnityEngine.UIElements.Label("Ver mais"); } };
            Assert.IsFalse(line.IsRow); line.Made ??= line.Custom(); line.Made ??= line.Custom(); Assert.AreEqual(1, made);
        }

        [Test]
        public void TheSmallCacheKeepsTheLastUsedAndLetsGoOfTheOldest()
        {
            var freed = new List<int>(); var cache = new LruCache<string, int>(3) { Evicted = freed.Add };
            cache.Put("a", 1); cache.Put("b", 2); cache.Put("c", 3); Assert.IsTrue(cache.TryGet("a", out var a)); Assert.AreEqual(1, a);   // "a" was used: "b" is now the oldest
            cache.Put("d", 4); CollectionAssert.AreEqual(new[] { 2 }, freed); Assert.IsFalse(cache.TryGet("b", out _)); Assert.AreEqual(3, cache.Count);
            cache.Put("a", 10); CollectionAssert.AreEqual(new[] { 2, 1 }, freed, "a new value for a key frees the old one"); Assert.IsTrue(cache.TryGet("a", out var again)); Assert.AreEqual(10, again);
            cache.Clear(); Assert.AreEqual(0, cache.Count); Assert.AreEqual(5, freed.Count);
        }

        [Test]
        public void OnlyTexturesAndPhotosNotTooHeavyHaveASmallPicture()
        {
            Assert.IsTrue(ThumbnailCache.Wanted("textures", "", 1000)); Assert.IsTrue(ThumbnailCache.Wanted("photos", "image/png", 1000)); Assert.IsTrue(ThumbnailCache.Wanted("objects", "image/webp", 10));
            Assert.IsFalse(ThumbnailCache.Wanted("models", "model/gltf-binary", 1000)); Assert.IsFalse(ThumbnailCache.Wanted("textures", "image/png", ThumbnailCache.MaxBytes + 1));
        }

        [Test]
        public void ABigPictureIsMadeSmall_AndASmallOneIsKeptAsItIs()
        {
            var big = new UnityEngine.Texture2D(512, 256); var small = new UnityEngine.Texture2D(64, 64);
            try
            {
                var shrunk = ThumbnailCache.Shrink(big, ThumbnailCache.Side); Assert.AreEqual((128, 64), (shrunk.width, shrunk.height)); UnityEngine.Object.DestroyImmediate(shrunk);
                Assert.AreSame(small, ThumbnailCache.Shrink(small, ThumbnailCache.Side));
            }
            finally { UnityEngine.Object.DestroyImmediate(big); UnityEngine.Object.DestroyImmediate(small); }
        }
    }
}
