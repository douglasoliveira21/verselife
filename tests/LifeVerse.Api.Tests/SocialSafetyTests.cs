using System.Text.Json;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Social;
using LifeVerse.Api.Modules.Users;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>Phase 8 of the social system: the notification center with friends and messages, reports that are checked, and the blocks that reach marriage proposals.</summary>
public sealed class SocialSafetyTests : IDisposable
{
    private readonly LifeVerseDbContext _db = new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private DateTimeOffset _now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private readonly Guid _ana, _bia, _caio;
    public void Dispose() => _db.Dispose();

    public SocialSafetyTests() { (_ana, _bia, _caio) = (User("ana"), User("bia"), User("caio")); }

    private Guid User(string name) { var id = Guid.NewGuid(); _db.Users.Add(new User { Id = id, Username = name, NormalizedUsername = name.ToUpperInvariant(), Email = $"{name}@t.local", NormalizedEmail = $"{name}@T.LOCAL", PasswordHash = "x", CreatedAt = _now, UpdatedAt = _now }); _db.SaveChanges(); return id; }
    private SocialMessage Say(Guid from, Guid? to, string text, string channel = "private", Guid? group = null) { var m = new SocialMessage { Id = Guid.NewGuid(), Channel = channel, SenderUserId = from, RecipientUserId = to, GroupId = group, Content = text, CreatedAt = _now }; _db.SocialMessages.Add(m); _db.SaveChanges(); return m; }
    private async Task<(SocialReport? Report, string? Error, bool Duplicate)> Report(Guid who, Guid? user, Guid? message, string reason = "conteúdo ofensivo", string? category = null) => await SocialReports.FileAsync(_db, who, new ReportRequest(user, message, null, reason, category), _now, default);
    private static JsonElement Json(object data) => JsonSerializer.SerializeToElement(data, new JsonSerializerOptions(JsonSerializerDefaults.Web));
    private async Task<JsonElement> Center(Guid me, string? category = null, bool unread = false) { var r = await NotificationCenter.ListAsync(_db, me, category, unread, null, 0, 50, _now, default); Assert.True(r.Ok, r.Error); return Json(r.Data!); }

    // ---- reports ----

    [Fact]
    public async Task AReportIsCheckedBeforeItIsKept()
    {
        Assert.Equal("bad_reason", (await Report(_ana, _bia, null, "x")).Error); Assert.Equal("bad_category", (await Report(_ana, _bia, null, "assédio", "xyz")).Error);
        Assert.Equal("nothing_reported", (await Report(_ana, null, null)).Error); Assert.Equal("self", (await Report(_ana, _ana, null)).Error); Assert.Equal("not_found", (await Report(_ana, Guid.NewGuid(), null)).Error);
        var (report, error, duplicate) = await Report(_ana, _bia, null, "assédio constante", "harassment"); Assert.Null(error); Assert.False(duplicate); Assert.Equal("harassment", report!.Category); Assert.Equal("open", report.Status);
        var again = await Report(_ana, _bia, null, "outra vez"); Assert.True(again.Duplicate); Assert.Equal(report.Id, again.Report!.Id); // the same person within a day is not a new report
        Assert.Equal(1, await _db.SocialReports.CountAsync());
    }

    [Fact]
    public async Task OnlyWhatOneCanSeeCanBeReported_AndItsWordsAreKept()
    {
        var secret = Say(_bia, _caio, "isto é entre nós"); Assert.Equal("not_found", (await Report(_ana, null, secret.Id)).Error); // a private message of two others
        var toAna = Say(_bia, _ana, "mensagem para a Ana"); var (report, error, _) = await Report(_ana, null, toAna.Id, "ameaça", "threat"); Assert.Null(error); Assert.Equal(_bia, report!.ReportedUserId); Assert.Equal("mensagem para a Ana", report.MessageSnapshot);
        _db.SocialMessages.Single(m => m.Id == toAna.Id).Content = "editada depois"; await _db.SaveChangesAsync(); Assert.Equal("mensagem para a Ana", (await _db.SocialReports.AsNoTracking().SingleAsync()).MessageSnapshot); // the review keeps what was reported
        Assert.Equal("self", (await Report(_bia, null, toAna.Id)).Error); Assert.Equal("bad_target", (await Report(_ana, _caio, toAna.Id)).Error); // not about oneself, and the person must be the author
        var group = Guid.NewGuid(); var inGroup = Say(_bia, null, "no grupo", "group", group); Assert.Equal("not_found", (await Report(_ana, null, inGroup.Id)).Error); // not a member
        _db.GroupMembers.Add(new GroupMember { Id = Guid.NewGuid(), GroupId = group, UserId = _ana, Role = "member", JoinedAt = _now }); await _db.SaveChangesAsync(); Assert.Null((await Report(_ana, null, inGroup.Id)).Error);
    }

    [Fact]
    public async Task NoMoreThanTwentyReportsADay()
    {
        for (var i = 0; i < SocialReports.MaxPerDay; i++) { var other = User("alvo" + i); Assert.Null((await Report(_ana, other, null)).Error); }
        Assert.Equal("too_many_reports", (await Report(_ana, _bia, null)).Error);
        _now = _now.AddDays(1).AddMinutes(1); Assert.Null((await Report(_ana, _bia, null)).Error);
    }

    // ---- notifications ----

    [Fact]
    public async Task AFriendRequestShowsAmongTheInvitations_UnlessTheyAreBlocked()
    {
        _db.Friendships.Add(new Friendship { Id = Guid.NewGuid(), UserId = _bia, FriendUserId = _ana, Status = "pending", CreatedAt = _now, UpdatedAt = _now }); _db.Friendships.Add(new Friendship { Id = Guid.NewGuid(), UserId = _caio, FriendUserId = _ana, Status = "pending", CreatedAt = _now.AddMinutes(1), UpdatedAt = _now }); await _db.SaveChangesAsync();
        var center = await Center(_ana, "convites"); Assert.Equal(2, center.GetProperty("items").GetArrayLength()); var first = center.GetProperty("items")[0]; Assert.Equal("friend", first.GetProperty("source").GetString()); Assert.Equal(_caio, first.GetProperty("id").GetGuid()); Assert.Equal("accept", first.GetProperty("actions")[0].GetString());
        Assert.Equal(2, center.GetProperty("unreadByCategory").GetProperty("convites").GetInt32());
        _db.UserBlocks.Add(new UserBlock { Id = Guid.NewGuid(), UserId = _ana, BlockedUserId = _caio, CreatedAt = _now }); await _db.SaveChangesAsync();
        Assert.Equal(1, (await Center(_ana, "convites")).GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task WhatTheFriendDidIsKeptForWhoWasOffline_ReadAndDeleted()
    {
        await SocialNotices.AddAsync(_db, _ana, "friend_accepted", "Pedido de amizade aceito", "bia aceitou seu pedido.", _bia, _now, default); await SocialNotices.AddAsync(_db, _ana, "friend_declined", "Pedido de amizade recusado", "caio recusou seu pedido.", _caio, _now.AddMinutes(1), default); await _db.SaveChangesAsync();
        var center = await Center(_ana, "amigos"); Assert.Equal(2, center.GetProperty("items").GetArrayLength()); Assert.Equal(2, center.GetProperty("unreadByCategory").GetProperty("amigos").GetInt32()); Assert.Equal("friend_declined", center.GetProperty("items")[0].GetProperty("kind").GetString());
        var id = center.GetProperty("items")[0].GetProperty("id").GetGuid();
        var read = await NotificationCenter.MarkReadAsync(_db, _ana, new CenterReadRequest([new CenterRef("notice", id)]), _now, default); Assert.Equal(1, Json(read.Data!).GetProperty("marked").GetInt32());
        Assert.Equal(1, (await Center(_ana, "amigos", true)).GetProperty("items").GetArrayLength());
        Assert.Equal("nothing_to_delete", (await NotificationCenter.DeleteAsync(_db, _ana, new CenterDeleteRequest(null), default)).Error);
        Assert.Equal(1, Json((await NotificationCenter.DeleteAsync(_db, _ana, new CenterDeleteRequest([new CenterRef("notice", id)]), default)).Data!).GetProperty("deleted").GetInt32());
        Assert.Equal(1, await _db.SocialNotices.CountAsync()); Assert.Equal(0, Json((await NotificationCenter.DeleteAsync(_db, _bia, new CenterDeleteRequest(null, true), default)).Data!).GetProperty("deleted").GetInt32()); // someone else's are not touched
        Assert.Equal(1, Json((await NotificationCenter.DeleteAsync(_db, _ana, new CenterDeleteRequest(null, true, "amigos"), default)).Data!).GetProperty("deleted").GetInt32());
    }

    [Fact]
    public async Task OnlyTheNewestTwoHundredNoticesAreKept()
    {
        for (var i = 0; i < SocialNotices.KeepPerPerson + 5; i++) { await SocialNotices.AddAsync(_db, _ana, "friend_accepted", "t" + i, "b", _bia, _now.AddSeconds(i), default); await _db.SaveChangesAsync(); }
        Assert.Equal(SocialNotices.KeepPerPerson, await _db.SocialNotices.CountAsync(n => n.UserId == _ana)); Assert.Contains(await _db.SocialNotices.Select(n => n.Title).ToListAsync(), t => t == "t204"); Assert.DoesNotContain(await _db.SocialNotices.Select(n => n.Title).ToListAsync(), t => t == "t0");
    }

    [Fact]
    public async Task UnreadMessagesShowAsOneLinePerConversation_AndReadingClearsThem()
    {
        Say(_bia, _ana, "oi"); Say(_bia, _ana, "tudo bem?"); Say(_caio, _ana, "bom dia");
        var center = await Center(_ana, "mensagens"); Assert.Equal(2, center.GetProperty("items").GetArrayLength()); Assert.Equal(2, center.GetProperty("unreadByCategory").GetProperty("mensagens").GetInt32()); Assert.Equal(2, center.GetProperty("unread").GetInt32());
        var bia = center.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("id").GetGuid() == _bia); Assert.Equal("2 mensagens de bia", bia.GetProperty("title").GetString());
        _db.ConversationSettings.Add(new ConversationSetting { Id = Guid.NewGuid(), OwnerUserId = _ana, OtherUserId = _caio, Muted = true, UpdatedAt = _now }); await _db.SaveChangesAsync(); Assert.Equal(1, (await Center(_ana, "mensagens")).GetProperty("items").GetArrayLength()); // silenced conversations do not nag
        var done = await NotificationCenter.MarkReadAsync(_db, _ana, new CenterReadRequest([new CenterRef("conversation", _bia)]), _now, default); Assert.Equal(2, Json(done.Data!).GetProperty("marked").GetInt32());
        Assert.Empty((await Center(_ana, "mensagens")).GetProperty("items").EnumerateArray());
    }

    // ---- marriage ----

    [Fact]
    public async Task AMarriageProposalRespectsABlock()
    {
        _db.UserBlocks.Add(new UserBlock { Id = Guid.NewGuid(), UserId = _bia, BlockedUserId = _ana, CreatedAt = _now }); await _db.SaveChangesAsync();
        var (marriage, failure) = await ProfileService.ProposeAsync(_db, _ana, _bia, "casa comigo?", _now, default); Assert.Null(marriage); Assert.Equal("blocked", failure!.Code);
        (marriage, failure) = await ProfileService.ProposeAsync(_db, _ana, _caio, "casa comigo?", _now, default); Assert.Null(failure); Assert.NotNull(marriage);
    }
}
