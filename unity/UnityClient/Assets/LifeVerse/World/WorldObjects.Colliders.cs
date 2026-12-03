using System;
using System.Collections.Generic;
using System.Linq;
using LifeVerse.Shared.Building;
using UnityEngine;
using UnityEngine.Rendering;

namespace LifeVerse.Unity.World
{
    /// <summary>The build editor can draw the solid each object has for the island's physics (see <see cref="ColliderWires"/>) over the object, seen through it, for the objects it asks for.</summary>
    public sealed partial class WorldObjects
    {
        private sealed class Wire { public GameObject Object; public Mesh Mesh; public string Key = ""; }
        private readonly Dictionary<Guid, Wire> _wires = new Dictionary<Guid, Wire>();
        private readonly Dictionary<ColliderWires.Kind, Material> _wireInks = new Dictionary<ColliderWires.Kind, Material>();

        /// <summary>How many objects have their solid drawn now.</summary>
        public int ColliderViews => _wires.Count;

        /// <summary>Draws the solids of exactly these objects (and takes the drawing off any other). An empty list clears all of them.</summary>
        public void ShowColliders(IEnumerable<Guid> ids)
        {
            var wanted = new HashSet<Guid>(ids ?? Array.Empty<Guid>());
            foreach (var gone in _wires.Keys.Where(id => !wanted.Contains(id) || !_objects.ContainsKey(id)).ToList()) DropWire(gone);
            foreach (var id in wanted)
            {
                if (!_objects.TryGetValue(id, out var entry) || entry.State == null || entry.Object == null) continue;
                var key = entry.State.PrimitiveType + "|" + entry.State.PhysicsJson;
                if (_wires.TryGetValue(id, out var have) && have.Key == key && have.Object != null) continue;
                DropWire(id);
                var lines = ColliderWires.Build(entry.State.PrimitiveType, entry.State.PhysicsJson); if (lines.Count == 0) continue;
                var kind = ColliderWires.KindOf(PhysicsRules.Read(entry.State.PhysicsJson));
                var mesh = new Mesh { name = "Collider wires", indexFormat = IndexFormat.UInt32 }; mesh.SetVertices(lines); mesh.SetIndices(Enumerable.Range(0, lines.Count).ToArray(), MeshTopology.Lines, 0); mesh.RecalculateBounds();
                var view = new GameObject("Collider wires"); view.transform.SetParent(entry.Object.transform, false); view.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = view.AddComponent<MeshRenderer>(); renderer.sharedMaterial = WireInk(kind); renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
                _wires[id] = new Wire { Object = view, Mesh = mesh, Key = key };
            }
        }

        private void DropWire(Guid id)
        {
            if (!_wires.TryGetValue(id, out var wire)) return; _wires.Remove(id);
            if (wire.Object != null) { if (Application.isPlaying) Destroy(wire.Object); else DestroyImmediate(wire.Object); }
            if (wire.Mesh != null) { if (Application.isPlaying) Destroy(wire.Mesh); else DestroyImmediate(wire.Mesh); }
        }

        private Material WireInk(ColliderWires.Kind kind)
        {
            if (_wireInks.TryGetValue(kind, out var found) && found != null) return found;
            var colour = ColliderWires.ColourOf(kind); var proto = Resources.Load<Material>("LifeVerse/EffectMaterial"); var material = proto != null ? new Material(proto) : new Material(Shader.Find("HDRP/Unlit"));
            var linear = colour.linear; material.SetVector("_UnlitColor", new Vector4(linear.r, linear.g, linear.b, 1f)); material.SetTexture("_UnlitColorMap", Texture2D.whiteTexture);
            material.SetFloat("_ZTestTransparent", (float)CompareFunction.Always); material.SetFloat("_ZTestDepthEqualForOpaque", (float)CompareFunction.Always); material.renderQueue = 3050; // over everything: it shows what is inside as well
            return _wireInks[kind] = material;
        }
    }
}
