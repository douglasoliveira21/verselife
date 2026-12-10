using System.Diagnostics;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.Json;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Inventory;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;
using Xunit.Abstractions;

namespace LifeVerse.Api.Tests;

/// <summary>
/// Phase 6 of the inventory (performance): an inventory of thousands of items on a real PostgreSQL. The tree of the viewer reads the folders once and each open folder a page of 100 at a time;
/// here the folders with their counts, every page of a folder of 3 000 items, the links, the search and the recent ones answer quickly and right, and no page repeats or loses an item.
/// </summary>
/// <summary>The tests that measure time on the shared PostgreSQL run one after the other (xUnit runs the classes of one collection in turn).</summary>
[CollectionDefinition(PostgresLoad.Name)]
public sealed class PostgresLoad { public const string Name = "PostgreSQL com carga"; }

[Collection(PostgresLoad.Name)]
public sealed class InventoryScalePostgresTests(ITestOutputHelper output)
{
    private static string Admin => Environment.GetEnvironmentVariable("LIFEVERSE_TEST_PG")!;
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    [PostgresFact]
    public async Task AnInventoryOfThousandsOfItemsAnswersEveryPageOfTheTreeQuicklyAndRight()
    {
        var name = "lifeverse_s_" + Guid.NewGuid().ToString("N")[..12];
        await using (var connection = new NpgsqlConnection(Admin)) { await connection.OpenAsync(); await using var command = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", connection); await command.ExecuteNonQueryAsync(); }
        var options = new DbContextOptionsBuilder<LifeVerseDbContext>().UseNpgsql(new NpgsqlConnectionStringBuilder(Admin) { Database = name, Pooling = true }.ConnectionString).Options;
        try
        {
            const int Big = 3000, Spread = 1500, Loose = 500, Folders = 60;
            Guid me; Guid big; var folders = new List<Guid>(); var seed = Stopwatch.StartNew();
            await using (var db = new LifeVerseDbContext(options))
            {
                await db.Database.MigrateAsync(); var now = DateTimeOffset.UtcNow; me = Guid.NewGuid();
                db.Users.Add(new User { Id = me, Username = "muitos", NormalizedUsername = "MUITOS", Email = "muitos@t.local", NormalizedEmail = "MUITOS@T.LOCAL", PasswordHash = "x", CreatedAt = now, UpdatedAt = now }); await db.SaveChangesAsync();
                big = ((InventoryFolder)(await InventoryOrganizer.CreateFolderAsync(db, me, "Grande", null, now, default)).Data!).Id;
                for (var f = 0; f < Folders; f++) folders.Add(((InventoryFolder)(await InventoryOrganizer.CreateFolderAsync(db, me, $"Pasta {f:00}", f < 20 ? null : folders[f % 20], now, default)).Data!).Id);   // 20 at the top, 40 inside them
                for (var i = 0; i < Big + Spread + Loose; i++)
                {
                    var asset = new Asset { Id = Guid.NewGuid(), OwnerUserId = me, CreatorUserId = me, Name = $"Item {i:0000}", Category = i % 4 == 0 ? "models" : i % 4 == 1 ? "textures" : i % 4 == 2 ? "sounds" : "clothing", Description = i % 10 == 0 ? "raro" : "", CreatedAt = now.AddSeconds(-i), UpdatedAt = now };
                    db.Assets.Add(asset); db.AssetVersions.Add(new AssetVersion { Id = Guid.NewGuid(), AssetId = asset.Id, Version = 1, ContentHash = Guid.NewGuid().ToString("N"), StorageKey = "k" + asset.Id, MimeType = "model/gltf-binary", ByteSize = 100 + i, CreatedAt = now });
                    Guid? folder = i < Big ? big : i < Big + Spread ? folders[i % Folders] : null;
                    db.InventoryItems.Add(new InventoryItem { Id = Guid.NewGuid(), OwnerUserId = me, AssetId = asset.Id, DisplayName = asset.Name, FolderId = folder, CreatedAt = now.AddSeconds(-i), UpdatedAt = now, LastUsedAt = i % 50 == 0 ? now.AddMinutes(-i) : null });
                    if (i % 500 == 499) { await db.SaveChangesAsync(); db.ChangeTracker.Clear(); }
                }
                await db.SaveChangesAsync(); db.ChangeTracker.Clear();
                var targets = await db.InventoryItems.Where(x => x.OwnerUserId == me && x.FolderId == big).OrderBy(x => x.Id).Select(x => x.Id).Take(200).ToListAsync();
                foreach (var target in targets) Assert.True((await InventoryLinks.CreateAsync(db, me, new LinkCreateRequest(target, folders[0], null), now, default)).Ok);
            }
            output.WriteLine($"semeado: {Big + Spread + Loose} itens, {Folders + 1} pastas, 200 links em {seed.ElapsedMilliseconds} ms");

            var context = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, me.ToString())], "test")) };
            async Task<(JsonElement Body, long Ms)> Timed(Func<LifeVerseDbContext, Task<IResult>> ask)
            {
                await using var db = new LifeVerseDbContext(options); var watch = Stopwatch.StartNew(); var result = await ask(db); watch.Stop();
                return (JsonSerializer.SerializeToElement((result as IValueHttpResult)?.Value, Web), watch.ElapsedMilliseconds);
            }
            await Timed(db => InventoryEndpoints.ListAsync(new InventoryQuery(), context, TimeProvider.System, db, default));   // the first query warms the pool and the plans

            var (tree, foldersMs) = await Timed(db => InventoryEndpoints.ListFoldersAsync(context, db, default));
            var bigRow = tree.EnumerateArray().Single(f => f.GetProperty("id").GetGuid() == big); Assert.Equal(Big, bigRow.GetProperty("itemCount").GetInt32());
            Assert.Equal(200, tree.EnumerateArray().Single(f => f.GetProperty("id").GetGuid() == folders[0]).GetProperty("linkCount").GetInt32());
            Assert.Equal(Spread, tree.EnumerateArray().Where(f => folders.Contains(f.GetProperty("id").GetGuid())).Sum(f => f.GetProperty("itemCount").GetInt32()));
            Assert.InRange(foldersMs, 0, 2000);

            var seen = new HashSet<string>(); var pageTimes = new List<long>(); var pages = (Big + 99) / 100;
            for (var page = 1; page <= pages; page++)
            {
                var (list, ms) = await Timed(db => InventoryEndpoints.ListAsync(new InventoryQuery(FolderId: big, Page: page, PageSize: 100), context, TimeProvider.System, db, default)); pageTimes.Add(ms);
                Assert.Equal(Big, list.GetProperty("total").GetInt32()); Assert.Equal(page < pages, list.GetProperty("hasMore").GetBoolean());
                foreach (var item in list.GetProperty("items").EnumerateArray()) Assert.True(seen.Add(item.GetProperty("itemId").GetString()!), "um item repetido na página " + page);
            }
            Assert.Equal(Big, seen.Count);
            var (unfiled, unfiledMs) = await Timed(db => InventoryEndpoints.ListAsync(new InventoryQuery(Unfiled: true, PageSize: 100), context, TimeProvider.System, db, default)); Assert.Equal(Loose, unfiled.GetProperty("total").GetInt32());
            var (byName, nameMs) = await Timed(db => InventoryEndpoints.ListAsync(new InventoryQuery(FolderId: big, Sort: "name", Page: 15, PageSize: 100), context, TimeProvider.System, db, default));
            var names = byName.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("name").GetString()!).ToList(); Assert.Equal(names.OrderBy(x => x, StringComparer.OrdinalIgnoreCase), names);
            var (found, searchMs) = await Timed(db => InventoryEndpoints.ListAsync(new InventoryQuery(Search: "raro", PageSize: 100), context, TimeProvider.System, db, default)); Assert.Equal((Big + Spread + Loose) / 10, found.GetProperty("total").GetInt32());
            var (recent, recentMs) = await Timed(db => InventoryEndpoints.ListAsync(new InventoryQuery(View: "recent", PageSize: 100), context, TimeProvider.System, db, default)); Assert.Equal(Big + Spread + Loose, recent.GetProperty("total").GetInt32()); Assert.Equal(100, recent.GetProperty("items").GetArrayLength());   // every item, the used ones first
            long linksMs; await using (var db = new LifeVerseDbContext(options)) { var watch = Stopwatch.StartNew(); var links = await InventoryLinks.ListAsync(db, me, folders[0], false, default); linksMs = watch.ElapsedMilliseconds; Assert.Equal(200, links.Count); Assert.All(links, l => Assert.False(l.Broken)); }

            output.WriteLine($"pastas com as contagens: {foldersMs} ms; {pages} páginas de 100 da pasta de {Big}: média {pageTimes.Average():0} ms, pior {pageTimes.Max()} ms; soltos {unfiledMs} ms; por nome (página 15) {nameMs} ms; busca {searchMs} ms; recentes {recentMs} ms; 200 links {linksMs} ms");
            var p90 = pageTimes.OrderBy(x => x).ElementAt((int)(pageTimes.Count * .9)); output.WriteLine($"percentil 90 das páginas: {p90} ms");
            Assert.True(p90 < 1000, "9 em cada 10 páginas de 100 respondem em menos de 1 s: " + p90 + " ms (pior " + pageTimes.Max() + " ms)");   // the worst alone can meet another test using the same database
            Assert.True(pageTimes.Average() < 400, "a média de uma página fica abaixo de 400 ms: " + pageTimes.Average());
            Assert.InRange(searchMs, 0, 2000); Assert.InRange(linksMs, 0, 1500);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools(); await using var connection = new NpgsqlConnection(Admin); await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)", connection); await command.ExecuteNonQueryAsync();
        }
    }
}
