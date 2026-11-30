using System;
using LifeVerse.Unity.UI;
using NUnit.Framework;

namespace LifeVerse.Unity.Tests.EditMode
{
    public sealed class InventoryDropTests
    {
        [Test]
        public void WhatADropDoesDependsOnWhatIsUnderTheCursor()
        {
            Assert.AreEqual(DropAction.Place, InventoryDrop.ActionFor("packages", false, false));
            Assert.AreEqual(DropAction.Place, InventoryDrop.ActionFor("models", false, false));
            Assert.AreEqual(DropAction.None, InventoryDrop.ActionFor("notecards", false, false));
            Assert.AreEqual(DropAction.None, InventoryDrop.ActionFor("scripts", false, true));
            Assert.AreEqual(DropAction.Script, InventoryDrop.ActionFor("scripts", true, false));
            Assert.AreEqual(DropAction.Script, InventoryDrop.ActionFor("scripts", true, true));
            Assert.AreEqual(DropAction.Texture, InventoryDrop.ActionFor("textures", true, false));
            Assert.AreEqual(DropAction.Content, InventoryDrop.ActionFor("textures", true, true));
            Assert.AreEqual(DropAction.Place, InventoryDrop.ActionFor("objects", true, false));
            Assert.AreEqual(DropAction.Content, InventoryDrop.ActionFor("objects", true, true));
            Assert.AreEqual(DropAction.Content, InventoryDrop.ActionFor("sounds", true, false));
            Assert.AreEqual(DropAction.Content, InventoryDrop.ActionFor("notecards", true, false));
        }

        [Test]
        public void ContentsGetOneEntryPerItem_UpTo64()
        {
            var a = Guid.NewGuid(); var json = InventoryDrop.WithEntry("[]", a, "Regras", "notecards");
            StringAssert.Contains(a.ToString(), json); StringAssert.Contains("\"notecards\"", json);
            Assert.IsNull(InventoryDrop.WithEntry(json, a, "Regras", "notecards"));
            var full = "[]"; for (var i = 0; i < 64; i++) full = InventoryDrop.WithEntry(full, Guid.NewGuid(), "x" + i, "sounds");
            Assert.IsNull(InventoryDrop.WithEntry(full, Guid.NewGuid(), "a mais", "sounds"));
            Assert.IsNotNull(InventoryDrop.WithEntry("not json", Guid.NewGuid(), "", "")); // a broken list starts over
        }

        [Test]
        public void ASavedNotecardTakesThePlaceOfTheOldOne_AndATextureReplacesThePattern()
        {
            Guid a = Guid.NewGuid(), b = Guid.NewGuid(); var json = InventoryDrop.WithEntry("[]", a, "Nota", "notecards");
            var swapped = InventoryDrop.Replaced(json, a, b, "Nota 2"); StringAssert.Contains(b.ToString(), swapped); StringAssert.DoesNotContain(a.ToString(), swapped); StringAssert.Contains("Nota 2", swapped);
            Assert.IsNull(InventoryDrop.Replaced(json, Guid.NewGuid(), b, "x"));
            var material = InventoryDrop.WithTexture("{\"builtin\":\"plywood\",\"color\":\"#FFFFFF\"}", a);
            StringAssert.Contains("\"texture\":\"" + a + "\"", material); StringAssert.DoesNotContain("builtin", material); StringAssert.Contains("#FFFFFF", material);
        }

        [Test]
        public void ScriptsAndNotecardsHaveWordsAndPictures()
        {
            Assert.AreEqual("nota", InventoryManagerWindow.CategoryWords("notecards"));
            Assert.AreEqual("doc", InventoryManagerWindow.IconOfCategory("notecards"));
            Assert.AreEqual("Notecards", BuildWindow.FolderOfCategory("notecards"));
            StringAssert.Contains("64 KB", TextItemWindow.Refusal(400, "{\"error\":\"text_too_long\"}"));
        }
    }
}
