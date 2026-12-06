using System;
using System.Collections.Generic;
using LifeVerse.Shared.Building;
using UnityEngine;

namespace LifeVerse.Unity.World
{
    /// <summary>
    /// The objects as solids for the camera. The game draws objects without colliders (the island server simulates their physics), so when the ALT camera takes a point
    /// the objects around it get a collider each: the exact shape of a mesh that can be read, its box otherwise (a skinned or locked mesh). They are added a few at a time
    /// (no stall on a big island) and stay with the object (removed with it). They change nothing else: nothing simulates them on this computer; they only stop the
    /// camera (and the eyes of the first person view) from going through walls. Grass, phantoms and trigger zones are walked through, so the camera goes through them too.
    /// </summary>
    public sealed partial class WorldObjects
    {
        /// <summary>The most colliders made in one call (the rest are made by the next calls).</summary>
        public const int CameraSolidsPerCall = 24;
        /// <summary>How many parts of objects are solid for the camera now.</summary>
        public int CameraSolids { get; private set; }
        private readonly HashSet<Renderer> _cameraSolid = new HashSet<Renderer>();
        private readonly List<Renderer> _cameraSolidGone = new List<Renderer>();

        /// <summary>Makes the objects within <paramref name="radius"/> of a point solid for the camera (at most <see cref="CameraSolidsPerCall"/> new parts per call). Returns how many were made.</summary>
        public int EnsureCameraSolids(Vector3 center, float radius)
        {
            var made = 0; var reach = radius * radius;
            _cameraSolidGone.Clear(); foreach (var r in _cameraSolid) if (r == null) _cameraSolidGone.Add(r); foreach (var r in _cameraSolidGone) _cameraSolid.Remove(r);
            foreach (var entry in _objects.Values)
            {
                if (made >= CameraSolidsPerCall) break;
                if (entry.Object == null || entry.Culled || entry.State == null || !entry.Object.activeInHierarchy) continue;
                var near = false; foreach (var r in entry.Renderers) if (r != null && r.bounds.SqrDistance(center) <= reach) { near = true; break; }
                if (!near || !SolidForCamera(entry.State)) continue;   // the settings are read only for what is close
                foreach (var renderer in entry.Renderers)
                {
                    if (made >= CameraSolidsPerCall) break;
                    if (renderer == null || !renderer.enabled || _cameraSolid.Contains(renderer) || IsEditorMark(renderer)) continue;
                    if (renderer.bounds.SqrDistance(center) > reach) continue;
                    _cameraSolid.Add(renderer); if (renderer.GetComponent<Collider>() != null) continue;
                    var mesh = renderer is MeshRenderer && renderer.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
                    if (mesh != null && mesh.isReadable && mesh.vertexCount >= 3) renderer.gameObject.AddComponent<MeshCollider>().sharedMesh = mesh;
                    else
                    {
                        // a box in the part's own space, as big as what is drawn
                        var box = renderer.gameObject.AddComponent<BoxCollider>(); var local = renderer.localBounds; box.center = local.center; box.size = local.size;
                    }
                    made++;
                }
            }
            CameraSolids = _cameraSolid.Count; if (made > 0) Physics.SyncTransforms(); return made;
        }

        /// <summary>Whether the camera stops at an object: not grass, not a phantom (no collision), not a trigger zone.</summary>
        public static bool SolidForCamera(WorldObjectState state)
        {
            if (string.Equals(state.PrimitiveType, "grass", StringComparison.OrdinalIgnoreCase)) return false;
            var physics = PhysicsRules.Read(state.PhysicsJson); return physics.Collision && !physics.Trigger;
        }
    }
}
