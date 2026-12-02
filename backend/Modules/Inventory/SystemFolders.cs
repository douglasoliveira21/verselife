using LifeVerse.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace LifeVerse.Api.Modules.Inventory;

/// <summary>
/// The system folders of an inventory, as in the Second Life viewer: every person has one folder per kind of content (Animações, Partes do corpo, Roupas, Gestos, Marcos, Notas, Objetos,
/// Scripts, Sons, Texturas) that cannot be renamed, moved or deleted, and what is new goes into the one of its kind. "Roupa atual", "Achados e perdidos" and "Lixeira" are not folders of the
/// database: they are what the avatar wears now, what was returned, and the bin the inventory already had.
/// </summary>
public static class SystemFolders
{
    public sealed record Kind(string Key, string Name, int Order);

    public static readonly IReadOnlyList<Kind> All =
    [
        new("animations", "Animações", 0), new("body_parts", "Partes do corpo", 1), new("clothing", "Roupas", 2), new("gestures", "Gestos", 3), new("landmarks", "Marcos", 4),
        new("notecards", "Notas", 5), new("objects", "Objetos", 6), new("scripts", "Scripts", 7), new("sounds", "Sons", 8), new("textures", "Texturas", 9),
    ];

    /// <summary>The system folder where an item of this category of asset belongs.</summary>
    public static string KeyOf(string? category) => (category ?? string.Empty).ToLowerInvariant() switch
    {
        "animations" => "animations", "bodyparts" => "body_parts", "clothing" or "accessories" => "clothing", "gestures" => "gestures", "landmarks" => "landmarks", "notecards" => "notecards",
        "scripts" => "scripts", "sounds" => "sounds", "textures" or "images" or "photos" => "textures", _ => "objects", // objects, models, packages, packs and whatever else is a thing to place or wear
    };

    public static string NameOf(string key) => All.FirstOrDefault(k => k.Key == key)?.Name ?? key;

    /// <summary>Makes the system folders of a person that do not exist yet (the caller saves). Returns them by key.</summary>
    public static async Task<Dictionary<string, InventoryFolder>> EnsureAsync(LifeVerseDbContext db, Guid owner, DateTimeOffset now, CancellationToken ct)
    {
        var have = await db.InventoryFolders.Where(f => f.OwnerUserId == owner && f.SystemType != null).ToDictionaryAsync(f => f.SystemType!, ct);
        foreach (var kind in All.Where(k => !have.ContainsKey(k.Key)))
        {
            var taken = await db.InventoryFolders.AnyAsync(f => f.OwnerUserId == owner && f.ParentId == null && f.DeletedAt == null && f.Name.ToLower() == kind.Name.ToLower(), ct);
            var folder = new InventoryFolder { Id = Guid.NewGuid(), OwnerUserId = owner, ParentId = null, Name = taken ? kind.Name + " (sistema)" : kind.Name, SystemType = kind.Key, CreatedAt = now, UpdatedAt = now };
            db.InventoryFolders.Add(folder); have[kind.Key] = folder;
        }
        return have;
    }

    /// <summary>
    /// Puts the person's system folders in place and moves every loose item (outside every folder, not in the bin) into the folder of its kind. Safe to run again.
    /// It runs for one person when they open their folders with the feature on, so nobody's data changes before the owner turns it on.
    /// </summary>
    public static async Task<int> BackfillAsync(LifeVerseDbContext db, Guid owner, DateTimeOffset now, CancellationToken ct)
    {
        var folders = await EnsureAsync(db, owner, now, ct); await db.SaveChangesAsync(ct);
        var loose = await db.InventoryItems.Where(i => i.OwnerUserId == owner && i.FolderId == null && i.DeletedAt == null && i.Status == "active").ToListAsync(ct);
        if (loose.Count == 0) return 0;
        var assetIds = loose.Select(i => i.AssetId).Distinct().ToList();
        var categories = await db.Assets.AsNoTracking().Where(a => assetIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.Category, ct);
        foreach (var item in loose) { item.FolderId = folders[KeyOf(categories.GetValueOrDefault(item.AssetId))].Id; item.UpdatedAt = now; }
        await db.SaveChangesAsync(ct); return loose.Count;
    }

    public static async Task<bool> IsSystemAsync(LifeVerseDbContext db, Guid owner, Guid folderId, CancellationToken ct) =>
        await db.InventoryFolders.AsNoTracking().AnyAsync(f => f.Id == folderId && f.OwnerUserId == owner && f.SystemType != null, ct);
}

/// <summary>The switch that sends new items to the system folder of their kind (off until the owner has run the data migration and turned it on).</summary>
public sealed class SystemFoldersOptionsExtension : IDbContextOptionsExtension
{
    private sealed class Info(IDbContextOptionsExtension extension) : DbContextOptionsExtensionInfo(extension)
    {
        public override bool IsDatabaseProvider => false; public override string LogFragment => "SystemFolders=on ";
        public override int GetServiceProviderHashCode() => 1; public override bool ShouldUseSameServiceProvider(DbContextOptionsExtensionInfo other) => other is Info;
        public override void PopulateDebugInfo(IDictionary<string, string> debugInfo) => debugInfo["SystemFolders"] = "on";
    }

    private DbContextOptionsExtensionInfo? _info;
    public DbContextOptionsExtensionInfo Info1 => _info ??= new Info(this);
    DbContextOptionsExtensionInfo IDbContextOptionsExtension.Info => Info1;
    public void ApplyServices(IServiceCollection services) { }
    public void Validate(IDbContextOptions options) { }
}

public static class SystemFoldersOptionsExtensions
{
    /// <summary>Turns on routing of new inventory items into the system folder of their kind.</summary>
    public static DbContextOptionsBuilder UseSystemFolders(this DbContextOptionsBuilder builder, bool on = true)
    {
        if (on) ((IDbContextOptionsBuilderInfrastructure)builder).AddOrUpdateExtension(new SystemFoldersOptionsExtension()); return builder;
    }
    public static DbContextOptionsBuilder<T> UseSystemFolders<T>(this DbContextOptionsBuilder<T> builder, bool on = true) where T : DbContext { ((DbContextOptionsBuilder)builder).UseSystemFolders(on); return builder; }
}
