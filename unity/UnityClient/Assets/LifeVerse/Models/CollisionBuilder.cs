#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using LifeVerse.Shared.Building;
using UnityEngine;
using Numerics = System.Numerics;

namespace LifeVerse.Unity.Models
{
    /// <summary>
    /// Works out the collision shape of an imported model when it is sent (the island server does not load models, so the shape travels with the asset). The shape lives in the normalised space
    /// of the model (centred, longest side one metre): the object's scale then gives the real size. A model of several pieces becomes a compound of up to <see cref="CollisionGeometry.MaxParts"/> solids,
    /// each a box, a ball or a convex hull, so a chair keeps its gap under the seat instead of becoming a block.
    /// </summary>
    public static class CollisionBuilder
    {
        /// <summary>A hull this close to filling its bounding box counts as a box; points this evenly far from the centre count as a ball.</summary>
        private const float BoxFill = .9f, BallSpread = .06f;
        private const int SampleAbove = 20000;

        /// <summary>The shape for the collision chosen in the upload window, or null when there is none (<c>none</c>) or the model cannot give one.</summary>
        public static CollisionGeometry? Build(ModelScene scene, string choice)
        {
            if (choice == "none" || scene.Parts.Count == 0) return null;
            var size = scene.Size; var longest = Mathf.Max(size.x, Mathf.Max(size.y, size.z)); if (!(longest > 1e-6f)) return null;
            var centre = scene.Centre; var pieces = scene.Parts.Where(p => p.Positions.Length > 0).Select(p => p.Positions.Select(v => (v - centre) / longest).ToArray()).ToList();
            if (pieces.Count == 0) return null;
            var parts = new List<CollisionPart>();
            if (choice == "box") parts.Add(BoxOf(pieces.SelectMany(p => p).ToArray()));
            else if (choice == "convex" || pieces.Count == 1) { if (Solid(pieces.SelectMany(p => p).ToArray()) is { } one) parts.Add(one); }
            else parts.AddRange(Compound(pieces));
            return parts.Count == 0 ? null : new CollisionGeometry(parts, choice == "triangle" ? Hollow(scene, centre, longest) : null);
        }

        /// <summary>The model's own surface as small cubes (see <see cref="CollisionVoxels"/>): what lets an avatar walk through a door of an imported house. Only for the exact ("triangle") choice; null if there is no surface.</summary>
        public static CollisionVoxels? Hollow(ModelScene scene, Vector3 centre, float longest)
        {
            var triangles = new List<(Numerics.Vector3, Numerics.Vector3, Numerics.Vector3)>();
            Numerics.Vector3 At(Vector3 v) { var p = (v - centre) / longest; return new Numerics.Vector3(p.x, p.y, p.z); }
            foreach (var part in scene.Parts)
                for (var i = 0; i + 2 < part.Indices.Length; i += 3)
                {
                    int a = part.Indices[i], b = part.Indices[i + 1], c = part.Indices[i + 2]; if (a >= part.Positions.Length || b >= part.Positions.Length || c >= part.Positions.Length) continue;
                    triangles.Add((At(part.Positions[a]), At(part.Positions[b]), At(part.Positions[c])));
                }
            return CollisionVoxels.Of(triangles);
        }

        // the pieces, biggest first; what does not fit in the part limit is folded into the last solid
        private static IEnumerable<CollisionPart> Compound(List<Vector3[]> pieces)
        {
            var ordered = pieces.Select(p => (Points: p, Volume: Volume(p))).OrderByDescending(x => x.Volume).ToList();
            var keep = Math.Min(ordered.Count, CollisionGeometry.MaxParts);
            var solids = new List<CollisionPart>();
            for (var i = 0; i < keep; i++)
            {
                var points = i == keep - 1 && ordered.Count > keep ? ordered.Skip(i).SelectMany(x => x.Points).ToArray() : ordered[i].Points;
                if (Solid(points) is { } solid) solids.Add(solid);
            }
            return solids;
        }

        private static float Volume(Vector3[] points) { var (min, max) = Bounds(points); var d = max - min; return d.x * d.y * d.z; }

        private static (Vector3 Min, Vector3 Max) Bounds(Vector3[] points)
        {
            var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue); var max = -min;
            foreach (var p in points) { min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
            return (min, max);
        }

        private static Numerics.Vector3 N(Vector3 v) => new Numerics.Vector3(Clamp(v.x), Clamp(v.y), Clamp(v.z));
        private static float Clamp(float v) => Mathf.Clamp(v, -CollisionGeometry.MaxCoordinate, CollisionGeometry.MaxCoordinate);

        private static CollisionPart BoxOf(Vector3[] points)
        {
            var (min, max) = Bounds(points); var half = Vector3.Max((max - min) / 2f, Vector3.one * .005f);
            return CollisionPart.Box(N((min + max) / 2f), N(half));
        }

        /// <summary>One solid for a set of points: a box when it fills its bounds, a ball when it is round, otherwise its convex hull (at most 64 points).</summary>
        public static CollisionPart? Solid(Vector3[] points)
        {
            if (points.Length == 0) return null;
            var (min, max) = Bounds(points); var middle = (min + max) / 2f; var extent = max - min;
            var hull = ConvexHull.Of(Sample(points));
            if (hull == null) return BoxOf(points); // flat or thin: a thin box is all it can be
            var boundsVolume = extent.x * extent.y * extent.z;
            if (boundsVolume > 0f && HullVolume(hull) / boundsVolume >= BoxFill) return BoxOf(points);
            var radius = Mathf.Max(extent.x, Mathf.Max(extent.y, extent.z)) / 2f;
            if (extent.x > 0f && Mathf.Abs(extent.x - extent.y) < .08f * radius * 2f && Mathf.Abs(extent.x - extent.z) < .08f * radius * 2f && hull.Points.All(p => Mathf.Abs((p - middle).magnitude - radius) <= radius * BallSpread))
                return CollisionPart.Sphere(N(middle), Mathf.Max(.005f, radius));
            return CollisionPart.Hull(Reduce(hull.Points, CollisionGeometry.MaxHullPoints).Select(N).ToArray());
        }

        private static IReadOnlyList<Vector3> Sample(Vector3[] points)
        {
            if (points.Length <= SampleAbove) return points;
            var step = points.Length / SampleAbove + 1; var kept = new List<Vector3>(SampleAbove + 8);
            for (var i = 0; i < points.Length; i += step) kept.Add(points[i]);
            for (var axis = 0; axis < 3; axis++) { kept.Add(points.Aggregate((a, b) => a[axis] <= b[axis] ? a : b)); kept.Add(points.Aggregate((a, b) => a[axis] >= b[axis] ? a : b)); } // the extremes always stay
            return kept;
        }

        /// <summary>The volume inside a hull (sum of the tetrahedra its faces make with one of its points).</summary>
        public static float HullVolume(ConvexHull.Result hull)
        {
            var origin = hull.Points[0]; var volume = 0f;
            for (var i = 0; i + 2 < hull.Indices.Count; i += 3) volume += Mathf.Abs(Vector3.Dot(hull.Points[hull.Indices[i]] - origin, Vector3.Cross(hull.Points[hull.Indices[i + 1]] - origin, hull.Points[hull.Indices[i + 2]] - origin))) / 6f;
            return volume;
        }

        /// <summary>At most <paramref name="limit"/> of the points, picked so each is as far as possible from those already picked (the corners stay, the middles of flat faces go).</summary>
        public static List<Vector3> Reduce(IReadOnlyList<Vector3> points, int limit)
        {
            if (points.Count <= limit) return points.ToList();
            var middle = points.Aggregate(Vector3.zero, (a, b) => a + b) / points.Count;
            var chosen = new List<Vector3>(limit); var far = new float[points.Count];
            var first = 0; var best = -1f; for (var i = 0; i < points.Count; i++) { var d = (points[i] - middle).sqrMagnitude; if (d > best) { best = d; first = i; } }
            chosen.Add(points[first]); for (var i = 0; i < points.Count; i++) far[i] = (points[i] - points[first]).sqrMagnitude;
            while (chosen.Count < limit)
            {
                var next = 0; best = -1f; for (var i = 0; i < points.Count; i++) if (far[i] > best) { best = far[i]; next = i; }
                if (best <= 0f) break;
                chosen.Add(points[next]); for (var i = 0; i < points.Count; i++) far[i] = Mathf.Min(far[i], (points[i] - points[next]).sqrMagnitude);
            }
            return chosen;
        }
    }
}
