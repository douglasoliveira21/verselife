using LifeVerse.Api.Data;

namespace LifeVerse.Api.Modules.Economy;

/// <summary>
/// The double entry of the paths that move coins between people, or into and out of existence: every coin that leaves an account enters another, in the same transaction.
/// A user's ledger balance (credits minus debits of the "user" account) is what the wallet must show; <see cref="Reconciliation"/> compares the two.
/// Coins are created only through the <see cref="Issuance"/> account (a VerseCoin purchase, an administrative credit) and destroyed only through <see cref="Burn"/> (a refund, an administrative debit),
/// so issued minus burned is the money in circulation.
/// </summary>
public static class Ledger
{
    /// <summary>The account coins come from when they are created. Its balance is minus everything ever issued.</summary>
    public const string Issuance = "issuance";
    /// <summary>The account coins go to when they are taken out of circulation. Its balance is everything ever burned.</summary>
    public const string Burn = "burn";
    /// <summary>The account that balances the history from before every movement had its entries (written once by docs/financeiro/sql/fase1-abertura.sql).</summary>
    public const string Opening = "opening_balance";
    public const string UserAccount = "user";

    /// <summary>One movement of <paramref name="amount"/> from the account <paramref name="from"/> to <paramref name="to"/>, as two entries of <paramref name="transaction"/>.</summary>
    internal static void Post(LifeVerseDbContext db, LedgerTransaction transaction, LedgerAccount from, LedgerAccount to, long amount, DateTimeOffset now)
    {
        if (amount <= 0) return; // nothing moved (a refund of coins already spent takes 0): no entries, so nothing to unbalance
        db.LedgerEntries.Add(new LedgerEntry { Id = Guid.NewGuid(), TransactionId = transaction.Id, AccountId = from.Id, Debit = amount, Credit = 0, CreatedAt = now });
        db.LedgerEntries.Add(new LedgerEntry { Id = Guid.NewGuid(), TransactionId = transaction.Id, AccountId = to.Id, Debit = 0, Credit = amount, CreatedAt = now });
    }

    internal static Task<LedgerAccount> UserAsync(LifeVerseDbContext db, Guid userId, DateTimeOffset now, CancellationToken ct) => Land.LandCommerce.AccountAsync(db, userId, UserAccount, now, ct);
    internal static Task<LedgerAccount> PlatformAsync(LifeVerseDbContext db, string type, DateTimeOffset now, CancellationToken ct) => Land.LandCommerce.AccountAsync(db, null, type, now, ct);

    /// <summary>Coins from one person to another.</summary>
    internal static async Task MoveAsync(LifeVerseDbContext db, LedgerTransaction transaction, Guid fromUser, Guid toUser, long amount, DateTimeOffset now, CancellationToken ct) =>
        Post(db, transaction, await UserAsync(db, fromUser, now, ct), await UserAsync(db, toUser, now, ct), amount, now);

    /// <summary>New coins into a person's wallet.</summary>
    internal static async Task IssueAsync(LifeVerseDbContext db, LedgerTransaction transaction, Guid toUser, long amount, DateTimeOffset now, CancellationToken ct) =>
        Post(db, transaction, await PlatformAsync(db, Issuance, now, ct), await UserAsync(db, toUser, now, ct), amount, now);

    /// <summary>Coins taken out of a person's wallet and out of circulation.</summary>
    internal static async Task BurnAsync(LifeVerseDbContext db, LedgerTransaction transaction, Guid fromUser, long amount, DateTimeOffset now, CancellationToken ct) =>
        Post(db, transaction, await UserAsync(db, fromUser, now, ct), await PlatformAsync(db, Burn, now, ct), amount, now);
}
