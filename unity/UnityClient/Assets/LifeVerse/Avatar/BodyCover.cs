using System.Collections.Generic;
using UnityEngine;

namespace LifeVerse.Unity.Avatar
{
    /// <summary>
    /// Which triangles of the skin a garment covers, measured at rest: a point of the skin is covered when a triangle of the garment lies right over (or just under) it, within
    /// <c>reach</c> along the garment's normal and inside the triangle seen from there. A triangle of the skin is hidden only when its three corners are covered, so the skin at the
    /// edge of a sleeve or a collar stays (the edge of the cloth hides the seam) and a garment that is far from the body hides nothing.
    /// </summary>
    public static class BodyCover
    {
        private struct Face { public Vector3 A, B, C, Normal; }

        /// <summary>For each triangle of <paramref name="skinTriangles"/> (3 indices each) whether all its corners are under <paramref name="cloth"/> (a list of triangles, 3 points each).</summary>
        public static bool[] Covered(Vector3[] skin, int[] skinTriangles, IReadOnlyList<Vector3> cloth, float reach) => Covered(skin, null, skinTriangles, cloth, reach, 0f, 0f);

        /// <summary>
        /// As above, and also (when the skin's normals are given) a point is covered when the cloth crosses the line out of the skin along its normal within <paramref name="outward"/>
        /// (loose cloth: a wide sleeve, trousers, a tunic away from the waist), or behind the skin within <paramref name="inward"/> (a body fuller than the one the garment was made on
        /// pokes through it: the muscles of a strong body through a shirt cut for a slim one).
        /// </summary>
        public static bool[] Covered(Vector3[] skin, Vector3[] normals, int[] skinTriangles, IReadOnlyList<Vector3> cloth, float reach, float outward, float inward)
        {
            if (normals == null || normals.Length != skin.Length) outward = inward = 0f;
            var hidden = new bool[skinTriangles.Length / 3]; if (cloth.Count < 3 || skin.Length == 0 || reach <= 0f) return hidden;
            var cell = reach * 2f; var grid = new Dictionary<Vector3Int, List<Face>>();
            Vector3Int Key(Vector3 p) => new Vector3Int(Mathf.FloorToInt(p.x / cell), Mathf.FloorToInt(p.y / cell), Mathf.FloorToInt(p.z / cell));
            for (var t = 0; t + 2 < cloth.Count; t += 3)
            {
                var face = new Face { A = cloth[t], B = cloth[t + 1], C = cloth[t + 2] }; var n = Vector3.Cross(face.B - face.A, face.C - face.A);
                if (n.sqrMagnitude < 1e-14f) continue; face.Normal = n.normalized;
                var min = Key(Vector3.Min(face.A, Vector3.Min(face.B, face.C)) - Vector3.one * reach); var max = Key(Vector3.Max(face.A, Vector3.Max(face.B, face.C)) + Vector3.one * reach);   // the line out of the skin is walked cell by cell, so the faces need no wider margin
                if ((long)(max.x - min.x + 1) * (max.y - min.y + 1) * (max.z - min.z + 1) > 4096) continue;   // a sheet far bigger than a body part: not a garment over the skin
                for (var x = min.x; x <= max.x; x++) for (var y = min.y; y <= max.y; y++) for (var z = min.z; z <= max.z; z++)
                {
                    var key = new Vector3Int(x, y, z); if (!grid.TryGetValue(key, out var list)) grid[key] = list = new List<Face>(); list.Add(face);
                }
            }
            var under = new sbyte[skin.Length];   // 0 not asked yet, 1 covered, -1 bare
            bool Under(int v)
            {
                if (under[v] != 0) return under[v] > 0; var p = skin[v]; var covered = false;
                if (grid.TryGetValue(Key(p), out var faces))
                    foreach (var f in faces)
                    {
                        var d = Vector3.Dot(p - f.A, f.Normal); if (Mathf.Abs(d) > reach) continue;
                        if (Inside(p - d * f.Normal, f)) { covered = true; break; }
                    }
                if (!covered && (outward > 0f || inward > 0f) && normals[v].sqrMagnitude > 1e-8f)
                {
                    var n = normals[v].normalized; var seen = new HashSet<Vector3Int>();
                    for (var s = -inward; s <= outward + cell * .5f && !covered; s += cell * .5f)
                    {
                        var key = Key(p + n * Mathf.Min(s, outward)); if (!seen.Add(key) || !grid.TryGetValue(key, out var along)) continue;
                        foreach (var f in along) if (Crosses(p, n, -inward, outward, f)) { covered = true; break; }
                    }
                }
                under[v] = covered ? (sbyte)1 : (sbyte)-1; return covered;
            }
            for (var t = 0; t < hidden.Length; t++) hidden[t] = Under(skinTriangles[t * 3]) && Under(skinTriangles[t * 3 + 1]) && Under(skinTriangles[t * 3 + 2]);
            return hidden;
        }

        // the line through the point along its normal meets the face between from and to (negative: behind the skin)
        private static bool Crosses(Vector3 origin, Vector3 direction, float from, float to, Face f)
        {
            var denominator = Vector3.Dot(direction, f.Normal); if (Mathf.Abs(denominator) < 1e-6f) return false;
            var t = Vector3.Dot(f.A - origin, f.Normal) / denominator; return t >= from && t <= to && Inside(origin + direction * t, f);
        }

        // the point (already on the plane of the face) falls inside the triangle, with a hair of tolerance so the shared edges of two faces leave no gap
        private static bool Inside(Vector3 q, Face f)
        {
            Vector3 v0 = f.B - f.A, v1 = f.C - f.A, v2 = q - f.A;
            float d00 = Vector3.Dot(v0, v0), d01 = Vector3.Dot(v0, v1), d11 = Vector3.Dot(v1, v1), d20 = Vector3.Dot(v2, v0), d21 = Vector3.Dot(v2, v1); var den = d00 * d11 - d01 * d01;
            if (Mathf.Abs(den) < 1e-20f) return false;
            float b = (d11 * d20 - d01 * d21) / den, c = (d00 * d21 - d01 * d20) / den; const float slack = -.02f;
            return b >= slack && c >= slack && b + c <= 1f - slack;
        }
    }
}
