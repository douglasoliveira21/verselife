namespace LifeVerse.Api.Data;

public sealed class AdminAudit { public Guid Id { get; set; } public Guid AdminUserId { get; set; } public required string Action { get; set; } public string TargetType { get; set; } = string.Empty; public Guid? TargetId { get; set; } public required string MetadataJson { get; set; } public DateTimeOffset CreatedAt { get; set; } public string? IpAddress { get; set; } public string? UserAgent { get; set; } }
public sealed class ModerationCase { public Guid Id { get; set; } public Guid? ReportId { get; set; } public Guid ReviewerUserId { get; set; } public required string Decision { get; set; } public required string EvidenceJson { get; set; } public string Notes { get; set; } = string.Empty; public DateTimeOffset CreatedAt { get; set; } }

/// <summary>An administrator with a second factor of their own and the roles they hold (Financial Core, phase 3). Who may be an administrator at all is still the LIFEVERSE_ADMIN_USER_IDS list; somebody on it without a row here holds every role, as before.</summary>
public sealed class AdminMember
{
    public Guid UserId { get; set; }
    /// <summary>The roles, separated by commas (see <c>AdminRoles</c>).</summary>
    public string Roles { get; set; } = string.Empty;
    /// <summary>The authenticator secret, encrypted; null until the person confirms it.</summary>
    public string? TotpSecret { get; set; }
    /// <summary>A secret being set up, encrypted, waiting for its first code.</summary>
    public string? TotpPending { get; set; }
    public DateTimeOffset? TotpConfirmedAt { get; set; }
    /// <summary>The last 30-second step a code was accepted for: the same code never passes twice.</summary>
    public long LastTotpStep { get; set; }
    public DateTimeOffset? DisabledAt { get; set; }
    public Guid? UpdatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Something an administrator asked for that a second one has to approve before it happens (a large adjustment of a wallet).</summary>
public sealed class AdminApproval
{
    public Guid Id { get; set; }
    public required string Kind { get; set; }
    public Guid RequestedBy { get; set; }
    public Guid TargetUserId { get; set; }
    public long Amount { get; set; }
    public required string Reason { get; set; }
    public required string IdempotencyKey { get; set; }
    /// <summary>pending, executed, rejected or expired.</summary>
    public required string Status { get; set; }
    public Guid? DecidedBy { get; set; }
    public string? DecisionReason { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
}
