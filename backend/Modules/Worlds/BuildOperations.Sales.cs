using System.Text.Json;
using System.Text.Json.Nodes;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Assets;
using LifeVerse.Api.Modules.Economy;
using LifeVerse.Api.Modules.Inventory;
using LifeVerse.Api.Modules.Platform;
using LifeVerse.Shared.Items;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Worlds;

/// <summary>
/// Buying an object that is for sale ("Comprar objeto" / click action Comprar). The whole purchase is decided here, in one transaction: the price is the one the object has now
/// (a buyer who saw another price is told and nothing is charged), the coins move on the ledger (with the platform fee), and what the buyer gets depends on what is sold:
/// the original (the object and its linked parts change owner, the previous owner is remembered, the sale ends), a copy (a construction in the buyer's inventory) or the contents
/// (copies of what the object carries). The buyer always gets the rights the seller marked for the next owner, never more than the seller holds.
/// </summary>
public static partial class BuildOperations
{
    private static async Task<IResult> BuyAsync(ServerBuildOperationRequest request, Island island, Guid buyer, LifeVerseDbContext db, AssetStorageService storage, DateTimeOffset now, CancellationToken ct, IServiceProvider? services = null, TimeProvider? clock = null)
    {
        // phase 7b, path 3: with FinancialCore:Paths:Market = core the Core moves the coins (buyer to seller and the fee) and decides; the API delivers and writes as before
        var core = services?.GetService<FinancialCoreClient>(); var configuration = services?.GetService<IConfiguration>();
        var native = configuration is not null && FinancialCorePaths.UsesCore(configuration, core, FinancialCorePaths.Market);
        if (request.ObjectId is not { } objectId || request.Properties is not { ValueKind: JsonValueKind.Object } p) return Refuse(400, "invalid_operation");
        var key = p.TryGetProperty("idempotencyKey", out var k) && k.ValueKind == JsonValueKind.String ? k.GetString() ?? string.Empty : string.Empty;
        long? expected = p.TryGetProperty("expectedPrice", out var e) && e.ValueKind == JsonValueKind.Number && e.TryGetInt64(out var n) ? n : null;
        if (key.Length is < 8 or > 128 || expected is null) return Refuse(400, "invalid_operation");

        // the same key twice is the same purchase: it is answered, never charged again
        var previous = await db.LedgerTransactions.AsNoTracking().SingleOrDefaultAsync(x => x.IdempotencyKey == key, ct);
        if (previous is not null) return previous.InitiatorUserId == buyer ? Results.Ok(new { operation = "bought", objectId, buyerUserId = buyer, replay = true, objects = Array.Empty<object>() }) : Refuse(409, "key_reused");

        var item = await db.BuildObjects.SingleOrDefaultAsync(x => x.Id == objectId && x.IslandId == island.Id && x.DeletedAt == null, ct);
        if (item is null) return Refuse(404, "not_found");
        var (type, price) = BuildSharing.Sale(item.PermissionsJson);
        if (type == "none") return Refuse(409, "not_for_sale");
        if (item.OwnerUserId == buyer) return Refuse(409, "own_object");
        if (expected != price) return Results.Json(new { code = "price_changed", error = "price_changed", price, saleType = type }, statusCode: 409);

        var seller = item.OwnerUserId;
        if (native && db.Database.IsRelational()) await EconomyEndpoints.LockWalletsAsync(db, [buyer, seller], ct);
        var parts = item.GroupId is { } linkset ? await db.BuildObjects.Where(x => x.IslandId == island.Id && x.GroupId == linkset && x.OwnerUserId == seller && x.DeletedAt == null).ToListAsync(ct) : [item];
        if (!parts.Contains(item)) parts.Add(item);
        if (type == "copy" && parts.Any(o => !ItemRights.IsCopyable(o.OwnerRights))) return Refuse(409, "no_copy");
        if (type == "original" && parts.Any(o => !ItemRights.Has(o.OwnerRights, Right.Transfer))) return Refuse(409, "no_transfer");

        var buyerWallet = await EconomyEndpoints.EnsureWallet(db, buyer, ct); var sellerWallet = await EconomyEndpoints.EnsureWallet(db, seller, ct);
        if (buyerWallet.IsBlocked || sellerWallet.IsBlocked) return Refuse(403, "wallet_blocked");
        if (buyerWallet.AvailableCoins < price) return Refuse(409, "insufficient_balance");
        if (await db.UserBlocks.AnyAsync(b => (b.UserId == buyer && b.BlockedUserId == seller) || (b.UserId == seller && b.BlockedUserId == buyer), ct)) return Refuse(403, "blocked");

        // with the Core, the coins move before anything is delivered (a copy is stored as it is made): if the Core says no, nothing was delivered; if what follows fails, the Core gives the coins back
        var fee = EconomyFees.Of(price, EconomyFees.ObjectSaleBps); var coreKey = "objbuy:" + key; var moved = false; Guid? coreTransaction = null; var transactionId = Guid.NewGuid();
        if (native && price > 0)
        {
            if (type != "original" && type != "copy" && !ContentEntries(item.ContentJson).Any()) return Refuse(409, "nothing_to_sell");
            var paid = await FinancialCorePaths.PurchaseAsync(services!, core!, clock ?? TimeProvider.System, coreKey, transactionId, buyer, new("user", seller), price - fee, fee, "object_purchase", ct);
            if (paid.Error is { } refused) return ObjectRefusal(refused);
            moved = true; coreTransaction = paid.Transaction;
        }
        try
        {
        var changed = new List<BuildObject>(); var delivered = new List<string>();
        var arrives = new ItemPermissions(item.OwnerRights, ItemRights.None, item.NextOwnerRights).ForNextOwner();
        switch (type)
        {
            case "original":
                foreach (var o in parts)
                {
                    var oneArrives = new ItemPermissions(o.OwnerRights, ItemRights.None, o.NextOwnerRights).ForNextOwner();
                    o.LastOwnerUserId = o.OwnerUserId; o.OwnerUserId = buyer; o.OwnerRights = oneArrives.Owner; o.NextOwnerRights = oneArrives.NextOwner;
                    o.PermissionsJson = BuildSharing.With(o.PermissionsJson, false, false, false, "none", null); // the sale is over, and so are the sharing choices of the seller
                    if (o.ClickAction == "buy") o.ClickAction = "touch";
                    o.Revision++; o.UpdatedAt = now; changed.Add(o);
                    db.BuildOperations.Add(new BuildOperation { Id = Guid.NewGuid(), IslandId = island.Id, ObjectId = o.Id, ActorUserId = buyer, Operation = "transfer", PayloadJson = JsonSerializer.Serialize(new { from = seller, to = buyer, price }), Revision = o.Revision, CreatedAt = now });
                }
                foreach (var script in await db.ObjectScripts.Where(s => parts.Select(o => o.Id).Contains(s.ObjectId)).ToListAsync(ct)) { script.OwnerUserId = buyer; script.UpdatedAt = now; } // what runs in it now belongs to the new owner
                delivered.Add(item.Name);
                break;
            case "copy":
            {
                var sources = await SourcesWithScriptsAsync(db, parts, ct); // a copy bought works like the original: its scripts come with it
                var package = PackageDocument.Create(item.Name, sources);
                var made = await BuildPackageStore.SaveAsync(db, storage, buyer, package, now, ct, arrives, "purchase");
                ItemRightsService.RecordOwner(db, made, buyer, seller, "purchase", now); delivered.Add(made.DisplayName);
                break;
            }
            default: // contents
            {
                foreach (var entry in ContentEntries(item.ContentJson))
                {
                    var made = new InventoryItem { Id = Guid.NewGuid(), OwnerUserId = buyer, AssetId = entry.Asset, DisplayName = entry.Name, OwnerRights = arrives.Owner, GroupRights = ItemRights.None, NextOwnerRights = arrives.NextOwner, CreatedAt = now, UpdatedAt = now, Origin = "purchase" };
                    db.InventoryItems.Add(made); ItemRightsService.RecordOwner(db, made, buyer, seller, "purchase", now); delivered.Add(entry.Name);
                }
                if (delivered.Count == 0) { if (moved) await FinancialCorePaths.UndoPurchaseAsync(services!, core!, coreKey, buyer, new("user", seller), price - fee, fee, "object_purchase"); db.ChangeTracker.Clear(); return Refuse(409, "nothing_to_sell"); }
                break;
            }
        }

        var transaction = new LedgerTransaction { Id = transactionId, IdempotencyKey = key, Type = "object_purchase", Status = "completed", Amount = price, InitiatorUserId = buyer, CounterpartyUserId = seller, MetadataJson = JsonSerializer.Serialize(new { objectId, saleType = type, seller }), CreatedAt = now, CompletedAt = now };
        db.LedgerTransactions.Add(transaction);
        buyerWallet.AvailableCoins -= price; buyerWallet.UpdatedAt = now; sellerWallet.AvailableCoins += price - fee; sellerWallet.UpdatedAt = now;
        var buyerAccount = await EconomyEndpoints.EnsureAccount(db, buyer, "user"); var sellerAccount = await EconomyEndpoints.EnsureAccount(db, seller, "user"); var treasury = await EconomyEndpoints.EnsureAccount(db, null, "treasury");
        db.LedgerEntries.AddRange(
            new LedgerEntry { Id = Guid.NewGuid(), TransactionId = transaction.Id, AccountId = buyerAccount.Id, Debit = price, Credit = 0, CreatedAt = now },
            new LedgerEntry { Id = Guid.NewGuid(), TransactionId = transaction.Id, AccountId = sellerAccount.Id, Debit = 0, Credit = price - fee, CreatedAt = now },
            new LedgerEntry { Id = Guid.NewGuid(), TransactionId = transaction.Id, AccountId = treasury.Id, Debit = 0, Credit = fee, CreatedAt = now });
        if (moved) db.CoreMirror.Add(new CoreMirrorRecord { TransactionId = transaction.Id, Status = FinancialCoreMirror.Native, CoreTransactionId = coreTransaction, Attempts = 1, UpdatedAt = now });
        try { await db.SaveChangesAsync(ct); }
        catch (Exception exception) when (RaceFailures.IsRace(exception))
        {
            db.ChangeTracker.Clear(); if (moved) await FinancialCorePaths.UndoPurchaseAsync(services!, core!, coreKey, buyer, new("user", seller), price - fee, fee, "object_purchase");
            return Refuse(409, "stale"); // somebody bought it first, or the same coins were spent: nothing was charged
        }
        return Results.Ok(new { operation = "bought", objectId, saleType = type, price, buyerUserId = buyer, sellerUserId = seller, delivered, objects = changed.Select(BuildEndpoints.ToResponse).ToArray() });
        }
        catch (Exception) when (moved && !ct.IsCancellationRequested)
        {
            // anything else that failed after the Core took the coins (storing the copy, the database): the coins go back, and the error still reaches the caller
            await FinancialCorePaths.UndoPurchaseAsync(services!, core!, coreKey, buyer, new("user", seller), price - fee, fee, "object_purchase"); throw;
        }
    }

    /// <summary>A purchase in the world the Core turned down, with the codes the game already knows.</summary>
    private static IResult ObjectRefusal(string error) => error switch
    {
        "insufficient_funds" => Refuse(409, "insufficient_balance"),
        "wallet_blocked" => Refuse(403, "wallet_blocked"),
        "try_again" or "idempotency_conflict" => Refuse(409, "stale"),
        "unreachable" or "not_configured" => Refuse(503, "core_unavailable"),
        _ => Refuse(409, "core_refused"),
    };

    private static IEnumerable<(Guid Asset, string Name)> ContentEntries(string contentJson)
    {
        JsonNode? node; try { node = JsonNode.Parse(string.IsNullOrWhiteSpace(contentJson) ? "[]" : contentJson); } catch (JsonException) { yield break; }
        if (node is not JsonArray array) yield break;
        foreach (var entry in array.OfType<JsonObject>())
            if (entry["assetId"] is JsonValue a && a.TryGetValue<string>(out var text) && Guid.TryParse(text, out var asset) && entry["category"]?.GetValue<string>() != "scripts") yield return (asset, entry["name"]?.GetValue<string>() ?? "Item");
    }
}
