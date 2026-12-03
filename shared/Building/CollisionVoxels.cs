using System.Numerics;

namespace LifeVerse.Shared.Building;

/// <summary>
/// The hollow shape of an imported model for the people who walk on it: a grid of small cubes (voxels) over the model's cube (centred, longest side one metre), set where a surface of the model
/// passes. It is a shell, not a solid: the inside of a house stays empty, a door is a hole in the wall and a floor holds a person up. It is worked out when the model is sent (the island server does not load models),
/// kept as runs of cubes along the up axis of each column, and read the same way by the island (who decides where people can stand) and by the player's game (which predicts it), so the two agree.
/// </summary>
public sealed class CollisionVoxels
{
    public const int MinSize = 8, MaxSize = 64, DefaultSize = 48;
    /// <summary>The longest text of the runs (base 64), so the settings of one object stay a reasonable size.</summary>
    public const int MaxData = 48 * 1024;

    private readonly bool[] _cells;   // index (x * N + z) * N + y: a column is contiguous
    public int Size { get; }
    public int Count { get; }

    public CollisionVoxels(int size, bool[] cells)
    {
        Size = size; _cells = cells; var n = 0; foreach (var c in cells) if (c) n++; Count = n;
    }

    public bool this[int x, int y, int z] => (uint)x < (uint)Size && (uint)y < (uint)Size && (uint)z < (uint)Size && _cells[(x * Size + z) * Size + y];

    // ---- making them ----

    /// <summary>The shell of the triangles (in the normalised space of the model), with the finest grid whose runs still fit in <see cref="MaxData"/>.</summary>
    public static CollisionVoxels? Of(IReadOnlyList<(Vector3 A, Vector3 B, Vector3 C)> triangles, int size = DefaultSize)
    {
        if (triangles.Count == 0) return null;
        for (var n = Math.Clamp(size, MinSize, MaxSize); n >= MinSize; n -= n > 32 ? 8 : 8)
        {
            var voxels = Rasterise(triangles, n); if (voxels.Count == 0) return null;
            if (voxels.Encode().Length <= MaxData) return voxels;
        }
        return null;
    }

    public static CollisionVoxels Rasterise(IReadOnlyList<(Vector3 A, Vector3 B, Vector3 C)> triangles, int n)
    {
        var cells = new bool[n * n * n]; var cell = 1f / n; var half = new Vector3(cell / 2f);
        foreach (var (a, b, c) in triangles)
        {
            var lo = Vector3.Min(a, Vector3.Min(b, c)); var hi = Vector3.Max(a, Vector3.Max(b, c));
            int x0 = Index(lo.X, n), y0 = Index(lo.Y, n), z0 = Index(lo.Z, n), x1 = Index(hi.X, n), y1 = Index(hi.Y, n), z1 = Index(hi.Z, n);
            for (var x = x0; x <= x1; x++)
                for (var z = z0; z <= z1; z++)
                    for (var y = y0; y <= y1; y++)
                    {
                        var at = (x * n + z) * n + y; if (cells[at]) continue;
                        var centre = new Vector3(-.5f + (x + .5f) * cell, -.5f + (y + .5f) * cell, -.5f + (z + .5f) * cell);
                        if (Overlaps(centre, half, a, b, c)) cells[at] = true;
                    }
        }
        return new CollisionVoxels(n, cells);
    }

    private static int Index(float v, int n) => Math.Clamp((int)MathF.Floor((v + .5f) * n), 0, n - 1);

    /// <summary>Does a triangle touch a box? (The separating axis test: the box faces, the plane of the triangle and the nine edge products.)</summary>
    private static bool Overlaps(Vector3 centre, Vector3 half, Vector3 a0, Vector3 b0, Vector3 c0)
    {
        var a = a0 - centre; var b = b0 - centre; var c = c0 - centre;
        if (Math.Min(a.X, Math.Min(b.X, c.X)) > half.X || Math.Max(a.X, Math.Max(b.X, c.X)) < -half.X) return false;
        if (Math.Min(a.Y, Math.Min(b.Y, c.Y)) > half.Y || Math.Max(a.Y, Math.Max(b.Y, c.Y)) < -half.Y) return false;
        if (Math.Min(a.Z, Math.Min(b.Z, c.Z)) > half.Z || Math.Max(a.Z, Math.Max(b.Z, c.Z)) < -half.Z) return false;
        var e0 = b - a; var e1 = c - b; var e2 = a - c;
        var normal = Vector3.Cross(e0, e1);
        var r = half.X * MathF.Abs(normal.X) + half.Y * MathF.Abs(normal.Y) + half.Z * MathF.Abs(normal.Z);
        if (MathF.Abs(Vector3.Dot(normal, a)) > r) return false;
        foreach (var edge in new[] { e0, e1, e2 })
        {
            if (!Axis(new Vector3(0, -edge.Z, edge.Y), half, a, b, c)) return false;
            if (!Axis(new Vector3(edge.Z, 0, -edge.X), half, a, b, c)) return false;
            if (!Axis(new Vector3(-edge.Y, edge.X, 0), half, a, b, c)) return false;
        }
        return true;
    }

    private static bool Axis(Vector3 axis, Vector3 half, Vector3 a, Vector3 b, Vector3 c)
    {
        if (axis.LengthSquared() < 1e-12f) return true;
        float pa = Vector3.Dot(axis, a), pb = Vector3.Dot(axis, b), pc = Vector3.Dot(axis, c);
        var r = half.X * MathF.Abs(axis.X) + half.Y * MathF.Abs(axis.Y) + half.Z * MathF.Abs(axis.Z);
        return !(Math.Min(pa, Math.Min(pb, pc)) > r || Math.Max(pa, Math.Max(pb, pc)) < -r);
    }

    // ---- keeping them ----

    /// <summary>The runs, as text: for each column with something in it, its place (counted from the last one), how many runs and each run (counted from the end of the last, and its length), as variable-length numbers in base 64.</summary>
    public string Encode()
    {
        var bytes = new List<byte>(); var last = -1;
        for (var column = 0; column < Size * Size; column++)
        {
            var runs = new List<(int Start, int Length)>(); var y = 0;
            while (y < Size)
            {
                if (!_cells[column * Size + y]) { y++; continue; }
                var start = y; while (y < Size && _cells[column * Size + y]) y++;
                runs.Add((start, y - start));
            }
            if (runs.Count == 0) continue;
            Put(bytes, column - last - 1); last = column; Put(bytes, runs.Count);
            var end = 0; foreach (var (start, length) in runs) { Put(bytes, start - end); Put(bytes, length - 1); end = start + length; }
        }
        return Convert.ToBase64String(bytes.ToArray());
    }

    /// <summary>The voxels in a text made by <see cref="Encode"/>, or null when it is not one (every number is checked: it comes from anybody).</summary>
    public static CollisionVoxels? Decode(int size, string? text)
    {
        if (size is < MinSize or > MaxSize || string.IsNullOrEmpty(text) || text!.Length > MaxData) return null;
        byte[] bytes; try { bytes = Convert.FromBase64String(text); } catch (FormatException) { return null; }
        var cells = new bool[size * size * size]; var at = 0; var last = -1;
        while (at < bytes.Length)
        {
            if (!Take(bytes, ref at, out var gap) || !Take(bytes, ref at, out var runs)) return null;
            var column = (long)last + 1 + gap; if (column >= size * size || runs < 1 || runs > size) return null; last = (int)column;
            var end = 0;
            for (var i = 0; i < runs; i++)
            {
                if (!Take(bytes, ref at, out var skip) || !Take(bytes, ref at, out var extra)) return null;
                var start = (long)end + skip; var length = (long)extra + 1; if (start + length > size) return null;
                for (var y = (int)start; y < start + length; y++) cells[(int)column * size + y] = true;
                end = (int)(start + length);
            }
        }
        var voxels = new CollisionVoxels(size, cells); return voxels.Count == 0 ? null : voxels;
    }

    private static void Put(List<byte> bytes, int value) { var v = (uint)value; while (v >= 0x80) { bytes.Add((byte)(v | 0x80)); v >>= 7; } bytes.Add((byte)v); }

    private static bool Take(byte[] bytes, ref int at, out int value)
    {
        value = 0; var shift = 0;
        while (at < bytes.Length && shift <= 28) { var b = bytes[at++]; value |= (b & 0x7F) << shift; if ((b & 0x80) == 0) return value >= 0; shift += 7; }
        return false;
    }

    /// <summary>The cubes as a few boxes (the runs of a column are joined with the next column when they match), in the normalised space: for the physics, which wants solids and not a grid. Null when they would be more than <paramref name="limit"/>.</summary>
    public List<(Vector3 Centre, Vector3 Half)>? Boxes(int limit)
    {
        var cell = 1f / Size; var boxes = new List<(Vector3, Vector3)>(); var used = new bool[_cells.Length];
        for (var x = 0; x < Size; x++)
            for (var z = 0; z < Size; z++)
                for (var y = 0; y < Size; y++)
                {
                    var at = (x * Size + z) * Size + y; if (!_cells[at] || used[at]) continue;
                    var y1 = y; while (y1 + 1 < Size && _cells[(x * Size + z) * Size + y1 + 1] && !used[(x * Size + z) * Size + y1 + 1]) y1++;
                    var z1 = z; while (z1 + 1 < Size && RunIs(x, z1 + 1, y, y1, used)) z1++;
                    var x1 = x; while (x1 + 1 < Size && BlockIs(x1 + 1, z, z1, y, y1, used)) x1++;
                    for (var i = x; i <= x1; i++) for (var j = z; j <= z1; j++) for (var k = y; k <= y1; k++) used[(i * Size + j) * Size + k] = true;
                    boxes.Add((new Vector3(-.5f + (x + x1 + 1) / 2f * cell, -.5f + (y + y1 + 1) / 2f * cell, -.5f + (z + z1 + 1) / 2f * cell), new Vector3((x1 - x + 1) * cell / 2f, (y1 - y + 1) * cell / 2f, (z1 - z + 1) * cell / 2f)));
                    if (boxes.Count > limit) return null;
                }
        return boxes;
    }

    private bool RunIs(int x, int z, int y0, int y1, bool[] used) { for (var y = y0; y <= y1; y++) { var at = (x * Size + z) * Size + y; if (!_cells[at] || used[at]) return false; } return true; }
    private bool BlockIs(int x, int z0, int z1, int y0, int y1, bool[] used) { for (var z = z0; z <= z1; z++) if (!RunIs(x, z, y0, y1, used)) return false; return true; }

    // ---- decoded once ----

    private static readonly Dictionary<string, CollisionVoxels?> Known = new();

    /// <summary>The voxels of a text, decoded once (objects of the same model share the text, and the world looks at them again at every change).</summary>
    public static CollisionVoxels? Cached(int size, string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        var key = size + ":" + text;
        lock (Known)
        {
            if (Known.TryGetValue(key, out var found)) return found;
            var made = Decode(size, text); if (Known.Count > 64) Known.Clear(); Known[key] = made; return made;
        }
    }
}
