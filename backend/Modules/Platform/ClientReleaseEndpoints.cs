namespace LifeVerse.Api.Modules.Platform;

/// What the desktop client may know about new versions. A version published from the administration panel (see ClientReleaseStore) answers first; without one, the configuration (ClientRelease:*) does.
/// The client decides what to do by comparing its own version with these two (see shared UpdateRules).
public sealed class ClientReleaseOptions
{
    public string Latest { get; init; } = string.Empty;
    public string Minimum { get; init; } = string.Empty;
    public string DownloadUrl { get; init; } = string.Empty;
    public string DownloadUrlWindows { get; init; } = string.Empty;
    public string DownloadUrlLinux { get; init; } = string.Empty;
    public string Notes { get; init; } = string.Empty;
    /// The SHA-256 (64 hex digits) of the Windows installer, when the build is published with one: the desktop client checks what it downloads against it. Empty: nothing to check against.
    public string Sha256Windows { get; init; } = string.Empty;
    /// The address players reach this API by (https://...), used in the link of a published installer. Empty: taken from the request.
    public string PublicBaseUrl { get; init; } = string.Empty;
}

public sealed record PublishReleaseRequest(string Version, bool Mandatory = true, string Notes = "");

public sealed record ClientReleaseInfo(string Latest, string Minimum, string DownloadUrl, string Notes, string Sha256 = "");

public static class ClientReleaseEndpoints
{
    public const string DownloadRoute = "/api/v1/client/download";

    public static IEndpointRouteBuilder MapClientReleaseEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/v1/client/release", async (string? platform, HttpContext context, ClientReleaseOptions options, ClientReleaseStore releases, ILogger<ClientReleaseStore> log, CancellationToken ct) =>
        {
            PublishedRelease? published = null;
            // a storage that cannot be reached must not keep anybody from learning what the configuration says
            try { published = await releases.CurrentAsync(ct); }
            catch (Exception exception) when (exception is IOException or HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested) { log.LogWarning(exception, "The published release could not be read"); }
            context.Response.Headers.CacheControl = "no-store";
            return Results.Ok(published is not null && ForWindows(platform) ? Describe(published, BaseUrl(context.Request, options)) : Describe(options, platform));
        }).WithName("GetClientRelease").WithTags("Platform").AllowAnonymous();

        endpoints.MapGet(DownloadRoute + "/{fileName}", async (string fileName, HttpContext context, ClientReleaseStore releases, CancellationToken ct) =>
        {
            // only the installer published now is handed out, by its own name
            if (await releases.CurrentAsync(ct) is not { } published || !string.Equals(fileName, published.FileName, StringComparison.Ordinal)) return Results.NotFound();
            if (await releases.OpenInstallerAsync(published, ct) is not { } stream) return Results.NotFound();
            context.Response.ContentLength = published.Size;   // the game shows how far the download is
            return Results.Stream(stream, "application/octet-stream", published.FileName);
        }).WithName("DownloadClient").WithTags("Platform").AllowAnonymous();

        var admin = endpoints.MapGroup("/api/v1/admin/releases").WithTags("Administration").RequireAuthorization();
        admin.MapGet("", async (HttpContext c, ClientReleaseOptions options, ClientReleaseStore releases, CancellationToken ct) =>
            !AdminEndpoints.Admin(c, out _) ? Results.Forbid() : Results.Ok(new { published = await releases.CurrentAsync(ct), configured = new { latest = options.Latest.Trim(), minimum = options.Minimum.Trim() }, partBytes = ClientReleaseStore.MaxPartBytes, maxBytes = ClientReleaseStore.MaxBytes }));
        admin.MapPost("/uploads", (HttpContext c, ClientReleaseStore releases) => !AdminEndpoints.Admin(c, out _) ? Results.Forbid() : Results.Ok(new { uploadId = releases.Begin(), received = 0 }));
        admin.MapGet("/uploads/{upload:guid}", (Guid upload, HttpContext c, ClientReleaseStore releases) =>
            !AdminEndpoints.Admin(c, out _) ? Results.Forbid() : releases.Received(upload) is { } received ? Results.Ok(new { uploadId = upload, received }) : Results.NotFound());
        admin.MapPut("/uploads/{upload:guid}", async (Guid upload, long offset, HttpContext c, ClientReleaseStore releases, CancellationToken ct) =>
        {
            if (!AdminEndpoints.Admin(c, out _)) return Results.Forbid();
            if (c.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit) limit.MaxRequestBodySize = ClientReleaseStore.MaxPartBytes + 1024;
            var (received, error) = await releases.AppendAsync(upload, offset, c.Request.Body, ct);
            return error switch
            {
                null => Results.Ok(new { received }),
                "unknown_upload" => Results.NotFound(new { error }),
                "wrong_offset" => Results.Json(new { error, received }, statusCode: StatusCodes.Status409Conflict),
                _ => Results.Json(new { error, received, message = "O arquivo ou a parte é grande demais." }, statusCode: StatusCodes.Status413PayloadTooLarge),
            };
        });
        admin.MapPost("/uploads/{upload:guid}/publish", async (Guid upload, PublishReleaseRequest request, HttpContext c, ClientReleaseStore releases, LifeVerse.Api.Data.LifeVerseDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            if (!AdminEndpoints.Admin(c, out var who)) return Results.Forbid();
            var outcome = await releases.PublishAsync(upload, request.Version, request.Mandatory, request.Notes, who, ct);
            if (outcome.Release is not { } release) return Results.Json(new { error = outcome.Error, message = outcome.Message }, statusCode: StatusCodes.Status400BadRequest);
            await AdminEndpoints.Audit(db, who, "client_release_published_" + release.Version + (request.Mandatory ? "_mandatory" : ""), "client_release", upload, clock.GetUtcNow(), ct);
            return Results.Ok(release);
        });
        admin.MapDelete("/current", async (HttpContext c, ClientReleaseStore releases, LifeVerse.Api.Data.LifeVerseDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            if (!AdminEndpoints.Admin(c, out var who)) return Results.Forbid();
            await releases.WithdrawAsync(ct);
            await AdminEndpoints.Audit(db, who, "client_release_withdrawn", "client_release", Guid.Empty, clock.GetUtcNow(), ct);
            return Results.NoContent();
        });
        return endpoints;
    }

    private static bool ForWindows(string? platform) => (platform ?? string.Empty).Trim().ToLowerInvariant() is "windows" or "";

    /// The answer for a published version: its link points back to this API.
    public static ClientReleaseInfo Describe(PublishedRelease published, string baseUrl) =>
        new(published.Version, published.Minimum, baseUrl.TrimEnd('/') + DownloadRoute + "/" + Uri.EscapeDataString(published.FileName), published.Notes, published.Sha256);

    /// Where players reach this API: the configured address, or the one of the request (behind a proxy that ends https, the scheme it reports).
    public static string BaseUrl(HttpRequest request, ClientReleaseOptions options)
    {
        if (IsWebLink(options.PublicBaseUrl)) return options.PublicBaseUrl.Trim();
        var reported = request.Headers["X-Forwarded-Proto"].ToString().Split(',')[0].Trim().ToLowerInvariant();
        return (reported == "https" ? "https" : request.Scheme) + "://" + request.Host.Value + request.PathBase.Value;
    }

    /// The platform-specific link when there is one, the general link otherwise. Only http(s) links are ever handed out,
    /// so a typo in the setting can't make the client open something else.
    public static ClientReleaseInfo Describe(ClientReleaseOptions options, string? platform)
    {
        var specific = (platform ?? string.Empty).Trim().ToLowerInvariant() switch { "windows" => options.DownloadUrlWindows, "linux" => options.DownloadUrlLinux, _ => string.Empty };
        var url = IsWebLink(specific) ? specific : options.DownloadUrl;
        var sha = (platform ?? string.Empty).Trim().ToLowerInvariant() == "windows" && IsSha256(options.Sha256Windows) ? options.Sha256Windows.Trim().ToLowerInvariant() : string.Empty;   // only for the file it belongs to
        return new ClientReleaseInfo(options.Latest.Trim(), options.Minimum.Trim(), IsWebLink(url) ? url : string.Empty, options.Notes.Length > 1000 ? options.Notes[..1000] : options.Notes, sha);
    }

    private static bool IsSha256(string text) => text.Trim().Length == 64 && text.Trim().All(Uri.IsHexDigit);

    private static bool IsWebLink(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https";
}
