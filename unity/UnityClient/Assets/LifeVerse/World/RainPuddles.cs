using System.Collections.Generic;
using LifeVerse.Shared.Terrain;
using UnityEngine;

namespace LifeVerse.Unity.World
{
    /// <summary>
    /// The puddles of a wet island: dark, almost mirror-smooth water lying on flat ground around the camera.
    /// - **Where:** the island is cut into squares of <see cref="Cell"/> metres. Some squares have a puddle, chosen from the island and the square, so a puddle is always in
    ///   the same place for everybody and when one comes back. A puddle needs flat, dry land: not a slope and not under the sea.
    /// - **Shape:** each puddle has its own size, turn and one of four shapes. Its surface follows the ground a little above it.
    /// - **Count:** at most <see cref="Max"/> are shown, the nearest ones, within <see cref="Reach"/> metres. They are laid out again only when the camera has moved a few metres or the ground changed.
    /// - **Fade:** they appear as the ground gets wet and go as it dries.
    /// </summary>
    public sealed class RainPuddles : MonoBehaviour
    {
        public const float Cell = 6.5f, Reach = 46f, Chance = .36f;
        public const int Max = 64, Grid = 9;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private sealed class Puddle { public GameObject Host; public Mesh Mesh; public MeshRenderer Renderer; public long Key = long.MinValue; public Vector3 Centre; }
        private readonly List<Puddle> _pool = new List<Puddle>();
        private Material _material; private Color _base; private Vector3 _laidAt = new Vector3(float.NaN, 0f, 0f); private TerrainView _ground; private bool _groundChanged; private int _seed; private float _shownAmount = -1f;

        /// <summary>Puddles on the screen now (for the checks).</summary>
        public int Shown { get; private set; }
        /// <summary>The centres of the puddles shown, in the scene (for the checks).</summary>
        public IEnumerable<Vector3> Centres { get { foreach (var p in _pool) if (p.Host.activeSelf) yield return p.Centre; } }
        public float Amount => Mathf.Max(0f, _shownAmount);

        /// <summary>One frame: <paramref name="amount"/> (0 to 1) is how much the puddles show; at 0 none is drawn and nothing is laid out.</summary>
        public void Tick(Vector3 camera, TerrainView ground, float amount, int seed)
        {
            if (ground != _ground) { if (_ground != null) _ground.Changed -= OnGround; _ground = ground; if (_ground != null) _ground.Changed += OnGround; _groundChanged = true; }
            if (ground == null || ground.Map == null || amount <= .001f) { if (Shown > 0) Hide(); _shownAmount = 0f; return; }
            if (_material == null) { var prototype = Resources.Load<Material>("LifeVerse/PuddleMaterial"); if (prototype == null) return; _material = new Material(prototype); _base = _material.GetColor(BaseColorId); }
            if (!Mathf.Approximately(amount, _shownAmount)) { _shownAmount = amount; _material.SetColor(BaseColorId, new Color(_base.r, _base.g, _base.b, _base.a * amount)); }
            var flat = new Vector3(camera.x, 0f, camera.z);
            if (_groundChanged || seed != _seed || float.IsNaN(_laidAt.x) || (flat - _laidAt).sqrMagnitude > 16f) { var again = _groundChanged || seed != _seed; _seed = seed; _groundChanged = false; _laidAt = flat; Layout(ground.Map, GameSpace.ToGame(camera), again); }
        }

        private void OnGround() => _groundChanged = true;

        private void Hide() { foreach (var p in _pool) { p.Host.SetActive(false); p.Key = long.MinValue; } Shown = 0; _laidAt = new Vector3(float.NaN, 0f, 0f); }

        /// <summary>Whether the square (<paramref name="ix"/>, <paramref name="iz"/>) of an island has a puddle, and its place (game metres), size, turn and shape.</summary>
        public static bool Candidate(TerrainMap map, int ix, int iz, int seed, out Vector2 centre, out float radius, out float angle, out int shape)
        {
            var h = Hash(ix, iz, seed); centre = default; radius = 0f; angle = 0f; shape = 0;
            if (Unit(h, 0) >= Chance) return false;
            centre = new Vector2((ix + .2f + .6f * Unit(h, 1)) * Cell, (iz + .2f + .6f * Unit(h, 2)) * Cell); radius = .8f + 1.9f * Unit(h, 3) * Unit(h, 3); angle = Unit(h, 4) * 360f; shape = (int)(Unit(h, 5) * 4f) & 3;
            if (Mathf.Abs(centre.x) > map.HalfExtent - radius - 1f || Mathf.Abs(centre.y) > map.HalfExtent - radius - 1f) return false;
            float low = float.MaxValue, high = float.MinValue;
            for (var k = 0; k < 9; k++)
            {
                var a = k * Mathf.PI * 2f / 8f; var r = k == 8 ? 0f : radius; var y = map.SampleHeight(centre.x + Mathf.Cos(a) * r, centre.y + Mathf.Sin(a) * r);
                low = Mathf.Min(low, y); high = Mathf.Max(high, y);
            }
            return low > map.SeaLevel + .15f && high - low < .05f + .035f * radius;   // flat, dry land: water gathers there
        }

        private void Layout(TerrainMap map, Vector3 at, bool again)
        {
            var found = new List<(long Key, Vector2 Centre, float Radius, float Angle, int Shape, float Distance)>();
            var reach = Mathf.CeilToInt(Reach / Cell); var cx = Mathf.FloorToInt(at.x / Cell); var cz = Mathf.FloorToInt(at.z / Cell);
            for (var iz = cz - reach; iz <= cz + reach; iz++)
                for (var ix = cx - reach; ix <= cx + reach; ix++)
                {
                    if (!Candidate(map, ix, iz, _seed, out var centre, out var radius, out var angle, out var shape)) continue;
                    var d = Vector2.Distance(centre, new Vector2(at.x, at.z)); if (d > Reach) continue;
                    found.Add((((long)ix << 32) ^ (uint)iz, centre, radius, angle, shape, d));
                }
            found.Sort((a, b) => a.Distance.CompareTo(b.Distance)); if (found.Count > Max) found.RemoveRange(Max, found.Count - Max);
            var wanted = new HashSet<long>(); foreach (var f in found) wanted.Add(f.Key);
            var have = new HashSet<long>(); var free = new List<Puddle>();
            foreach (var p in _pool) { if (wanted.Contains(p.Key) && !again) have.Add(p.Key); else { p.Key = long.MinValue; p.Host.SetActive(false); free.Add(p); } }
            foreach (var f in found)
            {
                if (have.Contains(f.Key)) continue;
                Puddle puddle; if (free.Count > 0) { puddle = free[free.Count - 1]; free.RemoveAt(free.Count - 1); } else { puddle = Make(); _pool.Add(puddle); }
                Shape(puddle, map, f.Centre, f.Radius, f.Angle, f.Shape); puddle.Key = f.Key; puddle.Host.SetActive(true);
            }
            Shown = found.Count;
        }

        private Puddle Make()
        {
            var host = new GameObject("Puddle"); host.transform.SetParent(transform, false);
            var mesh = new Mesh { name = "Puddle" }; host.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = host.AddComponent<MeshRenderer>(); renderer.sharedMaterial = _material; renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return new Puddle { Host = host, Mesh = mesh, Renderer = renderer };
        }

        /// <summary>A small grid over the puddle's square that follows the ground 1.5 cm above it, with the puddle's shape (a quarter of the picture) on it.</summary>
        private static void Shape(Puddle puddle, TerrainMap map, Vector2 centre, float radius, float angle, int shape)
        {
            var vertices = new Vector3[Grid * Grid]; var uv = new Vector2[vertices.Length]; var normals = new Vector3[vertices.Length];
            var turn = Quaternion.Euler(0f, angle, 0f); var offset = new Vector2((shape & 1) * .5f, (shape >> 1) * .5f);
            for (var j = 0; j < Grid; j++)
                for (var i = 0; i < Grid; i++)
                {
                    var u = i / (Grid - 1f); var v = j / (Grid - 1f); var local = turn * new Vector3((u * 2f - 1f) * radius, 0f, (v * 2f - 1f) * radius);
                    var x = centre.x + local.x; var z = centre.y + local.z;
                    vertices[j * Grid + i] = GameSpace.ToUnity(x, map.SampleHeight(x, z) + .015f, z); normals[j * Grid + i] = Vector3.up; uv[j * Grid + i] = offset + new Vector2(u, v) * .5f;
                }
            var indices = new int[(Grid - 1) * (Grid - 1) * 6]; var n = 0;
            for (var j = 0; j < Grid - 1; j++)
                for (var i = 0; i < Grid - 1; i++)
                {
                    var a = j * Grid + i;   // the game's z is flipped on screen, so this order faces up in Unity
                    indices[n++] = a; indices[n++] = a + 1; indices[n++] = a + Grid; indices[n++] = a + 1; indices[n++] = a + Grid + 1; indices[n++] = a + Grid;
                }
            var mesh = puddle.Mesh; mesh.Clear(); mesh.vertices = vertices; mesh.normals = normals; mesh.uv = uv; mesh.triangles = indices; mesh.RecalculateBounds(); mesh.RecalculateTangents();
            puddle.Centre = GameSpace.ToUnity(centre.x, map.SampleHeight(centre.x, centre.y), centre.y);
        }

        private static ulong Hash(int ix, int iz, int seed)
        {
            var h = 14695981039346656037UL; void Add(int value) { for (var b = 0; b < 4; b++) { h ^= (byte)(value >> (8 * b)); h *= 1099511628211UL; } }
            Add(ix); Add(iz); Add(seed); h ^= h >> 33; h *= 0xff51afd7ed558ccdUL; h ^= h >> 33; return h;
        }

        /// <summary>A number from 0 to 1 out of part <paramref name="part"/> of the hash.</summary>
        private static float Unit(ulong h, int part) { var x = h * (0x9E3779B97F4A7C15UL * (ulong)(part + 1)); x ^= x >> 29; x *= 0xbf58476d1ce4e5b9UL; x ^= x >> 32; return (x & 0xFFFFFF) / (float)0x1000000; }

        private void OnDestroy()
        {
            if (_ground != null) _ground.Changed -= OnGround;
            foreach (var p in _pool) if (p.Mesh != null) Destroy(p.Mesh);
            if (_material != null) Destroy(_material);
        }
    }
}
