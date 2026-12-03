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

    [Fact]
    public void ThePlainShapeIsKeptForABodyThatMovesAndWhenNoVoxelsCame()
    {
        var voxels = CollisionVoxels.Of(Room())!;
        var moving = Physics(voxels, "physical"); Assert.True(ObstacleField.Blocks(moving, "mesh") == false, "a convex body that falls is not drawn as a house"); // the shape is "triangle": no wall
        Assert.False(ObstacleField.Blocks("{\"collision\":true,\"shape\":\"triangle\"}", "mesh"));
        Assert.Equal(ObstacleShape.Box, ObstacleField.For("mesh", "{\"shape\":\"box\"}", Vector3.Zero, Vector3.Zero, Vector3.One)!.Value.Shape);
    }
}
