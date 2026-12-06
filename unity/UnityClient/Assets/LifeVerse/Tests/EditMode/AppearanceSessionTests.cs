using System;
using System.Linq;
using System.Text.Json;
using LifeVerse.Shared.Avatar;
using LifeVerse.Shared.Items;
using LifeVerse.Unity.UI;
using NUnit.Framework;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>The appearance editor without the screen: changes, undo and redo, Cancelar, the body parts it saves and opens, and wearing a whole shape.</summary>
    public sealed class AppearanceSessionTests
    {
        private const string Avatar = "{\"displayName\":\"Ana\",\"baseModel\":\"lifeverse_man\",\"skinColor\":\"#AAAAAA\",\"hairColor\":\"#111111\",\"hairStyle\":\"short\",\"eyeColor\":\"#222222\",\"beardStyle\":\"none\",\"bodySettingsJson\":\"{\\\"height\\\":1.1,\\\"belly\\\":80}\",\"faceSettingsJson\":\"{\\\"noseWidth\\\":30}\",\"outfitsJson\":\"[]\",\"attachmentsJson\":\"[]\",\"cameraSensitivity\":0.003,\"invertCameraY\":false,\"equippedItems\":[{\"slot\":\"top\",\"itemKey\":\"bare_top\",\"tintColor\":\"#FFFFFF\"}]}";

        private static AppearanceSession Open(out float[] clock)
        {
            var time = new float[] { 0f }; clock = time;
            return new AppearanceSession(CharacterDraft.FromResponse(Avatar)) { Clock = () => time[0] };
        }

        [Test]
        public void TheSavedShapeIsReadAndEveryControlShowsFrom0To100()
        {
            var s = Open(out _);
            Assert.AreEqual(80f, s.Shown(ShapeCatalog.Find("belly")), .01f); Assert.AreEqual(30f, s.Shown(ShapeCatalog.Find("noseWidth")), .01f);
            Assert.AreEqual(83.33f, s.Shown(ShapeCatalog.Find("height")), .05f, "the old factor 1.1 of 0.85–1.15 shows as 83");
            foreach (var p in ShapeCatalog.All) { var v = s.Shown(p); Assert.That(v, Is.InRange(0f, 100f), p.Key); }
            Assert.IsFalse(s.Dirty);
        }

        [Test]
        public void ADragIsOneStepToUndoAndCancelarGoesBackToWhatWasSaved()
        {
            var s = Open(out var clock); var fat = ShapeCatalog.Find("bodyFat");
            for (var i = 1; i <= 20; i++) { clock[0] += .02f; s.Set(fat, i * 5f); }   // one drag
            Assert.AreEqual(100f, s.Shown(fat), .01f); Assert.IsTrue(s.Dirty);
            clock[0] += 2f; s.Set(ShapeCatalog.Find("earSize"), 90f);
            Assert.IsTrue(s.Undo()); Assert.AreEqual(50f, s.Shown(ShapeCatalog.Find("earSize")), .01f); Assert.AreEqual(100f, s.Shown(fat), .01f);
            Assert.IsTrue(s.Undo()); Assert.AreEqual(0f, s.Shown(fat), .01f, "the whole drag undone at once"); Assert.IsFalse(s.Dirty);
            Assert.IsTrue(s.Redo()); Assert.AreEqual(100f, s.Shown(fat), .01f);
            s.SetColour("skin", "#123456"); s.Revert(); Assert.IsFalse(s.Dirty); Assert.AreEqual("#AAAAAA", s.Draft.SkinColor); Assert.AreEqual(80f, s.Shown(ShapeCatalog.Find("belly")), .01f);
            Assert.IsFalse(s.CanUndo);
        }

        [Test]
        public void RestoringAGroupOrEverythingPutsTheDefaultsBack()
        {
            var s = Open(out var clock);
            s.ResetGroup("Tronco"); Assert.AreEqual(ShapeCatalog.Find("belly").Shown(0f), s.Shown(ShapeCatalog.Find("belly")), .01f, "the belly is in Tronco");
            Assert.AreEqual(30f, s.Shown(ShapeCatalog.Find("noseWidth")), .01f, "the nose is not");
            clock[0] += 2f; s.ResetShape(); Assert.AreEqual(50f, s.Shown(ShapeCatalog.Find("noseWidth")), .01f); Assert.AreEqual("{}", s.Draft.BodyJson);
            Assert.IsTrue(s.Undo()); Assert.AreEqual(30f, s.Shown(ShapeCatalog.Find("noseWidth")), .01f);
        }

        [Test]
        public void TheShapeAndTheSkinBecomeBodyPartsTheServerRulesAccept()
        {
            var s = Open(out _); s.Set(ShapeCatalog.Find("lipThickness"), 75f);
            using (var d = JsonDocument.Parse(s.ShapePart()))
            {
                var r = d.RootElement; Assert.AreEqual("shape", r.GetProperty("part").GetString()); Assert.IsTrue(r.GetProperty("complete").GetBoolean());
                Assert.IsNull(AvatarRules.CheckSettings(r.GetProperty("body").GetRawText(), AvatarRules.BodyRanges)); Assert.IsNull(AvatarRules.CheckSettings(r.GetProperty("face").GetRawText(), AvatarRules.FaceRanges));
                Assert.AreEqual(75f, r.GetProperty("face").GetProperty("lipThickness").GetSingle(), .01f); Assert.Less(s.ShapePart().Length, 4096, "a body part holds up to 4 KB");
            }
            using (var d = JsonDocument.Parse(s.SkinPart())) Assert.AreEqual("#AAAAAA", d.RootElement.GetProperty("color").GetString());
            // every control away from the default still fits in a body part
            foreach (var p in ShapeCatalog.All) s.Set(p, 3f);
            Assert.Less(s.ShapePart().Length, 4096);
        }

        [Test]
        public void ASavedShapeWornLaterGivesExactlyThatShape()
        {
            var s = Open(out _); s.ResetShape(); s.Set(ShapeCatalog.Find("chinDepth"), 70f); var part = s.ShapePart();
            var request = BodyPartWear.Apply(Avatar, part, out var error); Assert.AreEqual("", error);
            using var d = JsonDocument.Parse(request); var body = d.RootElement.GetProperty("bodySettingsJson").GetString(); var face = d.RootElement.GetProperty("faceSettingsJson").GetString();
            Assert.AreEqual("{}", body, "the height and the belly of the avatar are replaced: the shape is whole"); StringAssert.Contains("chinDepth", face); StringAssert.DoesNotContain("noseWidth", face);
            // an older part (no "complete") still changes only what it names
            var older = BodyPartWear.Apply(Avatar, "{\"part\":\"shape\",\"body\":{\"legs\":0.9}}", out _); using var o = JsonDocument.Parse(older); StringAssert.Contains("height", o.RootElement.GetProperty("bodySettingsJson").GetString());
        }

        [Test]
        public void OpeningAPartOfTheInventoryPutsItsValuesOnAndCancelarTakesThemOff()
        {
            var s = Open(out _); var id = Guid.NewGuid();
            Assert.IsTrue(s.OpenPart(id, "Forma de festa", "{\"part\":\"shape\",\"complete\":true,\"body\":{\"bodyFat\":90},\"face\":{}}", true));
            Assert.AreEqual(id, s.Item); Assert.AreEqual("shape", s.ItemPart); Assert.AreEqual(90f, s.Shown(ShapeCatalog.Find("bodyFat")), .01f); Assert.IsTrue(s.Dirty);
            s.Revert(); Assert.AreEqual(0f, s.Shown(ShapeCatalog.Find("bodyFat")), .01f);
            Assert.IsTrue(s.OpenPart(id, "Pele", "{\"part\":\"skin\",\"color\":\"#E0B090\"}", false)); Assert.AreEqual("#E0B090", s.Draft.SkinColor); Assert.IsFalse(s.ItemWritable);
            Assert.IsFalse(s.OpenPart(id, "Cabelo", "{\"part\":\"hair\",\"style\":\"bob\"}", true), "hair opens elsewhere");
            Assert.IsFalse(s.OpenPart(id, "?", "não é json", true));
        }

        [Test]
        public void ABodyPartOffersEditingInsideAnIsland()
        {
            var inIsland = InventoryContextActions.For(new InventoryFacts("bodyparts", ItemRights.Standard, InWorld: true));
            Assert.IsTrue(inIsland.Any(c => c.Action == InventoryAction.Edit && c.Enabled)); Assert.IsTrue(inIsland.Any(c => c.Action == InventoryAction.Wear));
            var outside = InventoryContextActions.For(new InventoryFacts("bodyparts", ItemRights.Standard, InWorld: false));
            Assert.IsFalse(outside.Single(c => c.Action == InventoryAction.Edit).Enabled);
        }
    }
}
