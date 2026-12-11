using System.Security.Cryptography.X509Certificates;
using System.Threading.RateLimiting;
using LifeVerse.FinancialCore;
using LifeVerse.FinancialCore.Data;
using LifeVerse.FinancialCore.Ledger;
using LifeVerse.FinancialCore.Security;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using Microsoft.EntityFrameworkCore;

// dotnet LifeVerse.FinancialCore.dll --make-certs <folder> <password> <core host>[,<more hosts>] [<client>,…]
if (args.Length >= 4 && args[0] == "--make-certs")
{
    var made = Certificates.Make(args[1], args[2], args[3].Split(',', StringSplitOptions.RemoveEmptyEntries), args.Length > 4 ? args[4].Split(',', StringSplitOptions.RemoveEmptyEntries) : ["lifeverse-api"]);
    foreach (var file in made) Console.WriteLine(file);
    return;
}

var app = CoreHost.Build(args);
await CoreHost.MigrateAsync(app);
await app.RunAsync();

namespace LifeVerse.FinancialCore
{
    /// <summary>How the Core is put together: the database, the mutual TLS listener, the frequency limit, the endpoints and the worker that expires holds.</summary>
    public static class CoreHost
    {
        public const string CallerKey = "lifeverse.caller";

        public static WebApplication Build(string[] args, Action<WebApplicationBuilder>? adjust = null)
        {
            var builder = WebApplication.CreateBuilder(args); adjust?.Invoke(builder);
            var config = builder.Configuration;
            var connection = config.GetConnectionString("Financial") ?? throw new InvalidOperationException("ConnectionStrings:Financial is required.");
            builder.Services.AddDbContext<FinancialDb>(o => o.UseNpgsql(connection));
            var options = config.GetSection("FinancialCore:Ledger").Get<CoreOptions>() ?? new CoreOptions(); builder.Services.AddSingleton(options);
            builder.Services.AddSingleton(TimeProvider.System); builder.Services.AddScoped<LedgerService>(); builder.Services.AddHostedService<HoldExpiryWorker>();

            // mutual TLS: only callers with a certificate of our authority and an allowed name get a connection at all
            var tls = config.GetSection("FinancialCore:Tls");
            var authority = Certificates.Load(tls, "ClientAuthority", null, false) ?? throw new InvalidOperationException("FinancialCore:Tls:ClientAuthority (ca.crt) or ClientAuthorityBase64 is required.");
            var server = Certificates.Load(tls, "ServerCertificate", tls["ServerCertificatePassword"], true) ?? throw new InvalidOperationException("FinancialCore:Tls:ServerCertificate (server.pfx) or ServerCertificateBase64 is required.");
            var allowed = (config["FinancialCore:AllowedClients"] ?? "lifeverse-api").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.Ordinal);
            var port = config.GetValue("FinancialCore:Port", 8443); var healthPort = config.GetValue("FinancialCore:HealthPort", 8080);
            builder.Services.AddSingleton(new Callers(authority, allowed));
            builder.WebHost.ConfigureKestrel(k =>
            {
                k.ListenAnyIP(port, listen => listen.UseHttps(new HttpsConnectionAdapterOptions
                {
                    ServerCertificate = server, ClientCertificateMode = ClientCertificateMode.RequireCertificate, CheckCertificateRevocation = false,
                    ClientCertificateValidation = (certificate, _, _) => Certificates.IssuedBy(certificate, authority) && allowed.Contains(Certificates.NameOf(certificate)),
                }));
                if (healthPort > 0) k.ListenAnyIP(healthPort); // plain, and answers only /health (for the container's health check)
            });

            var perSecond = config.GetValue("FinancialCore:RateLimit:PerSecond", 200);
            builder.Services.AddRateLimiter(r =>
            {
                r.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                r.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(c => RateLimitPartition.GetFixedWindowLimiter(c.Items[CallerKey] as string ?? "anonymous", _ => new FixedWindowRateLimiterOptions { PermitLimit = perSecond, Window = TimeSpan.FromSeconds(1), QueueLimit = 0 }));
            });

            var app = builder.Build();
            app.Use(async (context, next) =>
            {
                if (context.Connection.LocalPort == healthPort && healthPort != port)
                {
                    if (context.Request.Path == "/health") { context.Response.StatusCode = 200; await context.Response.WriteAsync("Healthy"); } else context.Response.StatusCode = 404;
                    return;
                }
                var caller = context.RequestServices.GetRequiredService<Callers>().Who(context.Connection.ClientCertificate);
                if (caller is null) { context.Response.StatusCode = 401; return; }
                context.Items[CallerKey] = caller; await next();
            });
            app.UseRateLimiter();
            Endpoints.Map(app);
            return app;
        }

        /// <summary>Applies the migrations at start when FinancialCore:MigrateOnStart is on, with ConnectionStrings:FinancialMigrations (the owner of the tables) when given.</summary>
        public static async Task MigrateAsync(WebApplication app)
        {
            if (!app.Configuration.GetValue("FinancialCore:MigrateOnStart", true)) return;
            var owner = app.Configuration.GetConnectionString("FinancialMigrations");
            if (string.IsNullOrWhiteSpace(owner)) { using var scope = app.Services.CreateScope(); await scope.ServiceProvider.GetRequiredService<FinancialDb>().Database.MigrateAsync(); return; }
            await using var db = new FinancialDb(new DbContextOptionsBuilder<FinancialDb>().UseNpgsql(owner).Options); await db.Database.MigrateAsync();
        }
    }

    /// <summary>Who is calling: the name of a client certificate of our authority that is in the allowed list, or null.</summary>
    public sealed class Callers(X509Certificate2 authority, IReadOnlySet<string> allowed)
    {
        public string? Who(X509Certificate2? certificate) =>
            certificate is not null && Certificates.IssuedBy(certificate, authority) && Certificates.NameOf(certificate) is { Length: > 0 } name && allowed.Contains(name) ? name : null;
    }

    /// <summary>Gives back, every minute, the holds whose time ran out.</summary>
    public sealed class HoldExpiryWorker(IServiceScopeFactory scopes, ILogger<HoldExpiryWorker> logger) : BackgroundService
    {
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    using var scope = scopes.CreateScope(); var released = await scope.ServiceProvider.GetRequiredService<LedgerService>().ExpireHoldsAsync(stoppingToken);
                    if (released > 0) logger.LogInformation("event=holds_expired count={Count}", released);
                }
                catch (Exception exception) when (exception is not OperationCanceledException) { logger.LogWarning(exception, "event=hold_expiry_failed"); }
            }
        }
    }
}
