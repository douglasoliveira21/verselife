using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.Json;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Social;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>The relation of two people as the menu of the right button reads it, and silencing and following: kept on the server, so they hold on every device and after reconnecting.</summary>
public sealed class RelationTests : IDisposable
{
    private readonly LifeVerseDbContext _db = new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly Guid _ana = Guid.NewGuid(), _beto = Guid.NewGuid(), _gone = Guid.NewGuid();
    private readonly DateTimeOffset _now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    public RelationTests()
    {
        foreach (var (id, name, status) in new[] { (_ana, "ana", "active"), (_beto, "beto", "active"), (_gone, "sumido", "suspended") })
            _db.Users.Add(new User { Id = id, Username = name, NormalizedUsername = name.ToUpperInvariant(), Email = name + "@t.l", NormalizedEmail = name.ToUpperInvariant() + "@T.L", PasswordHash = "x", Status = status, CreatedAt = _now, UpdatedAt = _now });
        _db.SaveChanges();
    }
    public void Dispose() => _db.Dispose();

    private static HttpContext As(Guid user) => new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, user.ToString())], "test")) };
    private async Task<(int Status, RelationEndpoints.RelationView? View)> Mute(Guid me, Guid other, bool on) => Read(await RelationEndpoints.MuteAsync(As(me), _db, other, on, _now, default));
    private async Task<(int Status, RelationEndpoints.RelationView? View)> Follow(Guid me, Guid other, bool on) => Read(await RelationEndpoints.FollowAsync(As(me), _db, other, on, _now, default));
    private (int, RelationEndpoints.RelationView?) Read(IResult result) { _db.ChangeTracker.Clear(); return ((result as IStatusCodeHttpResult)?.StatusCode ?? 200, (result as IValueHttpResult)?.Value as RelationEndpoints.RelationView); }
    private Task<RelationEndpoints.RelationView> Relation(Guid me, Guid other) => RelationEndpoints.RelationAsync(_db, me, other, default);
    private async Task Block(Guid who, Guid whom) { _db.UserBlocks.Add(new UserBlock { Id = Guid.NewGuid(), UserId = who, BlockedUserId = whom, CreatedAt = _now }); await _db.SaveChangesAsync(); }

    [Fact]
    public async Task TheRelationSaysFriendshipAndWhoBlockedWhom()
    {
        Assert.Equal("none", (await Relation(_ana, _beto)).Friendship);
        _db.Friendships.Add(new Friendship { Id = Guid.NewGuid(), UserId = _ana, FriendUserId = _beto, Status = "pending", CreatedAt = _now }); await _db.SaveChangesAsync();
        Assert.Equal("pending_out", (await Relation(_ana, _beto)).Friendship); Assert.Equal("pending_in", (await Relation(_beto, _ana)).Friendship);
        var link = await _db.Friendships.SingleAsync(); link.Status = "accepted"; await _db.SaveChangesAsync();
        Assert.Equal("friend", (await Relation(_beto, _ana)).Friendship);

        await Block(_ana, _beto);
        var mine = await Relation(_ana, _beto); var theirs = await Relation(_beto, _ana);
        Assert.True(mine.BlockedByMe); Assert.False(mine.BlockedMe); Assert.True(theirs.BlockedMe); Assert.False(theirs.BlockedByMe); // the menu offers "Desbloquear" only to whoever blocked
        Assert.Equal("none", mine.Friendship);
    }

    [Fact]
    public async Task SilencingIsKeptAndUndoneAndOnlyTheOneWhoSilencedSeesIt()
    {
        var (status, view) = await Mute(_ana, _beto, true);
        Assert.Equal(200, status); Assert.True(view!.Muted);
        Assert.True((await Relation(_ana, _beto)).Muted); Assert.False((await Relation(_beto, _ana)).Muted);
        Assert.Equal(200, (await Mute(_ana, _beto, true)).Status); Assert.Equal(1, await _db.UserMutes.CountAsync()); // twice is once
        Assert.False((await Mute(_ana, _beto, false)).View!.Muted); Assert.Equal(0, await _db.UserMutes.CountAsync());
    }

    [Fact]
    public async Task NobodySilencesOrFollowsThemselfOrSomebodyWhoIsGone()
    {
        Assert.Equal(400, (await Mute(_ana, _ana, true)).Status); Assert.Equal(400, (await Follow(_ana, _ana, true)).Status);
        Assert.Equal(404, (await Mute(_ana, _gone, true)).Status); Assert.Equal(404, (await Follow(_ana, _gone, true)).Status);
    }

    [Fact]
    public async Task FollowingIsKeptAndSeenFromBothSides()
    {
        var (status, view) = await Follow(_ana, _beto, true);
        Assert.Equal(200, status); Assert.True(view!.Following);
        Assert.True((await Relation(_beto, _ana)).FollowsMe);
        Assert.Equal([_beto], await RelationEndpoints.FollowingAsync(_db, _ana, default)); // what the client reads again after reconnecting
        Assert.False((await Follow(_ana, _beto, false)).View!.Following); Assert.Empty(await RelationEndpoints.FollowingAsync(_db, _ana, default));
    }

    [Fact]
    public async Task ABlockOnEitherSideStopsFollowing()
    {
        await Follow(_ana, _beto, true);
        await Block(_beto, _ana);
        Assert.Empty(await RelationEndpoints.FollowingAsync(_db, _ana, default)); Assert.False((await Relation(_ana, _beto)).Following);
        Assert.Equal(403, (await Follow(_ana, _beto, true)).Status);
        var reverse = await Follow(_beto, _ana, true); Assert.Equal(403, reverse.Status);
    }

    [Fact]
    public async Task TwoPeopleSilencingAndFollowingEachOtherAtTheSameTimeEachKeepTheirOwn()
    {
        await Task.WhenAll(Mute(_ana, _beto, true), Mute(_beto, _ana, true));
        await Task.WhenAll(Follow(_ana, _beto, true), Follow(_beto, _ana, true));
        Assert.Equal(2, await _db.UserMutes.CountAsync()); Assert.Equal(2, await _db.UserFollows.CountAsync());
        var a = await Relation(_ana, _beto); Assert.True(a.Muted && a.Following && a.FollowsMe);
    }
}
