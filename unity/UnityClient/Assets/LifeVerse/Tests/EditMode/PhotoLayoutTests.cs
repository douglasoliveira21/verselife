using LifeVerse.Unity.UI;
using NUnit.Framework;

namespace LifeVerse.Unity.Tests.EditMode
{
    public sealed class PhotoLayoutTests
    {
        [Test]
        public void ThePictureIsAsLargeAsTheRoomAllows()
        {
            Assert.AreEqual((480f, false), PhotoColumns.Measure(900f, 700f, 40f), "never larger than its largest side");
            Assert.AreEqual((427f, false), PhotoColumns.Measure(900f, 600f, 173f), "the height, less what stands under it");
            Assert.AreEqual((282f, false), PhotoColumns.Measure(600f, 700f, 40f), "the width, less the other column");
            Assert.AreEqual((200f, false), PhotoColumns.Measure(900f, 150f, 40f), "never smaller than it can be seen");
        }

        [Test]
        public void InANarrowPageTheColumnsStandOneOverTheOther()
        {
            Assert.AreEqual((388f, true), PhotoColumns.Measure(400f, 700f, 40f)); Assert.AreEqual((480f, true), PhotoColumns.Measure(517f, 300f, 40f));
            Assert.IsFalse(PhotoColumns.Measure(518f, 700f, 40f).Stacked);
        }

        [Test]
        public void ThePlacesShowTheChosenOneBesideOnlyWithRoom()
        {
            var wide = GlobalSearchWindow.PlacesLayout(988f, 612f); Assert.AreEqual(380f, wide.Pane); Assert.AreEqual(3, wide.PerRow); Assert.AreEqual(184f, wide.Tile);
            var low = GlobalSearchWindow.PlacesLayout(988f, 340f); Assert.AreEqual(0f, low.Pane, "too low for a picture beside"); Assert.AreEqual(5, low.PerRow);
            var narrow = GlobalSearchWindow.PlacesLayout(620f, 612f); Assert.AreEqual(0f, narrow.Pane, "too narrow for both");
            var tiny = GlobalSearchWindow.PlacesLayout(150f, 600f); Assert.AreEqual(1, tiny.PerRow); Assert.Greater(tiny.Tile, 0f);
        }

        [Test]
        public void TheRingOfTheFaceFollowsThePresence()
        {
            Assert.AreEqual("online", ProfileHubWindow.PresenceMark("online")); Assert.AreEqual("busy", ProfileHubWindow.PresenceMark("busy"));
            Assert.AreEqual("invisible", ProfileHubWindow.PresenceMark("offline")); Assert.AreEqual("invisible", ProfileHubWindow.PresenceMark(""));
        }
    }
}
