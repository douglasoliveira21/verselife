using LifeVerse.Api.Modules.Map;
using System.Text;
using System.Threading.RateLimiting;
using LifeVerse.Api.Data;
using LifeVerse.Api.Infrastructure;
using LifeVerse.Api.Modules.Identity;
using LifeVerse.Api.Modules.Platform;
using LifeVerse.Api.Modules.Users;
using LifeVerse.Api.Modules.Worlds;
using LifeVerse.Api.Modules.Land;
using LifeVerse.Api.Modules.Assets;
using LifeVerse.Api.Modules.Inventory;
using LifeVerse.Api.Modules.Scripting;
using LifeVerse.Api.Modules.Social;
using LifeVerse.Api.Modules.Discovery;
using LifeVerse.Api.Modules.Economy;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("Postgres")
    ?? throw new InvalidOperationException("ConnectionStrings:Postgres is required.");
if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException("ConnectionStrings:Postgres must be supplied by the deployment environment.");
var jwt = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()
    ?? throw new InvalidOperationException("Jwt configuration is required.");
jwt.Validate();
var islandServiceKey = builder.Configuration["IslandServer:SharedKey"] ?? string.Empty;
if (islandServiceKey.Length < 32 || islandServiceKey.Contains("CONFIGURE", StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("IslandServer:SharedKey must be supplied securely and contain at least 32 characters.");
var islandEntry = builder.Configuration.GetSection(IslandEntryOptions.SectionName).Get<IslandEntryOptions>()
    ?? throw new InvalidOperationException("IslandEntry configuration is required.");
islandEntry.Validate();

builder.Services.AddSingleton(jwt);
builder.Services.AddSingleton(islandEntry);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(new LifeVerse.Api.Modules.Economy.FinancialCoreClient(builder.Configuration)); // the Financial Core (phase 5): off unless FinancialCore:Url is set
builder.Services.AddHostedService<LifeVerse.Api.Modules.Economy.FinancialCoreProbe>();
builder.Services.AddSingleton<LifeVerse.Api.Modules.Economy.FinancialCoreMirrorStatus>();
builder.Services.AddHostedService<LifeVerse.Api.Modules.Economy.FinancialCoreMirrorWorker>(); // phase 7a: copies the ledger to the Core when FinancialCore:Mirror:Enabled
builder.Services.AddDbContext<LifeVerseDbContext>(options => options.UseNpgsql(connectionString).UseSystemFolders(builder.Configuration.GetValue<bool>("Inventory:SystemFolders")));
builder.Services.AddScoped<TokenService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<IslandEntryTokenService>();
builder.Services.AddScoped<WorldManager>();
builder.Services.AddSingleton(builder.Configuration.GetSection("ObjectStorage").Get<AssetStorageOptions>() ?? new AssetStorageOptions());
builder.Services.AddSingleton<IObjectStore>(services =>
{
    var storage = services.GetRequiredService<AssetStorageOptions>();
    if (!storage.UsesS3) return new LocalObjectStore(storage.LocalRoot);
    var s3 = new S3ObjectStore(storage, new HttpClient { Timeout = TimeSpan.FromSeconds(60) }, services.GetRequiredService<TimeProvider>(), new HttpClient { Timeout = TimeSpan.FromMinutes(15) });
    try { s3.EnsureBucketAsync(CancellationToken.None).GetAwaiter().GetResult(); }
    catch (Exception exception) { services.GetRequiredService<ILogger<S3ObjectStore>>().LogWarning(exception, "Object storage bucket check failed; uploads will fail until it is reachable"); }
    return s3;
});
builder.Services.AddSingleton<AssetStorageService>();
builder.Services.AddSingleton<NotificationHub>();
builder.Services.AddSingleton(builder.Configuration.GetSection("ClientRelease").Get<LifeVerse.Api.Modules.Platform.ClientReleaseOptions>() ?? new LifeVerse.Api.Modules.Platform.ClientReleaseOptions());
builder.Services.AddSingleton(services => new LifeVerse.Api.Modules.Platform.ClientReleaseStore(services.GetRequiredService<IObjectStore>(), services.GetRequiredService<TimeProvider>(), services.GetRequiredService<LifeVerse.Api.Modules.Platform.ClientReleaseOptions>()));
builder.Services.AddSingleton(builder.Configuration.GetSection("LuaRuntime").Get<LuaRuntimeOptions>() ?? new LuaRuntimeOptions());
builder.Services.AddSingleton<LuaSandboxService>();
builder.Services.AddSingleton<ScriptMessagingService>();
builder.Services.AddHostedService<WorldManagerHostedService>();
builder.Services.AddHostedService<LifeVerse.Api.Modules.Worlds.IslandRestartWorker>();
builder.Services.AddHostedService<LifeVerse.Api.Modules.Worlds.TemporaryObjectWorker>();
builder.Services.AddHostedService<LandRentalWorker>();
builder.Services.AddHostedService<LifeVerse.Api.Modules.Groups.GroupProposalWorker>();
builder.Services.AddSingleton(builder.Configuration.GetSection("SnapshotRetention").Get<LifeVerse.Api.Modules.Worlds.SnapshotRetentionOptions>() ?? new LifeVerse.Api.Modules.Worlds.SnapshotRetentionOptions());
builder.Services.AddHostedService<LifeVerse.Api.Modules.Worlds.SnapshotRetentionWorker>();
builder.Services.AddSingleton<LifeVerse.Api.Modules.Discovery.SearchMetrics>();
builder.Services.AddHostedService<LifeVerse.Api.Modules.Discovery.SearchIndexWorker>();
builder.Services.AddHostedService<LifeVerse.Api.Modules.Inventory.ItemOfferWorker>();
builder.Services.AddHostedService<LifeVerse.Api.Modules.Inventory.InventoryTrashWorker>();
builder.Services.AddHostedService<LifeVerse.Api.Modules.Inventory.InventoryIntegrityWorker>();
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddHealthChecks().AddCheck<PostgresHealthCheck>("postgres");
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.MapInboundClaims = false;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidIssuer = jwt.Issuer,
        ValidateAudience = true,
        ValidAudience = jwt.Audience,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
        ValidateLifetime = true,
        ClockSkew = TimeSpan.FromSeconds(30)
    };
});
builder.Services.AddAuthorization();
// the panel (web/panel) is served from its own address: only the addresses in Panel:Origins may call the API from a browser. Without any, no cross-origin call is allowed, as before.
builder.Services.AddCors(options => options.AddPolicy(LifeVerse.Api.Modules.Platform.PanelOrigins.Policy, policy => LifeVerse.Api.Modules.Platform.PanelOrigins.Apply(policy, builder.Configuration["Panel:Origins"])));
builder.Services.AddJsonCompression();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // the search is asked often (suggestions while typing), so the limit is generous, and it is per person, not per address
    options.AddPolicy("search", context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 240, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    // what is announced or opened (events, shops) is limited harder
    options.AddPolicy("announce", context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    // the social routes (friend book, private conversations, scripts and notecards): per person, generous for a window that refreshes with every message, hard on a script that loops
    options.AddPolicy("social", context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 240, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    // files, per person: the six routes that keep one share the same count
    options.AddPolicy("upload", context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = RateLimitSettings.UploadsPerMinute(builder.Configuration), Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    // sign-up and sign-in: per address. 30 a minute (the default) lets a household, a school or a mobile operator that shares one address use the game; RateLimits:AuthPerMinute changes it
    options.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = RateLimitSettings.AuthPerMinute(builder.Configuration), Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    // keeping a session alive (the client trades its refresh token about every 14 minutes) and signing out: far more generous, a refresh token cannot be guessed
    options.AddPolicy("auth-refresh", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = RateLimitSettings.RefreshPerMinute(builder.Configuration), Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

var app = builder.Build();
// Behind a reverse proxy every player would look like the proxy's address (and share one rate limit). With Network:ForwardedHeaders=true the address the proxy reports in X-Forwarded-For is used instead. Only turn it on when the API is reachable ONLY through a proxy that sets that header itself: otherwise anybody could write it.
if (app.Configuration.GetValue<bool>("Network:ForwardedHeaders"))
{
    var forwarded = new Microsoft.AspNetCore.Builder.ForwardedHeadersOptions { ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto, ForwardLimit = 1 };
    forwarded.KnownIPNetworks.Clear(); forwarded.KnownProxies.Clear(); app.UseForwardedHeaders(forwarded);
}
LifeVerse.Api.Modules.Economy.EconomyFees.Configure(app.Configuration);
app.UseExceptionHandler();
app.UseResponseCompression();
app.UseCors(LifeVerse.Api.Modules.Platform.PanelOrigins.Policy);
app.Use(async (context, next) =>
{
    var correlationId = context.Request.Headers["X-Correlation-ID"].FirstOrDefault();
    if (!Guid.TryParse(correlationId, out _)) correlationId = Guid.NewGuid().ToString("N");
    context.Response.Headers["X-Correlation-ID"] = correlationId;
    await next();
});
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(30) });
app.UseAuthentication();
app.UseAdminRequestStamp(); app.UseIslandCredentialScope(); // an island with its own credential reaches only its own routes // the address and browser of an administrator go into every audit record of the request
app.UseRateLimiter(); // after the sign-in, so the "search" and "announce" limits count each person
app.Use(async (context, next) =>
{
    if (context.User.Identity?.IsAuthenticated == true)
    {
        var sub = context.User.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)?.Value;
        var sid = context.User.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sid)?.Value;
        if (!Guid.TryParse(sub, out var userId) || !Guid.TryParse(sid, out var sessionId)) { context.Response.StatusCode = StatusCodes.Status401Unauthorized; return; }
        await using var scope = context.RequestServices.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LifeVerseDbContext>();
        var valid = await db.Sessions.AsNoTracking().AnyAsync(x => x.Id == sessionId && x.UserId == userId && x.RevokedAt == null && x.ExpiresAt > DateTimeOffset.UtcNow && x.User.Status == "active" && x.User.DeletedAt == null, context.RequestAborted);
        if (!valid) { context.Response.StatusCode = StatusCodes.Status401Unauthorized; return; }
    }
    await next();
});
app.UseAuthorization();
app.UseInventorySync();

app.MapHealthChecks("/health");
app.MapGet("/api/v1/version", () => Results.Ok(new
{
    product = "LifeVerse",
    version = typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "0.1.0",
    apiVersion = "v1"
})).WithName("GetVersion").WithTags("Platform");
app.MapOpenApi("/openapi/{documentName}.json");
app.MapIdentityEndpoints();
app.MapUserEndpoints();
app.MapProfileEndpoints();
app.MapPlatformEndpoints();
app.MapWorldEndpoints();
app.MapIslandManagement();
app.MapIslandAccessManagement();
app.MapIslandBanManagement();
app.MapIslandPermissionManagement();
app.MapIslandObjectManagement();
app.MapIslandAuditManagement();
app.MapIslandServerManagement();
app.MapIslandPerformanceManagement();
app.MapIslandRestartManagement();
app.MapIslandEnvironmentManagement();
app.MapIslandMediaManagement();
app.MapIslandPhysicsManagement();
app.MapIslandTerrainManagement();
app.MapWelcomeEndpoints();
app.MapGlobalSearchEndpoints();
app.MapSearchModerationEndpoints();
app.MapItemRightsEndpoints();
app.MapTeleportInviteEndpoints();
app.MapItemOfferEndpoints();
app.MapObjectRightsEndpoints();
app.MapParcelEndpoints();
app.MapLandEndpoints();
app.MapVehicleEndpoints();
app.MapBuildEndpoints();
app.MapAssetManifestEndpoints();
app.MapTeleportEndpoints();
app.MapAssetEndpoints();
app.MapBuildPackageEndpoints();
app.MapTextItemEndpoints();
app.MapInventoryLinkEndpoints();
app.MapInventoryLibraryEndpoints();
app.MapInventoryOutfitEndpoints(); app.MapBodyLayerEndpoints(); app.MapInventoryFolderToolEndpoints(); app.MapPlayedAnimationEndpoints();
app.MapFriendBookEndpoints();
app.MapConversationEndpoints();
app.MapBuildLimitEndpoints();
app.MapScriptingEndpoints();
app.MapScriptPayouts();
app.MapSocialEndpoints();
LifeVerse.Api.Modules.Groups.GroupEndpoints.MapGroupEndpoints(app);
LifeVerse.Api.Modules.Social.NotificationCenter.MapNotificationCenterEndpoints(app);
app.MapPeopleEndpoints();
LifeVerse.Api.Modules.Platform.ClientReleaseEndpoints.MapClientReleaseEndpoints(app);
app.MapNotificationEndpoints();
app.MapDiscoveryEndpoints();
app.MapMapEndpoints();
app.MapMapPlaceEndpoints();
app.MapEconomyEndpoints();
app.MapAdminEndpoints();
app.MapAdminPanel();

if (!app.Environment.IsEnvironment("Testing"))
{
    await using var scope = app.Services.CreateAsyncScope();
    // Financial Core phase 2: the API may run with a database role that cannot change the schema (docs/financeiro/sql/fase2-papel-api.sql). Then the migrations and backfills run with the owner's
    // connection, given apart in ConnectionStrings:PostgresMigrations; without it, everything runs with the API's own connection, as before.
    var migrations = builder.Configuration.GetConnectionString("PostgresMigrations");
    await using var owned = string.IsNullOrWhiteSpace(migrations) ? null : new LifeVerseDbContext(new DbContextOptionsBuilder<LifeVerseDbContext>().UseNpgsql(migrations).UseSystemFolders(builder.Configuration.GetValue<bool>("Inventory:SystemFolders")).Options);
    var db = owned ?? scope.ServiceProvider.GetRequiredService<LifeVerseDbContext>();
    await db.Database.MigrateAsync();
    await BuildCostBackfill.RunAsync(db);
    await BuildCostBackfill.RepriceAsync(db);
    await LifeVerse.Api.Modules.Land.ParcelCellBackfill.RunAsync(db);
}

await app.RunAsync();

public partial class Program;
