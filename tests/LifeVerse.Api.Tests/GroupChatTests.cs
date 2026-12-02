using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Groups;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>Group chat, phase 5 of the social system: who may write, pinned messages, who is here, and blocks and silenced people.</summary>
public sealed class GroupChatTests : IDisposable
{
    private readonly LifeVerseDbContext _db = new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private DateTimeOffset _now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private readonly List<(Guid User, string Type)> _pushed = [];
    private readonly GroupNotifier _notify;
    private readonly Guid _leader, _mod, _bia, _caio; private readonly Guid _group;
    public void Dispose() => _db.Dispose();

    public GroupChatTests()
    {
        _notify = (user, type, _) => { _pushed.Add((user, type)); return Task.CompletedTask; };
        (_leader, _mod, _bia, _caio) = (User("lider"), User("moderadora"), User("bia"), User("caio"));
        var made = GroupService.CreateAsync(_db, _leader, new GroupProfileRequest("Chat Total", "d", null, "public", "open", null, null, null, null), _now, default).Result; Assert.True(made.Ok, made.Error);
        _group = System.Text.Json.JsonSerializer.SerializeToElement(made.Data).GetProperty("id").GetGuid();
        foreach (var user in new[] { _mod, _bia, _caio }) Assert.True(GroupService.JoinAsync(_db, user, _group, null, _now, null, default).Result.Ok);
        var role = _db.GroupRoles.Single(r => r.GroupId == _group && r.SystemKey == "moderator"); _db.GroupMembers.Single(m => m.GroupId == _group && m.UserId == _mod).RoleId = role.Id; _db.GroupMembers.Single(m => m.GroupId == _group && m.UserId == _mod).Role = "moderator"; _db.SaveChanges();
    }

    private Guid User(string name) { var id = Guid.NewGuid(); _db.Users.Add(new User { Id = id, Username = name, NormalizedUsername = name.ToUpperInvariant(), Email = $"{name}@t.local", NormalizedEmail = $"{name}@T.LOCAL", PasswordHash = "x", CreatedAt = _now, UpdatedAt = _now, PresenceStatus = "online", PresenceUpdatedAt = _now }); _db.SaveChanges(); return id; }
    private Task<GroupResult> Say(Guid who, string text) => GroupService.SendChatAsync(_db, who, _group, text, null, _now, _notify, default);
    private async Task<List<GroupService.ChatItem>> Chat(Guid who) => (List<GroupService.ChatItem>)(await GroupService.ChatAsync(_db, who, _group, null, 50, _now, default)).Data!;
    private static Guid IdOf(GroupResult r) => System.Text.Json.JsonSerializer.SerializeToElement(r.Data).GetProperty("id").GetGuid();

    [Fact]
    public async Task WhoMayWriteFollowsTheMode()
    {
        Assert.True((await Say(_bia, "oi")).Ok);
        Assert.Equal("forbidden", (await GroupService.SetChatModeAsync(_db, _bia, _group, "staff", null, _now, _notify, default)).Error); // an ordinary member cannot
        Assert.True((await GroupService.SetChatModeAsync(_db, _mod, _group, "staff", null, _now, _notify, default)).Ok);
        Assert.Equal("chat_staff_only", (await Say(_bia, "e agora?")).Error); Assert.True((await Say(_mod, "só nós")).Ok); Assert.True((await Say(_leader, "e o líder")).Ok);
        Assert.True((await GroupService.SetChatModeAsync(_db, _leader, _group, "locked", 30, _now, _notify, default)).Ok);
        Assert.Equal("chat_locked", (await Say(_mod, "bloqueado")).Error); Assert.Equal("chat_locked", (await Say(_leader, "até o líder")).Error);
        var info = JsonRead((await GroupService.ChatInfoAsync(_db, _bia, _group, _now, default)).Data!); Assert.Equal("locked", info.GetProperty("mode").GetString()); Assert.False(info.GetProperty("canWrite").GetBoolean()); Assert.False(info.GetProperty("canModerate").GetBoolean());
        _now = _now.AddMinutes(31); Assert.True((await Say(_bia, "voltou")).Ok); // the lock ran out
        Assert.Equal("open", JsonRead((await GroupService.ChatInfoAsync(_db, _bia, _group, _now, default)).Data!).GetProperty("mode").GetString());
        Assert.Equal("bad_mode", (await GroupService.SetChatModeAsync(_db, _mod, _group, "x", null, _now, _notify, default)).Error); Assert.Equal("bad_minutes", (await GroupService.SetChatModeAsync(_db, _mod, _group, "open", 5, _now, _notify, default)).Error);
        Assert.Contains("chat_mode", await _db.GroupAuditEntries.Where(e => e.GroupId == _group).Select(e => e.Action).ToListAsync());
        Assert.Contains(_pushed, p => p.Type == "group_chat_mode" && p.User == _bia);
    }

    private static System.Text.Json.JsonElement JsonRead(object data) => System.Text.Json.JsonSerializer.SerializeToElement(data);

    [Fact]
    public async Task OnlyModeratorsPin_AtMostThree_AndTheyShowOnTop()
    {
        var ids = new List<Guid>(); for (var i = 0; i < 4; i++) ids.Add(IdOf(await Say(_bia, "mensagem " + i)));
        Assert.Equal("forbidden", (await GroupService.PinChatMessageAsync(_db, _bia, _group, ids[0], true, _now, default)).Error);
        for (var i = 0; i < 3; i++) Assert.True((await GroupService.PinChatMessageAsync(_db, _mod, _group, ids[i], true, _now.AddSeconds(i), default)).Ok);
        Assert.Equal("too_many_pinned", (await GroupService.PinChatMessageAsync(_db, _mod, _group, ids[3], true, _now, default)).Error);
        Assert.True((await GroupService.PinChatMessageAsync(_db, _mod, _group, ids[0], true, _now, default)).Ok); // pinning again changes nothing
        var info = JsonRead((await GroupService.ChatInfoAsync(_db, _caio, _group, _now, default)).Data!); Assert.Equal(3, info.GetProperty("pinned").GetArrayLength()); Assert.Equal("mensagem 2", info.GetProperty("pinned")[0].GetProperty("Content").GetString()); // the newest pin first
        Assert.Equal(3, (await Chat(_caio)).Count(m => m.Pinned));
        Assert.True((await GroupService.PinChatMessageAsync(_db, _leader, _group, ids[2], false, _now, default)).Ok); Assert.Equal(2, (await Chat(_caio)).Count(m => m.Pinned));
        Assert.Equal("not_found", (await GroupService.PinChatMessageAsync(_db, _mod, _group, Guid.NewGuid(), true, _now, default)).Error);
        Assert.Contains("message_pinned", await _db.GroupAuditEntries.Where(e => e.GroupId == _group).Select(e => e.Action).ToListAsync());
    }

    [Fact]
    public async Task BlockedAndSilencedPeopleAreNeitherSeenNorHeard()
    {
        _db.UserBlocks.Add(new UserBlock { Id = Guid.NewGuid(), UserId = _bia, BlockedUserId = _caio, CreatedAt = _now }); await _db.SaveChangesAsync();
        await Say(_caio, "oi, pessoal"); await Say(_mod, "bom dia");
        var biaSees = await Chat(_bia); Assert.Equal(["bom dia"], biaSees.Select(m => m.Content)); // Caio's line is hidden from the one who blocked him
        Assert.Equal(2, (await Chat(_leader)).Count);
        Assert.Equal(["oi, pessoal", "bom dia"], (await Chat(_caio)).Select(m => m.Content)); // Caio still sees his own line and the others
        _pushed.Clear(); await Say(_caio, "mais uma"); Assert.DoesNotContain(_pushed, p => p.User == _bia); Assert.Contains(_pushed, p => p.User == _leader);
        _db.UserMutes.Add(new UserMute { Id = Guid.NewGuid(), UserId = _mod, MutedUserId = _caio, CreatedAt = _now }); await _db.SaveChangesAsync();
        _pushed.Clear(); await Say(_caio, "e outra"); Assert.DoesNotContain(_pushed, p => p.User == _mod); Assert.DoesNotContain((await Chat(_mod)).Select(m => m.Content), c => c == "e outra");
    }

    [Fact]
    public async Task WhoIsHereRespectsPresenceAndPrivacy()
    {
        _db.Users.Single(u => u.Id == _caio).PresenceStatus = "offline"; _db.Users.Single(u => u.Id == _bia).PresenceStatus = "busy"; await _db.SaveChangesAsync();
        var online = (List<GroupService.OnlineMember>)(await GroupService.OnlineAsync(_db, _leader, _group, _now, default)).Data!; Assert.Equal(["bia", "lider", "moderadora"], online.Select(o => o.Username).Order()); Assert.Equal("busy", online.Single(o => o.Username == "bia").Status);
        _db.Users.Single(u => u.Id == _bia).PrivacyJson = "{\"online\":\"nobody\"}"; await _db.SaveChangesAsync();
        Assert.DoesNotContain("bia", ((List<GroupService.OnlineMember>)(await GroupService.OnlineAsync(_db, _leader, _group, _now, default)).Data!).Select(o => o.Username)); // she hides it
        Assert.Contains("bia", ((List<GroupService.OnlineMember>)(await GroupService.OnlineAsync(_db, _bia, _group, _now, default)).Data!).Select(o => o.Username)); // but sees herself
        Assert.False((await GroupService.OnlineAsync(_db, User("estranho"), _group, _now, default)).Ok); // only members
    }
}
