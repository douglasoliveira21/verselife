using LifeVerse.Unity.UI;
using NUnit.Framework;

namespace LifeVerse.Unity.Tests.EditMode
{
    public sealed class InterfaceFinishTests
    {
        [Test]
        public void ALongNameOfTheBarShrinksUntilItFits_AndStopsAtTheSmallestSize()
        {
            Assert.AreEqual(13f, UiKit.ToolFontFor(60f, 72f));      // fits as it is
            Assert.AreEqual(11f, UiKit.ToolFontFor(85f, 72f));      // 85 at 13 is 71.9 at 11
            Assert.AreEqual(UiKit.ToolFontMin, UiKit.ToolFontFor(200f, 72f)); // never smaller; the tooltip has the whole name
            Assert.AreEqual(13f, UiKit.ToolFontFor(0f, 72f));       // nothing measured yet
        }

        [Test]
        public void WindowIconsUseTheVarandaArtWhenItHasTheSameThing()
        {
            Assert.AreEqual("settings", VarandaIcons.Equivalent("settings"));
            Assert.AreEqual("voice", VarandaIcons.Equivalent("mic"));
            Assert.AreEqual("inventory", VarandaIcons.Equivalent("bag"));
            Assert.AreEqual("back", VarandaIcons.Equivalent("chevron-left"));
            Assert.IsNull(VarandaIcons.Equivalent("scissors")); // no Varanda art: the line icon stays
            Assert.IsNull(VarandaIcons.Equivalent(null));
            foreach (var name in new[] { "settings", "people", "help", "send", "close", "coin", "coins", "map", "camera", "photo", "info", "chat", "mic", "bag", "search", "hammer", "bell", "chevron-left", "move" })
                Assert.IsNotNull(VarandaIcons.Equivalent(name), name);
        }
    }
}
