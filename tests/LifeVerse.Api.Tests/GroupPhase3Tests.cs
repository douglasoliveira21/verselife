using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Groups;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>Groups, phase 3 of the social system: the rules of a group, who founded it, favourite groups and finding members.</summary>
public sealed class GroupPhase3Tests : IDisposable
{
    private readonly LifeVerseDbContext _db = new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly DateTimeOffset _now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private readonly Guid _ana, _bia, _caio;
    public void Dispose() => _db.Dispose();

    public GroupPhase3Tests() { (_ana, _bia, _caio) = (User("ana"), User("bia"), User("caio")); }

    private Guid User(string name) { var id = Guid.NewGuid(); _db.Users.Add(new User { Id = id, Username = name, NormalizedUsername = name.ToUpperInvariant(), Email = $"{name}@t.local", NormalizedEmail = $"{name}@T.LOCAL", PasswordHash = "x", CreatedAt = _now, UpdatedAt = _now }); _db.SaveChanges(); return id; }

    private async Task<Guid> Made(string name, string? rules = null, Guid? by = null)
    {
        var result = await GroupService.CreateAsync(_db, by ?? _ana, new GroupProfileRequest(name, "Descrição", null, "public", "open", null, null, null, null, Rules: rules), _now, default);
        Assert.True(result.Ok, result.Error); return System.Text.Json.JsonSerializer.SerializeToElement(result.Data).GetProperty("id").GetGuid();
    }

    private async Task<GroupService.GroupView> View(Guid group, Guid who) => (GroupService.GroupView)(await GroupService.ViewAsync(_db, who, group, _now, default)).Data!;

    [Fact]
    public async Task ARuleTextAndTheFounderAreKept_AndShownToEveryoneWhoSeesTheGroup()
    {
        var group = await Made("Os Exploradores", "1. Respeito.\n2. Nada de spam.");
        var view = await View(group, _ana); Assert.Equal("1. Respeito.\n2. Nada de spam.", view.Rules); Assert.Equal("ana", view.FounderName); Assert.Equal("ana", view.LeaderName);
        Assert.Equal(_ana, (await _db.SocialGroups.SingleAsync(g => g.Id == group)).FounderUserId);
        Assert.Equal("1. Respeito.\n2. Nada de spam.", (await View(group, _bia)).Rules); // a visitor reads them too
    }

    [Fact]
    public async Task TheFounderStaysWhenTheLeadershipMoves()
    {
        var group = await Made("Os Pioneiros"); Assert.True((await GroupService.JoinAsync(_db, _bia, group, null, _now, null, default)).Ok);
        _db.SocialGroups.Single(g => g.Id == group).OwnerUserId = _bia; await _db.SaveChangesAsync(); // as a transfer leaves it
        var view = await View(group, _bia); Assert.Equal("bia", view.LeaderName); Assert.Equal("ana", view.FounderName);
        var old = await _db.SocialGroups.SingleAsync(g => g.Id == group); old.FounderUserId = null; await _db.SaveChangesAsync(); // a group from before this was kept
        Assert.Equal("bia", (await View(group, _bia)).FounderName);
    }

    [Fact]
    public async Task RulesAreEditedWithTheProfilePermission_AndLimitedInSize()
    {
        var group = await Made("Os Construtores"); Assert.True((await GroupService.JoinAsync(_db, _bia, group, null, _now, null, default)).Ok);
        Assert.Equal("forbidden", (await GroupService.UpdateProfileAsync(_db, _bia, group, new GroupProfileRequest(null, null, null, null, null, null, null, null, null, Rules: "regra minha"), _now, default)).Error);
        Assert.True((await GroupService.UpdateProfileAsync(_db, _ana, group, new GroupProfileRequest(null, null, null, null, null, null, null, null, null, Rules: "  Seja gentil.\r\nSem spam.  "), _now, default)).Ok);
        Assert.Equal("Seja gentil.\nSem spam.", (await View(group, _ana)).Rules);
        Assert.Equal("bad_rules", (await GroupService.UpdateProfileAsync(_db, _ana, group, new GroupProfileRequest(null, null, null, null, null, null, null, null, null, Rules: new string('x', GroupService.MaxRules + 1)), _now, default)).Error);
        Assert.Contains("profile_updated", await _db.GroupAuditEntries.Where(e => e.GroupId == group).Select(e => e.Action).ToListAsync());
        Assert.Null(GroupService.CleanRules(new string('x', 2001))); Assert.Equal("", GroupService.CleanRules("   "));
    }

    [Fact]
    public async Task FavouriteGroupsComeFirst_AndOnlyMembersCanMarkOne()
    {
        var a = await Made("Alfa"); var z = await Made("Zeta"); var m = await Made("Meio");
        Assert.Equal(["Alfa", "Meio", "Zeta"], (await GroupService.MineAsync(_db, _ana, _now, default)).Select(c => c.Name));
        Assert.True((await GroupService.SetFavoriteAsync(_db, _ana, z, true, _now, default)).Ok);
        var mine = await GroupService.MineAsync(_db, _ana, _now, default); Assert.Equal(["Zeta", "Alfa", "Meio"], mine.Select(c => c.Name)); Assert.True(mine[0].IsFavorite); Assert.False(mine[1].IsFavorite);
        Assert.True((await GroupService.SetFavoriteAsync(_db, _ana, z, false, _now, default)).Ok); Assert.Equal("Alfa", (await GroupService.MineAsync(_db, _ana, _now, default))[0].Name);
        Assert.False((await GroupService.SetFavoriteAsync(_db, _bia, a, true, _now, default)).Ok); // not a member
        Assert.False((await GroupService.MineAsync(_db, _bia, _now, default)).Any());
    }

    [Fact]
    public async Task MembersCanBeSearchedFilteredAndPaged()
    {
        var group = await Made("Cheio"); var names = new List<string>();
        for (var i = 0; i < 7; i++) { var u = User("membro" + i); names.Add("membro" + i); Assert.True((await GroupService.JoinAsync(_db, u, group, null, _now, null, default)).Ok); }
        var all = (List<GroupService.MemberItem>)(await GroupService.MembersAsync(_db, _ana, group, _now, default)).Data!; Assert.Equal(8, all.Count); Assert.Equal("ana", all[0].Username); // leader first
        var found = (List<GroupService.MemberItem>)(await GroupService.MembersAsync(_db, _ana, group, _now, default, query: "MEMBRO3")).Data!; Assert.Equal(["membro3"], found.Select(m => m.Username));
        var firstPage = (List<GroupService.MemberItem>)(await GroupService.MembersAsync(_db, _ana, group, _now, default, page: 0, pageSize: 3)).Data!; var secondPage = (List<GroupService.MemberItem>)(await GroupService.MembersAsync(_db, _ana, group, _now, default, page: 1, pageSize: 3)).Data!;
        Assert.Equal(3, firstPage.Count); Assert.Equal(3, secondPage.Count); Assert.Empty(firstPage.Select(m => m.UserId).Intersect(secondPage.Select(m => m.UserId)));
        var leaderRole = all[0].RoleId; Assert.Single((List<GroupService.MemberItem>)(await GroupService.MembersAsync(_db, _ana, group, _now, default, roleId: leaderRole)).Data!);
        Assert.False((await GroupService.MembersAsync(_db, _bia, group, _now, default)).Ok); // only members see the list
    }
}
