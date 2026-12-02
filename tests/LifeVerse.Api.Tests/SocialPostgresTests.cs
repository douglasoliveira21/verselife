using System.Text.Json;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Groups;
using LifeVerse.Api.Modules.Social;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>
/// The social system on a real PostgreSQL (phases 2 to 9): every migration applies to an empty database and every query of the friend book, the private conversations, the notification center,
/// the reports and the group chat translates and gives the right answer (the in-memory provider hides translation errors). Runs only when LIFEVERSE_TEST_PG is set.
/// </summary>
public sealed class SocialPostgresTests
{
    private static string Admin => Environment.GetEnvironmentVariable("LIFEVERSE_TEST_PG")!;

    private sealed class Scratch : IAsyncDisposable
    {
        public string Name = "lifeverse_s_" + Guid.NewGuid().ToString("N")[..12]; public DbContextOptions<LifeVerseDbContext> Options = null!;
        public static async Task<Scratch> CreateAsync()
        {
            var s = new Scratch();
            await using (var connection = new NpgsqlConnection(Admin)) { await connection.OpenAsync(); await using var command = new NpgsqlCommand($"CREATE DATABASE \"{s.Name}\"", connection); await command.ExecuteNonQueryAsync(); }
            s.Options = new DbContextOptionsBuilder<LifeVerseDbContext>().UseNpgsql(new NpgsqlConnectionStringBuilder(Admin) { Database = s.Name, Pooling = true, MaxPoolSize = 30 }.ConnectionString).Options;
            await using var db = new LifeVerseDbContext(s.Options); await db.Database.MigrateAsync(); return s;
        }
        public async ValueTask DisposeAsync() { NpgsqlConnection.ClearAllPools(); await using var connection = new NpgsqlConnection(Admin); await connection.OpenAsync(); await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{Name}\" WITH (FORCE)", connection); await command.ExecuteNonQueryAsync(); }
    }

    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private static async Task<Guid> AddUser(LifeVerseDbContext db, string name, string status = "online")
    {
        var id = Guid.NewGuid(); db.Users.Add(new User { Id = id, Username = name, NormalizedUsername = name.ToUpperInvariant(), Email = name + "@t.local", NormalizedEmail = name.ToUpperInvariant() + "@T.LOCAL", PasswordHash = "x", CreatedAt = Now, UpdatedAt = Now, PresenceStatus = status, PresenceUpdatedAt = Now }); await db.SaveChangesAsync(); return id;
    }
    private static async Task Befriend(LifeVerseDbContext db, Guid a, Guid b)
    {
        db.Friendships.Add(new Friendship { Id = Guid.NewGuid(), UserId = a, FriendUserId = b, Status = "accepted", CreatedAt = Now, UpdatedAt = Now }); db.Friendships.Add(new Friendship { Id = Guid.NewGuid(), UserId = b, FriendUserId = a, Status = "accepted", CreatedAt = Now, UpdatedAt = Now }); await db.SaveChangesAsync();
    }
    private static JsonElement Web(object data) => JsonSerializer.SerializeToElement(data, new JsonSerializerOptions(JsonSerializerDefaults.Web));

    [PostgresFact]
    public async Task TheFriendBookAndTheRelationRunOnPostgres()
    {
        await using var scratch = await Scratch.CreateAsync(); await using var db = new LifeVerseDbContext(scratch.Options);
        var ana = await AddUser(db, "ana"); var bia = await AddUser(db, "bia"); var caio = await AddUser(db, "caio", "offline"); await Befriend(db, ana, bia); await Befriend(db, ana, caio);
        var island = new Island { Id = Guid.NewGuid(), OwnerUserId = bia, Name = "Ilha da Bia", Slug = "bia", CreatedAt = Now, UpdatedAt = Now }; db.Islands.Add(island); db.PlayerLocations.Add(new PlayerLocation { UserId = bia, IslandId = island.Id, X = 4, Y = 0, Z = 9, UpdatedAt = Now }); await db.SaveChangesAsync();
        Assert.Null(await FriendBook.UpdateAsync(db, ana, bia, new FriendSettingsRequest(true, "Família", null, null), Now, default));
        var list = Web(await FriendBook.ListAsync(db, ana, Now, default)); Assert.Equal(2, list.GetArrayLength()); var biaRow = list.EnumerateArray().Single(r => r.GetProperty("id").GetGuid() == bia);
        Assert.True(biaRow.GetProperty("favorite").GetBoolean()); Assert.Equal("Família", biaRow.GetProperty("category").GetString()); Assert.Equal("Ilha da Bia", biaRow.GetProperty("islandName").GetString()); Assert.Equal(4f, biaRow.GetProperty("x").GetSingle());
        Assert.Null(await FriendBook.UpdateAsync(db, bia, ana, new FriendSettingsRequest(null, null, null, new Dictionary<string, bool> { ["location"] = false, ["teleport"] = false }), Now, default));
        biaRow = Web(await FriendBook.ListAsync(db, ana, Now, default)).EnumerateArray().Single(r => r.GetProperty("id").GetGuid() == bia); Assert.Equal(JsonValueKind.Null, biaRow.GetProperty("x").ValueKind); Assert.False(biaRow.GetProperty("canTeleport").GetBoolean());
        var relation = await RelationEndpoints.RelationAsync(db, ana, bia, default); Assert.Equal("friend", relation.Friendship); Assert.True(relation.Favorite); Assert.False(relation.CanGoTo);
        var (place, error) = await FriendBook.TeleportTargetAsync(db, ana, bia, default); Assert.Null(place); Assert.Equal("friend_permission", error);
        db.Friendships.Add(new Friendship { Id = Guid.NewGuid(), UserId = caio, FriendUserId = bia, Status = "pending", CreatedAt = Now, UpdatedAt = Now }); await db.SaveChangesAsync(); Assert.True(await FriendBook.CancelRequestAsync(db, caio, bia, default));
    }

    [PostgresFact]
    public async Task PrivateConversationsRunOnPostgres()
    {
        await using var scratch = await Scratch.CreateAsync(); await using var db = new LifeVerseDbContext(scratch.Options);
        var ana = await AddUser(db, "ana"); var bia = await AddUser(db, "bia"); var caio = await AddUser(db, "caio");
        SocialMessage Say(Guid from, Guid to, string text, int minutes, Guid? reply = null) { var m = new SocialMessage { Id = Guid.NewGuid(), Channel = "private", SenderUserId = from, RecipientUserId = to, Content = text, ReplyToMessageId = reply, CreatedAt = Now.AddMinutes(minutes) }; db.SocialMessages.Add(m); db.SaveChanges(); return m; }
        var first = Say(bia, ana, "vamos ao lago?", 1); Say(ana, bia, "vamos!", 2, first.Id); Say(bia, ana, "Dia de TEMPESTADE", 3); Say(caio, ana, "bom dia", 0);
        var list = Web(await Conversations.ListAsync(db, ana, false, default)); Assert.Equal(2, list.GetArrayLength()); Assert.Equal("bia", list[0].GetProperty("username").GetString()); Assert.Equal(2, list[0].GetProperty("unread").GetInt32()); Assert.Equal("Dia de TEMPESTADE", list[0].GetProperty("preview").GetString());
        var page = Web(await Conversations.MessagesAsync(db, ana, bia, null, 1, 50, Now.AddMinutes(10), default)); Assert.Equal(3, page.GetProperty("items").GetArrayLength()); Assert.Equal("vamos ao lago?", page.GetProperty("items")[1].GetProperty("replyTo").GetProperty("preview").GetString());
        Assert.Single(Web(await Conversations.MessagesAsync(db, ana, bia, "tempestade", 1, 50, Now, default)).GetProperty("items").EnumerateArray()); // the search ignores case
        Assert.True(await Conversations.HideAsync(db, ana, first.Id, Now, default)); Assert.Equal(2, Web(await Conversations.MessagesAsync(db, ana, bia, null, 1, 50, Now, default)).GetProperty("items").GetArrayLength()); Assert.Equal(3, Web(await Conversations.MessagesAsync(db, bia, ana, null, 1, 50, Now, default)).GetProperty("items").GetArrayLength());
        Assert.Null(await Conversations.SettingsAsync(db, ana, caio, new ConversationSettingsRequest(true, null, null), Now, default)); Assert.Equal("caio", Web(await Conversations.ListAsync(db, ana, false, default))[0].GetProperty("username").GetString());
        Assert.Equal(2, (await Conversations.UnreadSummaryAsync(db, ana, default)).Count); Assert.Equal(2, await Conversations.MarkReadAsync(db, ana, bia, Now, default));
        var edit = await Conversations.EditAsync(db, ana, db.SocialMessages.Single(m => m.Content == "vamos!").Id, "vamos sim", Now.AddMinutes(5), default); Assert.Null(edit.Error); Assert.NotNull(edit.Message!.EditedAt);
    }

    [PostgresFact]
    public async Task NoticesCenterAndReportsRunOnPostgres()
    {
        await using var scratch = await Scratch.CreateAsync(); await using var db = new LifeVerseDbContext(scratch.Options);
        var ana = await AddUser(db, "ana"); var bia = await AddUser(db, "bia"); var caio = await AddUser(db, "caio");
        db.Friendships.Add(new Friendship { Id = Guid.NewGuid(), UserId = bia, FriendUserId = ana, Status = "pending", CreatedAt = Now, UpdatedAt = Now });
        db.SocialMessages.Add(new SocialMessage { Id = Guid.NewGuid(), Channel = "private", SenderUserId = caio, RecipientUserId = ana, Content = "oi", CreatedAt = Now }); await db.SaveChangesAsync();
        await SocialNotices.AddAsync(db, ana, "friend_accepted", "Pedido aceito", "bia aceitou", bia, Now, default); await db.SaveChangesAsync();
        var center = Web((await NotificationCenter.ListAsync(db, ana, null, false, null, 0, 20, Now, default)).Data!); Assert.Equal(3, center.GetProperty("items").GetArrayLength()); Assert.Equal(3, center.GetProperty("unread").GetInt32());
        Assert.Equal(1, Web((await NotificationCenter.MarkReadAsync(db, ana, new CenterReadRequest(null, true, "mensagens"), Now, default)).Data!).GetProperty("marked").GetInt32());
        Assert.Equal(1, Web((await NotificationCenter.DeleteAsync(db, ana, new CenterDeleteRequest(null, true, "amigos"), default)).Data!).GetProperty("deleted").GetInt32());
        var message = db.SocialMessages.Single(); var (report, error, _) = await SocialReports.FileAsync(db, ana, new ReportRequest(null, message.Id, null, "mensagem ofensiva", "harassment"), Now, default); Assert.Null(error); Assert.Equal(caio, report!.ReportedUserId); Assert.Equal("oi", report.MessageSnapshot);
        Assert.True((await SocialReports.FileAsync(db, ana, new ReportRequest(null, message.Id, null, "de novo", null), Now, default)).Duplicate);
    }

    [PostgresFact]
    public async Task GroupRulesFavouritesMembersAndChatRunOnPostgres()
    {
        await using var scratch = await Scratch.CreateAsync(); await using var db = new LifeVerseDbContext(scratch.Options);
        var lead = await AddUser(db, "lider"); var mod = await AddUser(db, "moderadora"); var bia = await AddUser(db, "bia"); var caio = await AddUser(db, "caio", "offline");
        var made = await GroupService.CreateAsync(db, lead, new GroupProfileRequest("Chat Total", "d", null, "public", "open", null, null, null, null, Rules: "1. Respeito.\n2. Sem spam."), Now, default); Assert.True(made.Ok, made.Error);
        var group = JsonSerializer.SerializeToElement(made.Data).GetProperty("id").GetGuid(); foreach (var u in new[] { mod, bia, caio }) Assert.True((await GroupService.JoinAsync(db, u, group, null, Now, null, default)).Ok);
        var role = await db.GroupRoles.SingleAsync(r => r.GroupId == group && r.SystemKey == "moderator"); var member = await db.GroupMembers.SingleAsync(m => m.GroupId == group && m.UserId == mod); member.RoleId = role.Id; member.Role = "moderator"; await db.SaveChangesAsync();
        var view = (GroupService.GroupView)(await GroupService.ViewAsync(db, bia, group, Now, default)).Data!; Assert.Equal("1. Respeito.\n2. Sem spam.", view.Rules); Assert.Equal("lider", view.FounderName);
        Assert.True((await GroupService.SetFavoriteAsync(db, bia, group, true, Now, default)).Ok); Assert.True((await GroupService.MineAsync(db, bia, Now, default))[0].IsFavorite);
        Assert.Equal(["bia"], ((List<GroupService.MemberItem>)(await GroupService.MembersAsync(db, lead, group, Now, default, query: "BIA")).Data!).Select(m => m.Username)); Assert.Equal(2, ((List<GroupService.MemberItem>)(await GroupService.MembersAsync(db, lead, group, Now, default, page: 0, pageSize: 2)).Data!).Count);
        var line = JsonSerializer.SerializeToElement((await GroupService.SendChatAsync(db, bia, group, "oi pessoal", null, Now, null, default)).Data).GetProperty("id").GetGuid();
        Assert.True((await GroupService.PinChatMessageAsync(db, mod, group, line, true, Now, default)).Ok); Assert.Equal(1, Web((await GroupService.ChatInfoAsync(db, caio, group, Now, default)).Data!).GetProperty("pinned").GetArrayLength());
        Assert.True((await GroupService.SetChatModeAsync(db, mod, group, "staff", null, Now, null, default)).Ok); Assert.Equal("chat_staff_only", (await GroupService.SendChatAsync(db, bia, group, "e agora", null, Now, null, default)).Error);
        db.UserBlocks.Add(new UserBlock { Id = Guid.NewGuid(), UserId = caio, BlockedUserId = bia, CreatedAt = Now }); await db.SaveChangesAsync(); Assert.DoesNotContain("oi pessoal", ((List<GroupService.ChatItem>)(await GroupService.ChatAsync(db, caio, group, null, 50, Now, default)).Data!).Select(m => m.Content));
        var online = (List<GroupService.OnlineMember>)(await GroupService.OnlineAsync(db, lead, group, Now, default)).Data!; Assert.Equal(["bia", "lider", "moderadora"], online.Select(o => o.Username).Order()); // caio is offline
    }
}
