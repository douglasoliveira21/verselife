using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Platform;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Economy;

public sealed record WalletDivergence(Guid UserId, string Username, long Wallet, long Ledger, long Difference);
public sealed record ChestDivergence(Guid GroupId, string Name, long Chest, long Ledger, long Difference);
public sealed record AccountTotal(string AccountType, int Accounts, long Balance);

/// <summary>What the reconciliation found. <see cref="Balanced"/> is true only when every wallet, chest and hold matches its entries, every transaction closes and all the accounts together add up to zero.</summary>
public sealed record ReconciliationReport(
    DateTimeOffset CheckedAt, bool Balanced,
    int WalletsChecked, int WalletsDivergent, IReadOnlyList<WalletDivergence> Wallets,
    int ChestsChecked, int ChestsDivergent, IReadOnlyList<ChestDivergence> Chests,
    long HeldInHolds, long HoldAccountBalance,
    int UnbalancedTransactions, int TransactionsWithoutEntries, long SumOfAllAccounts,
    long Issued, long Burned, long Opening, long InCirculation,
    IReadOnlyList<AccountTotal> Accounts);

/// <summary>
/// The check that the money everyone sees is the money the ledger says: each wallet against the credits minus debits of the person's "user" account, each group chest against its "group_treasury" account,
/// the land holds against the "land_hold" account, each transaction against itself (debits = credits) and the whole ledger against zero. It only reads.
/// </summary>
public static class Reconciliation
{
    /// <summary>The most divergent wallets and chests listed (the counts are always complete).</summary>
    public const int MaxListed = 200;

    public static IEndpointRouteBuilder MapReconciliation(this RouteGroupBuilder admin)
    {
        admin.MapGet("/reconciliation", async (HttpContext c, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct) => !AdminEndpoints.Admin(c, out _, AdminRoles.EconomyReaders) ? Results.Forbid() : Results.Ok(await RunAsync(db, clock.GetUtcNow(), ct)));
        return admin;
    }

    public static async Task<ReconciliationReport> RunAsync(LifeVerseDbContext db, DateTimeOffset now, CancellationToken ct)
    {
        var balances = await (from e in db.LedgerEntries.AsNoTracking() join a in db.LedgerAccounts.AsNoTracking() on e.AccountId equals a.Id
                              group e by new { a.AccountType, a.UserId, a.GroupId } into g
                              select new { g.Key.AccountType, g.Key.UserId, g.Key.GroupId, Balance = g.Sum(x => x.Credit - x.Debit) }).ToListAsync(ct);
        long Of(string type) => balances.Where(b => b.AccountType == type).Sum(b => b.Balance);

        // wallets
        var userLedger = balances.Where(b => b.AccountType == Ledger.UserAccount && b.UserId != null).GroupBy(b => b.UserId!.Value).ToDictionary(g => g.Key, g => g.Sum(x => x.Balance));
        var wallets = await db.Wallets.AsNoTracking().Select(w => new { w.UserId, w.AvailableCoins }).ToListAsync(ct);
        var walletOf = wallets.ToDictionary(w => w.UserId, w => w.AvailableCoins);
        var walletGaps = walletOf.Keys.Union(userLedger.Keys).Select(u => (User: u, Wallet: walletOf.GetValueOrDefault(u), Ledger: userLedger.GetValueOrDefault(u))).Where(x => x.Wallet != x.Ledger).ToList();
        var listedUsers = walletGaps.OrderByDescending(x => Math.Abs(x.Wallet - x.Ledger)).Take(MaxListed).ToList();
        var ids = listedUsers.Select(x => x.User).ToList();
        var names = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Username, ct);

        // group chests
        var chestLedger = balances.Where(b => b.AccountType == "group_treasury" && b.GroupId != null).GroupBy(b => b.GroupId!.Value).ToDictionary(g => g.Key, g => g.Sum(x => x.Balance));
        var chestOf = await db.GroupTreasuries.AsNoTracking().ToDictionaryAsync(t => t.GroupId, t => t.Balance, ct);
        var chestGaps = chestOf.Keys.Union(chestLedger.Keys).Select(g => (Group: g, Chest: chestOf.GetValueOrDefault(g), Ledger: chestLedger.GetValueOrDefault(g))).Where(x => x.Chest != x.Ledger).ToList();
        var listedChests = chestGaps.OrderByDescending(x => Math.Abs(x.Chest - x.Ledger)).Take(MaxListed).ToList();
        var groupIds = listedChests.Select(x => x.Group).ToList();
        var groupNames = await db.SocialGroups.AsNoTracking().Where(g => groupIds.Contains(g.Id)).ToDictionaryAsync(g => g.Id, g => g.Name, ct);

        // holds, transactions, totals
        var held = await db.PaymentHolds.AsNoTracking().Where(h => h.Status == "held").SumAsync(h => (long?)h.Amount, ct) ?? 0;
        var holdAccount = Of(Land.PaymentHolds.HoldAccount);
        var unbalanced = await db.LedgerEntries.AsNoTracking().GroupBy(e => e.TransactionId).Where(g => g.Sum(x => x.Debit) != g.Sum(x => x.Credit)).CountAsync(ct);
        var withoutEntries = await db.LedgerTransactions.AsNoTracking().CountAsync(t => t.Amount != 0 && !db.LedgerEntries.Any(e => e.TransactionId == t.Id), ct);
        var sum = balances.Sum(b => b.Balance);
        var issued = -Of(Ledger.Issuance); var burned = Of(Ledger.Burn); var opening = -Of(Ledger.Opening);
        var accounts = balances.GroupBy(b => b.AccountType).Select(g => new AccountTotal(g.Key, g.Count(), g.Sum(x => x.Balance))).OrderBy(a => a.AccountType, StringComparer.Ordinal).ToList();

        var balanced = walletGaps.Count == 0 && chestGaps.Count == 0 && held == holdAccount && unbalanced == 0 && sum == 0;
        return new ReconciliationReport(now, balanced,
            walletOf.Count, walletGaps.Count, [.. listedUsers.Select(x => new WalletDivergence(x.User, names.GetValueOrDefault(x.User, "?"), x.Wallet, x.Ledger, x.Wallet - x.Ledger))],
            chestOf.Count, chestGaps.Count, [.. listedChests.Select(x => new ChestDivergence(x.Group, groupNames.GetValueOrDefault(x.Group, "?"), x.Chest, x.Ledger, x.Chest - x.Ledger))],
            held, holdAccount, unbalanced, withoutEntries, sum, issued, burned, opening, issued + opening - burned, accounts);
    }
}
