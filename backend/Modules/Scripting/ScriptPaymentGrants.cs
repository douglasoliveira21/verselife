using System.Security.Cryptography;
using System.Text;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Economy;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Scripting;

public sealed record PaymentGrantRequest(Guid IslandId, Guid ScriptId, long Amount, string RequestId);

/// <summary>
/// Financial Core, phase 4: the proof that the PLAYER agreed to a payment a script asked for. When the person presses "Pagar", their own game (signed in as them) asks for it here;
/// it names exactly that island, that script, that amount and that request, lasts 60 seconds, and the island only passes it on. With Economy:ScriptPaymentGrantRequired=true
/// the API moves nobody's money for an island without one, so a broken or dishonest island server cannot spend the coins of the people standing on it.
/// It is used once: the payment keeps the request in its idempotency key, and a second payment with the same request is the same payment.
/// </summary>
public static class ScriptPaymentGrants
{
    public const string Prefix = "lvp1.";
    public static readonly TimeSpan Life = TimeSpan.FromSeconds(60);

    public static IEndpointRouteBuilder MapScriptPaymentGrants(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/v1/scripting/payment-grants", CreateAsync).WithTags("Scripting").RequireAuthorization().RequireRateLimiting("auth");
        return endpoints;
    }

    internal static bool Required(IConfiguration? config) => config?.GetValue<bool?>("Economy:ScriptPaymentGrantRequired") ?? false;

    /// <summary>The request id as one text whatever way it was written (the island sends it without dashes, the game with them).</summary>
    internal static string Normal(string? requestId) => Guid.TryParse(requestId, out var id) ? id.ToString("N") : requestId?.Trim() ?? string.Empty;

    internal static async Task<IResult> CreateAsync(PaymentGrantRequest request, HttpContext context, IConfiguration config, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (!EconomyEndpoints.User(context, out var me)) return Results.Unauthorized();
        var requestId = Normal(request.RequestId);
        if (request.Amount < 1 || request.Amount > ScriptingEndpoints.MaxScriptPayment || requestId.Length is < 8 or > 100) return Results.BadRequest(new { error = "bad_amount" });
        var target = await (from script in db.ObjectScripts.AsNoTracking() join obj in db.BuildObjects.AsNoTracking() on script.ObjectId equals obj.Id
                            where script.Id == request.ScriptId && obj.IslandId == request.IslandId && obj.DeletedAt == null select new { obj.Name, obj.OwnerUserId }).SingleOrDefaultAsync(ct);
        if (target is null) return Results.NotFound();
        if (target.OwnerUserId == me) return Results.Conflict(new { error = "own_object" });
        var wallet = await db.Wallets.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == me, ct);
        if (wallet is { IsBlocked: true }) return Results.Conflict(new { error = "wallet_blocked" });
        if ((wallet?.AvailableCoins ?? 0) < request.Amount) return Results.Conflict(new { error = "insufficient_balance" });
        var receiver = await db.Users.AsNoTracking().Where(x => x.Id == target.OwnerUserId).Select(x => x.Username).SingleOrDefaultAsync(ct);
        var expires = clock.GetUtcNow() + Life;
        return Results.Ok(new { grant = Sign(config, me, request.IslandId, request.ScriptId, request.Amount, requestId, expires), expiresAt = expires, objectName = target.Name, receiver, amount = request.Amount });
    }

    private static byte[] Key(IConfiguration config) =>
        HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(config["Jwt:SigningKey"] ?? string.Empty), 32, info: Encoding.UTF8.GetBytes("lifeverse-script-payment-grant"));

    internal static string Sign(IConfiguration config, Guid payer, Guid island, Guid script, long amount, string requestId, DateTimeOffset expires)
    {
        var payload = Encoding.UTF8.GetBytes(string.Join('|', payer.ToString("N"), island.ToString("N"), script.ToString("N"), amount, Normal(requestId), expires.ToUnixTimeMilliseconds()));
        return Prefix + B64(payload) + "." + B64(HMACSHA256.HashData(Key(config), payload));
    }

    /// <summary>Whether the grant is this player's agreement to exactly this payment, still in time.</summary>
    internal static bool Matches(IConfiguration config, string? grant, Guid payer, Guid island, Guid script, long amount, string requestId, DateTimeOffset now)
    {
        if (grant is null || !grant.StartsWith(Prefix, StringComparison.Ordinal) || (config["Jwt:SigningKey"] ?? string.Empty).Length < 32) return false;
        var parts = grant[Prefix.Length..].Split('.'); if (parts.Length != 2 || Un64(parts[0]) is not { } payload || Un64(parts[1]) is not { } mac) return false;
        if (!CryptographicOperations.FixedTimeEquals(HMACSHA256.HashData(Key(config), payload), mac)) return false;
        var fields = Encoding.UTF8.GetString(payload).Split('|');
        return fields.Length == 6 && fields[0] == payer.ToString("N") && fields[1] == island.ToString("N") && fields[2] == script.ToString("N") && fields[3] == amount.ToString(System.Globalization.CultureInfo.InvariantCulture)
            && fields[4] == Normal(requestId) && long.TryParse(fields[5], out var expires) && now.ToUnixTimeMilliseconds() < expires;
    }

    private static string B64(byte[] data) => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    private static byte[]? Un64(string text) { try { var s = text.Replace('-', '+').Replace('_', '/'); return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '=')); } catch (FormatException) { return null; } }
}
