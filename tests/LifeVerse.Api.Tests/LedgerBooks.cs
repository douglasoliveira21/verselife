using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Economy;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>
/// The check every money path must pass since Phase 1 of the Financial Core: whatever it does, it adds no difference between a wallet (or chest) and its entries, every transaction it writes closes,
/// the whole ledger still sums to zero, and it writes no transaction without entries. Seeds may start with balances and no entries (the history from before): only what the operation adds is judged.
/// </summary>
internal static class LedgerBooks
{
    public static async Task<ReconciliationReport> KeptAsync(LifeVerseDbContext db, Func<Task> operation)
    {
        var before = await Reconciliation.RunAsync(db, DateTimeOffset.UtcNow, default);
        await operation();
        db.ChangeTracker.Clear();
        var after = await Reconciliation.RunAsync(db, DateTimeOffset.UtcNow, default);
        Assert.Equal(0, after.UnbalancedTransactions);
        Assert.Equal(0L, after.SumOfAllAccounts);
        Assert.Equal(before.TransactionsWithoutEntries, after.TransactionsWithoutEntries);
        Assert.Equal(Gaps(before), Gaps(after));
        Assert.Equal(before.Chests.ToDictionary(c => c.GroupId, c => c.Difference), after.Chests.ToDictionary(c => c.GroupId, c => c.Difference));
        return after;
    }

    private static Dictionary<Guid, long> Gaps(ReconciliationReport report) => report.Wallets.ToDictionary(w => w.UserId, w => w.Difference);
}
