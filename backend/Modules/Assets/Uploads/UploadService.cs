using System.Security.Cryptography;
using System.Text.Json;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Economy;
using LifeVerse.Api.Modules.Inventory;
using LifeVerse.Api.Modules.Land;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace LifeVerse.Api.Modules.Assets.Uploads;

/// <summary>The status and body to answer with, and what the upload made.</summary>
public sealed record UploadAnswer(int Status, object? Body, bool Ok = false, Guid? AssetId = null, Guid? ItemId = null, object? Result = null);

/// <summary>
/// One upload from start to end: price it, check the quote, take the money into a hold, put the file in and pay the platform in the same unit of work that creates the item,
/// and keep the record. When anything fails after the money was held, it goes back. Sending the same request again (the same client key) finds the first one.
/// </summary>
public static class UploadService
{
    public const string Processing = "processing", Done = "done", Failed = "failed", Purpose = "upload", LedgerType = "upload_fee";
    public const int MinKey = 8, MaxKey = 64;

    public static bool ValidKey(string? key) => key is { Length: >= MinKey and <= MaxKey } && key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    public static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static string Trim(string text, int max) => text.Length > max ? text[..max] : text;
    private static UploadAnswer Error(int status, string error) => new(status, new { error });

    /// <summary>The whole way, for the upload route.</summary>
    public static async Task<UploadAnswer> RunAsync(LifeVerseDbContext db, AssetStorageService storage, UploadPrices prices, byte[] quoteKey, UploadInput input, string clientKey, string? quoteToken, DateTimeOffset now, long quota, CancellationToken ct)
    {
        if (!UploadPaths.All.Contains(input.Path)) return Error(400, "bad_path");
        if (!ValidKey(clientKey)) return Error(400, "bad_key");
        if (input.Bytes.Length == 0 || input.Bytes.Length > UploadPaths.MaxBytes) return Error(400, input.Bytes.Length == 0 ? "empty_file" : "file_too_large");
        var hash = Hash(input.Bytes); var category = Trim(input.Category, 32); var levels = input.LevelsHash;

        var row = await db.Uploads.SingleOrDefaultAsync(u => u.UserId == input.User && u.ClientKey == clientKey, ct);
        if (row is not null)
        {
            if (row.FileHash != hash || row.PartsHash != levels || row.Path != input.Path || row.Category != category || input.Path == UploadPaths.Version && row.AssetId != input.AssetId) return Error(409, "key_reused");
            if (row.Status == Done) return new UploadAnswer(200, new { uploadId = row.Id, status = Done, replayed = true, price = row.QuotedPrice, charged = row.ChargedPrice, assetId = row.AssetId, itemId = row.ItemId }, true, row.AssetId, row.ItemId);
            if (row.Status == Processing && now - row.UpdatedAt < PaymentHolds.StaleAfter) return Error(409, "in_progress");
        }

        var (parts, refusal) = await UploadStores.MeasureAsync(db, input, ct);
        if (refusal is not null) return new UploadAnswer(refusal.Status, refusal.Body);
        var price = prices.Of(parts);
        if (price > 0)
        {
            var (quote, why) = string.IsNullOrEmpty(quoteToken) ? (null, "quote_required") : UploadQuotes.Read(quoteToken, quoteKey, now);
            if (quote is not null && (quote.User != input.User || quote.Path != input.Path || quote.Category != category || quote.Hash != hash || quote.Size != input.Bytes.Length || (quote.Levels ?? string.Empty) != levels)) why = "quote_invalid";
            else if (quote is not null && price > quote.Price) why = "quote_changed";   // never more than the person agreed to
            if (why is not null)
            {
                var fresh = new UploadQuote(Guid.NewGuid(), input.User, input.Path, category, hash, input.Bytes.Length, price, now.AddMinutes(prices.QuoteMinutes), levels);
                return new UploadAnswer(402, new { error = why, price, quoteId = UploadQuotes.Sign(fresh, quoteKey), expiresAt = fresh.Expires });
            }
        }

        // take the key: a new record, or the one of an attempt that failed or was left behind
        if (row is null)
        {
            row = new Upload { Id = Guid.NewGuid(), UserId = input.User, ClientKey = clientKey, Path = input.Path, Category = category, FileHash = hash, FileName = Trim(Path.GetFileName(input.FileName), 255), Status = Processing, CreatedAt = now };
            db.Uploads.Add(row);
        }
        else row.Attempt++;
        row.FileSize = input.Bytes.Length; row.PartsHash = levels; row.MetricsJson = JsonSerializer.Serialize(parts); row.QuotedPrice = price; row.ChargedPrice = 0; row.HoldId = null; row.LedgerTransactionId = null; row.ItemId = null;
        row.AssetId = input.Path == UploadPaths.Version ? input.AssetId : null; row.Status = Processing; row.Step = price > 0 ? "charge" : "store"; row.Error = string.Empty; row.UpdatedAt = now;
        try { await db.SaveChangesAsync(ct); }
        catch (Exception exception) when (exception is DbUpdateException or InvalidOperationException) { db.ChangeTracker.Clear(); return Error(409, "in_progress"); }
        var id = row.Id; var attempt = row.Attempt;

        PaymentHold? hold = null; IDbContextTransaction? transaction = null;
        try
        {
            if (price > 0)
            {
                var (held, error) = await PaymentHolds.ReserveAsync(db, $"upload:{id:N}:{attempt}", Purpose, input.User, price, id, now, ct);
                if (held is null) { await FailAsync(db, id, "charge", error ?? "conflict", now); return Error(409, error ?? "conflict"); }
                hold = held;
                if (db.Database.IsRelational()) transaction = await db.Database.BeginTransactionAsync(ct);
            }
            var stored = await UploadStores.StoreAsync(db, storage, input, now, quota, ct);
            if (!stored.Ok)
            {
                await UndoAsync(db, transaction, hold, "refused", now); transaction = null;
                await FailAsync(db, id, "store", stored.Error, now); return new UploadAnswer(stored.Status, stored.Body);
            }
            row = await db.Uploads.SingleAsync(u => u.Id == id, ct);
            if (hold is not null)
            {
                var open = await db.PaymentHolds.SingleAsync(h => h.Id == hold.Id, ct);
                if (open.Status != "held") throw new DbUpdateConcurrencyException("the hold was given back while the file was being stored");
                var ledger = await PaymentHolds.SettleAsync(db, open, $"upload:{id:N}", LedgerType, [(null, price)], new { uploadId = id, path = input.Path, fileName = row.FileName }, now, ct, IslandHosting.PlatformAccount);
                row.HoldId = open.Id; row.LedgerTransactionId = ledger.Id; row.ChargedPrice = price;
            }
            row.Status = Done; row.Step = Done; row.AssetId = stored.AssetId ?? row.AssetId; row.ItemId = stored.ItemId; row.UpdatedAt = now;
            await db.SaveChangesAsync(ct);
            if (transaction is not null) { await transaction.CommitAsync(ct); await transaction.DisposeAsync(); transaction = null; }
            return new UploadAnswer(stored.Status, new { uploadId = id, status = Done, price, charged = row.ChargedPrice, assetId = row.AssetId, itemId = row.ItemId, result = stored.Body }, true, row.AssetId, row.ItemId, stored.Body);
        }
        catch (Exception exception)
        {
            await UndoAsync(db, transaction, hold, "error", now);
            await FailAsync(db, id, "store", exception is OperationCanceledException ? "cancelled" : "error", now);
            if (EconomyConcurrency.IsRace(exception) || RaceFailures.IsRace(exception)) return Error(409, "conflict");
            throw;
        }
    }

    /// <summary>Leaves nothing of an attempt that did not finish: its unit of work is rolled back and the money held for it goes back. Does not stop for a cancelled request.</summary>
    private static async Task UndoAsync(LifeVerseDbContext db, IDbContextTransaction? transaction, PaymentHold? hold, string reason, DateTimeOffset now)
    {
        if (transaction is not null)
        {
            // a connection that broke may refuse even this; the database throws the unit away by itself, and the money still has to go back
            try { await transaction.RollbackAsync(CancellationToken.None); await transaction.DisposeAsync(); }
            catch (Exception exception) when (exception is InvalidOperationException or DbUpdateException or Npgsql.NpgsqlException or IOException) { }
        }
        db.ChangeTracker.Clear();
        if (hold is not null) await PaymentHolds.ReleaseAsync(db, hold.Id, reason, now, CancellationToken.None);
    }

    private static async Task FailAsync(LifeVerseDbContext db, Guid id, string step, string error, DateTimeOffset now)
    {
        db.ChangeTracker.Clear();
        var row = await db.Uploads.SingleOrDefaultAsync(u => u.Id == id, CancellationToken.None); if (row is null || row.Status == Done) return;
        row.Status = Failed; row.Step = step; row.Error = Trim(error, 120); row.UpdatedAt = now;
        try { await db.SaveChangesAsync(CancellationToken.None); }
        catch (DbUpdateException) { db.ChangeTracker.Clear(); }   // somebody took the record up again: it is theirs now
    }

    // ---- the routes there were before ----------------------------------------------------------------------------------------------

    /// <summary>
    /// For the routes that take a file without a quote: the answer that refuses it when it has a price, or null when it may go on. With every price at zero nothing is
    /// measured and they behave as they always did. With a price set, a file that cannot be measured is refused here: nothing is stored without having been priced.
    /// </summary>
    public static async Task<UploadAnswer?> PriceGateAsync(LifeVerseDbContext db, UploadPrices prices, UploadInput input, CancellationToken ct)
    {
        if (prices.Free) return null;
        var (parts, refusal) = await UploadStores.MeasureAsync(db, input, ct);
        if (refusal is not null) return new UploadAnswer(refusal.Status, refusal.Body);
        var price = prices.Of(parts);
        return price == 0 ? null : new UploadAnswer(402, new { error = "quote_required", price, detail = "Este envio tem preço: atualize o jogo para ver o valor e confirmar." });
    }

    /// <summary>Keeps the history of an upload that came through one of those routes. A failure to write it never undoes what was already done.</summary>
    public static async Task RememberAsync(LifeVerseDbContext db, UploadInput input, bool ok, string error, Guid? assetId, Guid? itemId, DateTimeOffset now, ILogger? logger = null)
    {
        if (!ok) db.ChangeTracker.Clear();   // what a refused attempt left half done is not saved with the history
        var record = new Upload { Id = Guid.NewGuid(), UserId = input.User, ClientKey = "direct-" + Guid.NewGuid().ToString("N"), Path = input.Path, Category = Trim(input.Category, 32), FileHash = Hash(input.Bytes), FileSize = input.Bytes.Length, FileName = Trim(Path.GetFileName(input.FileName), 255), Status = ok ? Done : Failed, Step = ok ? Done : "store", Error = Trim(error, 120), AssetId = assetId, ItemId = itemId, CreatedAt = now, UpdatedAt = now };
        try { db.Uploads.Add(record); await db.SaveChangesAsync(CancellationToken.None); }
        catch (Exception exception) when (exception is DbUpdateException or InvalidOperationException) { db.Entry(record).State = EntityState.Detached; logger?.LogWarning(exception, "event=upload_history_failed"); }
    }
}
