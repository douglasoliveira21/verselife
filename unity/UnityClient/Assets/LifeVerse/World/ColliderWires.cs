using System.Collections.Generic;
using LifeVerse.Shared.Building;
using LifeVerse.Unity.Models;
using UnityEngine;

namespace LifeVerse.Unity.World
{
    /// <summary>
    /// The wireframe of the solid an object has for the island's physics, in the object's own space (its scale is applied by whoever draws it): the box, the ball or the cylinder its shape asks for,
    /// or, for an imported model that brought one, the parts of its collision shape (boxes, balls, capsules and convex hulls). It is the same choice the island makes
    /// (<c>UnityIslandPhysics</c>): the shape set in the editor, else the one the kind of object suggests, else the model's own parts.
    /// </summary>
    public static class ColliderWires
    {
        public enum Kind { Static, Dynamic, Kinematic, Trigger }

        /// <summary>The colour of each state: fixed (blue), moves by itself (orange), moved by the builder only (violet), a zone that only tells scripts (green).</summary>
        public static Color ColourOf(Kind kind) => kind switch { Kind.Dynamic => new Color(1f, .62f, .2f), Kind.Kinematic => new Color(.72f, .5f, 1f), Kind.Trigger => new Color(.4f, .95f, .55f), _ => new Color(.4f, .75f, 1f) };

        public static Kind KindOf(PhysicsSettings settings) => settings.Trigger ? Kind.Trigger : settings.Kinematic ? Kind.Kinematic : settings.Physical ? Kind.Dynamic : Kind.Static;

        /// <summary>The segments (pairs of points) of the object's solid, or an empty list when it has none (phantom, or the shape "none").</summary>
        public static List<Vector3> Build(string primitiveType, string physicsJson)
        {
            var lines = new List<Vector3>(); var settings = PhysicsRules.Read(physicsJson);
            if (!settings.Collision && !settings.Trigger) return lines; if (settings.CollisionShape == "none") return lines;
            var type = (primitiveType ?? "").ToLowerInvariant();
            var geometry = type == "mesh" ? CollisionGeometry.FromPhysics(physicsJson) : null;
            if (geometry != null) { foreach (var part in geometry.Parts) Part(lines, part); return lines; }
            var kind = settings.CollisionShape switch { "sphere" => "sphere", "cylinder" => "cylinder", _ => type switch { "sphere" => "sphere", "cylinder" or "cone" or "tube" => "cylinder", _ => "box" } };
            if (kind == "sphere") Ball(lines, Vector3.zero, .5f);
            else if (kind == "cylinder") Tube(lines, Vector3.zero, .5f, 1f);
            else Box(lines, Vector3.zero, new Vector3(.5f, .5f, .5f));
            return lines;
        }

        private static Vector3 V(System.Numerics.Vector3 v) => new Vector3(v.X, v.Y, v.Z);

        private static void Part(List<Vector3> lines, CollisionPart part)
        {
            switch (part.Type)
            {
                case "box": Box(lines, V(part.Center), V(part.Half)); break;
                case "sphere": Ball(lines, V(part.Center), part.Radius); break;
                case "capsule": Tube(lines, V(part.Center), part.Radius, part.Height); break;
                default:
                {
                    var points = new List<Vector3>(); foreach (var p in part.Points) points.Add(V(p));
                    if (ConvexHull.Of(points) is not { } hull) break;
                    for (var t = 0; t + 2 < hull.Indices.Count; t += 3)
                        for (var e = 0; e < 3; e++) { int a = hull.Indices[t + e], b = hull.Indices[t + (e + 1) % 3]; if (a < b) { lines.Add(hull.Points[a]); lines.Add(hull.Points[b]); } }
                    break;
                }
            }
        }

        public static void Box(List<Vector3> lines, Vector3 centre, Vector3 half)
        {
            Vector3 Corner(int i) => centre + new Vector3((i & 1) == 0 ? -half.x : half.x, (i & 2) == 0 ? -half.y : half.y, (i & 4) == 0 ? -half.z : half.z);
            for (var i = 0; i < 8; i++) foreach (var bit in new[] { 1, 2, 4 }) if ((i & bit) == 0) { lines.Add(Corner(i)); lines.Add(Corner(i | bit)); }
        }

        public static void Ring(List<Vector3> lines, Vector3 centre, Vector3 a, Vector3 b, int steps = 24)
        {
            for (var i = 0; i < steps; i++) { float from = i / (float)steps * Mathf.PI * 2f, to = (i + 1) / (float)steps * Mathf.PI * 2f; lines.Add(centre + a * Mathf.Cos(from) + b * Mathf.Sin(from)); lines.Add(centre + a * Mathf.Cos(to) + b * Mathf.Sin(to)); }
        }

        public static void Ball(List<Vector3> lines, Vector3 centre, float radius)
        {
            Ring(lines, centre, Vector3.right * radius, Vector3.up * radius); Ring(lines, centre, Vector3.right * radius, Vector3.forward * radius); Ring(lines, centre, Vector3.forward * radius, Vector3.up * radius);
        }

        /// <summary>A cylinder (or a capsule: the same lines, which tell where it stands) standing on its height.</summary>
        public static void Tube(List<Vector3> lines, Vector3 centre, float radius, float height)
        {
            var up = Vector3.up * (height / 2f); Ring(lines, centre + up, Vector3.right * radius, Vector3.forward * radius); Ring(lines, centre - up, Vector3.right * radius, Vector3.forward * radius);
            for (var i = 0; i < 4; i++) { var side = Quaternion.Euler(0f, i * 90f, 0f) * Vector3.right * radius; lines.Add(centre - up + side); lines.Add(centre + up + side); }
        }
    }
}
