using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Users;
using LifeVerse.Shared.Avatar;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>
/// The skin against a real PostgreSQL (only when LIFEVERSE_TEST_PG is set): the migration Phase115 creates the column, the skin goes in and out of jsonb whole, and the search for the pictures
/// worn on a skin (raw SQL on the text of the jsonb, which PostgreSQL gives back respaced) finds a picture that is worn and not one that only looks like it.
/// </summary>
public sealed class AvatarSkinPostgresTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    [PostgresFact]
    public async Task TheSkinIsKeptInJsonbAndItsPicturesAreFoundThroughTheTextOfTheColumn()
    {
        var admin = Environment.GetEnvironmentVariable("LIFEVERSE_TEST_PG")!; var name = "lifeverse_s_" + Guid.NewGuid().ToString("N")[..12];
        var connection = new NpgsqlConnectionStringBuilder(admin) { Database = name }.ConnectionString;
        await using (var c = new NpgsqlConnection(admin)) { await c.OpenAsync(); await using var create = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", c); await create.ExecuteNonQueryAsync(); }
        try
        {
            LifeVerseDbContext Open() => new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseNpgsql(connection).Options);
            await using (var db = Open()) await db.Database.MigrateAsync();
            Guid face = Guid.NewGuid(), relief = Guid.NewGuid(), unworn = Guid.NewGuid();
            var skin = SkinRules.Write(new SkinSettings(70f, SkinRules.DefaultUv, new Dictionary<string, SkinLayer> { ["head"] = new(face, relief) }));
            await using (var db = Open())
            {
                var user = Guid.NewGuid(); var u = "u" + user.ToString("N")[..10];
                db.Users.Add(new User { Id = user, Username = u, NormalizedUsername = u.ToUpperInvariant(), Email = u + "@t.l", NormalizedEmail = (u + "@t.l").ToUpperInvariant(), PasswordHash = "x", CreatedAt = Now, UpdatedAt = Now });
                var avatar = new Avatar { Id = Guid.NewGuid(), UserId = user, DisplayName = "Ana", BaseModel = "lifeverse_man", CreatedAt = Now, UpdatedAt = Now };
                avatar.Appearance = new AvatarAppearance { Id = Guid.NewGuid(), AvatarId = avatar.Id, SkinColor = "#C89878", HairColor = "#111111", HairStyle = "short", SkinSettingsJson = skin, CreatedAt = Now, UpdatedAt = Now };
                db.Avatars.Add(avatar); await db.SaveChangesAsync();
            }
            await using (var db = Open())
            {
                var stored = await db.AvatarAppearances.AsNoTracking().Select(a => a.SkinSettingsJson).SingleAsync();
                var back = SkinRules.Read(stored); Assert.Equal(70f, back.Gloss); Assert.Equal(face, back.Regions["head"].Texture); Assert.Equal(relief, back.Regions["head"].Normal);
                Assert.True(await AvatarSkin.IsOnSomeSkinAsync(db, face, default)); Assert.True(await AvatarSkin.IsOnSomeSkinAsync(db, relief, default));
                Assert.False(await AvatarSkin.IsOnSomeSkinAsync(db, unworn, default));
                // a new appearance gets the default of the column
                var column = await db.Database.SqlQuery<string>($"SELECT column_default AS \"Value\" FROM information_schema.columns WHERE table_schema = 'identity' AND table_name = 'avatar_appearances' AND column_name = 'skin_settings_json'").SingleAsync();
                Assert.Contains("{}", column);
            }
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var c = new NpgsqlConnection(admin); await c.OpenAsync(); await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)", c); await drop.ExecuteNonQueryAsync();
        }
    }
}
