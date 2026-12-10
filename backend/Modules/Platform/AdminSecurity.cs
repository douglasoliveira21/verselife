using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LifeVerse.Api.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Platform;

public sealed record AdminCodeRequest(string Code);
public sealed record AdminMemberRequest(string[] Roles, string Reason);
public sealed record AdminReasonRequest(string Reason);

/// <summary>The roles of the administration (Financial Core, phase 3). Somebody on LIFEVERSE_ADMIN_USER_IDS without a row in platform.admin_members holds them all, as before phase 3.</summary>
public static class AdminRoles
{
    /// <summary>Administrador geral: people, groups, islands, moderation, library, versions.</summary>
    public const string General = "admin";
    /// <summary>Operador financeiro: adjusts, blocks and limits wallets; approves large adjustments of the others.</summary>
    public const string Finance = "finance";
    /// <summary>Auditor: reads the economy, the check of the ledger and the records; changes nothing.</summary>
    public const string Auditor = "auditor";
    /// <summary>Responsável por pagamentos: reads the economy (the payment screens come with phase 5).</summary>
    public const string Payments = "payments";
    /// <summary>Administrador de segurança: who holds which role, the second factors and the records.</summary>
    public const string Security = "security";
    /// <summary>Any administrator who passed the second step, whatever the roles.</summary>
    public const string Any = "*";

    public static readonly string[] All = [General, Finance, Auditor, Payments, Security];
    /// <summary>Who may read the economy.</summary>
    public static readonly string[] EconomyReaders = [Finance, Auditor, Payments];
    /// <summary>Who may read the records.</summary>
    public static readonly string[] RecordReaders = [General, Auditor, Security];

    public static string[] Parse(string? roles) => All.Where((roles ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Contains).ToArray();
    public static string Join(IEnumerable<string> roles) { var set = roles.ToHashSet(StringComparer.Ordinal); return string.Join(',', All.Where(set.Contains)); }
}

/// <summary>Where an administrator's request came from, so every audit record written while answering it carries the address and the browser.</summary>
public static class AdminRequest
{
    private static readonly AsyncLocal<(string? Ip, string? Agent)?> Current = new();

    public static IApplicationBuilder UseAdminRequestStamp(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        if (!context.Request.Path.StartsWithSegments("/api/v1/admin")) { await next(); return; }
        Current.Value = (Cut(context.Connection.RemoteIpAddress?.ToString(), 64), Cut(context.Request.Headers.UserAgent.ToString(), 256));
        try { await next(); } finally { Current.Value = null; }
    });

    internal static void Stamp(DbContext db)
    {
        if (Current.Value is not { } request) return;
        foreach (var entry in db.ChangeTracker.Entries<AdminAudit>())
            if (entry.State == EntityState.Added && entry.Entity.IpAddress is null) { entry.Entity.IpAddress = request.Ip; entry.Entity.UserAgent = request.Agent; }
    }

    private static string? Cut(string? value, int max) => string.IsNullOrEmpty(value) ? null : value.Length <= max ? value : value[..max];
}

/// <summary>Codes of an authenticator app (RFC 6238: HMAC-SHA1, 6 digits, 30 seconds), with one step of tolerance each way and never the same step twice.</summary>
internal static class Totp
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static string NewSecret() => ToBase32(RandomNumberGenerator.GetBytes(20));
    public static long Step(DateTimeOffset now) => now.ToUnixTimeSeconds() / 30;

    public static string Code(byte[] key, long step)
    {
        Span<byte> message = stackalloc byte[8]; BinaryPrimitives.WriteInt64BigEndian(message, step);
        var hash = HMACSHA1.HashData(key, message); var offset = hash[^1] & 0x0f;
        var value = ((hash[offset] & 0x7f) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (value % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>The step the code belongs to, when it is right and newer than <paramref name="lastStep"/>; otherwise null.</summary>
    public static long? Match(string secret, string? code, DateTimeOffset now, long lastStep)
    {
        if (code is not { Length: 6 } || !code.All(char.IsAsciiDigit) || FromBase32(secret) is not { } key) return null;
        var current = Step(now); long? found = null;
        for (var step = current - 1; step <= current + 1; step++)   // every step is compared, so the time taken does not tell which one matched
            if (step > lastStep && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Code(key, step)), Encoding.ASCII.GetBytes(code))) found ??= step;
        return found;
    }

    public static string ToBase32(byte[] data)
    {
        var text = new StringBuilder(); int buffer = 0, bits = 0;
        foreach (var b in data) { buffer = (buffer << 8) | b; bits += 8; while (bits >= 5) { text.Append(Alphabet[(buffer >> (bits - 5)) & 31]); bits -= 5; } }
        if (bits > 0) text.Append(Alphabet[(buffer << (5 - bits)) & 31]);
        return text.ToString();
    }

    public static byte[]? FromBase32(string text)
    {
        var bytes = new List<byte>(); int buffer = 0, bits = 0;
        foreach (var c in text.Trim().TrimEnd('=').ToUpperInvariant())
        {
            var value = Alphabet.IndexOf(c); if (value < 0) return null;
            buffer = (buffer << 5) | value; bits += 5;
            if (bits >= 8) { bytes.Add((byte)((buffer >> (bits - 8)) & 0xff)); bits -= 8; }
        }
        return bytes.Count == 0 ? null : bytes.ToArray();
    }
}

/// <summary>The keys of the administration, derived from Admin:SecretKey (or, without it, Jwt:SigningKey): one seals the authenticator secrets in the database, the other signs the sessions of the second step.</summary>
internal static class AdminKeys
{
    private static readonly byte[] Fallback = RandomNumberGenerator.GetBytes(32);   // only where nothing is configured (tests): lasts while the process does

    public static byte[] For(IServiceProvider? services, string purpose)
    {
        var configuration = services?.GetService<IConfiguration>();
        var root = configuration?["Admin:SecretKey"] is { Length: >= 32 } own ? own : configuration?["Jwt:SigningKey"];
        return HKDF.DeriveKey(HashAlgorithmName.SHA256, string.IsNullOrEmpty(root) ? Fallback : Encoding.UTF8.GetBytes(root), 32, info: Encoding.UTF8.GetBytes("lifeverse-admin-" + purpose));
    }

    public static string Seal(IServiceProvider? services, string plain)
    {
        var nonce = RandomNumberGenerator.GetBytes(12); var data = Encoding.UTF8.GetBytes(plain); var sealedData = new byte[data.Length]; var tag = new byte[16];
        using (var aes = new AesGcm(For(services, "totp"), 16)) aes.Encrypt(nonce, data, sealedData, tag);
        return Convert.ToBase64String([.. nonce, .. sealedData, .. tag]);
    }

    public static string? Open(IServiceProvider? services, string? sealedText)
    {
        try
        {
            if (sealedText is null) return null;
            var all = Convert.FromBase64String(sealedText); if (all.Length < 29) return null;
            var plain = new byte[all.Length - 28];
            using (var aes = new AesGcm(For(services, "totp"), 16)) aes.Decrypt(all.AsSpan(0, 12), all.AsSpan(12, plain.Length), all.AsSpan(12 + plain.Length), plain);
            return Encoding.UTF8.GetString(plain);
        }
        catch (Exception e) when (e is FormatException or CryptographicException) { return null; }
    }
}

/// <summary>
/// What the panel keeps after the second step: a short signed token naming the administrator, the sign-in session it belongs to, the roles and when it ends.
/// It is worthless with another account or another sign-in, and every token of a person ends when their roles or second factor change.
/// </summary>
internal static class AdminSessions
{
    public const string Prefix = "lva1.";
    private static readonly ConcurrentDictionary<Guid, long> EndedBefore = new();

    public static void EndAll(Guid user, DateTimeOffset now) => EndedBefore[user] = now.ToUnixTimeMilliseconds();

    public static (string Token, DateTimeOffset Expires) Issue(IServiceProvider? services, Guid user, string? sid, string[] roles, DateTimeOffset now, TimeSpan life)
    {
        var expires = now + life;
        var payload = Encoding.UTF8.GetBytes(string.Join('|', user.ToString("N"), sid ?? string.Empty, AdminRoles.Join(roles), now.ToUnixTimeMilliseconds(), expires.ToUnixTimeMilliseconds()));
        return (Prefix + Base64Url(payload) + "." + Base64Url(HMACSHA256.HashData(AdminKeys.For(services, "session"), payload)), expires);
    }

    /// <summary>The roles the token carries, when it is this person's, of this sign-in, signed, current and not ended; otherwise null.</summary>
    public static string[]? Read(IServiceProvider? services, string token, Guid user, string? sid, DateTimeOffset now)
    {
        var parts = token[Prefix.Length..].Split('.'); if (parts.Length != 2) return null;
        if (FromBase64Url(parts[0]) is not { } payload || FromBase64Url(parts[1]) is not { } mac) return null;
        if (!CryptographicOperations.FixedTimeEquals(HMACSHA256.HashData(AdminKeys.For(services, "session"), payload), mac)) return null;
        var fields = Encoding.UTF8.GetString(payload).Split('|'); if (fields.Length != 5) return null;
        if (fields[0] != user.ToString("N") || fields[1] != (sid ?? string.Empty)) return null;
        if (!long.TryParse(fields[3], out var issued) || !long.TryParse(fields[4], out var expires) || now.ToUnixTimeMilliseconds() >= expires) return null;
        if (EndedBefore.TryGetValue(user, out var ended) && issued <= ended) return null;
        return AdminRoles.Parse(fields[2]);
    }

    private static string Base64Url(byte[] data) => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    private static byte[]? FromBase64Url(string text)
    {
        try { var s = text.Replace('-', '+').Replace('_', '/'); return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '=')); }
        catch (FormatException) { return null; }
    }
}

/// <summary>
/// The second step of the administration and who holds which role (Financial Core, phase 3):
/// an authenticator code per person in place of the one shared code, and the roles kept by the security administrator, every change with a reason and an audit record.
/// </summary>
public static class AdminSecurity
{
    internal static IEndpointRouteBuilder MapAdminSecurity(this IEndpointRouteBuilder endpoints)
    {
        var admin = endpoints.MapGroup("/api/v1/admin").WithTags("Administration security").RequireAuthorization();
        admin.MapPost("/verify", VerifyAsync).RequireRateLimiting("auth");
        admin.MapGet("/mfa", MineAsync); admin.MapPost("/mfa/setup", SetupAsync); admin.MapPost("/mfa/confirm", ConfirmAsync).RequireRateLimiting("auth");
        admin.MapGet("/security/members", MembersAsync); admin.MapPut("/security/members/{id:guid}", RolesAsync);
        admin.MapPost("/security/members/{id:guid}/disable", (Guid id, [FromBody] AdminReasonRequest r, HttpContext c, LifeVerseDbContext d, TimeProvider t, CancellationToken ct) => SwitchAsync(id, r, false, c, d, t, ct));
        admin.MapPost("/security/members/{id:guid}/enable", (Guid id, [FromBody] AdminReasonRequest r, HttpContext c, LifeVerseDbContext d, TimeProvider t, CancellationToken ct) => SwitchAsync(id, r, true, c, d, t, ct));
        admin.MapPost("/security/members/{id:guid}/reset-mfa", ResetAsync);
        return endpoints;
    }

    /// <summary>Whether the one code of the server (LIFEVERSE_ADMIN_MFA_TOKEN) is still accepted from people who have no authenticator yet. Admin:SharedCode=false ends it.</summary>
    internal static bool SharedCodeAllowed(IServiceProvider? services) => services?.GetService<IConfiguration>()?.GetValue<bool?>("Admin:SharedCode") ?? true;

    internal static bool SharedCodeMatches(string sent)
    {
        var code = Environment.GetEnvironmentVariable("LIFEVERSE_ADMIN_MFA_TOKEN"); if (string.IsNullOrWhiteSpace(code)) return false;
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(sent), Encoding.UTF8.GetBytes(code));
    }

    private static TimeSpan SessionLife(IServiceProvider? services) => TimeSpan.FromMinutes(Math.Clamp(services?.GetService<IConfiguration>()?.GetValue<int?>("Admin:SessionMinutes") ?? 30, 5, 240));
    private static string? Sid(HttpContext c) => c.User.FindFirstValue("sid");
    private static bool ReasonOk(string? reason) => reason?.Trim() is { Length: >= 3 and <= 200 };

    /// <summary>The roles an administrator holds on this request, or null when the second step is missing or wrong.</summary>
    internal static string[]? RolesOf(HttpContext context, Guid user)
    {
        var sent = context.Request.Headers["X-Admin-MFA"].ToString(); var services = context.RequestServices;
        var now = (services?.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow();
        if (sent.StartsWith(AdminSessions.Prefix, StringComparison.Ordinal)) return AdminSessions.Read(services, sent, user, Sid(context), now);
        if (!SharedCodeAllowed(services) || !SharedCodeMatches(sent)) return null;
        // the shared code still opens the door, but only for somebody without an authenticator of their own and not disabled
        var member = services?.GetService<LifeVerseDbContext>()?.AdminMembers.AsNoTracking().FirstOrDefault(x => x.UserId == user);
        if (member is { TotpConfirmedAt: not null } or { DisabledAt: not null }) return null;
        return member is null ? AdminRoles.All : AdminRoles.Parse(member.Roles);
    }

    private static void Record(LifeVerseDbContext db, Guid admin, string action, Guid? target, object metadata, DateTimeOffset now) =>
        db.AdminAudits.Add(new AdminAudit { Id = Guid.NewGuid(), AdminUserId = admin, Action = action, TargetType = "admin", TargetId = target, MetadataJson = JsonSerializer.Serialize(metadata), CreatedAt = now });

    // ---- the second step ------------------------------------------------------------------------------------------------------------------

    internal static async Task<IResult> VerifyAsync(HttpContext c, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (!AdminEndpoints.Listed(c, out var me)) return Results.Forbid();
        var now = clock.GetUtcNow(); var code = c.Request.Headers["X-Admin-MFA"].ToString().Trim(); var services = c.RequestServices;
        var member = await db.AdminMembers.FirstOrDefaultAsync(x => x.UserId == me, ct);
        string[]? roles = null; var method = "";
        if (member?.DisabledAt is null)
        {
            if (member is { TotpConfirmedAt: not null } && AdminKeys.Open(services, member.TotpSecret) is { } secret && Totp.Match(secret, code, now, member.LastTotpStep) is { } step)
            { member.LastTotpStep = step; member.UpdatedAt = now; roles = AdminRoles.Parse(member.Roles); method = "authenticator"; }
            else if (member?.TotpConfirmedAt is null && SharedCodeAllowed(services) && SharedCodeMatches(code))
            { roles = member is null ? AdminRoles.All : AdminRoles.Parse(member.Roles); method = "shared_code"; }
        }
        if (roles is null)
        {
            db.ChangeTracker.Clear(); Record(db, me, "admin_mfa_failed", me, new { result = member?.DisabledAt is null ? "wrong_code" : "disabled" }, now);
            await db.SaveChangesAsync(ct); return Results.Forbid();
        }
        Record(db, me, "admin_signed_in", me, new { method, roles, result = "ok" }, now);
        try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return Results.Forbid(); }   // the same code sent twice at once: one of them passes
        var (token, expires) = AdminSessions.Issue(services, me, Sid(c), roles, now, SessionLife(services));
        return Results.Ok(new { token, expiresAt = expires, roles, authenticator = member?.TotpConfirmedAt is not null, sharedCode = method == "shared_code" });
    }

    // ---- one's own authenticator ----------------------------------------------------------------------------------------------------------

    internal static async Task<IResult> MineAsync(HttpContext c, LifeVerseDbContext db, CancellationToken ct)
    {
        if (!AdminEndpoints.Admin(c, out var me, AdminRoles.Any)) return Results.Forbid();
        var member = await db.AdminMembers.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == me, ct);
        return Results.Ok(new { enabled = member?.TotpConfirmedAt is not null, pending = member?.TotpPending is not null, enabledAt = member?.TotpConfirmedAt, sharedCodeAllowed = SharedCodeAllowed(c.RequestServices), roles = AdminEndpoints.RolesOf(c, me) });
    }

    internal static async Task<IResult> SetupAsync(HttpContext c, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (!AdminEndpoints.Admin(c, out var me, AdminRoles.Any)) return Results.Forbid();
        var now = clock.GetUtcNow(); var member = await db.AdminMembers.FirstOrDefaultAsync(x => x.UserId == me, ct);
        if (member?.TotpConfirmedAt is not null) return Results.Conflict(new { error = "already_enabled" });
        if (member is null) db.AdminMembers.Add(member = new AdminMember { UserId = me, Roles = AdminRoles.Join(AdminEndpoints.RolesOf(c, me) ?? []), CreatedAt = now });
        var secret = Totp.NewSecret(); member.TotpPending = AdminKeys.Seal(c.RequestServices, secret); member.UpdatedAt = now;
        Record(db, me, "admin_mfa_setup_started", me, new { result = "ok" }, now);
        try { await db.SaveChangesAsync(ct); } catch (DbUpdateException) { return Results.Conflict(new { error = "try_again" }); }
        var name = await db.Users.AsNoTracking().Where(x => x.Id == me).Select(x => x.Username).FirstOrDefaultAsync(ct) ?? "admin";
        return Results.Ok(new { secret, uri = $"otpauth://totp/LifeVerse:{Uri.EscapeDataString(name)}?secret={secret}&issuer=LifeVerse&digits=6&period=30" });
    }

    internal static async Task<IResult> ConfirmAsync([FromBody] AdminCodeRequest request, HttpContext c, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (!AdminEndpoints.Admin(c, out var me, AdminRoles.Any)) return Results.Forbid();
        var now = clock.GetUtcNow(); var member = await db.AdminMembers.FirstOrDefaultAsync(x => x.UserId == me, ct);
        if (member?.TotpConfirmedAt is not null) return Results.Conflict(new { error = "already_enabled" });
        if (AdminKeys.Open(c.RequestServices, member?.TotpPending) is not { } secret) return Results.Conflict(new { error = "no_setup" });
        if (Totp.Match(secret, request.Code?.Trim(), now, 0) is not { } step) return Results.BadRequest(new { error = "wrong_code" });
        member!.TotpSecret = member.TotpPending; member.TotpPending = null; member.TotpConfirmedAt = now; member.LastTotpStep = step; member.UpdatedAt = now;
        Record(db, me, "admin_mfa_enabled", me, new { result = "ok" }, now);
        try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return Results.Conflict(new { error = "try_again" }); }
        AdminSessions.EndAll(me, now);   // from now on only the authenticator opens the administration for this person: the panel asks for the new code
        return Results.NoContent();
    }

    // ---- who holds which role -------------------------------------------------------------------------------------------------------------

    private static string[] ListedIds() => (Environment.GetEnvironmentVariable("LIFEVERSE_ADMIN_USER_IDS") ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    private static bool OnTheList(Guid id) => ListedIds().Contains(id.ToString(), StringComparer.OrdinalIgnoreCase);

    internal static async Task<IResult> MembersAsync(HttpContext c, LifeVerseDbContext db, CancellationToken ct)
    {
        if (!AdminEndpoints.Admin(c, out _, AdminRoles.Security)) return Results.Forbid();
        var listed = ListedIds().Select(x => Guid.TryParse(x, out var id) ? id : Guid.Empty).Where(x => x != Guid.Empty).ToList();
        var rows = await db.AdminMembers.AsNoTracking().ToListAsync(ct);
        var ids = listed.Concat(rows.Select(x => x.UserId)).Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Username, ct);
        return Results.Ok(ids.Select(id =>
        {
            var row = rows.FirstOrDefault(x => x.UserId == id);
            return new { userId = id, username = names.GetValueOrDefault(id), listed = listed.Contains(id), roles = row is null ? AdminRoles.All : AdminRoles.Parse(row.Roles), allRolesByDefault = row is null, authenticator = row?.TotpConfirmedAt is not null, disabled = row?.DisabledAt is not null };
        }).OrderBy(x => x.username));
    }

    private static async Task<AdminMember> RowAsync(LifeVerseDbContext db, Guid id, DateTimeOffset now, CancellationToken ct)
    {
        var row = await db.AdminMembers.FirstOrDefaultAsync(x => x.UserId == id, ct);
        if (row is null) db.AdminMembers.Add(row = new AdminMember { UserId = id, Roles = AdminRoles.Join(AdminRoles.All), CreatedAt = now, UpdatedAt = now });
        return row;
    }

    private static async Task<IResult> SaveAsync(LifeVerseDbContext db, Guid id, DateTimeOffset now, CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); } catch (DbUpdateException) { return Results.Conflict(new { error = "try_again" }); }
        AdminSessions.EndAll(id, now); return Results.NoContent();
    }

    internal static async Task<IResult> RolesAsync(Guid id, [FromBody] AdminMemberRequest request, HttpContext c, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (!AdminEndpoints.Admin(c, out var me, AdminRoles.Security)) return Results.Forbid();
        if (!ReasonOk(request.Reason)) return Results.BadRequest(new { error = "reason_required" });
        var wanted = AdminRoles.Parse(string.Join(',', request.Roles ?? []));
        if ((request.Roles ?? []).Length != wanted.Length) return Results.BadRequest(new { error = "unknown_role" });
        if (!OnTheList(id)) return Results.Conflict(new { error = "not_listed" });
        if (id == me && !wanted.Contains(AdminRoles.Security)) return Results.Conflict(new { error = "keep_your_security_role" });
        if (!await db.Users.AnyAsync(x => x.Id == id, ct)) return Results.NotFound();
        var now = clock.GetUtcNow(); var row = await RowAsync(db, id, now, ct); var before = AdminRoles.Parse(row.Roles);
        row.Roles = AdminRoles.Join(wanted); row.UpdatedBy = me; row.UpdatedAt = now;
        Record(db, me, "admin_roles_changed", id, new { before, after = wanted, reason = request.Reason.Trim(), result = "ok" }, now);
        return await SaveAsync(db, id, now, ct);
    }

    internal static async Task<IResult> SwitchAsync(Guid id, AdminReasonRequest request, bool enable, HttpContext c, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (!AdminEndpoints.Admin(c, out var me, AdminRoles.Security)) return Results.Forbid();
        if (!ReasonOk(request.Reason)) return Results.BadRequest(new { error = "reason_required" });
        if (id == me) return Results.Conflict(new { error = "not_yourself" });
        if (!await db.Users.AnyAsync(x => x.Id == id, ct)) return Results.NotFound();
        var now = clock.GetUtcNow(); var row = await RowAsync(db, id, now, ct);
        row.DisabledAt = enable ? null : now; row.UpdatedBy = me; row.UpdatedAt = now;
        Record(db, me, enable ? "admin_enabled" : "admin_disabled", id, new { reason = request.Reason.Trim(), result = "ok" }, now);
        return await SaveAsync(db, id, now, ct);
    }

    internal static async Task<IResult> ResetAsync(Guid id, [FromBody] AdminReasonRequest request, HttpContext c, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (!AdminEndpoints.Admin(c, out var me, AdminRoles.Security)) return Results.Forbid();
        if (!ReasonOk(request.Reason)) return Results.BadRequest(new { error = "reason_required" });
        var now = clock.GetUtcNow(); var row = await db.AdminMembers.FirstOrDefaultAsync(x => x.UserId == id, ct);
        if (row?.TotpConfirmedAt is null && row?.TotpPending is null) return Results.Conflict(new { error = "no_authenticator" });
        row.TotpSecret = null; row.TotpPending = null; row.TotpConfirmedAt = null; row.UpdatedBy = me; row.UpdatedAt = now;   // LastTotpStep stays: an old code never passes again
        Record(db, me, "admin_mfa_reset", id, new { reason = request.Reason.Trim(), result = "ok" }, now);
        return await SaveAsync(db, id, now, ct);
    }
}
