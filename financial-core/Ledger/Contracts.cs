namespace LifeVerse.FinancialCore.Ledger;

/// <summary>Which account: its type and its owner (a person, a group; <see cref="Guid.Empty"/> for the platform's accounts).</summary>
public sealed record AccountRef(string Type, Guid Owner);

/// <summary>Who the money goes to, and how much (a sale is paid to the seller and the platform's fee in one capture).</summary>
public sealed record Leg(AccountRef To, long Amount);

public sealed record TransferRequest(string IdempotencyKey, AccountRef From, IReadOnlyList<Leg> To, string Kind, Guid? ActorUserId = null, string? Memo = null, string? MetadataJson = null);
public sealed record HoldRequest(string IdempotencyKey, AccountRef From, long Amount, string Purpose, string? Reference = null, int? Minutes = null, Guid? ActorUserId = null);
public sealed record CaptureRequest(string IdempotencyKey, IReadOnlyList<Leg> To, Guid? ActorUserId = null, string? Memo = null);
public sealed record ReleaseRequest(string IdempotencyKey, Guid? ActorUserId = null, string? Reason = null);
public sealed record SupplyRequest(string IdempotencyKey, AccountRef Account, long Amount, string Reason, Guid? ActorUserId = null, Guid? ApprovedByUserId = null);
public sealed record BlockRequest(bool Blocked, string Reason, Guid? ActorUserId = null);
public sealed record LimitRequest(long? DailyLimit, string Reason, Guid? ActorUserId = null);

/// <summary>One line of a movement copied from the API's own ledger (phase 7a): debit or credit, never both.</summary>
public sealed record MirrorEntry(AccountRef Account, long Debit, long Credit);
/// <summary>A movement the API already made in its own ledger, copied as it is (same accounts, same amounts). The key is the API's transaction id, so a copy sent twice is written once.</summary>
public sealed record MirrorRequest(string IdempotencyKey, string Kind, Guid ExternalId, DateTimeOffset OccurredAt, IReadOnlyList<MirrorEntry> Entries);
public sealed record AccountBalance(Guid Id, string Type, Guid Owner, long Balance);

public sealed record TransactionView(Guid Id, string Kind, long Amount, string Memo, Guid? ActorUserId, DateTimeOffset CreatedAt, IReadOnlyList<EntryView> Entries);
public sealed record EntryView(string AccountType, Guid Owner, long Debit, long Credit);
public sealed record HoldView(Guid Id, string Status, long Amount, string Purpose, string Reference, DateTimeOffset ExpiresAt, Guid ReserveTransactionId, Guid? CloseTransactionId);
public sealed record BalanceView(string Type, Guid Owner, long Balance, bool Blocked, long? DailyTransferLimit);

/// <summary>
/// The rules the Core keeps, whoever asks: types of accounts and which of them a caller may move money out of.
/// Coins are created only by an issuance (from "issuance") and destroyed only by a burn (to "burn"); a hold account is moved only by a hold, a capture or a release.
/// </summary>
public static class AccountTypes
{
    public const string User = "user", Group = "group", Treasury = "treasury", Escrow = "escrow", Hold = "hold", Issuance = "issuance", Burn = "burn", Opening = "opening_balance";
    public static readonly string[] All = [User, Group, Treasury, Escrow, Hold, Issuance, Burn, Opening];
    /// <summary>What a transfer may take money from or give money to.</summary>
    public static readonly string[] Movable = [User, Group, Treasury, Escrow];
    /// <summary>The platform's accounts have no owner.</summary>
    public static bool IsPlatform(string type) => type is Treasury or Issuance or Burn or Opening or Hold;
    public static bool MayGoNegative(string type) => type is Issuance or Opening;
}

/// <summary>A refusal of the Core: an HTTP status and a code the caller can act on (insufficient_funds, wallet_blocked, daily_limit, …).</summary>
public sealed class CoreRefusal(int status, string code) : Exception(code)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
}
