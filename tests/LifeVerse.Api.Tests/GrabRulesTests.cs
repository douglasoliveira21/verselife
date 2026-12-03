using System.Numerics;
using LifeVerse.Shared.Building;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>The hand: where an object may be carried, how hard it may be thrown, and when the menu offers "Segurar".</summary>
public sealed class GrabRulesTests
{
    private static readonly Vector3 Feet = new(10, 5, 10);

    [Fact]
    public void ACarryTargetStaysWithinSixMetresOfTheChestAndNeverBelowTheFeet()
    {
        var near = GrabRules.ClampTarget(Feet, new Vector3(12, 6, 10)); Assert.Equal(new Vector3(12, 6, 10), near); // within reach: as asked
        var far = GrabRules.ClampTarget(Feet, new Vector3(1000, 1000, 1000)); Assert.Equal(GrabRules.HoldDistance, Vector3.Distance(far, Feet + new Vector3(0, GrabRules.ChestHeight, 0)), 3);
        Assert.True(GrabRules.ClampTarget(Feet, new Vector3(10, -500, 10)).Y >= Feet.Y, "not through the floor");
        Assert.Equal(Feet + new Vector3(0, GrabRules.ChestHeight, 0), GrabRules.ClampTarget(Feet, new Vector3(float.NaN, 0, 0)));
        Assert.Equal(Feet + new Vector3(0, GrabRules.ChestHeight, 0), GrabRules.ClampTarget(Feet, new Vector3(float.PositiveInfinity, 0, 0)));
    }

    [Theory]
    [InlineData(1f, 0f, 0f, 5f, 5f), InlineData(0f, 3f, 4f, 99f, GrabRules.MaxThrowSpeed), InlineData(1f, 1f, 1f, 1e30f, GrabRules.MaxThrowSpeed)]
    public void AThrowGoesTowardTheDirectionAtTheAskedSpeedButNeverFasterThanTheLimit(float x, float y, float z, float asked, float expected)
    {
        var v = GrabRules.ThrowVelocity(new Vector3(x, y, z), asked); Assert.Equal(expected, v.Length(), 3);
        Assert.Equal(Vector3.Normalize(new Vector3(x, y, z)), Vector3.Normalize(v), new Vector3Comparer());
    }

    [Fact]
    public void ANonsenseThrowThrowsNothing()
    {
        Assert.Equal(Vector3.Zero, GrabRules.ThrowVelocity(Vector3.Zero, 10)); Assert.Equal(Vector3.Zero, GrabRules.ThrowVelocity(Vector3.UnitX, 0)); Assert.Equal(Vector3.Zero, GrabRules.ThrowVelocity(Vector3.UnitX, -3));
        Assert.Equal(Vector3.Zero, GrabRules.ThrowVelocity(new Vector3(float.NaN, 0, 0), 5)); Assert.Equal(Vector3.Zero, GrabRules.ThrowVelocity(Vector3.UnitX, float.NaN));
    }

    private sealed class Vector3Comparer : IEqualityComparer<Vector3>
    {
        public bool Equals(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < 1e-3f;
        public int GetHashCode(Vector3 v) => 0;
    }

    private static ObjectChoice? Hold(ObjectFacts facts) => ObjectContextActions.For(facts).FirstOrDefault(c => c.Action == ObjectAction.Hold);

    [Fact]
    public void TheMenuOffersTheHandOnlyForPhysicalObjectsTheirManagerCanMove()
    {
        var me = Guid.NewGuid(); var other = Guid.NewGuid();
        Assert.True(Hold(new ObjectFacts(me, me, 0x7, Physical: true))!.Enabled);
        Assert.Null(Hold(new ObjectFacts(me, me, 0x7, Physical: false))); // a wall does not obey physics
        Assert.Null(Hold(new ObjectFacts(me, other, 0x7, Physical: true))); // somebody else's
        Assert.True(Hold(new ObjectFacts(me, other, 0x7, ManagesLand: true, Physical: true))!.Enabled); // the island's editor may
        var locked = Hold(new ObjectFacts(me, me, 0x7, EditLocked: true, Physical: true))!; Assert.False(locked.Enabled); Assert.Contains("bloqueado", locked.Hint);
        Assert.Equal("Segurar", Hold(new ObjectFacts(me, me, 0x7, Physical: true))!.Label);
    }
}
