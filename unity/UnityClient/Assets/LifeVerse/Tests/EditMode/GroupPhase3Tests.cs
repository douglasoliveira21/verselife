using LifeVerse.Unity.UI;
using NUnit.Framework;

namespace LifeVerse.Unity.Tests.EditMode
{
    public sealed class GroupPhase3Tests
    {
        [Test]
        public void TheMemberListIsAskedInPagesWithTheSearchText()
        {
            Assert.AreEqual("/api/v1/groups/x/members?pageSize=25&page=0", GroupProfileWindow.MembersPath("/api/v1/groups/x", "", 0));
            Assert.AreEqual("/api/v1/groups/x/members?pageSize=25&page=2&q=ana%20maria", GroupProfileWindow.MembersPath("/api/v1/groups/x", "  ana maria ", 2));
            Assert.AreEqual("/api/v1/groups/x/members?pageSize=25&page=0", GroupProfileWindow.MembersPath("/api/v1/groups/x", null, -3));
        }
    }
}
