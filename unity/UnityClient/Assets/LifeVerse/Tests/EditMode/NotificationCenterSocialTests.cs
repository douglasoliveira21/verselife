using System;
using LifeVerse.Unity.UI;
using NUnit.Framework;

namespace LifeVerse.Unity.Tests.EditMode
{
    public sealed class NotificationCenterSocialTests
    {
        [Test]
        public void TheCenterReadsFriendsAndMessagesToo()
        {
            var friend = Guid.NewGuid(); var talk = Guid.NewGuid();
            var page = CenterPage.Parse("{\"unread\":4,\"unreadByCategory\":{\"grupos\":0,\"convites\":1,\"amigos\":1,\"mensagens\":2,\"sistema\":0},\"skip\":0,\"hasMore\":false,\"items\":[" +
                "{\"source\":\"friend\",\"id\":\"" + friend + "\",\"category\":\"convites\",\"kind\":\"friend_request\",\"title\":\"Pedido de amizade\",\"body\":\"Bia quer ser sua amiga\",\"at\":\"2026-12-02T10:00:00Z\",\"read\":false,\"actions\":[\"accept\",\"decline\"]}," +
                "{\"source\":\"conversation\",\"id\":\"" + talk + "\",\"category\":\"mensagens\",\"kind\":\"message\",\"title\":\"2 mensagens de Caio\",\"body\":\"oi\",\"at\":\"2026-12-02T10:01:00Z\",\"read\":false,\"actions\":[]}]}");
            Assert.AreEqual(4, page.Unread); Assert.AreEqual(1, page.Amigos); Assert.AreEqual(2, page.Mensagens); Assert.AreEqual(2, page.UnreadOf("mensagens")); Assert.AreEqual(1, page.UnreadOf("amigos"));
            Assert.IsTrue(page.Items[0].IsFriendRequest && page.Items[0].CanAnswer && !page.Items[0].CanDelete);
            Assert.IsTrue(page.Items[1].IsConversation && !page.Items[1].CanAnswer && !page.Items[1].CanDelete);
            Assert.IsTrue(new CenterEntry { Source = "notice" }.CanDelete && new CenterEntry { Source = "group" }.CanDelete && !new CenterEntry { Source = "invite" }.CanDelete);
        }

        [Test]
        public void ToastsFollowTheirOwnCategory()
        {
            var settings = new UserSettings { ToastMessages = false }; var events = new LiveEvents(null, settings);
            Assert.IsFalse(events.ToastsOn("mensagens")); Assert.IsTrue(events.ToastsOn("amigos")); Assert.IsTrue(events.ToastsOn("convites"));
            settings.ToastFriends = false; Assert.IsFalse(events.ToastsOn("amigos")); Assert.AreEqual(6, NotificationCenterWindow.Tabs.Length);
        }
    }
}
