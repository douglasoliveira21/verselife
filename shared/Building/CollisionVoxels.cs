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
    // for the top cube of each run: where the surface really is inside it, from its bottom (0) to its top (255); null when the text did not say (the whole cube then)
    private readonly byte[]? _tops;
    public int Size { get; }
    public int Count { get; }
    /// <summary>Whether the real height of the surfaces is known (models sent since it was added); otherwise a surface is the top of its cube.</summary>
    public bool HasTops => _tops is not null;

    public CollisionVoxels(int size, bool[] cells, byte[]? tops = null)
    {
        Size = size; _cells = cells; _tops = tops is not null && tops.Length == cells.Length ? tops : null; var n = 0; foreach (var c in cells) if (c) n++; Count = n;
    }

    public bool this[int x, int y, int z] => (uint)x < (uint)Size && (uint)y < (uint)Size && (uint)z < (uint)Size && _cells[(x * Size + z) * Size + y];

    /// <summary>
    /// How high in the cube (0 its bottom, 1 its top) the surface a person stands on is: a cube only says a surface passes through it, so a floor would be up to a whole cube higher than it is
    /// (people seemed to float). Known for the top cube of a run; 1 elsewhere or when the model was sent before this was kept.
    /// </summary>
    public float Top(int x, int y, int z) => _tops is null || !this[x, y, z] ? 1f : _tops[(x * Size + z) * Size + y] / 255f;

    // ---- making them ----

    /// <summary>The shell of the triangles (in the normalised space of the model), with the finest grid whose runs still fit in <see cref="MaxData"/>.</summary>
    public static CollisionVoxels? Of(IReadOnlyList<(Vector3 A, Vector3 B, Vector3 C)> triangles, int size = DefaultSize)
    {
        if (triangles.Count == 0) return null;
        for (var n = Math.Clamp(size, MinSize, MaxSize); n >= MinSize; n -= n > 32 ? 8 : 8)
        {
            var voxels = Rasterise(triangles, n); if (voxels.Count == 0) return null;
            if (voxels.Encode().Length <= MaxData && (voxels.EncodeTops()?.Length ?? 0) <= MaxData) return voxels;
        }
        return null;
    }

    /// <summary>
    /// The cubes the triangles touch. A surface that lies exactly on a line of the grid (the flat top of a box often does) touches the cubes on both sides; without a hair of tolerance
    /// rounding dropped it from both, and people fell through floors and roofs. For each cube it also keeps how high in it the surface is under the middle of its column (see <see cref="Top"/>).
    /// </summary>
    public static CollisionVoxels Rasterise(IReadOnlyList<(Vector3 A, Vector3 B, Vector3 C)> triangles, int n)
    {
        var cells = new bool[n * n * n]; var heights = new float[n * n * n]; var cell = 1f / n; var slack = cell * 1e-3f; var half = new Vector3(cell / 2f + slack);
        foreach (var (a, b, c) in triangles)
        {
            var lo = Vector3.Min(a, Vector3.Min(b, c)) - new Vector3(slack); var hi = Vector3.Max(a, Vector3.Max(b, c)) + new Vector3(slack);
            int x0 = Index(lo.X, n), y0 = Index(lo.Y, n), z0 = Index(lo.Z, n), x1 = Index(hi.X, n), y1 = Index(hi.Y, n), z1 = Index(hi.Z, n);
            for (var x = x0; x <= x1; x++)
                for (var z = z0; z <= z1; z++)
                    for (var y = y0; y <= y1; y++)
                    {
                        var centre = new Vector3(-.5f + (x + .5f) * cell, -.5f + (y + .5f) * cell, -.5f + (z + .5f) * cell);
                        if (!Overlaps(centre, half, a, b, c)) continue;
                        var at = (x * n + z) * n + y; var bottom = centre.Y - cell / 2f;
                        var h = Math.Clamp((SurfaceAt(a, b, c, centre.X, centre.Z) ?? MathF.Max(a.Y, MathF.Max(b.Y, c.Y))) - bottom, 0f, cell);
                        if (!cells[at] || h > heights[at]) heights[at] = h;
                        cells[at] = true;
                    }
        }
        var tops = new byte[cells.Length];
        for (var i = 0; i < cells.Length; i++) tops[i] = cells[i] ? (byte)MathF.Round(Math.Clamp(heights[i] / cell, 0f, 1f) * 255f) : (byte)0;
        // inside a run the surface goes on into the cube above: only the top cube of a run keeps its height
        for (var column = 0; column < n * n; column++) for (var y = 0; y + 1 < n; y++) if (cells[column * n + y] && cells[column * n + y + 1]) tops[column * n + y] = 255;
        return new CollisionVoxels(n, cells, tops);
    }

    /// <summary>The height of the triangle straight above or below (x, z), or null when (x, z) is not over it (or it stands on edge).</summary>
    private static float? SurfaceAt(Vector3 a, Vector3 b, Vector3 c, float x, float z)
    {
        float d = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z); if (MathF.Abs(d) < 1e-12f) return null;
        float u = ((b.Z - c.Z) * (x - c.X) + (c.X - b.X) * (z - c.Z)) / d, v = ((c.Z - a.Z) * (x - c.X) + (a.X - c.X) * (z - c.Z)) / d, w = 1f - u - v;
        const float edge = -1e-4f; if (u < edge || v < edge || w < edge) return null;
        return u * a.Y + v * b.Y + w * c.Y;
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

    /// <summary>The height of the surface in the top cube of each run, one byte per run in the order of <see cref="Encode"/> (base 64); null when it is not known.</summary>
    public string? EncodeTops()
    {
        if (_tops is null) return null; var bytes = new List<byte>();
        for (var column = 0; column < Size * Size; column++)
            for (var y = 0; y < Size; y++)
                if (_cells[column * Size + y] && (y + 1 == Size || !_cells[column * Size + y + 1])) bytes.Add(_tops[column * Size + y]);
        return Convert.ToBase64String(bytes.ToArray());
    }

    /// <summary>The voxels in a text made by <see cref="Encode"/>, with the heights of <see cref="EncodeTops"/> when given, or null when it is not one (every number is checked: it comes from anybody).
    /// Heights that do not match the runs are left out (the cubes still count).</summary>
    public static CollisionVoxels? Decode(int size, string? text, string? topsText)
    {
        var voxels = Decode(size, text); if (voxels is null || string.IsNullOrEmpty(topsText) || topsText!.Length > MaxData) return voxels;
        byte[] given; try { given = Convert.FromBase64String(topsText); } catch (FormatException) { return voxels; }
        var tops = new byte[voxels._cells.Length]; Array.Fill(tops, (byte)255); var at = 0;
        for (var column = 0; column < size * size; column++)
            for (var y = 0; y < size; y++)
                if (voxels._cells[column * size + y] && (y + 1 == size || !voxels._cells[column * size + y + 1])) { if (at >= given.Length) return voxels; tops[column * size + y] = given[at++]; }
        return at == given.Length ? new CollisionVoxels(size, voxels._cells, tops) : voxels;
    }

    /// <summary>Whether a text of heights matches these runs (one byte per run).</summary>
    public bool TopsFit(string? topsText)
    {
        if (string.IsNullOrEmpty(topsText)) return true; if (topsText!.Length > MaxData) return false;
        try { var runs = 0; for (var column = 0; column < Size * Size; column++) for (var y = 0; y < Size; y++) if (_cells[column * Size + y] && (y + 1 == Size || !_cells[column * Size + y + 1])) runs++; return Convert.FromBase64String(topsText).Length == runs; }
        catch (FormatException) { return false; }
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
    public static CollisionVoxels? Cached(int size, string? text, string? tops = null)
    {
        if (string.IsNullOrEmpty(text)) return null;
        var key = size + ":" + text + "|" + tops;
        lock (Known)
        {
            if (Known.TryGetValue(key, out var found)) return found;
            var made = Decode(size, text, tops); if (Known.Count > 64) Known.Clear(); Known[key] = made; return made;
        }
    }
}
