using System;
using System.Linq;
using LifeVerse.Unity.World;
using NUnit.Framework;
using UnityEngine;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>The drawing of the physics solid: which lines each shape gives, which colour each state has, and how the world puts it over (and takes it off) the selected objects.</summary>
    public sealed class ColliderWiresTests
    {
        [Test] public void ABoxHasTwelveEdgesInsideTheUnitCube()
        {
            var lines = ColliderWires.Build("box", "{}"); Assert.AreEqual(24, lines.Count);
            Assert.IsTrue(lines.All(p => Mathf.Abs(p.x) <= .5001f && Mathf.Abs(p.y) <= .5001f && Mathf.Abs(p.z) <= .5001f));
        }

        [Test] public void ABallAndACylinderAreDrawnFromTheirOwnShape()
        {
            var ball = ColliderWires.Build("sphere", "{}"); Assert.IsTrue(ball.All(p => Mathf.Abs(p.magnitude - .5f) < .01f), "every point of a ball is on its surface");
            Assert.IsTrue(ColliderWires.Build("cylinder", "{}").Count > 24);
            var asked = ColliderWires.Build("box", "{\"shape\":\"sphere\"}"); Assert.IsTrue(asked.All(p => Mathf.Abs(p.magnitude - .5f) < .01f), "the shape set in the editor wins over the kind of object");
        }

        [Test] public void APhantomObjectOrShapeNoneHasNothingToDraw()
        {
            Assert.AreEqual(0, ColliderWires.Build("box", "{\"collision\":false}").Count);
            Assert.AreEqual(0, ColliderWires.Build("box", "{\"shape\":\"none\"}").Count);
        }

        [Test] public void EachStateHasItsOwnColour()
        {
            var kinds = new[] { ColliderWires.Kind.Static, ColliderWires.Kind.Dynamic, ColliderWires.Kind.Kinematic, ColliderWires.Kind.Trigger };
            Assert.AreEqual(4, kinds.Select(ColliderWires.ColourOf).Distinct().Count());
            Assert.AreEqual(ColliderWires.Kind.Static, ColliderWires.KindOf(LifeVerse.Shared.Building.PhysicsRules.Read("{}")));
            Assert.AreEqual(ColliderWires.Kind.Dynamic, ColliderWires.KindOf(LifeVerse.Shared.Building.PhysicsRules.Read("{\"mode\":\"physical\"}")));
            Assert.AreEqual(ColliderWires.Kind.Kinematic, ColliderWires.KindOf(LifeVerse.Shared.Building.PhysicsRules.Read("{\"mode\":\"kinematic\"}")));
        }

        private WorldObjects _objects; private Guid _id;
        private void Make(string physics)
        {
            _objects = new GameObject("wires test").AddComponent<WorldObjects>(); _id = Guid.NewGuid();
            Assert.IsTrue(_objects.ApplyOperation("{\"operation\":\"create\",\"objectState\":{\"id\":\"" + _id + "\",\"primitiveType\":\"box\",\"physicsJson\":" + physics + ",\"positionX\":0,\"positionY\":1,\"positionZ\":0,\"scaleX\":1,\"scaleY\":1,\"scaleZ\":1,\"revision\":1}}"));
        }

        [Test] public void TheWorldDrawsTheSolidOfTheAskedObjectsOnlyAndTakesItOffAgain()
        {
            Make("\"{}\"");
            try
            {
                _objects.ShowColliders(new[] { _id }); Assert.AreEqual(1, _objects.ColliderViews);
                Assert.IsNotNull(_objects.ViewOf(_id).transform.Find("Collider wires"), "the drawing is a child of the object: it follows it");
                _objects.ShowColliders(new[] { _id }); Assert.AreEqual(1, _objects.ColliderViews, "asking again does not draw it twice");
                _objects.ShowColliders(Array.Empty<Guid>()); Assert.AreEqual(0, _objects.ColliderViews); Assert.IsNull(_objects.ViewOf(_id).transform.Find("Collider wires"));
            }
            finally { UnityEngine.Object.DestroyImmediate(_objects.gameObject); }
        }
    }
}

