using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Assets;
using LifeVerse.Api.Modules.Inventory;
using LifeVerse.Shared.Avatar;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Users;

/// <summary>
/// The Lua scripts inside the objects a person wears on the screen. A construction taken from the world keeps its scripts; worn as a HUD it runs them again, on the island the person is
/// on, for that person only. The island asks with its service key; the scripts are read from the construction itself (never from the client), and only for HUDs worn now by an item the
/// person still owns.
/// </summary>
public static class HudScripts
{
    public const int MaxScriptsPerHud = 32;

    public sealed record Script(int Part, string PartName, string Name, string Source, string Status, int InstructionBudget, int MemoryLimitKb);
    public sealed record Worn(Guid AttachmentId, Guid InventoryItemId, Guid AssetId, Guid OwnerUserId, string Name, string Point, long Revision, IReadOnlyList<Script> Scripts,
        float[] Position, float[] Rotation, float[] Scale, bool Visible, bool Interactive);

    public static async Task<List<Worn>> ForAvatarAsync(LifeVerseDbContext db, AssetStorageService storage, Guid avatarId, CancellationToken ct)
    {
        var avatar = await db.Avatars.AsNoTracking().SingleOrDefaultAsync(a => a.Id == avatarId, ct); if (avatar is null) return [];
        var rows = await (from a in db.AvatarAttachments.AsNoTracking()
                          join i in db.InventoryItems.AsNoTracking() on a.InventoryItemId equals i.Id
                          where a.AvatarId == avatarId && a.Equipped && i.OwnerUserId == avatar.UserId && i.Status == "active" && i.DeletedAt == null
                          select new { a, i }).ToListAsync(ct);
        var worn = new List<Worn>();
        foreach (var r in rows.Where(r => AttachmentPoints.Find(r.a.AttachmentPoint)?.IsHud == true).OrderBy(r => r.a.SortOrder))
        {
            var (package, _) = await BuildPackageEndpoints.LoadAsync(db, storage, r.i, ct);
            var scripts = package is null ? [] : package.Objects.SelectMany((o, index) => (o.Scripts ?? []).Select(s => new Script(index, o.Name, s.Name, s.Source, s.Status, Math.Clamp(s.InstructionBudget, 1, 10000), Math.Clamp(s.MemoryLimitKb, 16, 256))))
                .Where(s => s.Source.Length <= PackageDocument.MaxScriptBytes).Take(MaxScriptsPerHud).ToList();
            var hud = AvatarAttachments.HudOf(r.a);
            worn.Add(new Worn(r.a.Id, r.i.Id, r.a.AssetId, avatar.UserId, r.i.DisplayName, r.a.AttachmentPoint, r.a.Revision, scripts,
                [(float)r.a.PositionX, (float)r.a.PositionY, (float)r.a.PositionZ], [(float)r.a.RotationX, (float)r.a.RotationY, (float)r.a.RotationZ], [(float)r.a.ScaleX, (float)r.a.ScaleY, (float)r.a.ScaleZ], hud.Visible, hud.Interactive));
        }
        return worn;
    }
}
