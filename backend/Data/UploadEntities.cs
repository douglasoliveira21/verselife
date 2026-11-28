namespace LifeVerse.Api.Data;

/// <summary>
/// A file a person sent, from the request to the end: what it was, what it cost and what came out of it. The pair (user, client key) is unique, so a request that is sent
/// again finds the first one instead of making a second item or charging again.
/// </summary>
public sealed class Upload
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public required string ClientKey { get; set; }
    /// <summary>Which of the ways in: asset, version, pack, avatar-model, avatar-wearable or avatar-animation.</summary>
    public required string Path { get; set; }
    public required string Category { get; set; }
    public required string FileHash { get; set; }
    public long FileSize { get; set; }
    /// <summary>The fingerprint of the other files that came with it (the levels of detail of a model), or empty when it came alone.</summary>
    public string PartsHash { get; set; } = string.Empty;
    public required string FileName { get; set; }
    /// <summary>What the platform measured in the file (the numbers the price comes from).</summary>
    public string MetricsJson { get; set; } = "{}";
    public long QuotedPrice { get; set; }
    public long ChargedPrice { get; set; }
    public Guid? HoldId { get; set; }
    public Guid? LedgerTransactionId { get; set; }
    public Guid? AssetId { get; set; }
    public Guid? ItemId { get; set; }
    /// <summary>processing, done or failed.</summary>
    public required string Status { get; set; }
    /// <summary>Where it is or where it stopped: validation, charge, store or done.</summary>
    public string Step { get; set; } = string.Empty;
    public string Error { get; set; } = string.Empty;
    /// <summary>Goes up each time the same upload is taken up again; two requests cannot both take it.</summary>
    public int Attempt { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// A file kept beside the one of a version of an asset: today, the lighter levels of detail of a model (the high level is the version's own file). It belongs to that
/// version and goes with it: copies and sales hand out the asset, and a new version publishes its own.
/// </summary>
public sealed class AssetVersionPart
{
    public Guid Id { get; set; }
    public Guid AssetVersionId { get; set; }
    public AssetVersion AssetVersion { get; set; } = null!;
    /// <summary>lod_medium, lod_low or lod_lowest.</summary>
    public required string Role { get; set; }
    public required string ContentHash { get; set; }
    public required string StorageKey { get; set; }
    public long ByteSize { get; set; }
    /// <summary>Measured by the platform.</summary>
    public int Triangles { get; set; }
    public int Vertices { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
