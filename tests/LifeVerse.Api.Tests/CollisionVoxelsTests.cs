using System.Numerics;
using LifeVerse.Shared.Building;
using LifeVerse.Shared.Networking;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>The hollow shape of an imported model: a house with a door must be a house with a door for the people walking in it, on the island and in the game alike.</summary>
public sealed class CollisionVoxelsTests
{
    private const float Dt = 1f / 60f;

    private static void Quad(List<(Vector3, Vector3, Vector3)> list, Vector3 a, Vector3 b, Vector3 c, Vector3 d) { list.Add((a, b, c)); list.Add((a, c, d)); }

    /// <summary>A room in the unit cube: walls .45 from the middle, a floor on the bottom, a roof, and a door (z between -.1 and .1, up to y .1) in the west wall.</summary>
    private static List<(Vector3, Vector3, Vector3)> Room()
    {
        var t = new List<(Vector3, Vector3, Vector3)>(); const float w = .45f;
        Quad(t, new(-w, -.5f, -w), new(w, -.5f, -w), new(w, -.5f, w), new(-w, -.5f, w));   // floor
        Quad(t, new(-w, w, -w), new(w, w, -w), new(w, w, w), new(-w, w, w));              // roof
        Quad(t, new(w, -.5f, -w), new(w, w, -w), new(w, w, w), new(w, -.5f, w));          // east
        Quad(t, new(-w, -.5f, w), new(-w, w, w), new(w, w, w), new(w, -.5f, w));          // north
        Quad(t, new(-w, -.5f, -w), new(-w, w, -w), new(w, w, -w), new(w, -.5f, -w));      // south
        Quad(t, new(-w, -.5f, -w), new(-w, w, -w), new(-w, w, -.1f), new(-w, -.5f, -.1f)); // west, left of the door
        Quad(t, new(-w, -.5f, .1f), new(-w, w, .1f), new(-w, w, w), new(-w, -.5f, w));     // west, right of the door
        Quad(t, new(-w, .1f, -.1f), new(-w, w, -.1f), new(-w, w, .1f), new(-w, .1f, .1f));  // above the door
        return t;
    }

    private static string Physics(CollisionVoxels voxels, string mode = "") =>
        new CollisionGeometry([CollisionPart.Box(Vector3.Zero, new Vector3(.5f))], voxels).WriteInto("{\"collision\":true,\"shape\":\"triangle\"" + (mode.Length > 0 ? ",\"mode\":\"" + mode + "\"" : "") + "}");

    private static ObstacleField House(CollisionVoxels voxels, string mode = "")
    {
        var field = new ObstacleField(); var json = Physics(voxels, mode);
        Assert.Equal(mode.Length == 0, ObstacleField.Blocks(json, "mesh"));
        field.Set(Guid.NewGuid(), ObstacleField.For("mesh", json, new Vector3(0, 5, 0), Vector3.Zero, new Vector3(10, 10, 10)));   // 10 m on a side, the floor at y = 0
        return field;
    }

    private static AuthoritativePlayerState Walk(ObstacleField field, float x, float z, int steps, float dx = 1, float dz = 0)
    {
        var state = new AuthoritativePlayerState { X = x, Y = 0, Z = z };
        for (var i = 0; i < steps; i++) AuthoritativeMovement.Step(state, new MovementInput((uint)i, dx, dz, InputFlags.Run), Dt, null, float.NegativeInfinity, float.PositiveInfinity, field);
        return state;
    }

    [Fact]
    public void ARoomIsAShellTheInsideStaysEmptyAndTheDoorIsAGap()
    {
        var voxels = CollisionVoxels.Of(Room())!; Assert.NotNull(voxels); var n = voxels.Size;
        int At(float v) => (int)MathF.Floor((v + .5f) * n);
        Assert.True(voxels[At(-.45f), At(0f), At(.3f)], "the wall is there");
        Assert.False(voxels[At(0f), At(0f), At(0f)], "the middle of the room is empty");
        Assert.False(voxels[At(-.45f), At(-.3f), At(0f)], "the doorway is a hole in the wall");
        Assert.True(voxels[At(-.45f), At(.3f), At(0f)], "the wall above the door is there");
        Assert.True(voxels.Count < n * n * n / 4, "a shell, not a block");
    }

    [Fact]
    public void TheRunsComeBackExactlyAndAGarbledTextIsRefused()
    {
        var voxels = CollisionVoxels.Of(Room())!; var back = CollisionVoxels.Decode(voxels.Size, voxels.Encode())!;
        Assert.Equal(voxels.Count, back.Count);
        for (var x = 0; x < voxels.Size; x++) for (var y = 0; y < voxels.Size; y++) for (var z = 0; z < voxels.Size; z++) Assert.Equal(voxels[x, y, z], back[x, y, z]);
        Assert.Null(CollisionVoxels.Decode(48, "!!!not base 64!!!")); Assert.Null(CollisionVoxels.Decode(48, Convert.ToBase64String([0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x7F]))); Assert.Null(CollisionVoxels.Decode(3, voxels.Encode()));
        Assert.True(voxels.Encode().Length < CollisionVoxels.MaxData);
    }

    [Fact]
    public void TheGeometryWithVoxelsIsValidatedWrittenAndReadLikeTheRest()
    {
        var voxels = CollisionVoxels.Of(Room())!; var geometry = new CollisionGeometry([CollisionPart.Box(Vector3.Zero, new Vector3(.5f))], voxels);
        Assert.Null(CollisionGeometry.Validate(geometry.ToJson())); var read = CollisionGeometry.Read(geometry.ToJson())!; Assert.Equal(voxels.Count, read.Voxels!.Count);
        Assert.Equal(voxels.Count, CollisionGeometry.FromPhysics(Physics(voxels))!.Voxels!.Count);
        var broken = geometry.ToNode(); broken["voxels"]!["d"] = "AAAA"; Assert.NotNull(CollisionGeometry.Validate(broken.ToJsonString()));
    }

    [Fact]
    public void AnAvatarWalksInThroughTheDoorOfAnImportedHouseAndIsStoppedByItsWalls()
    {
        var field = House(CollisionVoxels.Of(Room())!);
        var inside = Walk(field, -9, 0, 420); Assert.True(inside.X > -1f, $"through the door and into the room (x {inside.X})");
        Assert.True(inside.Y < .4f, $"on the floor, not on the roof (y {inside.Y})");
        var blocked = Walk(field, -9, 3, 420); Assert.True(blocked.X < -4.5f, $"the wall beside the door stops the avatar outside (x {blocked.X})");
        var north = Walk(field, 0, 0, 420, 0, 1); Assert.True(north.Z < 4.6f, $"inside, the far wall stops it (z {north.Z})");
    }

    /// <summary>The triangles of a 10 m house in metres turned into the model's cube: thick walls, a door of a given width at a given place in the west wall, a floor of a given thickness.</summary>
    private static List<(Vector3, Vector3, Vector3)> Built(float door, float doorAt, float floor)
    {
        var list = new List<(Vector3, Vector3, Vector3)>(); const float height = 3.2f;
        void Box(float x0, float y0, float z0, float x1, float y1, float z1)
        {
            Vector3 P(float x, float y, float z) => new Vector3(x, y - height / 2f, z) / 10f;
            Quad(list, P(x0, y0, z0), P(x1, y0, z0), P(x1, y1, z0), P(x0, y1, z0)); Quad(list, P(x0, y0, z1), P(x1, y0, z1), P(x1, y1, z1), P(x0, y1, z1));
            Quad(list, P(x0, y0, z0), P(x0, y1, z0), P(x0, y1, z1), P(x0, y0, z1)); Quad(list, P(x1, y0, z0), P(x1, y1, z0), P(x1, y1, z1), P(x1, y0, z1));
            Quad(list, P(x0, y0, z0), P(x1, y0, z0), P(x1, y0, z1), P(x0, y0, z1)); Quad(list, P(x0, y1, z0), P(x1, y1, z0), P(x1, y1, z1), P(x0, y1, z1));
        }
        float a = doorAt - door / 2f, b = doorAt + door / 2f;
        Box(-5, 0, -4, 5, floor, 4); Box(-5, 3, -4, 5, height, 4); Box(4.75f, floor, -4, 5, 3, 4); Box(-5, floor, 3.75f, 5, 3, 4); Box(-5, floor, -4, 5, 3, -3.75f);
        Box(-5, floor, -4, -4.75f, 3, a); Box(-5, floor, b, -4.75f, 3, 4); Box(-5, floor + 2.3f, a, -4.75f, 3, b);
        return list;
    }

    /// <summary>A door of ordinary width lets the avatar in wherever it falls on the grid of cubes, and the wall beside it still holds.</summary>
    [Theory]
    [InlineData(1.15f, .2f)]
    [InlineData(1.3f, .1f)]
    [InlineData(1.5f, .3f)]
    public void OrdinaryDoorsAndFloorsLetTheAvatarInWhereverTheyFallOnTheGrid(float door, float floor)
    {
        for (var i = 0; i < 12; i++)
        {
            var at = -1.9f + i * .019f;
            var voxels = CollisionVoxels.Of(Built(door, at, floor))!;
            var field = new ObstacleField(); field.Set(Guid.NewGuid(), ObstacleField.For("mesh", Physics(voxels), new Vector3(0, 1.6f, 0), Vector3.Zero, new Vector3(10, 10, 10)));
            var inside = Walk(field, -9, at, 220); Assert.True(inside.X > -3.5f, $"door {door} floor {floor} at {at}: stopped at x {inside.X} y {inside.Y}");
            var beside = Walk(field, -9, at + 3, 300); Assert.True(beside.X < -5f, $"door {door} at {at}: through the wall to x {beside.X}");
            var back = Walk(field, 9, at, 300, -1); Assert.True(back.X > 5f, $"the far wall holds (x {back.X})");
        }
    }

    /// <summary>A detailed model's shape is bigger than the 32 KB the sender's own settings may take: moving or editing it must not be refused for that.</summary>
    [Fact]
    public void ABigHollowShapeDoesNotCountAgainstTheSizeOfTheSettings()
    {
        const int n = 48; var cells = new bool[n * n * n];
        for (var column = 0; column < 600; column++) for (var y = 0; y < n; y += 2) cells[column * n + y] = true;
        var physics = Physics(new CollisionVoxels(n, cells));
        Assert.True(physics.Length > 32768, $"{physics.Length}");
        Assert.Null(LifeVerse.Api.Modules.Worlds.BuildEndpoints.ValidateObject(new LifeVerse.Api.Modules.Worlds.BuildObjectRequest("mesh", 0, 0, 0, 0, 0, 0, 1, 1, 1, "{}", physics, null)));
    }

    [Fact]
    public void ThePlainShapeIsKeptForABodyThatMovesAndWhenNoVoxelsCame()
    {
        var voxels = CollisionVoxels.Of(Room())!;
        var moving = Physics(voxels, "physical"); Assert.True(ObstacleField.Blocks(moving, "mesh") == false, "a convex body that falls is not drawn as a house"); // the shape is "triangle": no wall
        Assert.False(ObstacleField.Blocks("{\"collision\":true,\"shape\":\"triangle\"}", "mesh"));
        Assert.Equal(ObstacleShape.Box, ObstacleField.For("mesh", "{\"shape\":\"box\"}", Vector3.Zero, Vector3.Zero, Vector3.One)!.Value.Shape);
    }

    /// <summary>A closed box in metres, turned into the model's cube (longest side 1, centred), as the import does it.</summary>
    private static List<(Vector3, Vector3, Vector3)> Crate(Vector3 lo, Vector3 hi, out float longest, out Vector3 centre)
    {
        var size = hi - lo; var l = MathF.Max(size.X, MathF.Max(size.Y, size.Z)); var c = (lo + hi) / 2; longest = l; centre = c; var t = new List<(Vector3, Vector3, Vector3)>();
        Vector3 P(int i) => (new Vector3((i & 1) == 0 ? lo.X : hi.X, (i & 2) == 0 ? lo.Y : hi.Y, (i & 4) == 0 ? lo.Z : hi.Z) - c) / l;
        foreach (var f in new[] { new[] { 0, 1, 3, 2 }, [4, 5, 7, 6], [0, 1, 5, 4], [2, 3, 7, 6], [0, 2, 6, 4], [1, 3, 7, 5] }) Quad(t, P(f[0]), P(f[1]), P(f[2]), P(f[3]));
        return t;
    }

    private static ObstacleField Placed(CollisionVoxels voxels, float longest, Vector3 centre)
    {
        var field = new ObstacleField(); var json = Physics(voxels); Assert.True(ObstacleField.Blocks(json, "mesh"));
        field.Set(Guid.NewGuid(), ObstacleField.For("mesh", json, centre, Vector3.Zero, new Vector3(longest)));
        return field;
    }

    [Theory]
    [InlineData(2f, 1f, 2f)]     // top and bottom fall exactly on lines of the grid: they were lost and people fell into the crate
    [InlineData(2f, .9f, 2f)]
    [InlineData(10f, 1.3f, 10f)] // a big stage: a cube is 21 cm, people stood up to that much above it
    [InlineData(30f, 2f, 30f)]   // a cube is 62 cm
    public void PeopleStandOnAnImportedModelRightOnItsSurfaceAndStayStill(float width, float height, float depth)
    {
        var triangles = Crate(new Vector3(-width / 2, 0, -depth / 2), new Vector3(width / 2, height, depth / 2), out var longest, out var centre);
        var voxels = CollisionVoxels.Of(triangles)!; Assert.True(voxels.HasTops);
        var field = Placed(voxels, longest, centre);
        var state = new AuthoritativePlayerState { X = .3f, Y = height + 1f, Z = -.2f }; var lowest = float.MaxValue; var highest = float.MinValue;
        for (var i = 0; i < 240; i++)
        {
            AuthoritativeMovement.Step(state, new MovementInput((uint)i, 0, 0, 0), Dt, null, float.NegativeInfinity, float.PositiveInfinity, field);
            if (i >= 90) { lowest = MathF.Min(lowest, state.Y); highest = MathF.Max(highest, state.Y); }
        }
        Assert.True(state.Grounded, "standing, not falling");
        Assert.True(MathF.Abs(lowest - height) < .02f, $"the feet are on the top ({height}), not in it nor floating above it (y {lowest})");
        Assert.True(highest - lowest < .001f, $"still, not shaking ({lowest}..{highest})");
        // and its sides are walls
        var walker = new AuthoritativePlayerState { X = 0, Y = 0, Z = -depth / 2 - 3f };
        for (var i = 0; i < 300; i++) AuthoritativeMovement.Step(walker, new MovementInput((uint)i, 0, 1, InputFlags.Run), Dt, null, float.NegativeInfinity, float.PositiveInfinity, field);
        if (height > ObstacleField.StepUp + .3f) Assert.True(walker.Z < -depth / 2 && walker.Y < .01f, $"the side stops the avatar (z {walker.Z}, y {walker.Y})");
    }

    [Fact]
    public void TheHeightOfTheSurfacesTravelsWithTheShapeAndOldShapesStillWork()
    {
        var voxels = CollisionVoxels.Of(Crate(new Vector3(-1, 0, -1), new Vector3(1, .9f, 1), out _, out _))!; var geometry = new CollisionGeometry([CollisionPart.Box(Vector3.Zero, new Vector3(.5f))], voxels);
        Assert.NotNull(geometry.ToNode()["voxels"]!["t"]);
        Assert.Null(CollisionGeometry.Validate(geometry.ToJson())); var read = CollisionGeometry.Read(geometry.ToJson())!.Voxels!; Assert.True(read.HasTops);
        for (var x = 0; x < voxels.Size; x++) for (var y = 0; y < voxels.Size; y++) for (var z = 0; z < voxels.Size; z++) Assert.Equal(voxels.Top(x, y, z), read.Top(x, y, z));
        var old = geometry.ToNode(); old["voxels"]!.AsObject().Remove("t");   // sent before the heights were kept
        Assert.Null(CollisionGeometry.Validate(old.ToJsonString())); var plain = CollisionGeometry.Read(old.ToJsonString())!.Voxels!; Assert.False(plain.HasTops); Assert.Equal(voxels.Count, plain.Count);
        var broken = geometry.ToNode(); broken["voxels"]!["t"] = "AAAA"; Assert.NotNull(CollisionGeometry.Validate(broken.ToJsonString()));
    }
}
