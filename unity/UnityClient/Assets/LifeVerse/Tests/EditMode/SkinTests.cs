using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using LifeVerse.Shared.Avatar;
using LifeVerse.Unity.Avatar;
using LifeVerse.Unity.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>The skin beyond its colour on the man of LifeVerse: a picture per region, the relief, the gloss, a skin made for another body, TGA pictures, and the skin as a body part.</summary>
    public sealed class SkinTests
    {
        private static string ManPath => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "assets", "avatars", "lifeverse_man.bin"));
        private static GLTFast.GltfImport _man;

        private static IEnumerator Done(Task task)
        {
            var until = DateTime.UtcNow.AddSeconds(120); while (!task.IsCompleted) { Assert.Less(DateTime.UtcNow, until, "too slow"); yield return null; }
            if (task.IsFaulted) throw task.Exception.GetBaseException();
        }

        private static IEnumerator Man()
        {
            if (_man != null) yield break; Assume.That(File.Exists(ManPath));
            var import = new GLTFast.GltfImport(deferAgent: new GLTFast.UninterruptedDeferAgent()); var load = import.LoadGltfBinary(File.ReadAllBytes(ManPath), new Uri("file:///lifeverse_man.glb")); yield return Done(load); Assert.IsTrue(load.Result); _man = import;
        }

        private static byte[] Png(Color colour) { var t = new Texture2D(8, 8, TextureFormat.RGBA32, false); t.SetPixels(Enumerable.Repeat(colour, 64).ToArray()); t.Apply(); var png = t.EncodeToPNG(); UnityEngine.Object.DestroyImmediate(t); return png; }

        private static Texture BaseOf(Material m) { foreach (var n in new[] { "baseColorTexture", "_BaseColorMap", "_MainTex" }) if (m.HasProperty(n)) return m.GetTexture(n); return null; }
        private static Texture NormalOf(Material m) { foreach (var n in new[] { "normalTexture", "_NormalMap", "_BumpMap" }) if (m.HasProperty(n)) return m.GetTexture(n); return null; }

        [UnityTest]
        public IEnumerator APicturePerRegionGoesOnItsMaterialsAndThePlainSkinComesBack()
        {
            yield return Man(); var parent = new GameObject("skin"); var oldLoader = SkinPictures.Loader; SkinPictures.Forget();
            LogAssert.ignoreFailingMessages = true;   // outside play the editor complains of the per-person copies of the materials, which the game makes on purpose
            try
            {
                var creating = SkeletalBody.CreateAsync(parent.transform, _man); yield return Done(creating); var body = creating.Result; body.TintSkin(Color.white);
                var face = Guid.NewGuid(); var legs = Guid.NewGuid(); var relief = Guid.NewGuid(); var asked = new List<Guid>();
                SkinPictures.Loader = id => { asked.Add(id); return Task.FromResult(id == face ? Png(Color.red) : id == legs ? Png(Color.blue) : id == relief ? Png(new Color(.5f, .5f, 1f)) : null); };
                var materials = body.SkinMaterials(); Assert.IsTrue(materials.Any(m => m.Region == "head") && materials.Any(m => m.Region == "upper") && materials.Any(m => m.Region == "lower"), "the man has the three regions: " + string.Join(", ", materials.Select(m => m.Material.name + "=" + m.Region)));
                var before = materials.ToDictionary(m => m.Material, m => BaseOf(m.Material));
                var skin = new SkinSettings(80f, SkinRules.DefaultUv, new Dictionary<string, SkinLayer> { ["head"] = new(face, relief), ["lower"] = new(legs, null) });
                body.ApplySkin(skin, null); var until = Time.realtimeSinceStartup + 20f; while (body.SkinPicturesShown < 3 && Time.realtimeSinceStartup < until) yield return null;
                Assert.IsTrue(body.SkinFits); Assert.GreaterOrEqual(body.SkinPicturesShown, 3);
                foreach (var (material, region) in materials)
                {
                    var shown = BaseOf(material);
                    if (region == "head") { Assert.AreNotEqual(before[material], shown); Assert.IsNotNull(NormalOf(material)); Assert.IsTrue(NormalOf(material).name.StartsWith("Relevo")); }
                    else if (region == "lower") Assert.IsTrue(shown != null && shown.name.StartsWith("Pele"), material.name);
                    else Assert.AreEqual(before[material], shown, "the upper body has no picture: it keeps its own (" + material.name + ")");
                    if (material.HasProperty("roughnessFactor")) Assert.Less(material.GetFloat("roughnessFactor"), .5f, "glossy");
                }
                Assert.AreEqual(3, asked.Distinct().Count(), "each picture downloaded once");
                body.ApplySkin(SkinSettings.Plain, null);
                foreach (var (material, _) in materials) Assert.AreEqual(before[material], BaseOf(material), "back to the body's own pictures");
            }
            finally { SkinPictures.Loader = oldLoader; SkinPictures.Forget(); UnityEngine.Object.DestroyImmediate(parent); }
        }

        [UnityTest]
        public IEnumerator ASkinMadeForAnotherBodyShowsOnlyItsColourAndGloss()
        {
            yield return Man(); var parent = new GameObject("skin"); var oldLoader = SkinPictures.Loader; SkinPictures.Forget();
            LogAssert.ignoreFailingMessages = true;   // outside play the editor complains of the per-person copies of the materials, which the game makes on purpose
            var asked = 0;
            try
            {
                var creating = SkeletalBody.CreateAsync(parent.transform, _man); yield return Done(creating); var body = creating.Result; body.TintSkin(Color.white);
                SkinPictures.Loader = id => { asked++; return Task.FromResult(Png(Color.green)); };
                var other = new SkinSettings(30f, SkinRules.UvOf(Guid.NewGuid()), new Dictionary<string, SkinLayer> { ["upper"] = new(Guid.NewGuid(), null) });
                var before = body.SkinMaterials().Select(m => BaseOf(m.Material)).ToList();
                body.ApplySkin(other, null); yield return null; yield return null;
                Assert.IsFalse(body.SkinFits); Assert.AreEqual(0, body.SkinPicturesShown); Assert.AreEqual(0, asked, "nothing is downloaded for a body it was not made for");
                CollectionAssert.AreEqual(before, body.SkinMaterials().Select(m => BaseOf(m.Material)).ToList());
            }
            finally { SkinPictures.Loader = oldLoader; SkinPictures.Forget(); UnityEngine.Object.DestroyImmediate(parent); }
        }

        [Test]
        public void ATgaPictureBecomesAPng()
        {
            // 2×2, 24 bits, the first row stored at the top: red green / blue white
            var header = new byte[18]; header[2] = 2; header[12] = 2; header[14] = 2; header[16] = 24; header[17] = 0x20;
            var pixels = new byte[] { 0, 0, 255, 0, 255, 0, /* bottom row comes second */ 255, 0, 0, 255, 255, 255 };
            var png = Uploads.TgaToPng(header.Concat(pixels).ToArray(), out var why); Assert.IsNotNull(png, why);
            var t = new Texture2D(2, 2); Assert.IsTrue(t.LoadImage(png));
            try { Assert.AreEqual(Color.red, (Color)t.GetPixel(0, 1)); Assert.AreEqual(Color.green, (Color)t.GetPixel(1, 1)); Assert.AreEqual(Color.blue, (Color)t.GetPixel(0, 0)); Assert.AreEqual(Color.white, (Color)t.GetPixel(1, 0)); }
            finally { UnityEngine.Object.DestroyImmediate(t); }
            // run-length packed, 32 bits: four of the same
            var rle = new byte[18]; rle[2] = 10; rle[12] = 2; rle[14] = 2; rle[16] = 32;
            Assert.IsNotNull(Uploads.TgaToPng(rle.Concat(new byte[] { 0x83, 10, 20, 30, 255 }).ToArray(), out why), why);
            Assert.IsNull(Uploads.TgaToPng(new byte[] { 1, 2, 3 }, out why)); Assert.AreEqual("not_tga", why);
            var indexed = (byte[])header.Clone(); indexed[1] = 1; indexed[2] = 1; Assert.IsNull(Uploads.TgaToPng(indexed.Concat(pixels).ToArray(), out why)); Assert.AreEqual("unsupported", why);
        }

        [Test]
        public void TheSkinAsABodyPartCarriesItsPicturesAndWearingItPutsThemOn()
        {
            var avatar = "{\"displayName\":\"Ana\",\"baseModel\":\"lifeverse_man\",\"skinColor\":\"#AAAAAA\",\"hairColor\":\"#111111\",\"hairStyle\":\"short\",\"eyeColor\":\"#222222\",\"beardStyle\":\"none\",\"bodySettingsJson\":\"{}\",\"faceSettingsJson\":\"{}\",\"skinSettingsJson\":\"{\\\"gloss\\\":60}\",\"equippedItems\":[]}";
            var session = new AppearanceSession(CharacterDraft.FromResponse(avatar)); Assert.AreEqual(60f, session.SkinSettings.Gloss);
            var picture = Guid.NewGuid(); session.SetSkinPicture("head", false, picture, SkinRules.DefaultUv);
            var part = session.SkinPart(); StringAssert.Contains("\"settings\":", part); StringAssert.Contains(picture.ToString("D"), part);
            using (var d = System.Text.Json.JsonDocument.Parse(part)) Assert.IsNull(SkinRules.Check(d.RootElement.GetProperty("settings").GetRawText()));
            var worn = BodyPartWear.Apply(avatar, part, out var error); Assert.AreEqual("", error);
            using (var d = System.Text.Json.JsonDocument.Parse(worn)) StringAssert.Contains(picture.ToString("D"), d.RootElement.GetProperty("skinSettingsJson").GetString());
            var plain = BodyPartWear.Apply(avatar, "{\"part\":\"skin\",\"color\":\"#E0B090\"}", out _);
            using (var d = System.Text.Json.JsonDocument.Parse(plain)) Assert.AreEqual("{}", d.RootElement.GetProperty("skinSettingsJson").GetString(), "a skin without pictures takes them off");
            var shape = BodyPartWear.Apply(avatar, "{\"part\":\"shape\"}", out _);
            using (var d = System.Text.Json.JsonDocument.Parse(shape)) Assert.AreEqual("{\"gloss\":60}", d.RootElement.GetProperty("skinSettingsJson").GetString(), "other parts keep the skin");
            Assert.IsTrue(session.Undo()); Assert.IsFalse(session.SkinSettings.HasPictures);
            Assert.IsTrue(session.OpenPart(Guid.NewGuid(), "Pele", part, true)); Assert.IsTrue(session.SkinSettings.HasPictures);
            StringAssert.Contains("skinSettingsJson", session.Draft.ToRequest());
        }
    }
}
