using System;
using System.Text.Json;
using LifeVerse.Shared.Items;
using LifeVerse.Unity.UI;
using NUnit.Framework;
using UnityEngine;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>Phase 5 of the full inventory: dropping on the avatar and on one face, the words of each row, how fresh the tree is, and more than one window.</summary>
    public sealed class InventoryWindowsClientTests
    {
        [Test]
        public void ARayMeetsTheOwnAvatarOnlyAroundTheBody()
        {
            var feet = new Vector3(10f, 2f, 5f);
            Assert.IsTrue(InventoryDrop.HitsAvatar(new Ray(new Vector3(10f, 3f, 0f), Vector3.forward), feet), "at the chest");
            Assert.IsTrue(InventoryDrop.HitsAvatar(new Ray(new Vector3(10f, 10f, 5f), Vector3.down), feet), "from above, at the head");
            Assert.IsFalse(InventoryDrop.HitsAvatar(new Ray(new Vector3(11f, 3f, 0f), Vector3.forward), feet), "one metre to the side");
            Assert.IsFalse(InventoryDrop.HitsAvatar(new Ray(new Vector3(10f, 4.2f, 0f), Vector3.forward), feet), "over the head");
            Assert.IsFalse(InventoryDrop.HitsAvatar(new Ray(new Vector3(10f, 3f, 0f), Vector3.back), feet), "looking away");
        }

        [Test]
        public void APictureGoesOnTheFaceUnderTheCursorAndTheRestOfTheLookStays()
        {
            var asset = Guid.NewGuid();
            var json = InventoryDrop.WithFaceTexture("{\"color\":\"#FF0000\",\"faces\":[{\"index\":2,\"builtin\":\"wood\"}]}", asset, 2);
            using (var d = JsonDocument.Parse(json))
            {
                var r = d.RootElement; Assert.AreEqual("#FF0000", r.GetProperty("color").GetString()); Assert.IsFalse(r.TryGetProperty("texture", out _), "the whole object keeps its look");
                var face = r.GetProperty("faces")[0]; Assert.AreEqual(2, face.GetProperty("index").GetInt32()); Assert.AreEqual(asset.ToString(), face.GetProperty("texture").GetString()); Assert.IsFalse(face.TryGetProperty("builtin", out _));
            }
            using (var d = JsonDocument.Parse(InventoryDrop.WithFaceTexture("{}", asset, 0))) Assert.AreEqual(1, d.RootElement.GetProperty("faces").GetArrayLength());
            using (var d = JsonDocument.Parse(InventoryDrop.WithFaceTexture("{}", asset, -1))) Assert.AreEqual(asset.ToString(), d.RootElement.GetProperty("texture").GetString(), "no face: the whole object");
        }

        [Test]
        public void EachRowSaysWhatThePersonMayNotDo()
        {
            Assert.AreEqual("", InventoryManagerWindow.LimitWords(ItemRights.All));
            Assert.AreEqual("não copia", InventoryManagerWindow.LimitWords(ItemRights.Modify | ItemRights.Transfer));
            Assert.AreEqual("não copia · não modifica · não transfere", InventoryManagerWindow.LimitWords(0));
            Assert.AreEqual("não transfere", InventoryManagerWindow.LimitWords(ItemRights.Copy | ItemRights.Modify));
        }

        [Test]
        public void TheBottomOfTheWindowSaysHowFreshTheTreeIs()
        {
            var now = new DateTime(2026, 12, 9, 22, 0, 0);
            Assert.AreEqual("Atualizando…", InventoryManagerWindow.SyncWords(true, true, now, now));
            Assert.AreEqual("Ao vivo · agora", InventoryManagerWindow.SyncWords(false, true, now.AddSeconds(-5), now));
            Assert.AreEqual("Ao vivo · às 21:40", InventoryManagerWindow.SyncWords(false, true, now.AddMinutes(-20), now));
            Assert.AreEqual("Atualizado · agora", InventoryManagerWindow.SyncWords(false, null, now, now), "the live link not known: only when it was read");
            Assert.AreEqual("Sem ligação ao vivo · às 21:40 (use Atualizar)", InventoryManagerWindow.SyncWords(false, false, now.AddMinutes(-20), now));
        }

        [Test]
        public void UpToThreeWindowsEachWithItsOwnPlace()
        {
            Assert.AreEqual(("inventory-manager", "inventory", "Inventário"), (InventoryManagerWindow.WindowId(1), InventoryManagerWindow.HudId(1), InventoryManagerWindow.TitleOf(1)));
            Assert.AreEqual(("inventory-manager-2", "inventory-2", "Inventário 2"), (InventoryManagerWindow.WindowId(2), InventoryManagerWindow.HudId(2), InventoryManagerWindow.TitleOf(2)));
            Assert.AreEqual(2, InventoryManagerWindow.NextNumber(new[] { 1 }));
            Assert.AreEqual(3, InventoryManagerWindow.NextNumber(new[] { 1, 2 }));
            Assert.AreEqual(2, InventoryManagerWindow.NextNumber(new[] { 1, 3 }), "a closed one is used again");
            Assert.AreEqual(0, InventoryManagerWindow.NextNumber(new[] { 1, 2, 3 }));
        }
    }
}
