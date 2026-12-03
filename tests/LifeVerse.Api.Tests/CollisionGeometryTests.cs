using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.Json;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Assets;
using LifeVerse.Api.Modules.Worlds;
using LifeVerse.Shared.Building;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>The collision shape of an imported model: its limits, how it is kept with the asset and how it reaches the objects made from it.</summary>
public sealed class CollisionGeometryTests : IDisposable
{
    private const string Box = "{\"v\":1,\"parts\":[{\"t\":\"box\",\"c\":[0,0,0],\"h\":[0.5,0.25,0.5]}]}";
    private const string Compound = "{\"v\":1,\"parts\":[{\"t\":\"box\",\"c\":[0,0.2,0],\"h\":[0.4,0.05,0.4]},{\"t\":\"capsule\",\"c\":[0.3,-0.2,0.3],\"r\":0.05,\"h\":0.5},{\"t\":\"sphere\",\"c\":[0,0,0],\"r\":0.1},{\"t\":\"hull\",\"p\":[[0,0,0],[1,0,0],[0,1,0],[0,0,1]]}]}";

    private readonly LifeVerseDbContext _db = new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly Guid _owner = Guid.NewGuid(), _other = Guid.NewGuid();
    public void Dispose() => _db.Dispose();

    public static IEnumerable<object?[]> Cases() =>
    [
        [null], [""], [Box], [Compound], ["not json"], ["[]"], ["{}"], ["{\"parts\":[]}"], ["{\"v\":2,\"parts\":[{\"t\":\"box\",\"c\":[0,0,0],\"h\":[1,1,1]}]}"],
        ["{\"parts\":[{\"t\":\"box\",\"c\":[0,0,0],\"h\":[0,1,1]}]}"], ["{\"parts\":[{\"t\":\"box\",\"c\":[0,0],\"h\":[1,1,1]}]}"], ["{\"parts\":[{\"t\":\"box\",\"c\":[0,0,9],\"h\":[1,1,1]}]}"],
        ["{\"parts\":[{\"t\":\"sphere\",\"c\":[0,0,0],\"r\":-1}]}"], ["{\"parts\":[{\"t\":\"capsule\",\"c\":[0,0,0],\"r\":0.3,\"h\":0.4}]}"], ["{\"parts\":[{\"t\":\"hull\",\"p\":[[0,0,0],[1,0,0],[0,1,0]]}]}"],
        ["{\"parts\":[{\"t\":\"cone\",\"c\":[0,0,0]}]}"], ["{\"parts\":[{\"c\":[0,0,0]}]}"], ["{\"parts\":[{\"t\":\"box\",\"c\":[0,0,\"x\"],\"h\":[1,1,1]}]}"],
    ];

    [Theory, MemberData(nameof(Cases))]
    public void TheGameAndTheApiAgreeOnWhatShapeIsAcceptable(string? json)
    {
        var physics = json is null ? null : "{\"collision\":true,\"geometry\":" + (json.Length == 0 ? "\"\"" : json) + "}";
        Assert.Equal(PhysicsRules.Validate(physics) is null, ObjectPhysics.Validate(physics) is null);
        if (json is { Length: > 0 }) Assert.Equal(CollisionGeometry.Validate(json) is null, PhysicsRules.Validate("{\"geometry\":" + json + "}") is null);
    }

    [Fact]
    public void TooManyPartsTooManyPointsAndNonFiniteNumbersAreRefused()
    {
        var many = "{\"parts\":[" + string.Join(",", Enumerable.Repeat("{\"t\":\"sphere\",\"c\":[0,0,0],\"r\":0.1}", CollisionGeometry.MaxParts + 1)) + "]}";
        Assert.NotNull(CollisionGeometry.Validate(many));
        var points = string.Join(",", Enumerable.Range(0, CollisionGeometry.MaxHullPoints + 1).Select(i => $"[{i % 7 * .1},{i % 5 * .1},{i % 3 * .1}]"));
        Assert.NotNull(CollisionGeometry.Validate("{\"parts\":[{\"t\":\"hull\",\"p\":[" + points + "]}]}"));
        Assert.NotNull(CollisionGeometry.Validate("{\"parts\":[{\"t\":\"sphere\",\"c\":[0,0,0],\"r\":1e999}]}"));
        Assert.NotNull(CollisionGeometry.Validate("{\"x\":\"" + new string('a', CollisionGeometry.MaxBytes) + "\"}"));
    }

    [Fact]
    public void AShapeIsReadBackWhatItWasAndKeepsItsKindsAndNumbers()
    {
        var read = CollisionGeometry.Read(Compound)!; Assert.True(read.IsCompound); Assert.Equal(["box", "capsule", "sphere", "hull"], read.Parts.Select(p => p.Type));
        Assert.Equal(.4f, read.Parts[0].Half.X); Assert.Equal(.5f, read.Parts[1].Height); Assert.Equal(.1f, read.Parts[2].Radius); Assert.Equal(4, read.Parts[3].Points.Length);
        var again = CollisionGeometry.Read(read.ToJson())!; Assert.Equal(read.Parts.Count, again.Parts.Count); Assert.Equal(read.Parts[3].Points, again.Parts[3].Points);
        Assert.Null(CollisionGeometry.Read("garbage")); Assert.Null(CollisionGeometry.Read(null));
        var inside = read.WriteInto("{\"collision\":true,\"mode\":\"physical\",\"mass\":4}"); Assert.Null(PhysicsRules.Validate(inside)); Assert.Equal(4, CollisionGeometry.FromPhysics(inside)!.Parts.Count); Assert.Equal(4f, PhysicsRules.Read(inside).Mass);
    }

    private Asset Model(Guid owner, string category = "models")
    {
        var asset = new Asset { Id = Guid.NewGuid(), OwnerUserId = owner, CreatorUserId = owner, Name = "Cadeira", Category = category, CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow };
        _db.Assets.Add(asset); _db.SaveChanges(); return asset;
    }

    private static HttpContext As(Guid user) => new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, user.ToString())], "test")) };
    private static AssetCollisionRequest Body(string json) => JsonSerializer.Deserialize<AssetCollisionRequest>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

    [Fact]
    public async Task OnlyTheOwnerOfAModelStoresItsShapeAndABadShapeIsRefused()
    {
        var asset = Model(_owner);
        Assert.IsType<NotFound>(await AssetCollision.SetAsync(asset.Id, Body("{\"geometry\":" + Box + "}"), As(_other), _db, TimeProvider.System, default));
        Assert.Equal(400, Status(await AssetCollision.SetAsync(asset.Id, Body("{\"geometry\":{\"parts\":[{\"t\":\"box\",\"c\":[0,0,0],\"h\":[0,0,0]}]}}"), As(_owner), _db, TimeProvider.System, default)));
        Assert.Null((await _db.Assets.FindAsync(asset.Id))!.CollisionJson);
        var set = await AssetCollision.SetAsync(asset.Id, Body("{\"geometry\":" + Compound + "}"), As(_owner), _db, TimeProvider.System, default); Assert.True(Status(set) == 200, System.Text.Json.JsonSerializer.Serialize((set as ProblemHttpResult)?.ProblemDetails));
        Assert.Equal(4, CollisionGeometry.Read((await _db.Assets.FindAsync(asset.Id))!.CollisionJson)!.Parts.Count);
        await AssetCollision.SetAsync(asset.Id, Body("{\"geometry\":null}"), As(_owner), _db, TimeProvider.System, default); Assert.Null((await _db.Assets.FindAsync(asset.Id))!.CollisionJson); // taken away
        var sound = Model(_owner, "sounds"); Assert.Equal(400, Status(await AssetCollision.SetAsync(sound.Id, Body("{\"geometry\":" + Box + "}"), As(_owner), _db, TimeProvider.System, default)));
    }

    private static int? Status(IResult r) => (r as IStatusCodeHttpResult)?.StatusCode;

    private static BuildObjectRequest Mesh(Guid asset, string? physics) => new("mesh", 0, 0, 0, 0, 0, 0, 1, 1, 1, "{}", physics, null, 0, "{\"assetId\":\"" + asset + "\"}");

    [Fact]
    public async Task AnObjectGetsTheShapeOfItsModelAndNeverOneItsSenderMadeUp()
    {
        var asset = Model(_owner); asset.CollisionJson = Compound; await _db.SaveChangesAsync();
        var made = await AssetCollision.EnforceAsync(_db, Mesh(asset.Id, "{\"collision\":true,\"mode\":\"physical\",\"mass\":3}"), default);
        Assert.Equal(4, CollisionGeometry.FromPhysics(made.PhysicsJson)!.Parts.Count); Assert.Equal(3f, PhysicsRules.Read(made.PhysicsJson).Mass); // the settings stay
        var forged = await AssetCollision.EnforceAsync(_db, Mesh(asset.Id, "{\"collision\":true,\"geometry\":" + Box + "}"), default);
        Assert.Equal(4, CollisionGeometry.FromPhysics(forged.PhysicsJson)!.Parts.Count); // the model's own, not the sender's box
        var again = await AssetCollision.EnforceAsync(_db, made, default); Assert.Equal(made.PhysicsJson, again.PhysicsJson); // doing it twice changes nothing
    }

    [Fact]
    public async Task AModelWithoutAShapeAndAnythingThatIsNotAModelCarryNoShape()
    {
        var plain = Model(_owner);
        var none = await AssetCollision.EnforceAsync(_db, Mesh(plain.Id, "{\"collision\":true,\"geometry\":" + Box + "}"), default); Assert.Null(CollisionGeometry.FromPhysics(none.PhysicsJson)); Assert.Contains("collision", none.PhysicsJson);
        var cube = await AssetCollision.EnforceAsync(_db, new BuildObjectRequest("cube", 0, 0, 0, 0, 0, 0, 1, 1, 1, "{}", "{\"geometry\":" + Box + "}", null), default); Assert.Null(CollisionGeometry.FromPhysics(cube.PhysicsJson));
        var untouched = await AssetCollision.EnforceAsync(_db, Mesh(plain.Id, "{\"collision\":true}"), default); Assert.Equal("{\"collision\":true}", untouched.PhysicsJson);
    }

    [Fact]
    public void TheIslandContentMergeKeepsAnObjectsOwnShapeAndAddsTheModelsToOldObjects()
    {
        Assert.Equal(4, CollisionGeometry.FromPhysics(AssetCollision.Merge("{\"collision\":true}", Compound))!.Parts.Count);
        var own = "{\"collision\":true,\"geometry\":" + Box + "}"; Assert.Single(CollisionGeometry.FromPhysics(AssetCollision.Merge(own, Compound))!.Parts);
        Assert.Equal("{\"a\":1}", AssetCollision.Merge("{\"a\":1}", null)); Assert.Equal("{}", AssetCollision.Merge(null, "garbage"));
        Assert.Equal(Guid.Empty, AssetCollision.AssetOf("mesh", "{\"assetId\":\"" + Guid.Empty + "\"}")); Assert.Null(AssetCollision.AssetOf("cube", "{\"assetId\":\"" + Guid.NewGuid() + "\"}")); Assert.Null(AssetCollision.AssetOf("mesh", "nope"));
    }
}
