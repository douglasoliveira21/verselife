using System;
using System.Collections.Generic;
using System.Linq;
using LifeVerse.Unity.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// The handles of the edit tool, as the classic build tool has them:
    /// <list type="bullet">
    /// <item>Posição: three arrows; dragging one moves along it.</item>
    /// <item>Girar: three rings round the selection, one per axis; dragging along a ring turns round its axis, with the selection turning round its middle when there are several.</item>
    /// <item>Esticar: a small square on each face stretches along that side (from both sides, or only the dragged one with "Dos dois lados" off), and one on each corner grows or shrinks the whole thing in proportion.</item>
    /// </list>
    /// They are drawn in the interface layer over the 3D world, projected from the selection's real box. Nothing is saved while dragging: the others see the drag live and the island
    /// receives one edit on release (the same path as the number fields).
    /// </summary>
    public sealed partial class BuildEditor
    {
        public enum HandleKind { Arrow, Ring, Face, Corner }

        /// <summary>One drag of a handle, as a change to an object's state (game space).</summary>
        public struct HandleDrag
        {
            public HandleKind Kind; public int Axis;
            /// <summary>Degrees (game) for a ring, the change of scale for a face, the factor for a corner.</summary>
            public float Amount;
            /// <summary>For a face stretched from one side: how far (game, metres) the object moves per unit of scale, so the opposite face stays where it is. Zero stretches both sides.</summary>
            public Vector3 ShiftPerScale;
            /// <summary>The point (game) several objects turn and grow round; ignored when <see cref="AroundCentre"/> is off.</summary>
            public Vector3 Centre; public bool AroundCentre;
        }

        /// <summary>"Dos dois lados": a face handle stretches the object from both sides (on) or only from the side dragged (off).</summary>
        public bool StretchBothSides { get; set; } = true;

        private sealed class Handle
        {
            public HandleKind Kind; public int Axis; public int Side; public Vector2 From, To; public Color Colour;
            public Vector2[] Ring; public bool[] Front; public float RingPixels;
            /// <summary>Face handles: metres of the world from the middle to the face, its outward direction (game), the size of the object along it without scale, and the part of it behind the middle.</summary>
            public float WorldLength; public Vector3 OutwardGame; public float Native, Opposite;
        }

        private Handle _dragHandle; private HandleDrag _drag;
        private readonly Dictionary<Guid, WorldObjectState> _dragStates = new Dictionary<Guid, WorldObjectState>(), _dragPreview = new Dictionary<Guid, WorldObjectState>();
        private Vector3 _dragCentreGame; private float _ringTurnPixels;

        private static readonly Vector3[] AxesGame = { Vector3.right, Vector3.up, Vector3.forward };
        public const int RingPoints = 72; public const float GrabPixels = 10f;

        /// <summary>Turns, stretches or grows one object's state by a drag (the same rule for the live picture and for what is sent).</summary>
        public static void ApplyHandle(WorldObjectState s, HandleDrag d)
        {
            var p = new Vector3(s.PositionX, s.PositionY, s.PositionZ);
            switch (d.Kind)
            {
                case HandleKind.Ring:
                {
                    var turn = Quaternion.AngleAxis(d.Amount, AxesGame[d.Axis]);
                    if (d.Axis == 1) s.RotationY = Tidy(s.RotationY + d.Amount);   // the vertical one is the outermost of the angles: adding is exact
                    else { var e = (turn * Quaternion.Euler(s.RotationX, s.RotationY, s.RotationZ)).eulerAngles; s.RotationX = Tidy(e.x); s.RotationY = Tidy(e.y); s.RotationZ = Tidy(e.z); }
                    if (d.AroundCentre) p = d.Centre + turn * (p - d.Centre);
                    break;
                }
                case HandleKind.Face:
                {
                    var old = d.Axis == 0 ? s.ScaleX : d.Axis == 1 ? s.ScaleY : s.ScaleZ; var now = Mathf.Clamp(old + d.Amount, .01f, 64f);
                    if (d.Axis == 0) s.ScaleX = now; else if (d.Axis == 1) s.ScaleY = now; else s.ScaleZ = now;
                    p += d.ShiftPerScale * (now - old);
                    break;
                }
                case HandleKind.Corner:
                {
                    var least = Mathf.Min(s.ScaleX, Mathf.Min(s.ScaleY, s.ScaleZ)); var most = Mathf.Max(s.ScaleX, Mathf.Max(s.ScaleY, s.ScaleZ));
                    var f = Mathf.Clamp(d.Amount, .01f / Mathf.Max(least, 1e-4f), 64f / Mathf.Max(most, 1e-4f));   // the proportions stay, so the factor stops where any side reaches its limit
                    s.ScaleX *= f; s.ScaleY *= f; s.ScaleZ *= f;
                    if (d.AroundCentre) p = d.Centre + (p - d.Centre) * f;
                    break;
                }
            }
            s.PositionX = p.x; s.PositionY = p.y; s.PositionZ = p.z;
        }

        private static float Tidy(float degrees) { var w = Mathf.Repeat(degrees + 180f, 360f) - 180f; return Mathf.Abs(w - Mathf.Round(w)) < 1e-3f ? Mathf.Round(w) : w; }

        // ---- building the handles each frame ----

        private void BuildHandles()
        {
            _handles.Clear(); var camera = _camera(); if (!Handles || _selected.Count == 0 || camera == null) return; var box = SelectionBounds(); var centre = box.center;
            if (Vector3.Dot(camera.transform.forward, centre - camera.transform.position) <= 0f) return;
            var length = GizmoLength(); var middle = ToPanel(centre);
            if (Mode == GizmoMode.Move) { for (var axis = 0; axis < 3; axis++) _handles.Add(new Handle { Kind = HandleKind.Arrow, Axis = axis, From = middle, To = ToPanel(centre + AxisOf(axis) * length), Colour = AxisColours[axis] }); return; }
            if (Mode == GizmoMode.Rotate)
            {
                var toEye = camera.transform.position - centre; length = Mathf.Max(length, box.extents.magnitude * 1.08f);   // round the object, never inside a big one
                for (var axis = 0; axis < 3; axis++)
                {
                    var n = AxesUnity[axis]; var u = Vector3.Cross(n, Mathf.Abs(n.y) > .9f ? Vector3.forward : Vector3.up).normalized; var v = Quaternion.AngleAxis(90f, n) * u;   // v is u turned forward round n, so the points go the way a positive turn goes
                    var ring = new Vector2[RingPoints]; var front = new bool[RingPoints]; var pixels = 0f;
                    for (var i = 0; i < RingPoints; i++)
                    {
                        var angle = i * Mathf.PI * 2f / RingPoints; var offset = (u * Mathf.Cos(angle) + v * Mathf.Sin(angle)) * length;
                        ring[i] = ToPanel(centre + offset); front[i] = Vector3.Dot(offset, toEye) >= -.02f * length; pixels = Mathf.Max(pixels, (ring[i] - middle).magnitude);
                    }
                    _handles.Add(new Handle { Kind = HandleKind.Ring, Axis = axis, From = middle, To = ring[0], Ring = ring, Front = front, RingPixels = pixels, Colour = AxisColours[axis] });
                }
                return;
            }
            // Esticar: the sides and corners of the first object's own box (turning with it), or of the box round several
            Vector3[] corners = null; var local = default(UnityEngine.Bounds);
            var single = _selected.Count == 1 && Objects.LocalBoundsOf(_selected[0], out local) && SelectionCorners(_selected[0], out corners);
            if (!single) { corners = new Vector3[8]; for (var i = 0; i < 8; i++) corners[i] = new Vector3((i & 1) == 0 ? box.min.x : box.max.x, (i & 2) == 0 ? box.min.y : box.max.y, (i & 4) == 0 ? box.min.z : box.max.z); }
            var mid = Vector3.zero; foreach (var c in corners) mid += c; mid /= 8f; var mp = ToPanel(mid);
            for (var axis = 0; axis < 3; axis++)
            {
                var bit = axis == 0 ? 1 : axis == 1 ? 2 : 4;
                for (var side = -1; side <= 1; side += 2)
                {
                    var face = Vector3.zero; for (var i = 0; i < 8; i++) if (((i & bit) != 0) == (side > 0)) face += corners[i]; face /= 4f;
                    var outward = face - mid; var reach = outward.magnitude; if (reach < 1e-4f) continue;
                    // the object's own (unscaled) size along this side and the part on the other side of its origin, so a one-sided stretch keeps the far face still
                    float native = 1f, opposite = .5f;
                    if (single) { var lo = local.min[axis]; var hi = local.max[axis]; native = Mathf.Max(1e-4f, hi - lo); opposite = side > 0 ? -lo : hi; }
                    var gameOut = GameSpace.ToGame(outward / reach);
                    _handles.Add(new Handle { Kind = HandleKind.Face, Axis = axis, Side = side, From = mp, To = ToPanel(face), Colour = AxisColours[axis], WorldLength = reach, OutwardGame = gameOut, Native = native, Opposite = opposite });
                }
            }
            for (var i = 0; i < 8; i++) _handles.Add(new Handle { Kind = HandleKind.Corner, Axis = 3, Side = i, From = mp, To = ToPanel(corners[i]), Colour = new Color(.92f, .94f, .96f), WorldLength = (corners[i] - mid).magnitude });
        }

        /// <summary>The handle under a point of the panel, if any: the nearest one within reach (rings in front win over their far half).</summary>
        private Handle HandleAt(Vector2 panel)
        {
            Handle best = null; var bestDistance = GrabPixels;
            foreach (var h in _handles)
            {
                float d;
                if (h.Kind == HandleKind.Arrow) { if ((panel - h.From).magnitude <= 8f) continue; d = DistanceToSegment(panel, h.From, h.To); }
                else if (h.Kind == HandleKind.Ring)
                {
                    d = float.MaxValue; for (var i = 0; i < h.Ring.Length; i++) { var j = (i + 1) % h.Ring.Length; var s = DistanceToSegment(panel, h.Ring[i], h.Ring[j]) + (h.Front[i] || h.Front[j] ? 0f : 4f); if (s < d) d = s; }
                }
                else d = (panel - h.To).magnitude - (h.Kind == HandleKind.Corner ? 0f : .5f);
                if (d < bestDistance) { bestDistance = d; best = h; }
            }
            return best;
        }

        private void StartDrag(Handle handle, Vector2 panel)
        {
            if (_selected.Any(id => _heldBy.ContainsKey(id))) { Say(BuildCommands.RejectionText("locked:" + _heldBy[_selected.First(id => _heldBy.ContainsKey(id))])); return; }
            _dragHandle = handle; _dragAxis = handle.Axis; _dragFrom = panel; _dragAmount = 0f; _dragStart.Clear(); _dragStates.Clear(); _dragPreview.Clear(); _dragRotation.Clear(); _dragScale.Clear();
            _dragCentreGame = GameSpace.ToGame(SelectionBounds().center);
            foreach (var id in _selected) { var go = Objects.ViewOf(id); var s = Latest(id); if (go != null && s != null) { _dragStart[id] = go.transform.position; _dragStates[id] = s.Copy(); _dragRotation[id] = new Vector3(s.RotationX, s.RotationY, s.RotationZ); _dragScale[id] = new Vector3(s.ScaleX, s.ScaleY, s.ScaleZ); } }
            _ringTurnPixels = 0f;
            if (handle.Kind == HandleKind.Ring)
            {
                // the way along the ring at the point grabbed: dragging that way turns forward
                var nearest = 0; var close = float.MaxValue; for (var i = 0; i < handle.Ring.Length; i++) { var d = (handle.Ring[i] - panel).sqrMagnitude; if (d < close) { close = d; nearest = i; } }
                var n = handle.Ring.Length; _ringTangent = (handle.Ring[(nearest + 1) % n] - handle.Ring[(nearest + n - 1) % n]); _ringTangent = _ringTangent.sqrMagnitude > 1e-6f ? _ringTangent.normalized : Vector2.right;
            }
            _drag = new HandleDrag { Kind = handle.Kind, Axis = handle.Axis, Centre = _dragCentreGame, Amount = handle.Kind == HandleKind.Corner ? 1f : 0f };
        }
        private Vector2 _ringTangent;

        /// <summary>What a drag of the mouse to this point stands for with the handle held.</summary>
        private HandleDrag DragFor(Handle h, Vector2 panel, bool free)
        {
            var d = new HandleDrag { Kind = h.Kind, Axis = h.Axis, Centre = _dragCentreGame };
            var moved = panel - _dragFrom;
            switch (h.Kind)
            {
                case HandleKind.Ring:
                {
                    // arc length over the ring's size on the screen is the angle; the points of the ring go the way of a positive turn in Unity, which is a negative one in the game (z is mirrored)
                    var degrees = Vector2.Dot(moved, _ringTangent) / Mathf.Max(24f, h.RingPixels) * Mathf.Rad2Deg; var game = -degrees;
                    d.Amount = free || RotateStep <= 0f ? game : Mathf.Round(game / RotateStep) * RotateStep; break;
                }
                case HandleKind.Face:
                {
                    var screen = h.To - h.From; var pixels = screen.magnitude; if (pixels < 1f) break;
                    var metres = Vector2.Dot(moved, screen / pixels) * h.WorldLength / pixels;   // how far the face was pulled out (or pushed in)
                    var both = StretchBothSides || _selected.Count > 1; var size = both ? metres * 2f : metres;
                    if (!free && ScaleStep > 0f) size = Mathf.Round(size / ScaleStep) * ScaleStep;
                    d.Amount = size / h.Native; if (!both) d.ShiftPerScale = h.OutwardGame * h.Opposite;
                    break;
                }
                case HandleKind.Corner:
                {
                    var screen = h.To - h.From; var pixels = screen.magnitude; if (pixels < 1f) { d.Amount = 1f; break; }
                    var f = 1f + Vector2.Dot(moved, screen / pixels) / pixels; d.Amount = Mathf.Max(.01f, f);
                    break;
                }
            }
            return d;
        }

        private void DragTo(Vector2 panel, bool free)
        {
            var handle = _dragHandle; if (handle == null) return;
            if (handle.Kind == HandleKind.Arrow)
            {
                var screenAxis = handle.To - handle.From; var length = screenAxis.magnitude; if (length < 1f) return;
                var pixels = Vector2.Dot(panel - _dragFrom, screenAxis / length); var metres = pixels / (length / Mathf.Max(.1f, GizmoLength())); _snapTarget = null; _dragAmount = AmountFor(metres, pixels, free);
                if (!free && SnapMagnet && !LocalAxes) { var near = SnapAmount(_dragAxis, metres); if (near.HasValue) _dragAmount = near.Value; }
                foreach (var pair in _dragStart) { var go = Objects.ViewOf(pair.Key); if (go != null) go.transform.position = pair.Value + AxisOf(_dragAxis) * _dragAmount; }
                SendLiveIfDue(); return;
            }
            _drag = DragFor(handle, panel, free); _dragAmount = _drag.Amount; ShowDrag();
            SendLiveIfDue();
        }

        // the live picture of a turn or stretch: every selected object as it will be, from where it was when the drag began
        private void ShowDrag()
        {
            _dragPreview.Clear();
            foreach (var pair in _dragStates)
            {
                var go = Objects.ViewOf(pair.Key); if (go == null) continue; var after = pair.Value.Copy(); ApplyHandle(after, ForObject(_drag, pair.Value)); _dragPreview[pair.Key] = after;
                var shift = new Vector3(after.PositionX - pair.Value.PositionX, after.PositionY - pair.Value.PositionY, after.PositionZ - pair.Value.PositionZ);
                go.transform.position = _dragStart[pair.Key] + GameSpace.ToUnity(shift); go.transform.rotation = GameSpace.RotationToUnity(after.RotationX, after.RotationY, after.RotationZ);
                go.transform.localScale = new Vector3(Mathf.Max(after.ScaleX, .001f), Mathf.Max(after.ScaleY, .001f), Mathf.Max(after.ScaleZ, .001f));
            }
        }

        // several objects turn and grow round their common middle, except parts whose parent is selected too (they ride on it)
        private HandleDrag ForObject(HandleDrag d, WorldObjectState s) { d.AroundCentre = _selected.Count > 1 && !(s.ParentObjectId is Guid parent && _selected.Contains(parent)); return d; }

        private void EndDrag()
        {
            var handle = _dragHandle; var axis = _dragAxis; var amount = _dragAmount; var drag = _drag; var direction = axis >= 0 && axis < 3 ? AxisOf(axis) : Vector3.zero; _dragAxis = -1; _dragHandle = null; _snapTarget = null;
            foreach (var pair in _dragStart) { var go = Objects?.ViewOf(pair.Key); var s = StateOf(pair.Key); if (go != null && s != null) { go.transform.position = pair.Value; go.transform.rotation = GameSpace.RotationToUnity(s.RotationX, s.RotationY, s.RotationZ); go.transform.localScale = new Vector3(Mathf.Max(s.ScaleX, .001f), Mathf.Max(s.ScaleY, .001f), Mathf.Max(s.ScaleZ, .001f)); } }   // back to what the island last confirmed; the answer moves it
            _dragStart.Clear(); _dragStates.Clear(); _dragPreview.Clear();
            var kind = handle?.Kind ?? (Mode == GizmoMode.Move ? HandleKind.Arrow : Mode == GizmoMode.Rotate ? HandleKind.Ring : HandleKind.Face);
            if (kind == HandleKind.Arrow) { if (Mathf.Abs(amount) >= .0005f) Move(GameSpace.ToGame(direction * amount)); return; }
            if (kind == HandleKind.Corner ? Mathf.Abs(drag.Amount - 1f) < 1e-4f : Mathf.Abs(drag.Amount) < .0005f) return;
            Edit(_selected.ToList(), s => ApplyHandle(s, ForObject(drag, s)), kind == HandleKind.Ring ? "girar" : "tamanho");
        }

        public void EndDragForTesting(int axis, float amount)
        {
            _dragHandle = null; _dragAxis = axis; _dragAmount = amount; _dragCentreGame = _selected.Count > 0 ? GameSpace.ToGame(SelectionBounds().center) : Vector3.zero;
            _drag = new HandleDrag { Kind = Mode == GizmoMode.Rotate ? HandleKind.Ring : HandleKind.Face, Axis = axis, Amount = amount, Centre = _dragCentreGame };
            EndDrag();
        }

        // ---- what tests (and the picture) can see ----

        /// <summary>The handles on screen now: what each is, its axis (3 for a corner), side, and where it is grabbed (panel pixels; a ring is grabbed anywhere on it).</summary>
        public IReadOnlyList<(HandleKind Kind, int Axis, int Side, Vector2 At)> HandlesNow => _handles.Select(h => (h.Kind, h.Axis, h.Side, h.To)).ToList();
        public IReadOnlyList<Vector2> RingOf(int axis) => _handles.FirstOrDefault(h => h.Kind == HandleKind.Ring && h.Axis == axis)?.Ring;
        /// <summary>Builds the handles for the camera now, as each frame does.</summary>
        public void RefreshHandles() => BuildHandles();
        /// <summary>A press, a drag and a release of the mouse at panel points, as the frame loop does them.</summary>
        public bool PressHandleForTesting(Vector2 panel) { var h = HandleAt(panel); if (h == null) return false; StartDrag(h, panel); return _dragHandle != null; }
        public void DragHandleForTesting(Vector2 panel, bool free) => DragTo(panel, free);
        public void ReleaseHandleForTesting() => EndDrag();
        /// <summary>What the selected object would be if the drag ended now (null outside a turn or stretch).</summary>
        public WorldObjectState DragPreviewOf(Guid id) => _dragPreview.TryGetValue(id, out var s) ? s : null;

        // ---- the picture ----

        private void DrawHandles(Painter2D painter)
        {
            foreach (var h in _handles)
            {
                var held = _dragHandle == h; var colour = held ? Color.Lerp(h.Colour, Color.white, .45f) : h.Colour;
                switch (h.Kind)
                {
                    case HandleKind.Arrow:
                        painter.lineWidth = 3.2f; painter.strokeColor = colour; painter.BeginPath(); painter.MoveTo(h.From); painter.LineTo(h.To); painter.Stroke();
                        Arrowhead(painter, h.From, h.To, colour); break;
                    case HandleKind.Ring:
                        // the far half thin and faint, the near half bold: it reads as a ring round the object
                        for (var pass = 0; pass < 2; pass++)
                        {
                            var near = pass == 1; painter.lineWidth = near ? (held ? 4f : 3f) : 1.4f; painter.strokeColor = near ? colour : new Color(colour.r, colour.g, colour.b, .35f); painter.BeginPath(); var open = false;
                            for (var i = 0; i <= h.Ring.Length; i++) { var k = i % h.Ring.Length; if (h.Front[k] == near) { if (!open) { painter.MoveTo(h.Ring[k]); open = true; } else painter.LineTo(h.Ring[k]); } else open = false; }
                            painter.Stroke();
                        }
                        break;
                    case HandleKind.Face:
                        painter.lineWidth = 1.2f; painter.strokeColor = new Color(colour.r, colour.g, colour.b, .5f); painter.BeginPath(); painter.MoveTo(h.From); painter.LineTo(h.To); painter.Stroke();
                        Square(painter, h.To, held ? 7.5f : 6f, colour); break;
                    case HandleKind.Corner:
                        Square(painter, h.To, held ? 6.5f : 5f, colour); break;
                }
            }
        }

        private static void Square(Painter2D painter, Vector2 at, float half, Color colour)
        {
            painter.fillColor = colour; painter.strokeColor = new Color(.05f, .07f, .1f, .9f); painter.lineWidth = 1.2f; painter.BeginPath();
            painter.MoveTo(at + new Vector2(-half, -half)); painter.LineTo(at + new Vector2(half, -half)); painter.LineTo(at + new Vector2(half, half)); painter.LineTo(at + new Vector2(-half, half)); painter.ClosePath(); painter.Fill(); painter.Stroke();
        }

        private static void Arrowhead(Painter2D painter, Vector2 from, Vector2 to, Color colour)
        {
            var along = to - from; if (along.sqrMagnitude < 1f) return; along.Normalize(); var across = new Vector2(-along.y, along.x);
            painter.fillColor = colour; painter.BeginPath(); painter.MoveTo(to + along * 9f); painter.LineTo(to + across * 6f); painter.LineTo(to - across * 6f); painter.ClosePath(); painter.Fill();
        }
    }
}
