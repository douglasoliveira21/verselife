using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Social;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>Friends beyond "who": favourites, lists, per-friend permissions and what each friend lets you see.</summary>
public sealed class FriendBookTests : IDisposable
{
    private readonly LifeVerseDbContext _db = new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly Guid _ana = Guid.NewGuid(), _bia = Guid.NewGuid(), _caio = Guid.NewGuid(), _island = Guid.NewGuid();
    private readonly DateTimeOffset _now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    public void Dispose() => _db.Dispose();

    public FriendBookTests()
    {
        foreach (var (id, name) in new[] { (_ana, "ana"), (_bia, "bia"), (_caio, "caio") })
            _db.Users.Add(new User { Id = id, Username = name, NormalizedUsername = name.ToUpperInvariant(), Email = $"{name}@t.local", NormalizedEmail = $"{name}@T.LOCAL", PasswordHash = "x", CreatedAt = _now, UpdatedAt = _now, PresenceStatus = "online", PresenceUpdatedAt = _now });
        Friends(_ana, _bia); Friends(_ana, _caio);
        _db.Islands.Add(new Island { Id = _island, OwnerUserId = _bia, Name = "Ilha da Bia", Slug = "bia", CreatedAt = _now, UpdatedAt = _now });
        _db.PlayerLocations.Add(new PlayerLocation { UserId = _bia, IslandId = _island, X = 12, Y = 0, Z = -7, UpdatedAt = _now });
        _db.SaveChanges();
    }

    private void Friends(Guid a, Guid b) { _db.Friendships.Add(new Friendship { Id = Guid.NewGuid(), UserId = a, FriendUserId = b, Status = "accepted", CreatedAt = _now, UpdatedAt = _now }); _db.Friendships.Add(new Friendship { Id = Guid.NewGuid(), UserId = b, FriendUserId = a, Status = "accepted", CreatedAt = _now, UpdatedAt = _now }); }

    private async Task<dynamic> Row(Guid viewer, Guid friend) => (await FriendBook.ListAsync(_db, viewer, _now, default)).Cast<object>().Select(o => (dynamic)o).Single(r => (Guid)r.id == friend);
    private static T Get<T>(object row, string name) => (T)row.GetType().GetProperty(name)!.GetValue(row)!;

    [Fact]
    public void GrantsHaveANameEach_AndUnknownNamesAreRefused()
    {
        Assert.Equal(7, FriendGrants.Names.Length); Assert.Equal(127, FriendGrants.All);
        Assert.Equal(FriendGrants.All & ~FriendGrants.Location, FriendGrants.Apply(FriendGrants.All, new Dictionary<string, bool> { ["location"] = false }));
        Assert.Null(FriendGrants.Apply(FriendGrants.All, new Dictionary<string, bool> { ["nonsense"] = true }));
        Assert.True(FriendGrants.ToObject(0).Values.All(on => !on)); Assert.True(FriendGrants.ToObject(FriendGrants.All).Values.All(on => on));
    }

    [Fact]
    public async Task WithNoSettingEveryoneIsAllowed_AndAFriendCanBeFavouritedAndFiled()
    {
        Assert.True(await FriendBook.AllowsAsync(_db, _bia, _ana, FriendGrants.Messages, default));
        Assert.Null(await FriendBook.UpdateAsync(_db, _ana, _bia, new FriendSettingsRequest(true, "  Família  ", null, null), _now, default));
        var row = await Row(_ana, _bia); Assert.True(Get<bool>(row, "favorite")); Assert.Equal("Família", Get<string>(row, "category"));
        Assert.Equal("not_found", await FriendBook.UpdateAsync(_db, _ana, Guid.NewGuid(), new FriendSettingsRequest(true, null, null, null), _now, default)); // not a friend
        Assert.Equal("bad_grant", await FriendBook.UpdateAsync(_db, _ana, _bia, new FriendSettingsRequest(null, null, null, new Dictionary<string, bool> { ["x"] = true }), _now, default));
        Assert.Equal(40, FriendBook.CleanCategory(new string('a', 90)).Length); Assert.Equal("ab", FriendBook.CleanCategory("a\nb".Replace("\n", "")));
    }

    [Fact]
    public async Task WhatAFriendLetsYouSeeIsDecidedByThem()
    {
        var row = await Row(_ana, _bia);
        Assert.Equal("online", Get<string>(row, "status")); Assert.Equal(_island, Get<Guid?>(row, "islandId")); Assert.Equal(12f, Get<float?>(row, "x")); Assert.True(Get<bool>(row, "canTeleport"));
        // Bia stops showing where she is, then that she is online
        await FriendBook.UpdateAsync(_db, _bia, _ana, new FriendSettingsRequest(null, null, null, new Dictionary<string, bool> { ["location"] = false, ["teleport"] = false }), _now, default);
        row = await Row(_ana, _bia); Assert.Null(Get<float?>(row, "x")); Assert.Equal(_island, Get<Guid?>(row, "islandId")); Assert.False(Get<bool>(row, "canTeleport"));
        await FriendBook.UpdateAsync(_db, _bia, _ana, new FriendSettingsRequest(null, null, null, new Dictionary<string, bool> { ["island"] = false }), _now, default);
        row = await Row(_ana, _bia); Assert.Null(Get<Guid?>(row, "islandId"));
        await FriendBook.UpdateAsync(_db, _bia, _ana, new FriendSettingsRequest(null, null, null, new Dictionary<string, bool> { ["online"] = false }), _now, default);
        row = await Row(_ana, _bia); Assert.Equal("offline", Get<string>(row, "status")); Assert.Null(Get<DateTimeOffset?>(row, "lastSeen"));
        Assert.False(await FriendBook.AllowsAsync(_db, _bia, _ana, FriendGrants.Online, default));
        Assert.True(await FriendBook.AllowsAsync(_db, _bia, _caio, FriendGrants.Online, default)); // per friend: Caio is not affected
    }

    [Fact]
    public async Task GoingToAFriendNeedsTheirPermission_AndTheyMustBeThere()
    {
        var (place, error) = await FriendBook.TeleportTargetAsync(_db, _ana, _bia, default); Assert.Null(error); Assert.Equal(_island, Get<Guid>(place!, "islandId")); Assert.Equal(-7f, Get<float?>(place!, "z"));
        await FriendBook.UpdateAsync(_db, _bia, _ana, new FriendSettingsRequest(null, null, null, new Dictionary<string, bool> { ["location"] = false }), _now, default);
        (place, error) = await FriendBook.TeleportTargetAsync(_db, _ana, _bia, default); Assert.Null(Get<float?>(place!, "x")); // the island, not the spot
        await FriendBook.UpdateAsync(_db, _bia, _ana, new FriendSettingsRequest(null, null, null, new Dictionary<string, bool> { ["teleport"] = false }), _now, default);
        (place, error) = await FriendBook.TeleportTargetAsync(_db, _ana, _bia, default); Assert.Null(place); Assert.Equal("friend_permission", error);
        (place, error) = await FriendBook.TeleportTargetAsync(_db, _ana, Guid.NewGuid(), default); Assert.Equal("not_found", error);
        (place, error) = await FriendBook.TeleportTargetAsync(_db, _ana, _caio, default); Assert.Equal("offline", error); // Caio has no place
    }

    [Fact]
    public async Task TheRelationTellsTheMenuIfTheFriendIsAFavouriteAndCanBeGoneTo()
    {
        var relation = await RelationEndpoints.RelationAsync(_db, _ana, _bia, default); Assert.Equal("friend", relation.Friendship); Assert.True(relation.CanGoTo); Assert.False(relation.Favorite);
        await FriendBook.UpdateAsync(_db, _ana, _bia, new FriendSettingsRequest(true, null, null, null), _now, default); Assert.True((await RelationEndpoints.RelationAsync(_db, _ana, _bia, default)).Favorite);
        await FriendBook.UpdateAsync(_db, _bia, _ana, new FriendSettingsRequest(null, null, null, new Dictionary<string, bool> { ["teleport"] = false }), _now, default); Assert.False((await RelationEndpoints.RelationAsync(_db, _ana, _bia, default)).CanGoTo);
        Assert.False((await RelationEndpoints.RelationAsync(_db, _ana, _caio, default)).CanGoTo); // Caio is a friend but is not anywhere
        var stranger = Guid.NewGuid(); _db.Users.Add(new User { Id = stranger, Username = "est", NormalizedUsername = "EST", Email = "e@t.l", NormalizedEmail = "E@T.L", PasswordHash = "x", CreatedAt = _now, UpdatedAt = _now }); await _db.SaveChangesAsync();
        var none = await RelationEndpoints.RelationAsync(_db, _ana, stranger, default); Assert.False(none.CanGoTo); Assert.False(none.Favorite);
    }

    [Fact]
    public async Task ARequestSentCanBeTakenBack_ButOnlyWhilePending()
    {
        _db.Friendships.Add(new Friendship { Id = Guid.NewGuid(), UserId = _bia, FriendUserId = _caio, Status = "pending", CreatedAt = _now, UpdatedAt = _now }); await _db.SaveChangesAsync();
        Assert.False(await FriendBook.CancelRequestAsync(_db, _caio, _bia, default)); // the one asked cannot cancel it
        Assert.True(await FriendBook.CancelRequestAsync(_db, _bia, _caio, default)); Assert.False(await FriendBook.CancelRequestAsync(_db, _bia, _caio, default));
        Assert.False(await FriendBook.CancelRequestAsync(_db, _ana, _bia, default)); // an accepted friendship is not a request
        Assert.True(await FriendBook.AreFriendsAsync(_db, _ana, _bia, default));
    }

    [Fact]
    public async Task AtMostTwentyLists()
    {
        for (var i = 0; i < FriendBook.MaxCategories; i++)
        {
            var other = Guid.NewGuid(); _db.Users.Add(new User { Id = other, Username = "u" + i, NormalizedUsername = "U" + i, Email = $"u{i}@t.l", NormalizedEmail = $"U{i}@T.L", PasswordHash = "x", CreatedAt = _now, UpdatedAt = _now }); Friends(_ana, other); await _db.SaveChangesAsync();
            Assert.Null(await FriendBook.UpdateAsync(_db, _ana, other, new FriendSettingsRequest(null, "Lista " + i, null, null), _now, default));
        }
        Assert.Equal("too_many_categories", await FriendBook.UpdateAsync(_db, _ana, _bia, new FriendSettingsRequest(null, "Uma a mais", null, null), _now, default));
        Assert.Null(await FriendBook.UpdateAsync(_db, _ana, _bia, new FriendSettingsRequest(null, "Lista 3", null, null), _now, default)); // an existing list is fine
    }
}
