using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LifeVerse.Unity.World
{
    /// <summary>What the rendering panel shows of the world (LIRSS, phase 11): the head of the queue and the objects that cost the most to draw.</summary>
    public sealed partial class WorldObjects
    {
        public int DrawnCount { get { var n = 0; foreach (var e in _objects.Values) if (!e.Pending && !e.Culled) n++; return n; } }

        /// <summary>The next objects the queue will draw: name, class and distance to the camera.</summary>
        public List<(string Name, ContentClass Class, float Distance)> QueueTop(Camera camera, int count)
        {
            var result = new List<(string, ContentClass, float)>(); if (camera == null) return result;
            var eye = camera.transform.position; var look = camera.transform.forward; var focus = Focus != null ? Focus() : eye; var pinned = Pinned != null ? new HashSet<Guid>(Pinned()) : null;
            for (var i = _pending.Count - 1; i >= 0 && result.Count < count; i--)
                if (_objects.TryGetValue(_pending[i], out var entry) && entry.State != null) { var facts = FactsOf(entry, eye, look, focus, pinned); result.Add((entry.State.Name, ContentPriority.ClassOf(facts, camera.fieldOfView), facts.CameraDistance)); }
            return result;
        }

        /// <summary>The drawn objects with the most triangles on screen now.</summary>
        public List<(string Name, int Triangles, int Materials)> Heaviest(int count)
        {
            var list = new List<(string, int, int)>();
            foreach (var entry in _objects.Values)
            {
                if (entry.Pending || entry.Culled || entry.Object == null) continue; var triangles = 0; var materials = 0;
                foreach (var renderer in entry.Renderers)
                {
                    if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                    var mesh = renderer is SkinnedMeshRenderer skinned ? skinned.sharedMesh : renderer.GetComponent<MeshFilter>()?.sharedMesh; if (mesh == null) continue;
                    for (var s = 0; s < mesh.subMeshCount; s++) triangles += (int)(mesh.GetIndexCount(s) / 3); materials += renderer.sharedMaterials.Length;
                }
                list.Add((entry.State?.Name ?? "?", triangles, materials));
            }
            return list.OrderByDescending(x => x.Item2).Take(count).ToList();
        }
    }
}
