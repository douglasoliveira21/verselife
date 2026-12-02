using System.Linq;
using LifeVerse.Unity.UI;
using NUnit.Framework;

namespace LifeVerse.Unity.Tests.EditMode
{
    public sealed class FriendListTests
    {
        private static Row[] Rows() => Json.Rows("[{\"id\":\"11111111-1111-1111-1111-111111111111\",\"displayName\":\"Bia\",\"favorite\":true,\"category\":\"\"},{\"id\":\"22222222-2222-2222-2222-222222222222\",\"displayName\":\"Caio\",\"favorite\":false,\"category\":\"Trabalho\"},{\"id\":\"33333333-3333-3333-3333-333333333333\",\"displayName\":\"Dani\",\"favorite\":false,\"category\":\"família\"},{\"id\":\"44444444-4444-4444-4444-444444444444\",\"displayName\":\"Edu\",\"favorite\":false,\"category\":\"Família\"},{\"id\":\"55555555-5555-5555-5555-555555555555\",\"displayName\":\"Fê\",\"favorite\":false,\"category\":\"\"}]").ToArray();

        [Test]
        public void FriendsAreShownByFavouritesThenEachListThenTheRest()
        {
            var groups = SocialWindow.FriendGroups(Rows().ToList());
            Assert.AreEqual(new[] { "Favoritos", "Família", "Trabalho", "Amigos" }, groups.Select(g => g.Title).ToArray());
            Assert.AreEqual(2, groups[1].Rows.Count); // "família" and "Família" are the same list
            Assert.AreEqual("Fê", groups[3].Rows.Single().Text("displayName"));
        }

        [Test]
        public void StatusAndRequestWords()
        {
            Assert.AreEqual("disponível", SocialWindow.StatusWords("online")); Assert.AreEqual("offline", SocialWindow.StatusWords("invisible")); Assert.AreEqual("offline", SocialWindow.StatusWords("???"));
            Assert.AreEqual(7, FriendSettingsWindow.Grants.Length); Assert.IsTrue(FriendSettingsWindow.Lists.Contains("Família"));
        }
    }
}
