using System.Text.Json;
using LifeVerse.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Social;

/// <summary>What a person lets one of their friends see and do. One bit each; no setting row means everything (friendships made before this existed keep working).</summary>
public static class FriendGrants
{
    public const int Online = 1, Location = 2, Island = 4, Teleport = 8, Messages = 16, Invites = 32, Calls = 64, All = 127;
    public static readonly string[] Names = ["online", "location", "island", "teleport", "messages", "invites", "calls"];

    public static bool Has(int mask, int grant) => (mask & grant) == grant;

    public static Dictionary<string, bool> ToObject(int mask) => Names.Select((name, i) => (name, on: (mask & (1 << i)) != 0)).ToDictionary(x => x.name, x => x.on);

    /// <summary>The mask after the changes named in <paramref name="changes"/> (unknown names are refused with null).</summary>
    public static int? Apply(int mask, IReadOnlyDictionary<string, bool> changes)
    {
        foreach (var (name, on) in changes)
        {
            var index = Array.IndexOf(Names, name); if (index < 0) return null;
            mask = on ? mask | (1 << index) : mask & ~(1 << index);
        }
        return mask & All;
    }
}

public sealed record FriendSettingsRequest(bool? Favorite, string? Category, bool? MuteNotifications, Dictionary<string, bool>? Grants);

/// <summary>
/// The friend list beyond "who": favourites and lists, per-friend permissions, and what each friend lets you see (online, where they are, which island).
/// Everything that depends on a permission is decided here, on the server; the game only draws what it is given.
/// </summary>
public static class FriendBook
{
    public const int MaxPendingOut = 50, MaxCategories = 20, CategoryLength = 40;

    public static async Task<bool> AreFriendsAsync(LifeVerseDbContext db, Guid a, Guid b, CancellationToken ct) =>
        await db.Friendships.AsNoTracking().AnyAsync(x => x.UserId == a && x.FriendUserId == b && x.Status == "accepted", ct) && await db.Friendships.AsNoTracking().AnyAsync(x => x.UserId == b && x.FriendUserId == a && x.Status == "accepted", ct);

    /// <summary>What <paramref name="owner"/> lets <paramref name="other"/> do: the mask for a friend, everything for someone who is not a friend (the general privacy choices govern those).</summary>
    public static async Task<int> GrantsAsync(LifeVerseDbContext db, Guid owner, Guid other, CancellationToken ct)
    {
        var mask = await db.FriendSettings.AsNoTracking().Where(x => x.OwnerUserId == owner && x.FriendUserId == other).Select(x => (int?)x.Grants).SingleOrDefaultAsync(ct);
        return mask ?? FriendGrants.All;
    }

    /// <summary>Whether <paramref name="owner"/> lets <paramref name="other"/> do something. Not friends: yes (nothing was granted or taken away).</summary>
    public static async Task<bool> AllowsAsync(LifeVerseDbContext db, Guid owner, Guid other, int grant, CancellationToken ct) => FriendGrants.Has(await GrantsAsync(db, owner, other, ct), grant);

    public static string CleanCategory(string? category)
    {
        var text = new string((category ?? string.Empty).Where(c => !char.IsControl(c)).ToArray()).Trim();
        return text.Length > CategoryLength ? text[..CategoryLength].TrimEnd() : text;
    }

    /// <summary>The friends of a person with what they may see of each: presence, last time seen, and the island and place when allowed.</summary>
    public static async Task<List<object>> ListAsync(LifeVerseDbContext db, Guid me, DateTimeOffset now, CancellationToken ct)
    {
        var friendIds = await db.Friendships.AsNoTracking().Where(x => x.UserId == me && x.Status == "accepted").Select(x => x.FriendUserId).ToListAsync(ct);
        var users = await db.Users.AsNoTracking().Where(u => friendIds.Contains(u.Id) && u.DeletedAt == null).Select(u => new { u.Id, u.Username, DisplayName = u.Avatar == null ? null : u.Avatar.DisplayName, u.PresenceStatus, u.PresenceUpdatedAt, u.PrivacyJson }).ToListAsync(ct);
        var mine = await db.FriendSettings.AsNoTracking().Where(x => x.OwnerUserId == me && friendIds.Contains(x.FriendUserId)).ToDictionaryAsync(x => x.FriendUserId, ct);
        var theirs = await db.FriendSettings.AsNoTracking().Where(x => x.FriendUserId == me && friendIds.Contains(x.OwnerUserId)).ToDictionaryAsync(x => x.OwnerUserId, ct);
        var places = await db.PlayerLocations.AsNoTracking().Where(x => friendIds.Contains(x.UserId)).ToDictionaryAsync(x => x.UserId, ct);
        var islands = await db.Islands.AsNoTracking().Where(i => places.Values.Select(p => p.IslandId).Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.Name, ct);
        var result = new List<object>();
        foreach (var user in users.OrderBy(u => u.DisplayName ?? u.Username, StringComparer.CurrentCultureIgnoreCase))
        {
            var given = mine.TryGetValue(user.Id, out var m) ? m : null; var received = theirs.TryGetValue(user.Id, out var t) ? t.Grants : FriendGrants.All;
            var sees = FriendGrants.Has(received, FriendGrants.Online) && Users.PrivacyChoices.Read(user.PrivacyJson).OnlineVisibility != Users.PrivacyChoices.Nobody; // they are all friends, so "everyone" and "friends" both let this person see
            var status = sees ? user.PresenceStatus : "offline"; DateTimeOffset? lastSeen = sees ? user.PresenceUpdatedAt : null;
            var where = places.TryGetValue(user.Id, out var p) && sees && status != "offline" && status != "invisible" ? p : null;
            var showIsland = where != null && FriendGrants.Has(received, FriendGrants.Island); var showPlace = where != null && FriendGrants.Has(received, FriendGrants.Location);
            result.Add(new
            {
                id = user.Id, username = user.Username, displayName = user.DisplayName ?? user.Username, status, lastSeen,
                islandId = showIsland ? where!.IslandId : (Guid?)null, islandName = showIsland && islands.TryGetValue(where!.IslandId, out var name) ? name : null,
                x = showPlace ? where!.X : (float?)null, z = showPlace ? where!.Z : (float?)null,
                canTeleport = showIsland && FriendGrants.Has(received, FriendGrants.Teleport), canMessage = FriendGrants.Has(received, FriendGrants.Messages), canCall = FriendGrants.Has(received, FriendGrants.Calls),
                favorite = given?.Favorite ?? false, category = given?.Category ?? string.Empty, muteNotifications = given?.MuteNotifications ?? false, grants = FriendGrants.ToObject(given?.Grants ?? FriendGrants.All),
            });
        }
        return result;
    }

    /// <summary>
    /// Of several people, those who let <paramref name="viewer"/> see that they are online (their general choice of who sees them, and what they granted this person as a friend; with
    /// <paramref name="needIsland"/> also that they may be seen on an island). The same rules as <see cref="AllowsAsync"/>, asked in two queries instead of two per person.
    /// </summary>
    public static async Task<HashSet<Guid>> WhoShowsOnlineAsync(LifeVerseDbContext db, Guid viewer, IReadOnlyCollection<(Guid Id, string? PrivacyJson)> people, bool needIsland, CancellationToken ct)
    {
        var ids = people.Select(p => p.Id).ToList();
        var friends = (await db.Friendships.AsNoTracking().Where(f => f.UserId == viewer && f.Status == "accepted" && ids.Contains(f.FriendUserId)).Select(f => f.FriendUserId).ToListAsync(ct)).ToHashSet();
        var grants = await db.FriendSettings.AsNoTracking().Where(s => s.FriendUserId == viewer && ids.Contains(s.OwnerUserId)).ToDictionaryAsync(s => s.OwnerUserId, s => s.Grants, ct);
        var wanted = needIsland ? FriendGrants.Online | FriendGrants.Island : FriendGrants.Online; var result = new HashSet<Guid>();
        foreach (var (id, json) in people)
        {
            if (id == viewer) { result.Add(id); continue; }
            var rule = Users.PrivacyChoices.Read(json).OnlineVisibility;
            if (rule == Users.PrivacyChoices.Nobody || rule == Users.PrivacyChoices.Friends && !friends.Contains(id)) continue;
            if (FriendGrants.Has(grants.TryGetValue(id, out var mask) ? mask : FriendGrants.All, wanted)) result.Add(id);
        }
        return result;
    }

    /// <summary>Changes what the person keeps about a friend. Null error when it went through.</summary>
    public static async Task<string?> UpdateAsync(LifeVerseDbContext db, Guid me, Guid friendId, FriendSettingsRequest request, DateTimeOffset now, CancellationToken ct)
    {
        if (friendId == me || !await db.Friendships.AnyAsync(x => x.UserId == me && x.FriendUserId == friendId && x.Status == "accepted", ct)) return "not_found";
        var row = await db.FriendSettings.SingleOrDefaultAsync(x => x.OwnerUserId == me && x.FriendUserId == friendId, ct);
        if (request.Category is not null)
        {
            var category = CleanCategory(request.Category);
            if (category.Length > 0 && !await db.FriendSettings.AnyAsync(x => x.OwnerUserId == me && x.Category == category, ct) && await db.FriendSettings.Where(x => x.OwnerUserId == me && x.Category != "").Select(x => x.Category).Distinct().CountAsync(ct) >= MaxCategories) return "too_many_categories";
        }
        var grants = row?.Grants ?? FriendGrants.All;
        if (request.Grants is { Count: > 0 } changes) { if (FriendGrants.Apply(grants, changes) is not { } applied) return "bad_grant"; grants = applied; }
        if (row is null) { row = new FriendSetting { Id = Guid.NewGuid(), OwnerUserId = me, FriendUserId = friendId }; db.FriendSettings.Add(row); }
        if (request.Favorite is { } favorite) row.Favorite = favorite;
        if (request.Category is not null) row.Category = CleanCategory(request.Category);
        if (request.MuteNotifications is { } mute) row.MuteNotifications = mute;
        row.Grants = grants; row.UpdatedAt = now; await db.SaveChangesAsync(ct); return null;
    }

    /// <summary>Takes back a request the person sent that has not been answered.</summary>
    public static async Task<bool> CancelRequestAsync(LifeVerseDbContext db, Guid me, Guid userId, CancellationToken ct)
    {
        var pending = await db.Friendships.Where(x => x.UserId == me && x.FriendUserId == userId && x.Status == "pending").ToListAsync(ct);
        if (pending.Count == 0) return false; db.Friendships.RemoveRange(pending); await db.SaveChangesAsync(ct); return true;
    }

    /// <summary>The island and spot of a friend who lets this person go there (the "Ir até" of the friend list): null with the reason when not.</summary>
    public static async Task<(object? Place, string? Error)> TeleportTargetAsync(LifeVerseDbContext db, Guid me, Guid friendId, CancellationToken ct)
    {
        if (!await AreFriendsAsync(db, me, friendId, ct)) return (null, "not_found");
        var granted = await GrantsAsync(db, friendId, me, ct);
        if (!FriendGrants.Has(granted, FriendGrants.Teleport) || !FriendGrants.Has(granted, FriendGrants.Island)) return (null, "friend_permission");
        var friend = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == friendId && u.DeletedAt == null, ct); if (friend is null) return (null, "not_found");
        if (!await Users.PrivacyChoices.SeesPresenceAsync(db, friend, me, ct) || friend.PresenceStatus is "offline" or "invisible") return (null, "offline");
        var place = await db.PlayerLocations.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == friendId, ct); if (place is null) return (null, "offline");
        return (new { islandId = place.IslandId, x = FriendGrants.Has(granted, FriendGrants.Location) ? place.X : (float?)null, z = FriendGrants.Has(granted, FriendGrants.Location) ? place.Z : (float?)null }, null);
    }
}
