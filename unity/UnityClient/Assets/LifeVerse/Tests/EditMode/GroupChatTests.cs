using LifeVerse.Unity.UI;
using NUnit.Framework;

namespace LifeVerse.Unity.Tests.EditMode
{
    public sealed class GroupChatTests
    {
        [Test]
        public void TheChatIsAskedInPages()
        {
            Assert.AreEqual("/api/v1/groups/g/chat?take=50", GroupProfileWindow.ChatPath("/api/v1/groups/g", null));
            Assert.AreEqual("/api/v1/groups/g/chat?take=50&before=2026-12-02T10%3A00%3A00Z", GroupProfileWindow.ChatPath("/api/v1/groups/g", "2026-12-02T10:00:00Z"));
        }

        [Test]
        public void TheModeSaysWhoMayWrite()
        {
            Assert.AreEqual("", GroupProfileWindow.ModeWords("open", "", true, ""));
            StringAssert.Contains("só quem modera", GroupProfileWindow.ModeWords("staff", "", false, ""));
            StringAssert.Contains("você está nela", GroupProfileWindow.ModeWords("staff", "", true, ""));
            StringAssert.Contains("até um moderador abrir", GroupProfileWindow.ModeWords("locked", "", false, ""));
            StringAssert.Contains("Chat bloqueado até", GroupProfileWindow.ModeWords("locked", "2026-12-02T15:00:00Z", false, ""));
            StringAssert.Contains("silenciado", GroupProfileWindow.ModeWords("open", "", false, "2026-12-02T15:00:00Z"));
        }

        [Test]
        public void ModerationEntriesHaveWords()
        {
            foreach (var action in GroupProfileWindow.ModerationActions) Assert.AreNotEqual(action, GroupProfileWindow.ActionWords(action));
            Assert.AreEqual("outra", GroupProfileWindow.ActionWords("outra"));
        }
    }
}
