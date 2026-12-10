using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Economy;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>Phase 1 of the Financial Core: administrative adjustments create and destroy coins through their own accounts, and the reconciliation sees a balance changed without entries.</summary>
public sealed class LedgerPhase1Tests : IDisposable
{
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
    private readonly LifeVerseDbContext _db = new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options);
    private readonly Guid _admin = Guid.NewGuid(), _user = Guid.NewGuid();

    public LedgerPhase1Tests()
    {
        _db.Users.Add(new User { Id = _user, Username = "cleo", NormalizedUsername = "CLEO", Email = "cleo@t.l", NormalizedEmail = "CLEO@T.L", PasswordHash = "x", CreatedAt = Now, UpdatedAt = Now });
        _db.SaveChanges();
    }
    public void Dispose() => _db.Dispose();

    private static int Status(IResult r) => r is IStatusCodeHttpResult { StatusCode: { } code } ? code : r is IValueHttpResult ? 200 : 0;
    private Task<IResult> Adjust(long amount, string key) => EconomyAdmin.AdjustAsAsync(_admin, _user, new WalletAdjustRequest(amount, "teste de ajuste", key), null, _db, new FixedClock(Now), default);

    [Fact]
    public async Task AnAdministrativeCreditIssuesAndADebitBurns()
    {
        var credit = await LedgerBooks.KeptAsync(_db, async () => { Assert.Equal(200, Status(await Adjust(1000, "adjust-0001"))); Assert.Equal(200, Status(await Adjust(1000, "adjust-0001"))); });
        Assert.Equal((1000L, 0L, 1000L), (credit.Issued, credit.Burned, credit.InCirculation));
        var debit = await LedgerBooks.KeptAsync(_db, async () => Assert.Equal(200, Status(await Adjust(-300, "adjust-0002"))));
        Assert.Equal((1000L, 300L, 700L), (debit.Issued, debit.Burned, debit.InCirculation));
        Assert.True(debit.Balanced); Assert.Equal(700L, (await _db.Wallets.AsNoTracking().SingleAsync()).AvailableCoins);
        await LedgerBooks.KeptAsync(_db, async () => Assert.Equal(409, Status(await Adjust(-701, "adjust-0003"))));                                                         // never below zero, and nothing written
    }

    [Fact]
    public async Task TheReconciliationSeesABalanceChangedWithoutEntries()
    {
        Assert.Equal(200, Status(await Adjust(500, "adjust-0001")));
        Assert.True((await Reconciliation.RunAsync(_db, Now, default)).Balanced);
        var wallet = await _db.Wallets.SingleAsync(); wallet.AvailableCoins += 40; await _db.SaveChangesAsync();                                                        // a balance changed by hand
        var report = await Reconciliation.RunAsync(_db, Now, default);
        Assert.False(report.Balanced); Assert.Equal(1, report.WalletsDivergent);
        var gap = Assert.Single(report.Wallets); Assert.Equal((_user, "cleo", 540L, 500L, 40L), (gap.UserId, gap.Username, gap.Wallet, gap.Ledger, gap.Difference));
    }
}
