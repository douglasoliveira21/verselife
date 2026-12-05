using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace LifeVerse.Unity.World
{
    /// <summary>
    /// The queue of objects still to be drawn. On entering an island every object is known at once (its place, its solid for walking), but its mesh, materials, pictures and model
    /// are made a few at a time, a few milliseconds per frame, nearest and largest on screen first (<see cref="ContentPriority"/>), so the person can move while the island fills in.
    /// What the island changes later is drawn at once. Anything that needs an object drawn (picking it, editing it) draws it on the spot.
    /// </summary>
    public sealed partial class WorldObjects
    {
        /// <summary>Milliseconds a frame may spend drawing queued objects (the adaptive budget moves it).</summary>
        public static float BuildMilliseconds = 4f;
        /// <summary>Where the person is going to be in a moment (Unity space): the place they stand plus where they are heading. Null: the camera.</summary>
        public Func<Vector3> Focus;
        /// <summary>Objects that must keep their full detail and be drawn first (the ones selected or edited).</summary>
        public Func<IReadOnlyList<Guid>> Pinned;

        private readonly List<Guid> _pending = new List<Guid>();
        private readonly HashSet<Guid> _pendingSet = new HashSet<Guid>();
        private bool _reorder; private float _orderClock; private Vector3 _orderEye, _orderLook;

        public int PendingCount => _pendingSet.Count;
        public bool IsPending(Guid id) => _pendingSet.Contains(id);
        /// <summary>How many objects the queue drew, and the longest a frame spent on it (milliseconds), for the panel and the tests.</summary>
        public int QueueBuilt { get; private set; }
        public double QueueWorstMs { get; private set; }
        public double QueueLastMs { get; private set; }
        /// <summary>Starts the worst frame of the queue over (the measurements of one entry).</summary>
        public void ResetQueueStats() { QueueWorstMs = 0; QueueLastMs = 0; }
        /// <summary>How many objects of each class wait now (P0 to P3), recounted when the queue is reordered.</summary>
        public readonly int[] PendingByClass = new int[4];

        private void Defer(Guid id, Entry entry)
        {
            entry.Pending = true;
            if (_pendingSet.Add(id)) { _pending.Add(id); _reorder = true; }
        }

        private void Undefer(Guid id) { if (_pendingSet.Remove(id)) _pending.Remove(id); }

        /// <summary>Draws an object now when it is still waiting (picking, editing and the tests need it as it is).</summary>
        public void EnsureBuilt(Guid id) { if (_objects.TryGetValue(id, out var entry)) EnsureBuilt(id, entry); }

        private void EnsureBuilt(Guid id, Entry entry)
        {
            if (!entry.Pending) return;
            entry.Pending = false; Undefer(id);
            if (entry.State != null) Build(entry, entry.State, entry.State.PrimitiveType.ToLowerInvariant());
            if (entry.Culled) foreach (var r in entry.Renderers) if (r != null) r.enabled = false;
        }

        /// <summary>Draws everything still waiting (tests, and a photo that must show the whole island).</summary>
        public void BuildPending() { foreach (var id in new List<Guid>(_pending)) EnsureBuilt(id); }

        private ContentPriority.Facts FactsOf(Entry entry, Vector3 eye, Vector3 look, Vector3 focus, HashSet<Guid> pinned)
        {
            var s = entry.State; var position = entry.Object.transform.position; var offset = position - eye; var distance = offset.magnitude;
            var radius = Mathf.Max(s.ScaleX, Mathf.Max(s.ScaleY, s.ScaleZ)) * .87f;   // half the diagonal of the object's box
            return new ContentPriority.Facts
            {
                CameraDistance = distance, FocusDistance = Vector3.Distance(position, focus), Radius = radius,
                InView = distance < radius + 1f || Vector3.Dot(look, offset) > distance * .3f,   // about 70° each side: wider than the view, so turning shows no holes
                Pinned = pinned != null && pinned.Contains(s.Id),
                Interactive = !string.IsNullOrEmpty(s.ClickAction) || s.ContentJson.Length > 4 || s.PhysicsJson.Contains("\"seat\""),
                Cached = s.PrimitiveType != "mesh" && !s.MaterialJson.Contains("\"texture\""),
            };
        }

        private void Reorder(Camera camera)
        {
            var eye = camera.transform.position; var look = camera.transform.forward; var focus = Focus != null ? Focus() : eye;
            var pinned = Pinned != null ? new HashSet<Guid>(Pinned()) : null; var fov = camera.fieldOfView;
            var scores = new Dictionary<Guid, float>(_pending.Count); Array.Clear(PendingByClass, 0, 4);
            foreach (var id in _pending)
            {
                if (!_objects.TryGetValue(id, out var entry) || entry.State == null) { scores[id] = float.MaxValue; continue; }
                var facts = FactsOf(entry, eye, look, focus, pinned); scores[id] = ContentPriority.Score(facts, fov); PendingByClass[(int)ContentPriority.ClassOf(facts, fov)]++;
            }
            _pending.Sort((a, b) => scores[b].CompareTo(scores[a]));   // the first to draw last in the list, so taking it is cheap
            _orderEye = eye; _orderLook = look; _orderClock = 0f; _reorder = false;
        }

        /// <summary>Draws queued objects, in order, until the frame's share of time is spent. Reorders when the camera moved or turned enough, or now and then.</summary>
        public void DrainQueue(Camera camera, float delta)
        {
            if (_pending.Count == 0) { QueueLastMs = 0; return; }
            var clock = Stopwatch.StartNew();   // the reordering counts in the frame's cost too
            _orderClock += delta;   // without a camera (a test, a world being prepared) the queue keeps the order things came in
            if (camera != null && (_reorder || _orderClock > .5f || (camera.transform.position - _orderEye).sqrMagnitude > 25f || Vector3.Dot(camera.transform.forward, _orderLook) < .94f)) Reorder(camera);
            var budget = Math.Max(.5, BuildMilliseconds); var made = 0;
            while (_pending.Count > 0 && (made == 0 || clock.Elapsed.TotalMilliseconds < budget))
            {
                var id = _pending[_pending.Count - 1]; _pending.RemoveAt(_pending.Count - 1); _pendingSet.Remove(id);
                if (_objects.TryGetValue(id, out var entry) && entry.Pending) { entry.Pending = false; Build(entry, entry.State, entry.State.PrimitiveType.ToLowerInvariant()); if (entry.Culled) foreach (var r in entry.Renderers) if (r != null) r.enabled = false; made++; QueueBuilt++; }
            }
            QueueLastMs = clock.Elapsed.TotalMilliseconds; QueueWorstMs = Math.Max(QueueWorstMs, QueueLastMs);
        }
    }
}
