using LifeVerse.Unity.Server;
using NUnit.Framework;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>The island physics on the real PhysX (the same checks the player runs with -lifeverse-physics-selfcheck): falling, resting, colliding, pushing, bouncing and the shapes imported models bring.</summary>
    public sealed class PhysicsSelfCheckTests
    {
        [Test] public void ThePhysicsChecksPassOnTheRealEngine() => Assert.GreaterOrEqual(PhysicsSelfCheck.Run(), 30);
    }
}
