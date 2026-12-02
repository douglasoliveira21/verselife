using System;
using LifeVerse.Unity.UI;
using NUnit.Framework;

namespace LifeVerse.Unity.Tests.EditMode
{
    public sealed class ConversationsWindowTests
    {
        [Test]
        public void MessagesAreAskedByPageWithTheSearchText()
        {
            var id = Guid.Parse("11111111-1111-1111-1111-111111111111");
            Assert.AreEqual("/api/v1/social/conversations/" + id + "/messages?page=1&pageSize=50", ConversationsWindow.MessagesPath(id, 0, ""));
            Assert.AreEqual("/api/v1/social/conversations/" + id + "/messages?page=3&pageSize=50&q=bom%20dia", ConversationsWindow.MessagesPath(id, 3, " bom dia "));
        }

        [Test]
        public void TheStateOfAMessageOfOnesOwnIsInWords()
        {
            Assert.AreEqual("", ConversationsWindow.MarkOf(Json.Rows("[{\"fromMe\":false,\"readAt\":\"2026-12-02T10:00:00Z\"}]")[0]));
            Assert.AreEqual("enviada", ConversationsWindow.MarkOf(Json.Rows("[{\"fromMe\":true}]")[0]));
            Assert.AreEqual("entregue", ConversationsWindow.MarkOf(Json.Rows("[{\"fromMe\":true,\"deliveredAt\":\"2026-12-02T10:00:00Z\"}]")[0]));
            Assert.AreEqual("lida", ConversationsWindow.MarkOf(Json.Rows("[{\"fromMe\":true,\"deliveredAt\":\"2026-12-02T10:00:00Z\",\"readAt\":\"2026-12-02T10:01:00Z\"}]")[0]));
        }

        [Test]
        public void ARefusalIsAnExplanation()
        {
            StringAssert.Contains("15 minutos", ConversationsWindow.Words(409, "{\"error\":\"edit_window_closed\"}"));
            StringAssert.Contains("não está recebendo", ConversationsWindow.Words(403, "{\"error\":\"friend_permission\"}"));
            StringAssert.Contains("Devagar", ConversationsWindow.Words(429, ""));
        }
    }
}
