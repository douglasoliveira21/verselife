using System.Linq;
using System.Text.Json;
using LifeVerse.Shared.Avatar;
using LifeVerse.Shared.Items;
using LifeVerse.Unity.UI;
using NUnit.Framework;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>Phase 4 of the full inventory in the game: what the client reads for the new menus (active gestures, sizes) and the choice of a point of the body.</summary>
    public sealed class InventoryMenuClientTests
    {
        [Test]
        public void AGestureIsOnUnlessThePlatformSaysItIsOff()
        {
            using var on = JsonDocument.Parse("{\"itemId\":\"" + System.Guid.NewGuid() + "\",\"active\":true}"); using var off = JsonDocument.Parse("{\"active\":false}"); using var old = JsonDocument.Parse("{\"name\":\"Aceno\"}");
            Assert.IsTrue(InventoryManagerWindow.IsActive(on.RootElement)); Assert.IsFalse(InventoryManagerWindow.IsActive(off.RootElement));
            Assert.IsTrue(InventoryManagerWindow.IsActive(old.RootElement), "a list of an older platform (no «active») keeps every gesture on, as before");
        }

        [Test]
        public void TheSizeOfAFolderIsWrittenInBytesKilobytesOrMegabytes()
        {
            Assert.AreEqual("512 B", FolderPropertiesWindow.Size(512)); Assert.AreEqual("2 KB", FolderPropertiesWindow.Size(2048)); Assert.AreEqual((3.0).ToString("0.0") + " MB", FolderPropertiesWindow.Size(3L << 20));
        }

        [Test]
        public void ThePointsOfferedToAttachAreThoseOfEveryBody_NeverTheScreen()
        {
            var offered = AttachmentPoints.All.Where(p => p.Region != AttachmentPoints.Hud && p.Profile == AttachmentPoints.Humanoid).Select(p => p.Key).ToList();
            Assert.IsTrue(offered.Contains("skull") && offered.Contains("hand_r") && offered.Contains("chest"));
            Assert.IsFalse(offered.Any(k => k.StartsWith("hud")), "the HUD has its own picker");
        }

        [Test]
        public void TheMenuOfTheGameHasTheNewWordsAndEveryActionHasOne()
        {
            foreach (var action in System.Enum.GetValues(typeof(InventoryAction)).Cast<InventoryAction>()) Assert.IsTrue(InventoryContextActions.Labels.ContainsKey(action), "sem palavra: " + action);
            Assert.AreEqual("Dar a pasta a alguém…", InventoryContextActions.For(new InventoryFacts("", 0, IsFolder: true)).Single(c => c.Action == InventoryAction.Give).Label);
        }
    }
}
