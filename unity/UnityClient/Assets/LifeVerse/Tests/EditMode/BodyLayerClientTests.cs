using System;
using System.Collections.Generic;
using System.Linq;
using LifeVerse.Shared.Avatar;
using LifeVerse.Shared.Items;
using LifeVerse.Unity.Avatar;
using LifeVerse.Unity.UI;
using NUnit.Framework;
using UnityEngine;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>Phase 3 of the full inventory in the game: the layers worn on the skin (painting, alpha masks, reading them from the appearance) and their place in the inventory.</summary>
    public sealed class BodyLayerClientTests
    {
        [Test]
        public void ThePaintedSkinIsTheSameSumAsTheRules()
        {
            var skin = new[] { new Color32(128, 128, 128, 255), new Color32(200, 100, 50, 255) };
            var picture = new[] { new Color32(255, 255, 255, 128), new Color32(0, 0, 0, 0) };
            var result = SkeletalBody.Composite(skin, Color.white, new List<(Color32[], Color, float)> { (picture, new Color(1f, .5f, 0f), 1f) });
            var expected = BodyLayerRules.Paint((128 / 255f, 128 / 255f, 128 / 255f), (1f, 1f, 1f, 128 / 255f), (1f, .5f, 0f), 1f);
            Assert.AreEqual(Mathf.RoundToInt(expected.R * 255f), result[0].r); Assert.AreEqual(Mathf.RoundToInt(expected.G * 255f), result[0].g); Assert.AreEqual(Mathf.RoundToInt(expected.B * 255f), result[0].b);
            Assert.AreEqual(new Color32(200, 100, 50, 255), result[1], "a see-through pixel leaves the skin");
            // the colour of the skin is baked in under the layers
            var tinted = SkeletalBody.Composite(new[] { new Color32(255, 255, 255, 255) }, new Color(.5f, .25f, 1f), new List<(Color32[], Color, float)>());
            Assert.AreEqual(new Color32(128, 64, 255, 255), tinted[0]);
            // a layer at no opacity changes nothing; the later layer goes over the earlier
            var two = SkeletalBody.Composite(new[] { new Color32(0, 0, 0, 255) }, Color.white, new List<(Color32[], Color, float)> { (new[] { new Color32(255, 0, 0, 255) }, Color.white, 1f), (new[] { new Color32(0, 255, 0, 255) }, Color.white, 0f) });
            Assert.AreEqual(new Color32(255, 0, 0, 255), two[0]);
        }

        [Test]
        public void AnAlphaMaskHidesWholeRegionsOrWhereItIsSeeThrough()
        {
            var holder = new GameObject("corpo");
            try
            {
                var body = holder.AddComponent<SkeletalBody>();
                var triangles = new[] { 0, 1, 2, 2, 3, 0 }; var uvs = new[] { new Vector2(.1f, .1f), new Vector2(.4f, .1f), new Vector2(.4f, .4f), new Vector2(.1f, .9f) };
                body.SetAlphaForTests(new[] { "lower" });
                CollectionAssert.AreEqual(new[] { true, true }, body.HiddenByAlpha("Ga_Skin_Leg (Instance)", triangles, uvs), "the whole legs");
                CollectionAssert.AreEqual(new[] { false, false }, body.HiddenByAlpha("Ga_Skin_Head", triangles, uvs), "the head is another region");
                CollectionAssert.AreEqual(new[] { false, false }, body.HiddenByAlpha("Shirt", triangles, uvs), "a garment is never hidden by an alpha mask");
                // a mask: the bottom half see-through, the top half opaque
                var pixels = new Color32[4 * 4]; for (var y = 0; y < 4; y++) for (var x = 0; x < 4; x++) pixels[y * 4 + x] = new Color32(255, 255, 255, (byte)(y < 2 ? 0 : 255));
                body.SetAlphaForTests(Array.Empty<string>(), new Dictionary<string, SkeletalBody.AlphaMask> { ["upper"] = SkeletalBody.AlphaMask.Of(pixels, 4, 4) });
                CollectionAssert.AreEqual(new[] { true, false }, body.HiddenByAlpha("Ga_Skin_Body", triangles, uvs), "only the triangle whose three corners are see-through goes");
                // two masks of a region: the least opaque wins
                var opaque = Enumerable.Repeat(new Color32(255, 255, 255, 255), 16).ToArray(); var both = SkeletalBody.AlphaMask.Of(opaque, 4, 4, SkeletalBody.AlphaMask.Of(pixels, 4, 4));
                Assert.AreEqual(0f, both.At(new Vector2(.1f, .1f))); Assert.AreEqual(1f, both.At(new Vector2(.1f, .9f))); Assert.AreEqual(0f, both.At(new Vector2(1.1f, 1.1f)), "the UVs wrap");
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        [Test]
        public void TheAppearanceCarriesTheLayersWorn()
        {
            var picture = Guid.NewGuid(); var item = Guid.NewGuid();
            var worn = BodyLayerRules.WriteWorn(new[] { new BodyLayer("tattoo", "lifeverse_man", new Dictionary<string, BodyLayerRegion> { ["upper"] = new BodyLayerRegion(picture, "#FF0000", .5f) }, item, "Dragão"),
                new BodyLayer("alpha", "lifeverse_man", new Dictionary<string, BodyLayerRegion> { ["lower"] = new BodyLayerRegion(null, Hide: true) }) });
            var appearance = AvatarAppearance.Parse("{\"displayName\":\"Ana\",\"baseModel\":\"lifeverse_man\",\"bodyLayersJson\":" + System.Text.Json.JsonSerializer.Serialize(worn) + "}");
            Assert.AreEqual(2, appearance.BodyLayers.Count); Assert.AreEqual(("Dragão", item, picture), (appearance.BodyLayers[0].Name, appearance.BodyLayers[0].ItemId.Value, appearance.BodyLayers[0].Regions["upper"].Texture.Value));
            CollectionAssert.AreEqual(new[] { "lower" }, BodyLayerRules.HiddenRegions(appearance.BodyLayers).ToArray());
            Assert.AreEqual(0, AvatarAppearance.Parse("{\"displayName\":\"Ana\"}").BodyLayers.Count, "no layers when the platform sends none");
        }

        [Test]
        public void TheLayersHaveWordsPicturesAndTheirOwnMenu()
        {
            Assert.AreEqual(("tatuagem", "máscara alfa", "camada universal"), (InventoryManagerWindow.CategoryWords("tattoos"), InventoryManagerWindow.CategoryWords("alphas"), InventoryManagerWindow.CategoryWords("universals")));
            Assert.AreEqual(("image", "eye", "layers"), (InventoryManagerWindow.IconOfCategory("tattoos"), InventoryManagerWindow.IconOfCategory("alphas"), InventoryManagerWindow.IconOfCategory("universals")));
            Assert.AreEqual("image", InventoryManagerWindow.IconOfSystem("clothing:tattoos")); Assert.AreEqual("folder-filled", InventoryManagerWindow.IconOfSystem("clothing:socks"));
            var off = InventoryContextActions.For(new InventoryFacts("tattoos", ItemRights.All)).Where(c => c.Group == InventoryGroup.Use).ToList();
            CollectionAssert.AreEqual(new[] { InventoryAction.Wear, InventoryAction.Edit }, off.Select(c => c.Action).ToArray()); Assert.IsTrue(off.All(c => c.Enabled));
            var on = InventoryContextActions.For(new InventoryFacts("alphas", ItemRights.Copy | ItemRights.Transfer, Attached: true)).Where(c => c.Group == InventoryGroup.Use).ToList();
            Assert.AreEqual(InventoryAction.Detach, on[0].Action); Assert.IsFalse(on.Single(c => c.Action == InventoryAction.Edit).Enabled, "no modify right: the editor is greyed out");
            Assert.AreEqual(("meias", "saia"), (AvatarStudioWindow.SlotWords("socks"), AvatarStudioWindow.SlotWords("skirt")));
        }
    }
}
