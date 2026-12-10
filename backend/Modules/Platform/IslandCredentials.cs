using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using LifeVerse.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Platform;

public sealed record IslandCredentialRequest(Guid IslandId, Guid InstanceId);

/// <summary>
/// Financial Core, phase 4: each island server gets a credential of its own, tied to its island and its instance and valid for a short time, in place of the one key of the whole platform.
/// The supervisor (which keeps the platform key) asks for it before starting the island; the island renews it while it runs. With it an island reaches only its own routes
/// (/servers/{its instance}/…, its entry tokens, avatars' looks): it cannot register as another island, act for another instance or call the supervisor's routes.
/// </summary>
public static partial class IslandCredentials
{
    public const string Prefix = "lvi1.";
    private const string Header = "X-LifeVerse-Service-Key";
    private const string CallerKey = "lifeverse.island-caller";

    /// <summary>Who called a platform route: the supervisor (platform key) or one island (its credential).</summary>
    public sealed record Caller(bool Supervisor, Guid IslandId, Guid InstanceId);

    public static IEndpointRouteBuilder MapIslandCredentials(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/v1/platform/supervisor/island-credentials", IssueAsync).WithTags("Platform");
        endpoints.MapPost("/api/v1/platform/servers/{instanceId:guid}/credential", (Guid instanceId, HttpContext context, IConfiguration config, TimeProvider clock) =>
            Current(context) is { Supervisor: false } island && island.InstanceId == instanceId ? Results.Ok(Answer(config, island.IslandId, instanceId, clock.GetUtcNow())) : Results.Unauthorized()).WithTags("Platform");
        return endpoints;
    }

    private static TimeSpan Life(IConfiguration config) => TimeSpan.FromMinutes(Math.Clamp(config.GetValue<int?>("IslandServer:CredentialMinutes") ?? 120, 10, 24 * 60));
    private static object Answer(IConfiguration config, Guid island, Guid instance, DateTimeOffset now) { var (token, expires) = Issue(config, island, instance, now); return new { credential = token, expiresAt = expires }; }

    private static async Task<IResult> IssueAsync(IslandCredentialRequest request, HttpContext context, IConfiguration config, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (Current(context) is not { Supervisor: true }) return Results.Unauthorized();
        if (request.IslandId == Guid.Empty || request.InstanceId == Guid.Empty) return Results.BadRequest();
        if (!await db.Islands.AsNoTracking().AnyAsync(x => x.Id == request.IslandId && x.DeletedAt == null, ct)) return Results.NotFound(new { error = "island_not_found" });
        return Results.Ok(Answer(config, request.IslandId, request.InstanceId, clock.GetUtcNow()));
    }

    private static byte[] Key(IConfiguration config) =>
        HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(config["IslandServer:SharedKey"] ?? string.Empty), 32, info: Encoding.UTF8.GetBytes("lifeverse-island-credential"));

    public static (string Token, DateTimeOffset Expires) Issue(IConfiguration config, Guid island, Guid instance, DateTimeOffset now)
    {
        var expires = now + Life(config);
        var payload = Encoding.UTF8.GetBytes($"{island:N}|{instance:N}|{expires.ToUnixTimeMilliseconds()}");
        return (Prefix + B64(payload) + "." + B64(HMACSHA256.HashData(Key(config), payload)), expires);
    }

    public static (Guid Island, Guid Instance)? Read(IConfiguration config, string token, DateTimeOffset now)
    {
        if (!token.StartsWith(Prefix, StringComparison.Ordinal) || (config["IslandServer:SharedKey"] ?? string.Empty).Length < 32) return null;
        var parts = token[Prefix.Length..].Split('.'); if (parts.Length != 2 || Un64(parts[0]) is not { } payload || Un64(parts[1]) is not { } mac) return null;
        if (!CryptographicOperations.FixedTimeEquals(HMACSHA256.HashData(Key(config), payload), mac)) return null;
        var fields = Encoding.UTF8.GetString(payload).Split('|');
        if (fields.Length != 3 || !Guid.TryParseExact(fields[0], "N", out var island) || !Guid.TryParseExact(fields[1], "N", out var instance) || !long.TryParse(fields[2], out var expires)) return null;
        return now.ToUnixTimeMilliseconds() < expires ? (island, instance) : null;
    }

    private static bool IsPlatformKey(string sent, IConfiguration config)
    {
        var expected = config["IslandServer:SharedKey"] ?? string.Empty;
        return expected.Length >= 32 && sent.Length == expected.Length && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(sent), Encoding.UTF8.GetBytes(expected));
    }

    /// <summary>The caller of this request, read once from the header: null when the header is missing or wrong.</summary>
    public static Caller? Current(HttpContext context, IConfiguration? configuration = null)
    {
        if (context.Items.TryGetValue(CallerKey, out var known)) return known as Caller;
        var config = configuration ?? context.RequestServices?.GetService<IConfiguration>(); var sent = context.Request.Headers[Header].ToString(); Caller? caller = null;
        if (config is not null && sent.Length > 0)
        {
            if (IsPlatformKey(sent, config)) caller = new Caller(true, Guid.Empty, Guid.Empty);
            else if (Read(config, sent, (context.RequestServices?.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow()) is { } island) caller = new Caller(false, island.Island, island.Instance);
        }
        context.Items[CallerKey] = caller; return caller;
    }

    [GeneratedRegex(@"^/api/v1/platform/servers/(?<instance>[0-9a-fA-F\-]{36})(/|$)")] private static partial Regex InstancePath();

    /// <summary>The routes an island reaches (its own instance, the entry tokens, avatars' looks); the platform key is still accepted there unless IslandServer:PlatformKeyOnIslandRoutes=false.</summary>
    private static bool IslandRoute(string path) =>
        InstancePath().IsMatch(path) || path.Equals("/api/v1/platform/servers/register", StringComparison.OrdinalIgnoreCase) ||
        path.Equals("/api/v1/platform/entry-tokens/validate", StringComparison.OrdinalIgnoreCase) || path.StartsWith("/api/v1/platform/avatars/", StringComparison.OrdinalIgnoreCase);

    /// <summary>Keeps every island inside its own routes. Runs before the routes, so no handler has to remember it.</summary>
    public static IApplicationBuilder UseIslandCredentialScope(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        var path = context.Request.Path.Value ?? string.Empty;
        if (!path.StartsWith("/api/v1/platform/", StringComparison.OrdinalIgnoreCase) || context.Request.Headers[Header].Count == 0) { await next(); return; }
        var caller = Current(context); var config = context.RequestServices.GetRequiredService<IConfiguration>();
        if (caller is null) { context.Response.StatusCode = StatusCodes.Status401Unauthorized; return; }
        if (caller.Supervisor)
        {
            if (IslandRoute(path) && config.GetValue<bool?>("IslandServer:PlatformKeyOnIslandRoutes") == false) { context.Response.StatusCode = StatusCodes.Status403Forbidden; return; }
            await next(); return;
        }
        var mine = InstancePath().Match(path);
        var allowed = mine.Success ? Guid.TryParse(mine.Groups["instance"].Value, out var instance) && instance == caller.InstanceId : IslandRoute(path);
        if (!allowed) { context.Response.StatusCode = StatusCodes.Status403Forbidden; return; }
        await next();
    });

    private static string B64(byte[] data) => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    private static byte[]? Un64(string text) { try { var s = text.Replace('-', '+').Replace('_', '/'); return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '=')); } catch (FormatException) { return null; } }
}
