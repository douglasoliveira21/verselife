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
        // added with the full inventory (9/12/2026): people who already have the first ten get these the next time their folders are listed
        new(Received, "Itens recebidos", 10), new(Outfits, "Aparências", 11), new("favorites", "Favoritos", 12), new("materials", "Materiais", 13),
        new("calling_cards", "Cartões de contato", 14), new("photo_album", "Álbum de fotos", 15), new("settings", "Configurações", 16),
    ];

    /// <summary>Where what arrives from somebody else waits (gifts, transfers, purchases, things a script gave).</summary>
    public const string Received = "received";
    /// <summary>The saved outfits, one subfolder each.</summary>
    public const string Outfits = "outfits";

    /// <summary>
    /// The subfolders of "Roupas", one per clothing type of the Second Life viewer: they are system folders too (not renamed, moved or deleted), new clothing of a type goes into its
    /// own, and only clothing of that type may be put there. Rigid pieces (hats, glasses…) stay in "Roupas" itself.
    /// </summary>
    public static readonly IReadOnlyList<Kind> ClothingKinds =
    [
        new("clothing:undershirt", "Camisetas de baixo", 0), new("clothing:top", "Camisas", 1), new("clothing:jacket", "Jaquetas", 2), new("clothing:underpants", "Roupas íntimas", 3),
        new("clothing:bottom", "Calças", 4), new("clothing:skirt", "Saias", 5), new("clothing:dress", "Vestidos", 6), new("clothing:socks", "Meias", 7), new("clothing:shoes", "Sapatos", 8),
        new("clothing:gloves", "Luvas", 9), new("clothing:tattoos", "Tatuagens", 10), new("clothing:alphas", "Máscaras alfa", 11), new("clothing:universals", "Camadas universais", 12),
    ];
    public const string ClothingPrefix = "clothing:";

    /// <summary>The subfolder of "Roupas" for a clothing type ("top", "dress", "tattoos"…), or null when the item is not one (a rigid piece, or not clothing at all).</summary>
    public static string? ClothingKeyOf(string? type) => type is null ? null : ClothingKinds.FirstOrDefault(k => k.Key == ClothingPrefix + type)?.Key;

    /// <summary>The clothing type of each asset that has one: a layer worn on the skin by its category, rigged clothing by the slot (and a top that covers the bottom is a dress).</summary>
    public static async Task<Dictionary<Guid, string>> ClothingTypesAsync(LifeVerseDbContext db, IReadOnlyDictionary<Guid, string> categories, CancellationToken ct)
    {
        var types = new Dictionary<Guid, string>();
        foreach (var (asset, category) in categories) if (category is "tattoos" or "alphas" or "universals") types[asset] = category;
        var clothing = categories.Where(c => c.Value == "clothing").Select(c => c.Key).ToList(); if (clothing.Count == 0) return types;
        var tracked = db.ChangeTracker.Entries<AvatarWearable>().Where(e => e.State != EntityState.Deleted).Select(e => e.Entity).Where(w => w.AssetId is { } id && clothing.Contains(id)).ToList();
        var stored = await db.AvatarWearables.AsNoTracking().Where(w => w.AssetId != null && clothing.Contains(w.AssetId.Value)).ToListAsync(ct);
        foreach (var w in tracked.Concat(stored))
            if (w.Kind == "clothing" && !types.ContainsKey(w.AssetId!.Value) && LifeVerse.Shared.Avatar.WearableValidator.ClothingSlots.Contains(w.Slot))
                types[w.AssetId!.Value] = LifeVerse.Shared.Avatar.AvatarRules.ClothingType(w.Slot, LifeVerse.Api.Modules.Users.AvatarWearableExtensions.Covers(w));
        return types;
    }

    /// <summary>The folder a new item goes into: the subfolder of its clothing type when it has one, else the system folder of its kind.</summary>
    public static InventoryFolder Home(Dictionary<string, InventoryFolder> folders, string? category, string? clothingType) =>
        ClothingKeyOf(clothingType) is { } sub && folders.TryGetValue(sub, out var typed) ? typed : folders[KeyOf(category)];

    /// <summary>The system folder where an item of this category of asset belongs.</summary>
    public static string KeyOf(string? category) => (category ?? string.Empty).ToLowerInvariant() switch
    {
        "animations" => "animations", "bodyparts" => "body_parts", "clothing" or "accessories" or "tattoos" or "alphas" or "universals" => "clothing", "gestures" => "gestures", "landmarks" => "landmarks", "notecards" => "notecards",
        "scripts" => "scripts", "sounds" => "sounds", "textures" or "images" => "textures", "photos" => "photo_album", "materials" => "materials", "callingcards" => "calling_cards",
        "settings" => "settings", _ => "objects", // objects, models, packages, packs and whatever else is a thing to place or wear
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
        var clothing = have["clothing"];
        foreach (var kind in ClothingKinds.Where(k => !have.ContainsKey(k.Key)))
        {
            var taken = await db.InventoryFolders.AnyAsync(f => f.OwnerUserId == owner && f.ParentId == clothing.Id && f.DeletedAt == null && f.Name.ToLower() == kind.Name.ToLower(), ct);
            var folder = new InventoryFolder { Id = Guid.NewGuid(), OwnerUserId = owner, ParentId = clothing.Id, Name = taken ? kind.Name + " (sistema)" : kind.Name, SystemType = kind.Key, CreatedAt = now, UpdatedAt = now };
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
        var types = await ClothingTypesAsync(db, categories, ct);
        foreach (var item in loose) { item.FolderId = Home(folders, categories.GetValueOrDefault(item.AssetId), types.GetValueOrDefault(item.AssetId)).Id; item.UpdatedAt = now; }
        await db.SaveChangesAsync(ct); return loose.Count;
    }

    /// <summary>Null when every item may be put in the folder: a subfolder of "Roupas" takes only clothing of its type (<c>wrong_clothing_type</c>).</summary>
    public static async Task<string?> CheckTypedAsync(LifeVerseDbContext db, InventoryFolder? target, IReadOnlyCollection<Guid> assetIds, CancellationToken ct)
    {
        if (target?.SystemType is not { } system || !system.StartsWith(ClothingPrefix, StringComparison.Ordinal) || assetIds.Count == 0) return null;
        var ids = assetIds.Distinct().ToList();
        var categories = await db.Assets.AsNoTracking().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.Category, ct);
        var types = await ClothingTypesAsync(db, categories, ct);
        return ids.All(id => ClothingKeyOf(types.GetValueOrDefault(id)) == system) ? null : "wrong_clothing_type";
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
