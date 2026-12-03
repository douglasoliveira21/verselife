using System.Numerics;
using LifeVerse.Api.Modules.Worlds;
using LifeVerse.Shared.Building;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>Static, dynamic and kinematic bodies and their extra properties (gravity, drag, centre of mass, pushable), and what an imported model is placed with.</summary>
public sealed class PhysicsStatesTests
{
    public static IEnumerable<object[]> Cases() =>
    [
        ["{\"mode\":\"kinematic\"}"], ["{\"mode\":\"kinematic\",\"shape\":\"triangle\"}"], ["{\"mode\":\"kinematic\",\"collision\":false}"], ["{\"mode\":\"flying\"}"],
        ["{\"mode\":\"physical\",\"gravity\":false,\"pushable\":false,\"drag\":2.5,\"angularDrag\":0}"], ["{\"drag\":101}"], ["{\"drag\":-1}"], ["{\"angularDrag\":\"x\"}"], ["{\"gravity\":\"no\"}"], ["{\"pushable\":1}"],
        ["{\"com\":[0,-0.2,0]}"], ["{\"com\":[0,0]}"], ["{\"com\":[0,0,9]}"], ["{\"com\":[0,0,\"a\"]}"], ["{\"com\":3}"],
    ];

    [Theory, MemberData(nameof(Cases))]
    public void TheGameAndTheApiAgree(string json) => Assert.Equal(PhysicsRules.Validate(json) is null, ObjectPhysics.Validate(json) is null);

    [Fact]
    public void AKinematicBodyIsABodyThatIsNotPushedAndTheOtherPropertiesComeBack()
    {
        var kinematic = PhysicsRules.Read("{\"mode\":\"kinematic\",\"mass\":5}"); Assert.True(kinematic.Physical); Assert.True(kinematic.Kinematic);
        var dynamic = PhysicsRules.Read("{\"mode\":\"physical\"}"); Assert.True(dynamic.Physical); Assert.False(dynamic.Kinematic); Assert.True(dynamic.Gravity); Assert.True(dynamic.Pushable); Assert.Null(dynamic.Drag); Assert.Null(dynamic.CenterOfMass);
        Assert.False(PhysicsRules.Read("{\"collision\":true}").Physical);
        var all = new PhysicsSettings(Physical: true, Mass: 3f, Gravity: false, Pushable: false, Drag: 2f, AngularDrag: .5f, CenterOfMass: new Vector3(0, -.2f, 0));
        var written = PhysicsRules.Write(null, all); Assert.Null(PhysicsRules.Validate(written)); Assert.Null(ObjectPhysics.Validate(written));
        var back = PhysicsRules.Read(written); Assert.False(back.Gravity); Assert.False(back.Pushable); Assert.Equal(2f, back.Drag); Assert.Equal(.5f, back.AngularDrag); Assert.Equal(-.2f, back.CenterOfMass!.Value.Y);
        Assert.Contains("kinematic", PhysicsRules.Write(null, all with { Kinematic = true }));
    }

    [Fact]
    public void ADefaultBodyWritesNothingExtraAndAStaticObjectLosesTheBodyKeys()
    {
        var plain = PhysicsRules.Write(null, new PhysicsSettings(Physical: true)); foreach (var key in new[] { "gravity", "pushable", "drag", "angularDrag", "com" }) Assert.DoesNotContain(key, plain);
        var stopped = PhysicsRules.Write("{\"mode\":\"physical\",\"gravity\":false,\"drag\":3,\"com\":[0,0,0],\"geometry\":{\"v\":1}}", new PhysicsSettings());
        foreach (var key in new[] { "mode", "gravity", "drag", "com" }) Assert.DoesNotContain("\"" + key + "\"", stopped);
        Assert.Contains("geometry", stopped); // the model's own shape is not a setting
    }

    [Fact]
    public void AnImportedModelIsPlacedAsABodyWithAMassFromItsSizeAndBuildingsStayStill()
    {
        var chair = PhysicsRules.Read(PhysicsRules.ForImport(.5f, .9f, .5f, "triangle")); Assert.True(chair.Physical); Assert.Equal("convex", chair.CollisionShape);
        Assert.InRange(chair.Mass, .1f, 100f); Assert.Equal(.5f * .9f * .5f * PhysicsRules.ImportFill * PhysicsRules.ImportDensity, chair.Mass, 2);
        var box = PhysicsRules.Read(PhysicsRules.ForImport(1, 1, 1, "box")); Assert.True(box.Physical); Assert.Equal("box", box.CollisionShape);
        var house = PhysicsRules.Read(PhysicsRules.ForImport(12, 6, 10, "triangle")); Assert.False(house.Physical); Assert.Equal("triangle", house.CollisionShape); Assert.True(house.Collision);
        Assert.False(PhysicsRules.Read(PhysicsRules.ForImport(2, 2, 2, "triangle")).Physical is false, "a 2 m model is a body");
        var heavy = PhysicsRules.Read(PhysicsRules.ForImport(5.9f, 5.9f, 5.9f, "convex")); Assert.False(heavy.Physical, "too heavy to be pushed about");
        var ghost = PhysicsRules.Read(PhysicsRules.ForImport(1, 1, 1, "none")); Assert.False(ghost.Physical); Assert.False(ghost.Collision);
        foreach (var size in new[] { .001f, 1f, 6f, 40f }) foreach (var shape in new[] { "triangle", "box", "convex", "none", "sphere", "weird" }) { var json = PhysicsRules.ForImport(size, size, size, shape); Assert.Null(PhysicsRules.Validate(json)); Assert.Null(ObjectPhysics.Validate(json)); }
    }
}
