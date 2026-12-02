using LifeVerse.Unity.UI;
using NUnit.Framework;

namespace LifeVerse.Unity.Tests.EditMode
{
    public sealed class FriendActionsTests
    {
        [Test]
        public void AWhyIsSaidInWordsWhenAFriendCannotBeGoneTo()
        {
            StringAssert.Contains("não deixa ninguém", FriendActions.GoToRefusal("Bia", 403, "{\"error\":\"friend_permission\"}"));
            StringAssert.Contains("não está em nenhuma ilha", FriendActions.GoToRefusal("Bia", 403, "{\"error\":\"offline\"}"));
            Assert.AreEqual("/api/v1/social/friends", FriendActions.Route);
        }
    }
}
