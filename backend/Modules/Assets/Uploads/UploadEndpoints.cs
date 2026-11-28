using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.Json;
using LifeVerse.Api.Data;
using LifeVerse.Api.Infrastructure;
using LifeVerse.Api.Modules.Inventory;
using LifeVerse.Api.Modules.Social;
using LifeVerse.Api.Modules.Users;
using LifeVerse.Shared.Avatar;
using LifeVerse.Shared.Building;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Assets.Uploads;

/// <summary>The numbers of a file the game read itself, for a quote. The platform measures the file again when it arrives.</summary>
public sealed record QuoteMetrics(int Width = 0, int Height = 0, int Triangles = 0, int Textures = 0, int Hulls = 0);
/// <summary>One file of a pack.</summary>
public sealed record QuoteFile(string? FileName, QuoteMetrics? Metrics);
/// <summary>A level of detail that will come with a model: its word ("medium"), the hash and the size of its file.</summary>
public sealed record QuoteLevel(string? Level, string? Sha256, long Size);
public sealed record UploadQuoteRequest(string? Path, string? Category, string? FileName, long Size, string? Sha256, Guid? AssetId, QuoteMetrics? Metrics, QuoteFile[]? Files, QuoteLevel[]? Levels = null);

public static class UploadEndpoints
{
    public static IEndpointRouteBuilder MapUploadEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var uploads = endpoints.MapGroup("/api/v1/uploads").WithTags("Uploads").RequireAuthorization();
        uploads.MapGet("/capabilities", CapabilitiesAsync);
        uploads.MapPost("/quotes", QuoteAsync).RequireRateLimiting("search");
        uploads.MapPost("", UploadAsync).DisableAntiforgery().RequireRateLimiting("upload");
        uploads.MapGet("", ListAsync);
        uploads.MapGet("/{id:guid}", ReadAsync);
        return endpoints;
    }

    private static bool TryUser(HttpContext context, out Guid user) => Guid.TryParse(context.User.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? context.User.FindFirstValue(ClaimTypes.NameIdentifier), out user);

    /// <summary>The category a way in is filed and quoted under. Only a plain file chooses its own.</summary>
    public static string CategoryOf(string path, string? chosen) => path switch
    {
        UploadPaths.Version => "version", UploadPaths.Pack => "pack", UploadPaths.AvatarModel => "models", UploadPaths.AvatarWearable => "clothing", UploadPaths.AvatarAnimation => "animations",
        _ => (chosen ?? string.Empty).Trim().ToLowerInvariant(),
    };

    internal static async Task<IResult> CapabilitiesAsync(HttpContext context, LifeVerseDbContext db, CancellationToken ct)
    {
        if (!TryUser(context, out var user)) return Results.Unauthorized();
        var configuration = context.RequestServices.GetService<IConfiguration>(); var prices = UploadPrices.From(configuration);
        var wallet = await db.Wallets.AsNoTracking().SingleOrDefaultAsync(w => w.UserId == user, ct);
        return Results.Ok(new
        {
            paths = UploadPaths.All, categories = UploadPaths.Categories, extensions = new[] { ".glb", ".gltf", ".png", ".jpg", ".jpeg", ".webp", ".ogg", ".wav", ".mp3" },
            maxBytes = new { model = 100L * 1024 * 1024, image = 20L * 1024 * 1024, sound = 25L * 1024 * 1024, pack = PackUnzip.MaxZipBytes, avatarModel = (long)AvatarModelValidator.MaxBytes, avatarWearable = (long)WearableValidator.MaxBytes, avatarAnimation = (long)AnimationValidator.MaxBytes },
            levels = ModelLevels.Names, maxName = UploadStores.MaxName, maxDescription = UploadStores.MaxDescription, free = prices.Free,
            prices = new { prices.Image, prices.ImageLarge, prices.Sound, prices.Animation, prices.ModelBase, prices.ModelPerThousandTriangles, prices.ModelPerTexture, prices.ModelPerHull },
            quoteMinutes = prices.QuoteMinutes, perMinute = RateLimitSettings.UploadsPerMinute(configuration), balance = wallet?.AvailableCoins ?? 0, canPay = wallet?.IsBlocked != true,
        });
    }

    internal static async Task<IResult> QuoteAsync(UploadQuoteRequest request, HttpContext context, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (!TryUser(context, out var user)) return Results.Unauthorized();
        var path = request.Path ?? UploadPaths.Asset; var fileName = request.FileName ?? string.Empty; var hash = (request.Sha256 ?? string.Empty).ToLowerInvariant();
        if (!UploadPaths.All.Contains(path)) return Results.BadRequest(new { error = "bad_path" });
        if (fileName.Length is 0 or > 255 || request.Size <= 0 || request.Size > UploadPaths.MaxBytes || hash.Length != 64 || !hash.All(char.IsAsciiHexDigitLower) || request.Files?.Length > PackUnzip.MaxEntries) return Results.BadRequest(new { error = "bad_request" });
        var category = CategoryOf(path, request.Category);
        if (path == UploadPaths.Asset && !UploadPaths.Categories.Contains(category)) return Results.BadRequest(new { error = "invalid_category" });
        var kindOf = category;
        if (path == UploadPaths.Version)
        {
            var asset = await db.Assets.AsNoTracking().FirstOrDefaultAsync(a => a.Id == request.AssetId && a.OwnerUserId == user && a.DeletedAt == null, ct); if (asset is null) return Results.NotFound(new { error = "not_found" });
            kindOf = asset.Category;
        }
        static UploadPart Declared(string name, string kind, QuoteMetrics? m) => Path.GetExtension(name).ToLowerInvariant() switch
        {
            ".png" or ".jpg" or ".jpeg" or ".webp" => new UploadPart("image", Math.Clamp(m?.Width ?? 0, 0, 100_000), Math.Clamp(m?.Height ?? 0, 0, 100_000)),
            ".ogg" or ".wav" or ".mp3" => new UploadPart("sound"),
            _ when kind == "animations" => new UploadPart("animation"),
            _ => new UploadPart("model", Triangles: Math.Clamp(m?.Triangles ?? 0, 0, 100_000_000), Textures: Math.Clamp(m?.Textures ?? 0, 0, 10_000), Hulls: Math.Clamp(m?.Hulls ?? 0, 0, 10_000)),
        };
        var asked = request.Levels ?? [];
        if (asked.Length > 0 && (path != UploadPaths.Asset || asked.Length > ModelLevels.Names.Length || asked.Any(l => ModelLevels.IndexOf(l?.Level) < 0 || l!.Size <= 0 || l.Size > UploadPaths.MaxBytes || l.Sha256 is not { Length: 64 } own || !own.ToLowerInvariant().All(char.IsAsciiHexDigitLower))
            || asked.Select(l => ModelLevels.IndexOf(l.Level)).Distinct().Count() != asked.Length || request.Size + asked.Sum(l => l.Size) > UploadPaths.MaxBytes))
            return Results.BadRequest(new { error = "bad_request" });
        var levels = AssetLevels.Fingerprint(asked.Select(l => (ModelLevels.Role(ModelLevels.IndexOf(l.Level)), l.Sha256!.ToLowerInvariant())));
        var warnings = new List<string>(); var parts = new List<UploadPart>();
        if (path == UploadPaths.Pack) parts.AddRange((request.Files ?? []).Select(f => Declared(f.FileName ?? string.Empty, "pack", f.Metrics)));
        else parts.Add(Declared(fileName, kindOf, request.Metrics));
        if (path == UploadPaths.Asset && await AssetReuse.OwnAsync(db, user, hash, category, ct, levels) is not null) { parts = [parts[0] with { Owned = true }]; warnings.Add("already_yours"); }

        var configuration = context.RequestServices.GetService<IConfiguration>(); var prices = UploadPrices.From(configuration); var price = prices.Of(parts);
        var quote = new UploadQuote(Guid.NewGuid(), user, path, category, hash, request.Size, price, clock.GetUtcNow().AddMinutes(prices.QuoteMinutes), levels);
        var wallet = await db.Wallets.AsNoTracking().SingleOrDefaultAsync(w => w.UserId == user, ct);
        var reason = price == 0 ? null : wallet?.IsBlocked == true ? "wallet_blocked" : (wallet?.AvailableCoins ?? 0) < price ? "insufficient_balance" : null;
        return Results.Ok(new
        {
            id = quote.Id, quoteId = UploadQuotes.Sign(quote, UploadQuotes.Key(configuration)), price, balance = wallet?.AvailableCoins ?? 0, expiresAt = quote.Expires,
            breakdown = parts.Select(p => new { p.Kind, p.Width, p.Height, p.Triangles, p.Textures, p.Hulls, owned = p.Owned, price = prices.Of(p) }),
            restrictions = new { path, category, size = request.Size, sha256 = hash, levels = asked.Select(l => ModelLevels.Names[ModelLevels.IndexOf(l.Level)]).ToArray() }, warnings, authorized = reason is null, reason,
        });
    }

    private static async Task<IResult> UploadAsync(HttpRequest request, HttpContext context, LifeVerseDbContext db, AssetStorageService storage, TimeProvider clock, NotificationHub hub, CancellationToken ct)
    {
        if (!TryUser(context, out var user)) return Results.Unauthorized();
        if (context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit) limit.MaxRequestBodySize = UploadPaths.MaxBytes + 1024 * 1024;
        if (!request.HasFormContentType) return Results.BadRequest(new { error = "missing_file" });
        IFormCollection form; try { form = await request.ReadFormAsync(ct); } catch (Exception exception) when (exception is InvalidDataException or BadHttpRequestException or IOException) { return Results.BadRequest(new { error = "bad_request" }); }
        var file = form.Files.GetFile("file"); if (file is null) return Results.BadRequest(new { error = "missing_file" });
        if (file.Length == 0 || file.Length > UploadPaths.MaxBytes) return Results.BadRequest(new { error = file.Length == 0 ? "empty_file" : "file_too_large" });
        using var memory = new MemoryStream(); await using (var input = file.OpenReadStream()) await input.CopyToAsync(memory, ct);
        var path = form["path"].ToString() is { Length: > 0 } chosen ? chosen : UploadPaths.Asset;
        Guid? Id(string name) => Guid.TryParse(form[name].ToString(), out var value) ? value : null;
        string? Words(string name) => form[name].ToString() is { Length: > 0 } text ? text : null;
        var folder = Id("folderId"); if (folder is null && Words("folderId") is not null) return Results.BadRequest(new { error = "bad_folder" });
        var levels = new List<UploadLevel>(); var total = file.Length;
        for (var i = 0; i < ModelLevels.Names.Length; i++)
        {
            if (form.Files.GetFile(ModelLevels.Field(i)) is not { } extra) continue;
            total += extra.Length;
            if (extra.Length == 0 || total > UploadPaths.MaxBytes) return Results.BadRequest(new { error = extra.Length == 0 ? "empty_file" : "file_too_large" });
            using var read = new MemoryStream(); await using (var input = extra.OpenReadStream()) await input.CopyToAsync(read, ct);
            levels.Add(new UploadLevel(ModelLevels.Role(i), extra.FileName, read.ToArray()));
        }
        var upload = new UploadInput(user, path, CategoryOf(path, form["category"].ToString()), file.FileName, memory.ToArray(), Words("name"), Words("description"), folder, Id("assetId"), Words("notes"), levels);
        var configuration = context.RequestServices.GetService<IConfiguration>();
        var answer = await UploadService.RunAsync(db, storage, UploadPrices.From(configuration), UploadQuotes.Key(configuration), upload, form["clientKey"].ToString(), Words("quoteId"), clock.GetUtcNow(), InventoryStorage.QuotaOf(configuration), ct);
        if (answer.Ok && answer.Result is VersionResult published) await AssetVersioning.NotifyHoldersAsync(hub, db, published.AssetId, published.Version, ct);
        return Results.Json(answer.Body, statusCode: answer.Status);
    }

    private static object View(Upload u) => new { id = u.Id, path = u.Path, category = u.Category, fileName = u.FileName, fileSize = u.FileSize, status = u.Status, step = u.Step, error = u.Error, price = u.QuotedPrice, charged = u.ChargedPrice, assetId = u.AssetId, itemId = u.ItemId, createdAt = u.CreatedAt, updatedAt = u.UpdatedAt };

    internal static async Task<IResult> ListAsync(HttpContext context, LifeVerseDbContext db, CancellationToken ct)
    {
        if (!TryUser(context, out var user)) return Results.Unauthorized();
        var rows = await db.Uploads.AsNoTracking().Where(u => u.UserId == user).OrderByDescending(u => u.CreatedAt).Take(50).ToListAsync(ct);
        return Results.Ok(rows.Select(View));
    }

    internal static async Task<IResult> ReadAsync(Guid id, HttpContext context, LifeVerseDbContext db, CancellationToken ct)
    {
        if (!TryUser(context, out var user)) return Results.Unauthorized();
        var row = await db.Uploads.AsNoTracking().SingleOrDefaultAsync(u => u.Id == id && u.UserId == user, ct);
        return row is null ? Results.NotFound() : Results.Ok(View(row));
    }
}
