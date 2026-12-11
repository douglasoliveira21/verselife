using System.Text;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.FinancialCore.Data;

/// <summary>
/// An account of the ledger: a person's wallet ("user"), a group's treasury ("group"), the money held during a purchase ("hold"),
/// or one of the platform's own ("treasury" for fees, "issuance" where coins are created, "burn" where they are destroyed, "opening_balance").
/// Platform accounts have no owner (<see cref="Guid.Empty"/>). <see cref="Balance"/> is credits minus debits of its entries, kept in step in the same
/// database transaction and checked by the reconciliation; only "issuance" and "opening_balance" may go below zero (the database refuses it for the others).
/// </summary>
public sealed class Account
{
    public Guid Id { get; set; }
    public required string Type { get; set; }
    public Guid OwnerId { get; set; }
    public long Balance { get; set; }
    public bool Blocked { get; set; }
    public string? BlockedReason { get; set; }
    /// <summary>How much a person may send to other people per UTC day; null = the service default.</summary>
    public long? DailyTransferLimit { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>One operation of the ledger (immutable): its entries always balance (the sum of debits equals the sum of credits).</summary>
public sealed class LedgerTransaction
{
    public Guid Id { get; set; }
    /// <summary>transfer, purchase, hold, capture, release, issuance, burn, …: what the caller says it is.</summary>
    public required string Kind { get; set; }
    public long Amount { get; set; }
    /// <summary>Who asked (the name of the client certificate) and the idempotency key it gave.</summary>
    public required string Source { get; set; }
    public required string IdempotencyKey { get; set; }
    public Guid? ActorUserId { get; set; }
    public string Memo { get; set; } = string.Empty;
    public string MetadataJson { get; set; } = "{}";
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>One side of a movement (immutable): a debit or a credit of one account.</summary>
public sealed class LedgerEntry
{
    public Guid Id { get; set; }
    public Guid TransactionId { get; set; }
    public Guid AccountId { get; set; }
    public long Debit { get; set; }
    public long Credit { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Money set apart during a purchase that also changes something outside the Core (an item, a parcel): captured to the seller when the other part is done, released back otherwise, or released when it expires.</summary>
public sealed class Hold
{
    public Guid Id { get; set; }
    public Guid AccountId { get; set; }
    public long Amount { get; set; }
    /// <summary>active, captured, released, expired.</summary>
    public required string Status { get; set; }
    public required string Purpose { get; set; }
    public string Reference { get; set; } = string.Empty;
    public Guid ReserveTransactionId { get; set; }
    public Guid? CloseTransactionId { get; set; }
    public required string Source { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
}

/// <summary>Every idempotency key ever used, with what was asked (a hash) and what was answered: the same key again gets the same answer, never a second movement.</summary>
public sealed class IdempotencyKey
{
    public required string Source { get; set; }
    public required string Key { get; set; }
    public required string Operation { get; set; }
    public required string RequestHash { get; set; }
    public int Status { get; set; }
    public required string ResponseJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Coins created (immutable): the transaction, why, who asked and who approved.</summary>
public sealed class Issuance
{
    public Guid Id { get; set; }
    public Guid TransactionId { get; set; }
    public Guid AccountId { get; set; }
    public long Amount { get; set; }
    public required string Reason { get; set; }
    public Guid? ActorUserId { get; set; }
    public Guid? ApprovedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Coins destroyed (immutable), with the same facts as an issuance.</summary>
public sealed class Burn
{
    public Guid Id { get; set; }
    public Guid TransactionId { get; set; }
    public Guid AccountId { get; set; }
    public long Amount { get; set; }
    public required string Reason { get; set; }
    public Guid? ActorUserId { get; set; }
    public Guid? ApprovedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Each change of a wallet's daily limit or block (immutable history).</summary>
public sealed class LimitChange
{
    public Guid Id { get; set; }
    public Guid AccountId { get; set; }
    /// <summary>daily_limit, block, unblock.</summary>
    public required string Change { get; set; }
    public long? Value { get; set; }
    public required string Reason { get; set; }
    public Guid? ActorUserId { get; set; }
    public required string Source { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Everything asked of the Core, done or refused (insert only).</summary>
public sealed class AuditLog
{
    public Guid Id { get; set; }
    public required string Source { get; set; }
    public required string Operation { get; set; }
    public string IdempotencyKey { get; set; } = string.Empty;
    public long Amount { get; set; }
    public Guid? ActorUserId { get; set; }
    public Guid? TransactionId { get; set; }
    /// <summary>ok, or the refusal code.</summary>
    public required string Result { get; set; }
    public string RemoteAddress { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class FinancialDb(DbContextOptions<FinancialDb> options) : DbContext(options)
{
    public const string Schema = "fin";

    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<LedgerTransaction> Transactions => Set<LedgerTransaction>();
    public DbSet<LedgerEntry> Entries => Set<LedgerEntry>();
    public DbSet<Hold> Holds => Set<Hold>();
    public DbSet<IdempotencyKey> IdempotencyKeys => Set<IdempotencyKey>();
    public DbSet<Issuance> Issuances => Set<Issuance>();
    public DbSet<Burn> Burns => Set<Burn>();
    public DbSet<LimitChange> LimitChanges => Set<LimitChange>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasDefaultSchema(Schema);
        b.Entity<Account>(e =>
        {
            e.ToTable("accounts", t => t.HasCheckConstraint("ck_accounts_not_negative", "balance >= 0 OR type IN ('issuance', 'opening_balance')"));
            e.HasKey(x => x.Id); e.Property(x => x.Type).HasMaxLength(32); e.Property(x => x.BlockedReason).HasMaxLength(500);
            e.HasIndex(x => new { x.Type, x.OwnerId }).IsUnique();
        });
        b.Entity<LedgerTransaction>(e =>
        {
            e.ToTable("transactions", t => t.HasCheckConstraint("ck_transactions_amount", "amount >= 0"));
            e.HasKey(x => x.Id); e.Property(x => x.Kind).HasMaxLength(40); e.Property(x => x.Source).HasMaxLength(64); e.Property(x => x.IdempotencyKey).HasMaxLength(200);
            e.Property(x => x.Memo).HasMaxLength(500); e.Property(x => x.MetadataJson).HasColumnType("jsonb");
            e.HasIndex(x => new { x.Source, x.IdempotencyKey }).IsUnique(); e.HasIndex(x => x.CreatedAt);
        });
        b.Entity<LedgerEntry>(e =>
        {
            e.ToTable("entries", t => t.HasCheckConstraint("ck_entries_one_side", "(debit > 0 AND credit = 0) OR (credit > 0 AND debit = 0)"));
            e.HasKey(x => x.Id); e.HasIndex(x => x.TransactionId); e.HasIndex(x => new { x.AccountId, x.CreatedAt });
            e.HasOne<LedgerTransaction>().WithMany().HasForeignKey(x => x.TransactionId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<Hold>(e =>
        {
            e.ToTable("holds", t => t.HasCheckConstraint("ck_holds_amount", "amount > 0"));
            e.HasKey(x => x.Id); e.Property(x => x.Status).HasMaxLength(16); e.Property(x => x.Purpose).HasMaxLength(64); e.Property(x => x.Reference).HasMaxLength(200); e.Property(x => x.Source).HasMaxLength(64);
            e.HasIndex(x => new { x.Status, x.ExpiresAt });
            e.HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<IdempotencyKey>(e =>
        {
            e.ToTable("idempotency_keys"); e.HasKey(x => new { x.Source, x.Key });
            e.Property(x => x.Source).HasMaxLength(64); e.Property(x => x.Key).HasMaxLength(200); e.Property(x => x.Operation).HasMaxLength(40); e.Property(x => x.RequestHash).HasMaxLength(64); e.Property(x => x.ResponseJson).HasColumnType("jsonb");
        });
        b.Entity<Issuance>(e => { e.ToTable("issuances", t => t.HasCheckConstraint("ck_issuances_amount", "amount > 0")); e.HasKey(x => x.Id); e.Property(x => x.Reason).HasMaxLength(500); e.HasOne<LedgerTransaction>().WithMany().HasForeignKey(x => x.TransactionId).OnDelete(DeleteBehavior.Restrict); });
        b.Entity<Burn>(e => { e.ToTable("burns", t => t.HasCheckConstraint("ck_burns_amount", "amount > 0")); e.HasKey(x => x.Id); e.Property(x => x.Reason).HasMaxLength(500); e.HasOne<LedgerTransaction>().WithMany().HasForeignKey(x => x.TransactionId).OnDelete(DeleteBehavior.Restrict); });
        b.Entity<LimitChange>(e => { e.ToTable("limit_changes"); e.HasKey(x => x.Id); e.Property(x => x.Change).HasMaxLength(16); e.Property(x => x.Reason).HasMaxLength(500); e.Property(x => x.Source).HasMaxLength(64); e.HasIndex(x => new { x.AccountId, x.CreatedAt }); });
        b.Entity<AuditLog>(e =>
        {
            e.ToTable("audit_logs"); e.HasKey(x => x.Id); e.Property(x => x.Source).HasMaxLength(64); e.Property(x => x.Operation).HasMaxLength(40); e.Property(x => x.IdempotencyKey).HasMaxLength(200);
            e.Property(x => x.Result).HasMaxLength(64); e.Property(x => x.RemoteAddress).HasMaxLength(64); e.HasIndex(x => x.CreatedAt);
        });

        // snake_case names, as in the API's database
        foreach (var entity in b.Model.GetEntityTypes())
            foreach (var property in entity.GetProperties()) property.SetColumnName(Snake(property.Name));
    }

    internal static string Snake(string name)
    {
        var sb = new StringBuilder(name.Length + 8);
        for (var i = 0; i < name.Length; i++) { var c = name[i]; if (char.IsUpper(c)) { if (i > 0) sb.Append('_'); sb.Append(char.ToLowerInvariant(c)); } else sb.Append(c); }
        return sb.ToString();
    }
}
