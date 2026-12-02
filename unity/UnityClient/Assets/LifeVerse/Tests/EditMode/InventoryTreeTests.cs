using LifeVerse.Shared.Items;
using LifeVerse.Unity.UI;
using NUnit.Framework;
using System.Linq;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>The words, pictures and menu rules behind the inventory tree ("Meu inventário").</summary>
    public sealed class InventoryTreeTests
    {
        [Test]
        public void EverySystemFolderHasItsOwnPicture()
        {
            var keys = new[] { "animations", "body_parts", "clothing", "gestures", "landmarks", "notecards", "objects", "scripts", "sounds", "textures" };
            var icons = keys.Select(InventoryManagerWindow.IconOfSystem).ToList();
            CollectionAssert.AllItemsAreUnique(icons); Assert.IsFalse(icons.Contains("folder"));
            Assert.AreEqual("folder", InventoryManagerWindow.IconOfSystem("minha"));
        }

        [Test]
        public void TheNewKindsHaveWordsAndPictures()
        {
            Assert.AreEqual("gesto", InventoryManagerWindow.CategoryWords("gestures")); Assert.AreEqual("marco", InventoryManagerWindow.CategoryWords("landmarks")); Assert.AreEqual("parte do corpo", InventoryManagerWindow.CategoryWords("bodyparts"));
            Assert.AreEqual("hand", InventoryManagerWindow.IconOfCategory("gestures")); Assert.AreEqual("pin", InventoryManagerWindow.IconOfCategory("landmarks")); Assert.AreEqual("user", InventoryManagerWindow.IconOfCategory("bodyparts"));
        }

        [Test]
        public void ASystemFolderCannotBeRenamedMovedCutOrDeleted_ButCanBeOpenedAndGetSubfolders()
        {
            var menu = InventoryContextActions.For(new InventoryFacts("", 0, true, SystemFolder: true));
            foreach (var action in new[] { InventoryAction.Rename, InventoryAction.MoveToFolder, InventoryAction.Cut, InventoryAction.Delete })
            { var choice = menu.Single(c => c.Action == action); Assert.IsFalse(choice.Enabled, action.ToString()); StringAssert.Contains("sistema", choice.Hint); }
            Assert.IsTrue(menu.Single(c => c.Action == InventoryAction.Open).Enabled); Assert.IsTrue(menu.Single(c => c.Action == InventoryAction.NewSubfolder).Enabled);
            Assert.IsTrue(InventoryContextActions.For(new InventoryFacts("", 0, true)).Single(c => c.Action == InventoryAction.Rename).Enabled);
        }

        [Test]
        public void TheRefusalOfASystemFolderIsInWords()
        {
            StringAssert.Contains("sistema", InventoryManagerWindow.Words(400, "{\"error\":\"system_folder\"}")); StringAssert.Contains("ilha", InventoryManagerWindow.Words(400, "{\"error\":\"invalid_island\"}"));
        }

        [Test]
        public void TheArrowKeysStepThroughTheRowsAndStopAtTheEnds()
        {
            var a = System.Guid.NewGuid(); var b = System.Guid.NewGuid(); var c = System.Guid.NewGuid(); var rows = new[] { a, b, c };
            Assert.AreEqual(a, InventoryManagerWindow.Step(rows, System.Guid.Empty, 1)); Assert.AreEqual(c, InventoryManagerWindow.Step(rows, System.Guid.Empty, -1));
            Assert.AreEqual(b, InventoryManagerWindow.Step(rows, a, 1)); Assert.AreEqual(c, InventoryManagerWindow.Step(rows, c, 1)); Assert.AreEqual(a, InventoryManagerWindow.Step(rows, a, -1));
            Assert.AreEqual(System.Guid.Empty, InventoryManagerWindow.Step(new System.Guid[0], a, 1));
        }

        [Test]
        public void AFolderCannotBeDroppedIntoItselfOrIntoWhatIsInsideIt()
        {
            System.Guid a = System.Guid.NewGuid(), b = System.Guid.NewGuid(), c = System.Guid.NewGuid(), other = System.Guid.NewGuid();
            var parents = new System.Collections.Generic.Dictionary<System.Guid, System.Guid?> { [a] = null, [b] = a, [c] = b, [other] = null };
            System.Func<System.Guid, System.Guid?> parentOf = id => parents[id];
            Assert.IsFalse(InventoryManagerWindow.CanMoveFolders(new[] { a }, a, parentOf)); Assert.IsFalse(InventoryManagerWindow.CanMoveFolders(new[] { a }, c, parentOf));
            Assert.IsTrue(InventoryManagerWindow.CanMoveFolders(new[] { c }, a, parentOf)); Assert.IsTrue(InventoryManagerWindow.CanMoveFolders(new[] { a, b }, other, parentOf)); Assert.IsTrue(InventoryManagerWindow.CanMoveFolders(new[] { a }, null, parentOf));
            Assert.IsFalse(InventoryManagerWindow.CanMoveFolders(new[] { a, other }, b, parentOf));
        }

        [Test]
        public void TheDropTargetIsReadFromTheRowUnderTheCursor()
        {
            var folder = new UnityEngine.UIElements.VisualElement { userData = "drop-folder:abc" }; var inner = new UnityEngine.UIElements.Label(); folder.Add(inner);
            var trash = new UnityEngine.UIElements.VisualElement { userData = "drop-trash" }; var content = new UnityEngine.UIElements.VisualElement { userData = "drop-content" };
            Assert.AreEqual("folder:abc", InventoryManagerWindow.DropTarget(inner)); Assert.AreEqual("trash", InventoryManagerWindow.DropTarget(trash)); Assert.AreEqual("content", InventoryManagerWindow.DropTarget(content));
            Assert.AreEqual("world", InventoryManagerWindow.DropTarget(new UnityEngine.UIElements.VisualElement())); Assert.AreEqual("world", InventoryManagerWindow.DropTarget(null));
        }

        [Test]
        public void AGestureIsReadIntoStepsAndALandmarkIntoAPlace()
        {
            var steps = GestureScript.Steps("{\"steps\":[{\"type\":\"animation\",\"id\":\"wave\"},{\"type\":\"wait\",\"seconds\":99},{\"type\":\"chat\",\"text\":\"Oi\"},{\"type\":\"outra\"}]}");
            Assert.AreEqual(3, steps.Count); Assert.AreEqual("wave", steps[0].Value); Assert.AreEqual(10f, steps[1].Seconds); Assert.AreEqual("Oi", steps[2].Value);
            Assert.AreEqual(0, GestureScript.Steps("não é json").Count);
            var island = System.Guid.NewGuid(); Assert.IsTrue(GestureScript.Place("{\"islandId\":\"" + island + "\",\"x\":12.5,\"y\":0,\"z\":-3}", out var found, out var x, out var z));
            Assert.AreEqual(island, found); Assert.AreEqual(12.5f, x); Assert.AreEqual(-3f, z); Assert.IsFalse(GestureScript.Place("{}", out _, out _, out _));
        }

        [Test]
        public void TheMenuOffersWhatFitsTheNewKinds()
        {
            Assert.IsTrue(InventoryContextActions.For(new InventoryFacts("landmarks", ItemRights.Standard)).Any(c => c.Action == InventoryAction.Teleport));
            var gesture = InventoryContextActions.For(new InventoryFacts("gestures", ItemRights.Standard, InWorld: false));
            Assert.IsFalse(gesture.Single(c => c.Action == InventoryAction.Play).Enabled); Assert.IsTrue(gesture.Any(c => c.Action == InventoryAction.StopAnimations));
            Assert.IsTrue(InventoryContextActions.For(new InventoryFacts("animations", ItemRights.Standard)).Any(c => c.Action == InventoryAction.StopAnimations));
        }

        [Test]
        public void ATriggerIsSetReadAndTakenAwayWithoutLosingTheSteps()
        {
            var gesture = "{\"steps\":[{\"type\":\"animation\",\"id\":\"wave\"}]}";
            var withTrigger = GestureScript.WithTrigger(gesture, " /Oi "); Assert.AreEqual("/oi", GestureScript.Trigger(withTrigger)); Assert.AreEqual(1, GestureScript.Steps(withTrigger).Count);
            Assert.AreEqual("", GestureScript.Trigger(GestureScript.WithTrigger(withTrigger, ""))); Assert.AreEqual(1, GestureScript.Steps(GestureScript.WithTrigger(withTrigger, "")).Count);
            Assert.IsNull(GestureScript.WithTrigger(gesture, "oi")); Assert.IsNull(GestureScript.WithTrigger(gesture, "/a")); Assert.IsNull(GestureScript.WithTrigger("nope", "/oi"));
            Assert.IsTrue(GestureScript.ValidTrigger("/danca2")); Assert.IsFalse(GestureScript.ValidTrigger("/Oi")); Assert.IsFalse(GestureScript.ValidTrigger("/muito-longo-demais-aqui"));
        }

        [Test]
        public void ABodyPartIsAppliedToTheAvatarAndNothingElseChanges()
        {
            var avatar = "{\"displayName\":\"Ana\",\"baseModel\":\"lifeverse_man\",\"skinColor\":\"#AAAAAA\",\"hairColor\":\"#111111\",\"hairStyle\":\"short\",\"eyeColor\":\"#222222\",\"beardStyle\":\"none\",\"bodySettingsJson\":\"{\\\"height\\\":1.1}\",\"faceSettingsJson\":\"{}\",\"outfitsJson\":\"[]\",\"attachmentsJson\":\"[]\",\"cameraSensitivity\":1.5,\"invertCameraY\":true,\"equippedItems\":[{\"slot\":\"top\",\"itemKey\":\"tee_basic\",\"tintColor\":\"#FFFFFF\"}]}";
            var skin = BodyPartWear.Apply(avatar, "{\"part\":\"skin\",\"color\":\"#E0B090\"}", out var e1); Assert.AreEqual("", e1);
            using (var d = System.Text.Json.JsonDocument.Parse(skin)) { var r = d.RootElement; Assert.AreEqual("#E0B090", r.GetProperty("skinColor").GetString()); Assert.AreEqual("#222222", r.GetProperty("eyeColor").GetString()); Assert.AreEqual("Ana", r.GetProperty("displayName").GetString()); Assert.AreEqual(1, r.GetProperty("equippedItems").GetArrayLength()); Assert.IsTrue(r.GetProperty("invertCameraY").GetBoolean()); }
            var shape = BodyPartWear.Apply(avatar, "{\"part\":\"shape\",\"body\":{\"legs\":0.9},\"face\":{\"noseSize\":1.1}}", out _);
            using (var d = System.Text.Json.JsonDocument.Parse(shape)) { var body = d.RootElement.GetProperty("bodySettingsJson").GetString(); StringAssert.Contains("height", body); StringAssert.Contains("legs", body); StringAssert.Contains("noseSize", d.RootElement.GetProperty("faceSettingsJson").GetString()); }
            var hair = BodyPartWear.Apply(avatar, "{\"part\":\"hair\",\"style\":\"bob\"}", out _); StringAssert.Contains("\"hairStyle\":\"bob\"", hair); StringAssert.Contains("#111111", hair);
            Assert.IsNull(BodyPartWear.Apply(avatar, "{\"part\":\"cauda\"}", out var bad)); Assert.AreEqual("invalid_part", bad);
        }

        [Test]
        public void APieceIsTakenOffAnOptionalSlot_AndARequiredSlotGoesBackToThePlainPiece()
        {
            var avatar = "{\"displayName\":\"Ana\",\"baseModel\":\"lifeverse_man\",\"skinColor\":\"#AAAAAA\",\"hairColor\":\"#111111\",\"hairStyle\":\"short\",\"eyeColor\":\"#222222\",\"beardStyle\":\"none\",\"equippedItems\":[{\"slot\":\"hat\",\"itemKey\":\"cap_basic\",\"tintColor\":\"#FF0000\"},{\"slot\":\"top\",\"itemKey\":\"tee_basic\",\"tintColor\":\"#00FF00\"},{\"slot\":\"bottom\",\"itemKey\":\"bare_bottom\",\"tintColor\":\"#FFFFFF\"}]}";
            var hat = BodyPartWear.TakeOff(avatar, "hat", out var e1); Assert.AreEqual("", e1); StringAssert.Contains("\"slot\":\"hat\",\"itemKey\":\"none\"", hat); StringAssert.Contains("tee_basic", hat); StringAssert.Contains("Ana", hat);
            var top = BodyPartWear.TakeOff(avatar, "top", out _); StringAssert.Contains("\"slot\":\"top\",\"itemKey\":\"bare_top\"", top); StringAssert.Contains("cap_basic", top);
            Assert.IsNull(BodyPartWear.TakeOff(avatar, "bottom", out var plain)); Assert.AreEqual("already_plain", plain);
            Assert.IsNull(BodyPartWear.TakeOff(avatar, "glasses", out var none)); Assert.AreEqual("invalid_slot", none);
            Assert.IsTrue(BodyPartWear.CanTakeOff("hat", "cap_basic", "lifeverse_man")); Assert.IsFalse(BodyPartWear.CanTakeOff("hat", "none", "lifeverse_man")); Assert.IsFalse(BodyPartWear.CanTakeOff("bottom", "bare_bottom", "lifeverse_man")); Assert.IsTrue(BodyPartWear.CanTakeOff("top", "tee_basic", "lifeverse_man"));
        }
    }
}
