using LifeVerse.Unity.UI;
using NUnit.Framework;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>"Enviar VerseCoin" on somebody's profile: the amount typed is checked before anything is sent, and the server's refusals become words.</summary>
    public sealed class ProfileCoinsTests
    {
        [Test]
        public void TheAmountIsCheckedBeforeItIsSent()
        {
            Assert.IsNull(ProfileHubWindow.CoinsProblem("10", 100, out var coins)); Assert.AreEqual(10, coins);
            Assert.IsNull(ProfileHubWindow.CoinsProblem(" 1.000 ", 5_000, out coins)); Assert.AreEqual(1_000, coins);   // the thousands dot people type
            Assert.IsNull(ProfileHubWindow.CoinsProblem("50", -1, out coins)); Assert.AreEqual(50, coins);               // the balance is not known yet: the server checks
            Assert.IsNotNull(ProfileHubWindow.CoinsProblem("101", 100, out _));
            foreach (var bad in new[] { "", "0", "-5", "abc", "1,5", "99999999999999999999" }) Assert.IsNotNull(ProfileHubWindow.CoinsProblem(bad, 1_000, out _), bad);
        }

        [Test]
        public void TheServersRefusalsBecomeWords()
        {
            StringAssert.Contains("saldo insuficiente", ProfileHubWindow.TransferRefusal(409, "{\"error\":\"transfer_rejected\"}"));
            StringAssert.Contains("limite", ProfileHubWindow.TransferRefusal(409, "{\"error\":\"limit_exceeded\"}"));
            StringAssert.Contains("tente de novo", ProfileHubWindow.TransferRefusal(409, "{\"error\":\"try_again\"}"));
            StringAssert.Contains("fora do ar", ProfileHubWindow.TransferRefusal(503, "{\"error\":\"core_unavailable\"}"));
            StringAssert.Contains("recusou", ProfileHubWindow.TransferRefusal(409, "{\"error\":\"core_refused\",\"code\":\"x\"}"));
            StringAssert.Contains("não existe", ProfileHubWindow.TransferRefusal(404, ""));
            Assert.IsNull(ProfileHubWindow.TransferRefusal(401, ""));   // the general words
        }
    }
}
