using System.Text.Json;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Inventory;
using LifeVerse.Shared.Items;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;
using Xunit.Abstractions;

namespace LifeVerse.Api.Tests;

/// <summary>
/// The final tests of the full inventory (phase 7) on a real PostgreSQL: the public Library, two clients of the same person working at once (each its own connection, as two
/// game windows), and everything coming back the same after logging in again (no connection, cache or tracked state kept).
/// </summary>
[Collection(PostgresLoad.Name)]
public sealed class InventoryFullPostgresTests(ITestOutputHelper output)
{
    private static string Admin => Environment.GetEnvironmentVariable("LIFEVERSE_TEST_PG")!;
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static async Task<(string Name, DbContextOptions<LifeVerseDbContext> Options)> CreateAsync()
    {
        var name = "lifeverse_l_" + Guid.NewGuid().ToString("N")[..12];
        await using (var connection = new NpgsqlConnection(Admin)) { await connection.OpenAsync(); await using var command = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", connection); await command.ExecuteNonQueryAsync(); }
        var options = new DbContextOptionsBuilder<LifeVerseDbContext>().UseNpgsql(new NpgsqlConnectionStringBuilder(Admin) { Database = name, Pooling = true, MaxPoolSize = 60 }.ConnectionString).UseSystemFolders().Options;
        await using var db = new LifeVerseDbContext(options); await db.Database.MigrateAsync(); return (name, options);
    }

    private static async Task DropAsync(string name)
    {
        NpgsqlConnection.ClearAllPools(); await using var connection = new NpgsqlConnection(Admin); await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)", connection); await command.ExecuteNonQueryAsync();
    }

    private static User NewUser(Guid id, string name, DateTimeOffset now) => new() { Id = id, Username = name, NormalizedUsername = name.ToUpperInvariant(), Email = name + "@t.local", NormalizedEmail = name.ToUpperInvariant() + "@T.LOCAL", PasswordHash = "x", CreatedAt = now, UpdatedAt = now };

    private static Asset NewAsset(LifeVerseDbContext db, Guid owner, string name, string category, DateTimeOffset now)
    {
        var asset = new Asset { Id = Guid.NewGuid(), OwnerUserId = owner, CreatorUserId = owner, Name = name, Category = category, CreatedAt = now, UpdatedAt = now }; db.Assets.Add(asset);
        db.AssetVersions.Add(new AssetVersion { Id = Guid.NewGuid(), AssetId = asset.Id, Version = 1, ContentHash = Guid.NewGuid().ToString("N"), StorageKey = "k/" + asset.Id, MimeType = category == "textures" ? "image/png" : "model/gltf-binary", ByteSize = 500, CreatedAt = now });
        return asset;
    }

    private static JsonElement Json(object? data) => JsonSerializer.SerializeToElement(data, Web);

    [PostgresFact]
    public async Task TheLibraryWorksOnPostgresAndTwoClientsCopyingAtOnceEachGetEveryCopy()
    {
        var (name, options) = await CreateAsync();
        try
        {
            var now = DateTimeOffset.UtcNow; var admin = Guid.NewGuid(); var ana = Guid.NewGuid(); var bia = Guid.NewGuid(); Guid entry, folder, asset;
            await using (var db = new LifeVerseDbContext(options))
            {
                foreach (var (id, n) in new[] { (admin, "chefe"), (ana, "ana"), (bia, "bia") }) db.Users.Add(NewUser(id, n, now));
                asset = NewAsset(db, admin, "Piso de madeira", "textures", now).Id; await db.SaveChangesAsync();
                Assert.Equal(0, Json(await InventoryLibrary.ItemsAsync(db, null, 1, 50, default)).GetProperty("total").GetInt32());   // starts empty
                folder = Json((await InventoryLibrary.CreateFolderAsync(db, new LibraryFolderRequest("Texturas da casa", null, null), now, default)).Data).GetProperty("id").GetGuid();
                var added = await InventoryLibrary.AddEntryAsync(db, admin, new LibraryEntryRequest(asset, folder, null, ItemRights.Copy | ItemRights.Modify, ItemRights.Copy), now, default); Assert.True(added.Ok, added.Error);
                entry = Json(added.Data).GetProperty("id").GetGuid();
                var page = Json(await InventoryLibrary.ItemsAsync(db, folder, 1, 50, default)); Assert.Equal(1, page.GetProperty("total").GetInt32()); Assert.Equal("image/png", page.GetProperty("items")[0].GetProperty("mimeType").GetString());
                var view = Json(await InventoryLibrary.AdminViewAsync(db, admin, default)); Assert.Equal(1, view.GetProperty("entries").GetArrayLength()); Assert.Equal(1, view.GetProperty("myAssets").GetArrayLength());
                var listed = Json(await InventoryLibrary.FoldersAsync(db, default)).GetProperty("folders")[0]; Assert.Equal(1, listed.GetProperty("itemCount").GetInt32());
            }

            // two clients of Ana and two of Bia copy at the same moment, ten times each
            var failures = new System.Collections.Concurrent.ConcurrentBag<string>();
            async Task Client(Guid person) { for (var i = 0; i < 10; i++) { await using var db = new LifeVerseDbContext(options); var r = await InventoryLibrary.CopyAsync(db, person, entry, null, DateTimeOffset.UtcNow, default); if (!r.Ok) failures.Add(r.Error!); } }
            await Task.WhenAll(Task.Run(() => Client(ana)), Task.Run(() => Client(ana)), Task.Run(() => Client(bia)), Task.Run(() => Client(bia)));
            Assert.Empty(failures);

            await using (var check = new LifeVerseDbContext(options))
            {
                foreach (var person in new[] { ana, bia })
                {
                    var copies = await check.InventoryItems.AsNoTracking().Where(i => i.OwnerUserId == person && i.Origin == "library").ToListAsync();
                    Assert.Equal(20, copies.Count); Assert.All(copies, c => Assert.Equal(asset, c.AssetId));
                    var textures = await check.InventoryFolders.AsNoTracking().Where(f => f.OwnerUserId == person && f.SystemType == "textures").ToListAsync();
                    Assert.Single(textures);   // the clients at once never made the system folder twice
                    Assert.All(copies, c => Assert.Equal(textures[0].Id, c.FolderId));
                }
                Assert.True(await InventoryLibrary.ReadableAsync(check, Guid.NewGuid(), asset, default));
                Assert.True((await InventoryLibrary.DeleteFolderAsync(check, folder, now, default)).Ok);
                Assert.True(await InventoryLibrary.ReadableAsync(check, ana, asset, default)); Assert.False(await InventoryLibrary.ReadableAsync(check, Guid.NewGuid(), asset, default));
                Assert.Equal(40, await check.InventoryItems.CountAsync(i => i.Origin == "library" && i.DeletedAt == null));   // taking it out of the Library leaves the copies
                var integrity = await InventoryIntegrity.CheckAsync(check, null, default); Assert.True(integrity.Clean, string.Join("; ", integrity.Findings.Select(x => x.Rule + " " + x.Detail)));
            }
        }
        finally { await DropAsync(name); }
    }

    [PostgresFact]
    public async Task TwoClientsOfOnePersonWorkAtOnceAndEverythingComesBackTheSameAfterLoggingInAgain()
    {
        var (name, options) = await CreateAsync();
        try
        {
            var now = DateTimeOffset.UtcNow; var me = Guid.NewGuid(); var friend = Guid.NewGuid(); var items = new List<Guid>(); Guid casa, roupas, gift;
            await using (var db = new LifeVerseDbContext(options))
            {
                db.Users.Add(NewUser(me, "eu", now)); db.Users.Add(NewUser(friend, "amiga", now));
                for (var i = 0; i < 40; i++) { var a = NewAsset(db, me, $"Peça {i:00}", i % 2 == 0 ? "textures" : "objects", now); var item = new InventoryItem { Id = Guid.NewGuid(), OwnerUserId = me, AssetId = a.Id, DisplayName = a.Name, CreatedAt = now, UpdatedAt = now }; db.InventoryItems.Add(item); items.Add(item.Id); }
                var g = NewAsset(db, friend, "Presente", "objects", now); var giftItem = new InventoryItem { Id = Guid.NewGuid(), OwnerUserId = friend, AssetId = g.Id, DisplayName = "Presente", CreatedAt = now, UpdatedAt = now }; db.InventoryItems.Add(giftItem); gift = giftItem.Id;
                await db.SaveChangesAsync();
                casa = ((InventoryFolder)(await InventoryOrganizer.CreateFolderAsync(db, me, "Casa", null, now, default)).Data!).Id;
                roupas = ((InventoryFolder)(await InventoryOrganizer.CreateFolderAsync(db, me, "Guardados", null, now, default)).Data!).Id;
            }

            // client A organizes (subfolders, moves, renames, the bin) while client B links, copies a folder and receives a gift: each with its own connection, at the same time
            var unexpected = new System.Collections.Concurrent.ConcurrentBag<string>();
            void Expect(InventoryOutcome r, string what) { if (!r.Ok && r.Error != "stale") unexpected.Add(what + ": " + r.Error); }
            async Task ClientA()
            {
                for (var i = 0; i < 20; i++)
                {
                    await using var db = new LifeVerseDbContext(options); var at = DateTimeOffset.UtcNow;
                    var sub = await InventoryOrganizer.CreateFolderAsync(db, me, "Sala " + i, casa, at, default); Expect(sub, "subpasta");
                    if (sub.Ok) { var id = ((InventoryFolder)sub.Data!).Id; Expect(await InventoryOrganizer.MoveAsync(db, me, [items[i]], null, id, at, default), "mover"); Expect(await InventoryOrganizer.UpdateFolderAsync(db, me, id, "Cômodo " + i, null, false, at, default), "renomear");
                        if (i % 5 == 0) { Expect(await InventoryOrganizer.DeleteFolderAsync(db, me, id, at, default), "lixeira"); Expect(await InventoryOrganizer.RestoreFolderAsync(db, me, id, at, default), "restaurar"); } }
                }
            }
            async Task ClientB()
            {
                for (var i = 0; i < 20; i++)
                {
                    await using var db = new LifeVerseDbContext(options); var at = DateTimeOffset.UtcNow;
                    Expect(await InventoryLinks.CreateAsync(db, me, new LinkCreateRequest(items[20 + i], roupas, null), at, default), "link");
                    if (i == 10) Expect(await InventoryFolderTools.CopyFolderAsync(db, me, roupas, casa, false, at, default), "copiar pasta");
                }
                await using var last = new LifeVerseDbContext(options);
                var offer = await ItemTransfers.OfferAsync(last, friend, gift, me, "gift", "pra você", false, "chave-" + Guid.NewGuid().ToString("N"), DateTimeOffset.UtcNow, default); if (!offer.Ok) unexpected.Add("oferta: " + offer.Error);
                var pending = await last.ItemOffers.AsNoTracking().SingleAsync(o => o.ItemId == gift && o.Status == "pending");
                var accepted = await ItemTransfers.AcceptAsync(last, me, pending.Id, DateTimeOffset.UtcNow, default); if (!accepted.Ok) unexpected.Add("aceitar: " + accepted.Error);
            }
            await Task.WhenAll(Task.Run(ClientA), Task.Run(ClientB));
            foreach (var line in unexpected.Take(5)) output.WriteLine("unexpected: " + line);
            Assert.Empty(unexpected);

            // what each client sees: the same folders, items and links, read by a fresh connection each
            async Task<string> Seen()
            {
                await using var db = new LifeVerseDbContext(options);
                var folders = (await db.InventoryFolders.AsNoTracking().Where(f => f.OwnerUserId == me).OrderBy(f => f.Name).ThenBy(f => f.Id).ToListAsync()).Select(f => $"F {f.Name}|{f.ParentId}|{f.DeletedAt is not null}|{f.SystemType}");
                var mine = (await db.InventoryItems.AsNoTracking().Where(i => i.OwnerUserId == me).OrderBy(i => i.DisplayName).ThenBy(i => i.Id).ToListAsync()).Select(i => $"I {i.Id}|{i.DisplayName}|{i.FolderId}|{i.DeletedAt is not null}|{i.ReceivedAt is not null}|{i.Origin}");
                var links = (await InventoryLinks.ListAsync(db, me, null, true, default)).Select(l => $"L {l.Name}|{l.FolderId}|{l.TargetItemId}|{l.Broken}");
                return string.Join("\n", folders.Concat(mine).Concat(links));
            }
            var clientA = await Seen(); var clientB = await Seen(); Assert.Equal(clientA, clientB);
            NpgsqlConnection.ClearAllPools(); var again = await Seen();   // logging in again: nothing kept from before
            Assert.Equal(clientA, again);

            await using var check = new LifeVerseDbContext(options);
            Assert.Equal(20, await check.InventoryFolders.CountAsync(f => f.OwnerUserId == me && f.ParentId == casa && f.Name.StartsWith("Cômodo") && f.DeletedAt == null));   // every subfolder made, renamed, and the binned ones back
            for (var i = 0; i < 20; i++) { var id = items[i]; Assert.NotNull((await check.InventoryItems.SingleAsync(x => x.Id == id)).FolderId); }
            Assert.Equal(40, await check.InventoryItems.CountAsync(i => i.OwnerUserId == me && i.Origin == null && i.ReceivedAt == null));   // nothing of the person was duplicated or lost
            var originalLinks = await check.InventoryLinks.CountAsync(l => l.OwnerUserId == me && l.FolderId == roupas && l.DeletedAt == null); Assert.Equal(20, originalLinks);
            var received = await check.InventoryItems.SingleAsync(i => i.Id == gift); Assert.Equal(me, received.OwnerUserId); Assert.NotNull(received.ReceivedAt);   // «Itens recebidos»
            var integrity = await InventoryIntegrity.CheckAsync(check, null, default); Assert.True(integrity.Clean, string.Join("; ", integrity.Findings.Select(x => x.Rule + " " + x.Detail)));
        }
        finally { await DropAsync(name); }
    }
}
