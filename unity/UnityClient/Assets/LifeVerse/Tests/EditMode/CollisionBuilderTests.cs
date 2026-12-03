using System.Collections.Generic;
using System.Linq;
using LifeVerse.Shared.Building;
using LifeVerse.Unity.Models;
using NUnit.Framework;
using UnityEngine;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>The collision shape worked out from an imported model: simple things stay simple, a chair keeps its legs, and nothing leaves the limits the platform checks.</summary>
    public sealed class CollisionBuilderTests
    {
        private static Vector3[] Cuboid(Vector3 min, Vector3 max) => new[]
        {
            new Vector3(min.x, min.y, min.z), new Vector3(max.x, min.y, min.z), new Vector3(min.x, max.y, min.z), new Vector3(max.x, max.y, min.z),
            new Vector3(min.x, min.y, max.z), new Vector3(max.x, min.y, max.z), new Vector3(min.x, max.y, max.z), new Vector3(max.x, max.y, max.z),
        };

        private static Vector3[] Ball(float radius, Vector3 at, int rings = 12, int around = 18)
        {
            var points = new List<Vector3>();
            for (var r = 0; r <= rings; r++) { var a = Mathf.PI * r / rings; for (var s = 0; s < around; s++) { var b = Mathf.PI * 2f * s / around; points.Add(at + radius * new Vector3(Mathf.Sin(a) * Mathf.Cos(b), Mathf.Cos(a), Mathf.Sin(a) * Mathf.Sin(b))); } }
            return points.ToArray();
        }

        private static ModelScene Scene(params Vector3[][] parts)
        {
            var scene = new ModelScene(); var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue); var max = -min;
            foreach (var points in parts) { scene.Parts.Add(new ScenePart { Positions = points }); foreach (var p in points) { min = Vector3.Min(min, p); max = Vector3.Max(max, p); } }
            scene.Min = min; scene.Max = max; return scene;
        }

        private static void Fits(CollisionGeometry g)
        {
            Assert.IsNull(CollisionGeometry.Validate(g.ToJson()), "the platform must accept it");
            foreach (var part in g.Parts) { Assert.LessOrEqual(Mathf.Abs(part.Center.X), 1.5f); if (part.Type == "hull") Assert.LessOrEqual(part.Points.Length, CollisionGeometry.MaxHullPoints); }
        }

        [Test]
        public void ABlockIsOneBoxInTheNormalisedSpace()
        {
            var g = CollisionBuilder.Build(Scene(Cuboid(new Vector3(10, 0, 0), new Vector3(14, 2, 2))), "triangle")!; Fits(g);
            Assert.AreEqual(1, g.Parts.Count); Assert.AreEqual("box", g.Parts[0].Type);
            Assert.AreEqual(.5f, g.Parts[0].Half.X, 1e-4f); Assert.AreEqual(.25f, g.Parts[0].Half.Y, 1e-4f); Assert.AreEqual(0f, g.Parts[0].Center.X, 1e-4f); // longest side one metre, centred
        }

        [Test]
        public void ABallIsOneSphere()
        {
            var g = CollisionBuilder.Build(Scene(Ball(3f, new Vector3(5, 5, 5))), "triangle")!; Fits(g);
            Assert.AreEqual(1, g.Parts.Count); Assert.AreEqual("sphere", g.Parts[0].Type); Assert.AreEqual(.5f, g.Parts[0].Radius, .02f);
        }

        [Test]
        public void AChairOfFivePiecesKeepsTheGapBetweenItsLegs()
        {
            var seat = Cuboid(new Vector3(0, .45f, 0), new Vector3(.5f, .5f, .5f)); var legs = new[] { new Vector2(0, 0), new Vector2(.45f, 0), new Vector2(0, .45f), new Vector2(.45f, .45f) }.Select(l => Cuboid(new Vector3(l.x, 0, l.y), new Vector3(l.x + .05f, .45f, l.y + .05f))).ToArray();
            var g = CollisionBuilder.Build(Scene(new[] { seat }.Concat(legs).ToArray()), "triangle")!; Fits(g);
            Assert.AreEqual(5, g.Parts.Count, "a seat and four legs"); Assert.IsTrue(g.IsCompound);
            Assert.IsFalse(g.Parts.Any(p => p.Type == "box" && p.Half.X > .4f && p.Half.Y > .4f), "no solid block under the seat");
        }

        [Test]
        public void TheChoiceOfBoxOrConvexMakesOneSolidAndNoneMakesNothing()
        {
            var pieces = new[] { Cuboid(Vector3.zero, new Vector3(.5f, .5f, .5f)), Ball(.3f, new Vector3(1, 0, 0)) }; var scene = Scene(pieces);
            Assert.AreEqual(1, CollisionBuilder.Build(scene, "box")!.Parts.Count); Assert.AreEqual("box", CollisionBuilder.Build(scene, "box")!.Parts[0].Type);
            Assert.AreEqual(1, CollisionBuilder.Build(scene, "convex")!.Parts.Count); Assert.AreEqual("hull", CollisionBuilder.Build(scene, "convex")!.Parts[0].Type);
            Assert.IsNull(CollisionBuilder.Build(scene, "none")); Assert.IsNull(CollisionBuilder.Build(new ModelScene(), "triangle"));
        }

        [Test]
        public void ManyPiecesAreFoldedIntoTheLimitAndABigHullIsReducedToSixtyFourPoints()
        {
            var many = Enumerable.Range(0, 40).Select(i => Cuboid(new Vector3(i * .1f, 0, 0), new Vector3(i * .1f + .05f, .1f + i % 3 * .05f, .05f))).ToArray();
            var g = CollisionBuilder.Build(Scene(many), "triangle")!; Fits(g); Assert.LessOrEqual(g.Parts.Count, CollisionGeometry.MaxParts);
            var rough = Ball(1f, Vector3.zero, 30, 40).Select(p => p + new Vector3(Mathf.Sin(p.y * 9f) * .12f, 0, 0)).ToArray(); // lumpy: neither a ball nor a block
            var hull = CollisionBuilder.Build(Scene(rough), "convex")!; Fits(hull); Assert.AreEqual("hull", hull.Parts[0].Type); Assert.AreEqual(CollisionGeometry.MaxHullPoints, hull.Parts[0].Points.Length);
        }

        [Test]
        public void AFlatSheetStillGetsAThinBox()
        {
            var g = CollisionBuilder.Build(Scene(new[] { new Vector3(0, 0, 0), new Vector3(2, 0, 0), new Vector3(0, 0, 2), new Vector3(2, 0, 2) }), "triangle")!; Fits(g);
            Assert.AreEqual("box", g.Parts[0].Type); Assert.Greater(g.Parts[0].Half.Y, 0f);
        }
    }
}
