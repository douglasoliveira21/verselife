using System.Collections.Concurrent;
using System.Text;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Assets;
using LifeVerse.Api.Modules.Assets.Uploads;
using LifeVerse.Api.Modules.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>Paid uploads on a real PostgreSQL: many requests at once, and a unit of work that is really rolled back.</summary>
public sealed class UploadServicePostgresTests
{
    private static string Admin => Environment.GetEnvironmentVariable("LIFEVERSE_TEST_PG")!;
    private static readonly byte[] Key = Encoding.UTF8.GetBytes("a test key for the quotes, thirty-two bytes");
    private static readonly UploadPrices Priced = new(Image: 10);

    private sealed class MemoryStore : IObjectStore
    {
        public readonly ConcurrentDictionary<string, byte[]> Files = new(); public volatile bool Broken;
        public Task PutAsync(string key, byte[] bytes, CancellationToken ct) { if (Broken) throw new IOException("the storage is down"); Files[key] = bytes; return Task.CompletedTask; }
        public Task<Stream?> OpenReadAsync(string key, CancellationToken ct) => Task.FromResult<Stream?>(Files.TryGetValue(key, out var b) ? new MemoryStream(b) : null);
    }

    /// <summary>A database of its own, migrated by the real migrations, and dropped at the end.</summary>
    private static async Task OnADatabase(Func<DbContextOptions<LifeVerseDbContext>, Guid, Task> body, long coins)
    {
        var name = "lifeverse_u_" + Guid.NewGuid().ToString("N")[..12];
        await using (var connection = new NpgsqlConnection(Admin)) { await connection.OpenAsync(); await using var command = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", connection); await command.ExecuteNonQueryAsync(); }
        try
        {
            var options = new DbContextOptionsBuilder<LifeVerseDbContext>().UseNpgsql(new NpgsqlConnectionStringBuilder(Admin) { Database = name, Pooling = true, MaxPoolSize = 40 }.ConnectionString).Options;
            await using (var migrate = new LifeVerseDbContext(options)) await migrate.Database.MigrateAsync();
            var user = Guid.NewGuid(); var now = DateTimeOffset.UtcNow;
            await using (var db = new LifeVerseDbContext(options))
            {
                db.Users.Add(new User { Id = user, Username = "ana", NormalizedUsername = "ANA", Email = "a@t.local", NormalizedEmail = "A@T.LOCAL", PasswordHash = "x", CreatedAt = now, UpdatedAt = now });
                db.Wallets.Add(new Wallet { Id = Guid.NewGuid(), UserId = user, AvailableCoins = coins, CreatedAt = now, UpdatedAt = now });
                await db.SaveChangesAsync();
            }
            await body(options, user);
        }
        finally { NpgsqlConnection.ClearAllPools(); await using var connection = new NpgsqlConnection(Admin); await connection.OpenAsync(); await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)", connection); await command.ExecuteNonQueryAsync(); }
    }

    private static AssetStorageService Storage(MemoryStore store) => new(store, NullLogger<AssetStorageService>.Instance);

    private static async Task<UploadAnswer> Send(DbContextOptions<LifeVerseDbContext> options, MemoryStore store, UploadInput input, string key, long quota = InventoryStorage.DefaultQuotaBytes)
    {
        var now = DateTimeOffset.UtcNow;
        var quote = UploadQuotes.Sign(new UploadQuote(Guid.NewGuid(), input.User, input.Path, input.Category, UploadService.Hash(input.Bytes), input.Bytes.Length, 10, now.AddMinutes(30)), Key);
        await using var db = new LifeVerseDbContext(options);
        return await UploadService.RunAsync(db, Storage(store), Priced, Key, input, key, quote, now, quota, default);
    }

    private static UploadInput Picture(Guid user, int width = 32) => new(user, UploadPaths.Asset, "textures", "foto.png", TestFiles.Png(width, 24));

    /// <summary>Nothing of the money is lost: what left the wallet is what was paid, no hold stays open and the books close.</summary>
    private static async Task<(long Coins, int Paid)> Books(DbContextOptions<LifeVerseDbContext> options, Guid user, long started)
    {
        await using var db = new LifeVerseDbContext(options);
        var coins = (await db.Wallets.AsNoTracking().SingleAsync(w => w.UserId == user)).AvailableCoins;
        var paid = await db.LedgerTransactions.Where(t => t.Type == "upload_fee").ToListAsync();
        Assert.Equal(0, await db.PaymentHolds.CountAsync(h => h.Status == "held"));
        Assert.Equal(started - paid.Sum(t => t.Amount), coins);
        Assert.Equal(await db.LedgerEntries.SumAsync(e => e.Debit), await db.LedgerEntries.SumAsync(e => e.Credit));
        Assert.Equal(paid.Count, await db.Uploads.CountAsync(u => u.Status == "done" && u.ChargedPrice > 0));
        Assert.Equal(paid.Count, await db.InventoryItems.CountAsync());
        return (coins, paid.Count);
    }

    [PostgresFact]
    public Task TheSameRequestSentManyTimesAtOnceMakesOneItemAndChargesOnce() => OnADatabase(async (options, user) =>
    {
        var store = new MemoryStore(); var input = Picture(user);
        var answers = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => Task.Run(() => Send(options, store, input, "chave-repetida"))));
        Assert.All(answers, a => Assert.Contains(a.Status, new[] { 200, 201, 409 })); Assert.Single(answers, a => a.Status == 201);
        Assert.Equal((90L, 1), await Books(options, user, 100));
        Assert.Equal(200, (await Send(options, store, input, "chave-repetida")).Status); Assert.Equal((90L, 1), await Books(options, user, 100));
    }, 100);

    [PostgresFact]
    public Task DifferentUploadsAtOnceNeverSpendMoreThanThereIs() => OnADatabase(async (options, user) =>
    {
        var store = new MemoryStore();
        var answers = await Task.WhenAll(Enumerable.Range(0, 10).Select(i => Task.Run(() => Send(options, store, Picture(user, 40 + i), "chave-varias-" + i))));
        Assert.All(answers, a => Assert.Contains(a.Status, new[] { 201, 409 }));
        var (coins, paid) = await Books(options, user, 35);
        Assert.InRange(paid, 1, 3); Assert.Equal(35 - paid * 10, coins); Assert.Equal(paid, answers.Count(a => a.Status == 201));
        // whoever lost a race can send again, one after the other, until the money ends
        for (var i = 0; i < 10; i++) await Send(options, store, Picture(user, 40 + i), "chave-varias-" + i);
        Assert.Equal((5L, 3), await Books(options, user, 35));
    }, 35);

    [PostgresFact]
    public Task AFailureAfterTheMoneyWasHeldLeavesNeitherItemNorCharge() => OnADatabase(async (options, user) =>
    {
        var store = new MemoryStore { Broken = true };
        await Assert.ThrowsAsync<IOException>(() => Send(options, store, Picture(user), "chave-quebrada"));
        Assert.Equal((100L, 0), await Books(options, user, 100));
        store.Broken = false; Assert.Equal(409, (await Send(options, store, Picture(user), "chave-cheia", quota: 1)).Status); Assert.Equal((100L, 0), await Books(options, user, 100));
        Assert.Equal(201, (await Send(options, store, Picture(user), "chave-quebrada")).Status); Assert.Equal((90L, 1), await Books(options, user, 100));
    }, 100);

    [PostgresFact]
    public Task APaidNewVersionTakesItsTurnInsideTheSameUnitOfWork() => OnADatabase(async (options, user) =>
    {
        var store = new MemoryStore(); Assert.Equal(201, (await Send(options, store, Picture(user), "chave-primeira")).Status);
        Guid asset; await using (var db = new LifeVerseDbContext(options)) asset = (await db.Assets.SingleAsync()).Id;
        var answers = await Task.WhenAll(Enumerable.Range(0, 5).Select(i => Task.Run(() => Send(options, store, new UploadInput(user, UploadPaths.Version, "version", "v.png", TestFiles.Png(50 + i, 24), AssetId: asset), "chave-versao-" + i))));
        await using var check = new LifeVerseDbContext(options);
        var versions = await check.AssetVersions.AsNoTracking().Where(v => v.AssetId == asset).Select(v => v.Version).OrderBy(v => v).ToListAsync(); var published = answers.Count(a => a.Status == 200);
        Assert.True(published >= 1, string.Join(",", answers.Select(a => a.Status))); Assert.Equal(Enumerable.Range(1, published + 1), versions);
        Assert.Equal(published + 1, await check.LedgerTransactions.CountAsync(t => t.Type == "upload_fee")); Assert.Equal(0, await check.PaymentHolds.CountAsync(h => h.Status == "held"));
        Assert.Equal(100 - 10 * (published + 1), (await check.Wallets.AsNoTracking().SingleAsync()).AvailableCoins);
    }, 100);
}
