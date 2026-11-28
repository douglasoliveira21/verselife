#nullable enable
using System.Collections.Generic;
using UnityEngine;

namespace LifeVerse.Unity.Models
{
    /// <summary>The smallest convex solid that holds a set of points (quickhull): what a "convex" collision of a model is.</summary>
    public static class ConvexHull
    {
        public sealed class Result
        {
            public readonly List<Vector3> Points = new List<Vector3>(); public readonly List<int> Indices = new List<int>();
            public int Triangles => Indices.Count / 3;
        }

        private sealed class Face
        {
            public int A, B, C; public Vector3 Normal; public float Offset; public bool Gone; public List<int> Outside = new List<int>();
            public float Distance(Vector3 p) => Vector3.Dot(Normal, p) - Offset;
        }

        /// <summary>The hull, or null when the points do not enclose a volume (fewer than four, or all on one plane).</summary>
        public static Result? Of(IReadOnlyList<Vector3> points)
        {
            var n = points.Count; if (n < 4) return null;
            Vector3 min = points[0], max = points[0]; foreach (var p in points) { min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
            var span = Mathf.Max(max.x - min.x, Mathf.Max(max.y - min.y, max.z - min.z)); if (span <= 0f) return null; var tolerance = span * 1e-5f;

            // a first solid of four points far from each other
            int first = 0, second = 0; var extremes = new int[6];
            for (var i = 0; i < n; i++) { var p = points[i]; for (var axis = 0; axis < 3; axis++) { if (p[axis] < points[extremes[axis * 2]][axis]) extremes[axis * 2] = i; if (p[axis] > points[extremes[axis * 2 + 1]][axis]) extremes[axis * 2 + 1] = i; } }
            var best = -1f; foreach (var a in extremes) foreach (var b in extremes) { var d = (points[a] - points[b]).sqrMagnitude; if (d > best) { best = d; first = a; second = b; } }
            var line = (points[second] - points[first]).normalized; var third = -1; best = tolerance;
            for (var i = 0; i < n; i++) { var d = Vector3.Cross(points[i] - points[first], line).magnitude; if (d > best) { best = d; third = i; } }
            if (third < 0) return null;
            var plane = Vector3.Cross(points[second] - points[first], points[third] - points[first]).normalized; var fourth = -1; best = tolerance;
            for (var i = 0; i < n; i++) { var d = Mathf.Abs(Vector3.Dot(points[i] - points[first], plane)); if (d > best) { best = d; fourth = i; } }
            if (fourth < 0) return null;
            var inside = (points[first] + points[second] + points[third] + points[fourth]) / 4f;

            var faces = new List<Face>(); var edges = new Dictionary<(int, int), Face>();
            Face Make(int a, int b, int c)
            {
                var normal = Vector3.Cross(points[b] - points[a], points[c] - points[a]); var length = normal.magnitude; normal = length > 0f ? normal / length : Vector3.zero;
                if (Vector3.Dot(normal, points[a] - inside) < 0f) { (b, c) = (c, b); normal = -normal; }
                var face = new Face { A = a, B = b, C = c, Normal = normal, Offset = Vector3.Dot(normal, points[a]) };
                faces.Add(face); edges[(a, b)] = face; edges[(b, c)] = face; edges[(c, a)] = face; return face;
            }
            Make(first, second, third); Make(first, second, fourth); Make(first, third, fourth); Make(second, third, fourth);
            for (var i = 0; i < n; i++)
            {
                if (i == first || i == second || i == third || i == fourth) continue;
                foreach (var face in faces) if (face.Distance(points[i]) > tolerance) { face.Outside.Add(i); break; }
            }

            var pending = new Stack<Face>(faces); var steps = 0;
            while (pending.Count > 0 && steps++ < n * 2 + 64)
            {
                var face = pending.Pop(); if (face.Gone || face.Outside.Count == 0) continue;
                var apex = face.Outside[0]; var far = face.Distance(points[apex]); foreach (var i in face.Outside) { var d = face.Distance(points[i]); if (d > far) { far = d; apex = i; } }
                // every face the new point sees, found by walking across edges, and the rim around them
                var seen = new List<Face> { face }; face.Gone = true; var rim = new List<(int, int)>();
                for (var at = 0; at < seen.Count; at++)
                {
                    var f = seen[at];
                    foreach (var (a, b) in new[] { (f.A, f.B), (f.B, f.C), (f.C, f.A) })
                    {
                        if (!edges.TryGetValue((b, a), out var next)) { rim.Add((a, b)); continue; }
                        if (next.Gone) continue;
                        if (next.Distance(points[apex]) > tolerance) { next.Gone = true; seen.Add(next); } else rim.Add((a, b));
                    }
                }
                var orphans = new List<int>(); foreach (var f in seen) { orphans.AddRange(f.Outside); foreach (var edge in new[] { (f.A, f.B), (f.B, f.C), (f.C, f.A) }) if (edges.TryGetValue(edge, out var owner) && owner == f) edges.Remove(edge); }
                var added = new List<Face>(); foreach (var (a, b) in rim) added.Add(Make(a, b, apex));
                foreach (var i in orphans) { if (i == apex) continue; foreach (var f in added) if (f.Distance(points[i]) > tolerance) { f.Outside.Add(i); break; } }
                foreach (var f in added) pending.Push(f);
            }

            var result = new Result(); var map = new Dictionary<int, int>();
            foreach (var f in faces)
            {
                if (f.Gone) continue;
                foreach (var i in new[] { f.A, f.B, f.C }) { if (!map.TryGetValue(i, out var now)) { now = result.Points.Count; map[i] = now; result.Points.Add(points[i]); } result.Indices.Add(now); }
            }
            return result.Triangles >= 4 ? result : null;
        }
    }
}
