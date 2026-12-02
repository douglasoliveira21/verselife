using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Social;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>Private conversations: the list, the messages with replies and marks, reading, delete for me, editing, and pinning, archiving and silencing.</summary>
public sealed class ConversationsTests : IDisposable
{
    private readonly LifeVerseDbContext _db = new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly Guid _ana, _bia, _caio;
    private DateTimeOffset _now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    public void Dispose() => _db.Dispose();

    public ConversationsTests() { (_ana, _bia, _caio) = (User("ana"), User("bia"), User("caio")); }

    private Guid User(string name) { var id = Guid.NewGuid(); _db.Users.Add(new User { Id = id, Username = name, NormalizedUsername = name.ToUpperInvariant(), Email = $"{name}@t.local", NormalizedEmail = $"{name}@T.LOCAL", PasswordHash = "x", CreatedAt = _now, UpdatedAt = _now }); _db.SaveChanges(); return id; }

    private SocialMessage Say(Guid from, Guid to, string text, int minutes = 0, Guid? reply = null)
    {
        var m = new SocialMessage { Id = Guid.NewGuid(), Channel = "private", SenderUserId = from, RecipientUserId = to, Content = text, ReplyToMessageId = reply, CreatedAt = _now.AddMinutes(minutes) }; _db.SocialMessages.Add(m); _db.SaveChanges(); return m;
    }

    private static T Get<T>(object row, string name) => (T)row.GetType().GetProperty(name)!.GetValue(row)!;
    private async Task<List<object>> Items(Guid me, Guid other, string? q = null, int page = 1, int size = 50) { var page1 = await Conversations.MessagesAsync(_db, me, other, q, page, size, _now.AddMinutes(30), default); return Get<IEnumerable<object>>(page1, "items").ToList(); }

    [Fact]
    public async Task TheListHasTheLastMessageAndWhatIsUnread_PinnedFirst()
    {
        Say(_bia, _ana, "oi!", 1); Say(_ana, _bia, "tudo bem?", 2); Say(_bia, _ana, "tudo, e você?", 3); Say(_caio, _ana, "bom dia", 0);
        var list = await Conversations.ListAsync(_db, _ana, false, default);
        Assert.Equal(2, list.Count); Assert.Equal("bia", Get<string>(list[0], "username")); Assert.Equal(2, Get<int>(list[0], "unread")); Assert.Equal("tudo, e você?", Get<string>(list[0], "preview")); Assert.False(Get<bool>(list[0], "lastFromMe"));
        Assert.Equal(1, Get<int>(list[1], "unread"));
        Assert.Null(await Conversations.SettingsAsync(_db, _ana, _caio, new ConversationSettingsRequest(true, null, null), _now, default));
        list = await Conversations.ListAsync(_db, _ana, false, default); Assert.Equal("caio", Get<string>(list[0], "username")); Assert.True(Get<bool>(list[0], "pinned")); // the older one is at the top because it is pinned
    }

    [Fact]
    public async Task MessagesCarryRepliesAndMarks_AndOpeningThemMarksDelivery()
    {
        var first = Say(_bia, _ana, "vamos ao lago?", 1); var answer = Say(_ana, _bia, "vamos!", 2, first.Id);
        var seen = await Items(_ana, _bia); Assert.Equal(2, seen.Count);
        var reply = Get<object>(seen[1], "replyTo"); Assert.Equal("vamos ao lago?", Get<string>(reply, "preview")); Assert.False(Get<bool>(reply, "fromMe"));
        Assert.NotNull((await _db.SocialMessages.AsNoTracking().SingleAsync(m => m.Id == first.Id)).DeliveredAt); // Ana opened it: delivered
        Assert.Null((await _db.SocialMessages.AsNoTracking().SingleAsync(m => m.Id == answer.Id)).DeliveredAt); // Bia has not
        Assert.Equal(1, await Conversations.MarkReadAsync(_db, _ana, _bia, _now.AddMinutes(5), default)); Assert.Equal(0, await Conversations.MarkReadAsync(_db, _ana, _bia, _now.AddMinutes(5), default));
        Assert.NotNull((await _db.SocialMessages.AsNoTracking().SingleAsync(m => m.Id == first.Id)).ReadAt); Assert.Null((await _db.SocialMessages.AsNoTracking().SingleAsync(m => m.Id == answer.Id)).ReadAt);
        Assert.True(await Conversations.CanReplyToAsync(_db, _ana, _bia, first.Id, default)); Assert.False(await Conversations.CanReplyToAsync(_db, _ana, _caio, first.Id, default)); // not part of that conversation
    }

    [Fact]
    public async Task DeleteForMeKeepsTheMessageForTheOtherPerson()
    {
        var m = Say(_ana, _bia, "segredo do bolo", 1); Say(_bia, _ana, "ok", 2);
        Assert.True(await Conversations.HideAsync(_db, _ana, m.Id, _now, default)); Assert.True(await Conversations.HideAsync(_db, _ana, m.Id, _now, default)); // twice is fine
        Assert.Single(await Items(_ana, _bia)); Assert.Equal(2, (await Items(_bia, _ana)).Count);
        Assert.False(await Conversations.HideAsync(_db, _caio, m.Id, _now, default)); // not theirs
        Assert.Equal("ok", Get<string>((await Conversations.ListAsync(_db, _ana, false, default))[0], "preview"));
    }

    [Fact]
    public async Task OnlyTheSenderEdits_AndOnlyForAQuarterOfAnHour()
    {
        var m = Say(_ana, _bia, "chego as 8", 0);
        Assert.Equal("not_found", (await Conversations.EditAsync(_db, _bia, m.Id, "x", _now, default)).Error);
        Assert.Equal("empty", (await Conversations.EditAsync(_db, _ana, m.Id, "   ", _now, default)).Error);
        var (edited, error) = await Conversations.EditAsync(_db, _ana, m.Id, "  chego às 9 ", _now.AddMinutes(10), default); Assert.Null(error); Assert.Equal("chego às 9", edited!.Content); Assert.NotNull(edited.EditedAt);
        Assert.Equal("edit_window_closed", (await Conversations.EditAsync(_db, _ana, m.Id, "tarde demais", _now.AddMinutes(16), default)).Error);
        var shown = await Items(_bia, _ana); Assert.NotNull(Get<DateTimeOffset?>(shown[0], "editedAt")); Assert.False(Get<bool>(shown[0], "canEdit"));
    }

    [Fact]
    public async Task ConversationsCanBeArchivedPinnedAndSilenced_WithALimit()
    {
        Say(_bia, _ana, "oi", 1);
        Assert.Null(await Conversations.SettingsAsync(_db, _ana, _bia, new ConversationSettingsRequest(true, null, true), _now, default));
        Assert.True(await Conversations.SilencedAsync(_db, _ana, _bia, default)); Assert.False(await Conversations.SilencedAsync(_db, _bia, _ana, default));
        Assert.Null(await Conversations.SettingsAsync(_db, _ana, _bia, new ConversationSettingsRequest(null, true, null), _now, default));
        Assert.Empty(await Conversations.ListAsync(_db, _ana, false, default)); Assert.Single(await Conversations.ListAsync(_db, _ana, true, default));
        Assert.False(Get<bool>((await Conversations.ListAsync(_db, _ana, true, default))[0], "pinned")); // archiving unpins
        await Conversations.UnarchiveAsync(_db, _ana, _bia, _now, default); Assert.Single(await Conversations.ListAsync(_db, _ana, true, default)); // silenced: it stays archived
        await Conversations.SettingsAsync(_db, _ana, _bia, new ConversationSettingsRequest(null, null, false), _now, default); await Conversations.UnarchiveAsync(_db, _ana, _bia, _now, default);
        Assert.Single(await Conversations.ListAsync(_db, _ana, false, default)); // a new message brought it back
        Assert.Equal("not_found", await Conversations.SettingsAsync(_db, _ana, Guid.NewGuid(), new ConversationSettingsRequest(true, null, null), _now, default));
        for (var i = 0; i < Conversations.MaxPinned; i++) Assert.Null(await Conversations.SettingsAsync(_db, _ana, User("p" + i), new ConversationSettingsRequest(true, null, null), _now, default));
        Assert.Equal("too_many_pinned", await Conversations.SettingsAsync(_db, _ana, _bia, new ConversationSettingsRequest(true, null, null), _now, default));
    }

    [Fact]
    public async Task MessagesCanBeSearchedAndPaged()
    {
        for (var i = 0; i < 7; i++) Say(i % 2 == 0 ? _ana : _bia, i % 2 == 0 ? _bia : _ana, i == 3 ? "Dia de TEMPESTADE" : "msg " + i, i);
        var found = await Items(_ana, _bia, "tempestade"); Assert.Single(found); Assert.Equal("Dia de TEMPESTADE", Get<string>(found[0], "content"));
        var newest = await Items(_ana, _bia, null, 1, 3); var older = await Items(_ana, _bia, null, 2, 3); Assert.Equal(3, newest.Count); Assert.Equal("msg 6", Get<string>(newest[2], "content")); Assert.Equal("msg 3".Length > 0 ? 3 : 0, older.Count);
        Assert.Empty(newest.Select(x => Get<Guid>(x, "id")).Intersect(older.Select(x => Get<Guid>(x, "id"))));
        Assert.Equal(7, Get<int>(await Conversations.MessagesAsync(_db, _ana, _bia, null, 1, 3, _now, default), "total")); Assert.True(Get<bool>(await Conversations.MessagesAsync(_db, _ana, _bia, null, 1, 3, _now, default), "hasMore"));
    }
}
