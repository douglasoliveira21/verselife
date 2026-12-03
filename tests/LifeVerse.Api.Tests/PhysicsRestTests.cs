using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Platform;
using LifeVerse.Shared.Building;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>Where a body came to rest becomes the position of the object: which objects it may move, what it records, and what it refuses.</summary>
public sealed class PhysicsRestTests : IDisposable
{
    private readonly LifeVerseDbContext _db = new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly Guid _island = Guid.NewGuid(), _owner = Guid.NewGuid();
    public void Dispose() => _db.Dispose();

    private BuildObject Make(string physics, Guid? group = null, Guid? parent = null, bool locked = false, Guid? island = null)
    {
        var item = new BuildObject { Id = Guid.NewGuid(), IslandId = island ?? _island, CreatorUserId = _owner, OwnerUserId = _owner, Name = "Caixa", PrimitiveType = "cube", PhysicsJson = physics, GroupId = group, ParentObjectId = parent, EditLocked = locked, Revision = 1 };
        _db.BuildObjects.Add(item); _db.SaveChanges(); return item;
    }

    private static PhysicsRestEntry At(Guid id, float x = 3, float y = .5f, float z = 4, float rx = 0, float ry = 30, float rz = 0) => new(id, x, y, z, rx, ry, rz);
    private Task<IResult> Save(params PhysicsRestEntry[] bodies) => PhysicsRestEndpoints.ApplyAsync(_island, new PhysicsRestBatch(bodies), _db, TimeProvider.System, default);
    private static T Body<T>(IResult result) where T : class => (result as Ok<T>)?.Value ?? throw new Xunit.Sdk.XunitException("answer was " + result.GetType().Name);
    private static int? Status(IResult r) => (r as IStatusCodeHttpResult)?.StatusCode;

    private static (int Saved, List<Guid> Refused, int Objects) Read(IResult result)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(result.GetType().GetProperty("Value")!.GetValue(result)); using var document = System.Text.Json.JsonDocument.Parse(json); var root = document.RootElement;
        return (root.GetProperty("saved").GetInt32(), root.GetProperty("refused").EnumerateArray().Select(e => e.GetGuid()).ToList(), root.GetProperty("objects").GetArrayLength());
    }

    [Fact]
    public async Task APhysicalObjectIsKeptWhereItRestedAndItsRevisionGoesUp()
    {
        var ball = Make("{\"collision\":true,\"mode\":\"physical\",\"mass\":2}");
        var (saved, refused, objects) = Read(await Save(At(ball.Id)));
        Assert.Equal((1, 0, 1), (saved, refused.Count, objects));
        var now = await _db.BuildObjects.AsNoTracking().SingleAsync(x => x.Id == ball.Id);
        Assert.Equal((3f, .5f, 4f, 30f, 2), (now.PositionX, now.PositionY, now.PositionZ, now.RotationY, now.Revision));
    }

    [Fact]
    public async Task OnlyBodiesMoveAndNothingProtectedOrFromAnotherIslandDoes()
    {
        var fixedBox = Make("{\"collision\":true}"); var kinematic = Make("{\"collision\":true,\"mode\":\"kinematic\"}"); var protectedBall = Make("{\"collision\":true,\"mode\":\"physical\"}", locked: true);
        var elsewhere = Make("{\"collision\":true,\"mode\":\"physical\"}", island: Guid.NewGuid()); var ghost = Guid.NewGuid();
        var (saved, refused, _) = Read(await Save(At(fixedBox.Id), At(kinematic.Id), At(protectedBall.Id), At(elsewhere.Id), At(ghost)));
        Assert.Equal(0, saved); Assert.Equivalent(new[] { fixedBox.Id, kinematic.Id, protectedBall.Id, elsewhere.Id, ghost }, refused);
        Assert.All(await _db.BuildObjects.AsNoTracking().ToListAsync(), x => { Assert.Equal(0f, x.PositionX); Assert.Equal(1, x.Revision); });
    }

    [Fact]
    public async Task ThePartsOfALinkSetRideAlongWhenTheirRootIsABody()
    {
        var group = Guid.NewGuid(); var root = Make("{\"collision\":true,\"mode\":\"physical\"}", group); var part = Make("{\"collision\":true}", group, root.Id);
        var loneGroup = Guid.NewGuid(); var fixedRoot = Make("{\"collision\":true}", loneGroup); var loosePart = Make("{\"collision\":true,\"mode\":\"physical\"}", loneGroup, fixedRoot.Id);
        var (saved, refused, _) = Read(await Save(At(root.Id), At(part.Id, x: 4), At(loosePart.Id)));
        Assert.Equal(2, saved); Assert.Equal([loosePart.Id], refused); // a physical part under a fixed root is not a body: the simulation ignores it
        Assert.Equal(4f, (await _db.BuildObjects.AsNoTracking().SingleAsync(x => x.Id == part.Id)).PositionX);
    }

    [Fact]
    public async Task NonsenseNumbersAndTooManyBodiesAreRefusedWholeAndNothingChanges()
    {
        var ball = Make("{\"collision\":true,\"mode\":\"physical\"}");
        Assert.Equal(400, Status(await Save(At(ball.Id), At(ball.Id, x: float.NaN))));
        Assert.Equal(400, Status(await Save(At(ball.Id, y: 1e9f))));
        Assert.Equal(400, Status(await Save(Enumerable.Range(0, PhysicsRestEndpoints.MaxBodies + 1).Select(_ => At(Guid.NewGuid())).ToArray())));
        Assert.Equal(400, Status(await PhysicsRestEndpoints.ApplyAsync(_island, null, _db, TimeProvider.System, default)));
        Assert.Equal(0f, (await _db.BuildObjects.AsNoTracking().SingleAsync(x => x.Id == ball.Id)).PositionX);
    }

    [Fact]
    public async Task TheLastPoseOfABodyInOneBatchIsTheOneKept()
    {
        var ball = Make("{\"collision\":true,\"mode\":\"physical\"}");
        await Save(At(ball.Id, x: 1), At(ball.Id, x: 2));
        var now = await _db.BuildObjects.AsNoTracking().SingleAsync(x => x.Id == ball.Id); Assert.Equal((2f, 2), (now.PositionX, now.Revision));
    }

    [Theory]
    [InlineData(0f, 0f, 0f), InlineData(30f, 0f, 0f), InlineData(0f, 135f, 0f), InlineData(0f, 0f, -70f), InlineData(20f, 40f, 60f), InlineData(-80f, 170f, 10f), InlineData(89f, 10f, 5f)]
    public void AnglesGoToAQuaternionAndBackToTheSameOrientation(float x, float y, float z)
    {
        var q = PoseMath.FromEuler(x, y, z); var length = MathF.Sqrt(q.X * q.X + q.Y * q.Y + q.Z * q.Z + q.W * q.W); Assert.Equal(1f, length, 4);
        var (rx, ry, rz) = PoseMath.ToEuler(q.X, q.Y, q.Z, q.W);
        Assert.True(PoseMath.Between(q, PoseMath.FromEuler(rx, ry, rz)) < 5e-3f, $"({x},{y},{z}) -> ({rx},{ry},{rz})"); // acos near 1 loses float digits: 5e-3 rad is a quarter of a degree
    }

    [Fact]
    public void StraightUpOrDownTheTurnsAboutYAndZAreOneAndTheOrientationSurvives()
    {
        foreach (var x in new[] { 90f, -90f }) { var q = PoseMath.FromEuler(x, 25, 40); var (rx, ry, rz) = PoseMath.ToEuler(q.X, q.Y, q.Z, q.W); Assert.True(PoseMath.Between(q, PoseMath.FromEuler(rx, ry, rz)) < 1e-2f, $"{x}: ({rx},{ry},{rz})"); }
        Assert.Equal((0f, 0f, 0f), PoseMath.ToEuler(0, 0, 0, 0));
    }
}
