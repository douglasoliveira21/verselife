using System;
using System.Linq;
using LifeVerse.Unity.UI;
using LifeVerse.Unity.World;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;
using Kind = LifeVerse.Unity.UI.BuildEditor.HandleKind;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>Phase 3 of the edit mode: rings to turn, squares on the faces to stretch (from both sides or one) and on the corners to grow in proportion, dragged with the mouse.</summary>
    public sealed class EditHandlesTests
    {
        private GameObject _host; private WorldObjects _objects; private WorldClient _client; private Camera _camera; private RenderTexture _target; private IslandEntryClient _api; private BuildEditor _editor;

        [SetUp]
        public void Make()
        {
            _host = new GameObject("handles test"); _objects = _host.AddComponent<WorldObjects>(); _client = _host.AddComponent<WorldClient>(); _client.Objects = _objects;
            _camera = new GameObject("eye").AddComponent<Camera>(); _target = new RenderTexture(1280, 720, 16); _camera.targetTexture = _target; _camera.fieldOfView = 60f;
            _api = new IslandEntryClient("http://127.0.0.1:9");
            _editor = new BuildEditor(new ApiContext { Api = _api }, () => _client, () => _camera, () => Vector3.zero, () => null) { SnapMagnet = false };
        }

        [TearDown]
        public void Clean() { Object.DestroyImmediate(_host); Object.DestroyImmediate(_camera.gameObject); Object.DestroyImmediate(_target); _api.Dispose(); }

        private Guid Cube(float x = 0f, float ry = 0f, float sx = 1f, float sy = 1f, float sz = 1f)
        {
            var id = Guid.NewGuid(); string N(float v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Assert.IsTrue(_objects.ApplyOperation("{\"operation\":\"create\",\"objectState\":{\"id\":\"" + id + "\",\"primitiveType\":\"cube\",\"positionX\":" + N(x) + ",\"positionY\":1,\"positionZ\":0,\"rotationY\":" + N(ry)
                + ",\"scaleX\":" + N(sx) + ",\"scaleY\":" + N(sy) + ",\"scaleZ\":" + N(sz) + ",\"revision\":1}}"));
            return id;
        }

        // from straight above, with the top of the screen towards +z of Unity (so -z of the game)
        private void LookDown(float height = 12f) { _camera.transform.SetPositionAndRotation(new Vector3(0f, height, 0f), Quaternion.Euler(90f, 0f, 0f)); }
        private void LookFromCorner() { _camera.transform.position = new Vector3(6f, 7f, -8f); _camera.transform.LookAt(new Vector3(0f, 1f, 0f)); }

        private (Kind Kind, int Axis, int Side, Vector2 At) HandleOf(Kind kind, int axis, int side) => _editor.HandlesNow.First(h => h.Kind == kind && h.Axis == axis && (kind == Kind.Ring || h.Side == side));

        private static Vector3 FaceCentre(Vector3[] corners, int bit, bool high) { var sum = Vector3.zero; for (var i = 0; i < 8; i++) if (((i & bit) != 0) == high) sum += corners[i]; return sum / 4f; }

        [Test]
        public void EachModeShowsItsOwnHandles()
        {
            var id = Cube(); _editor.Select(new[] { id }); LookFromCorner();
            _editor.Mode = BuildEditor.GizmoMode.Move; _editor.RefreshHandles(); Assert.AreEqual(3, _editor.HandlesNow.Count(h => h.Kind == Kind.Arrow), "three arrows to move");
            _editor.Mode = BuildEditor.GizmoMode.Rotate; _editor.RefreshHandles(); Assert.AreEqual(3, _editor.HandlesNow.Count(h => h.Kind == Kind.Ring), "three rings to turn");
            Assert.AreEqual(BuildEditor.RingPoints, _editor.RingOf(0).Count);
            _editor.Mode = BuildEditor.GizmoMode.Scale; _editor.RefreshHandles();
            Assert.AreEqual(6, _editor.HandlesNow.Count(h => h.Kind == Kind.Face), "a square on each face"); Assert.AreEqual(8, _editor.HandlesNow.Count(h => h.Kind == Kind.Corner), "and on each corner");
            // the squares sit on the object's own box: the corner squares are its corners on the screen
            Assert.IsTrue(_editor.SelectionCorners(id, out var corners));
            foreach (var c in corners) Assert.IsTrue(_editor.HandlesNow.Any(h => h.Kind == Kind.Corner && (h.At - Panel(c)).magnitude < .5f));
            _editor.Handles = false; _editor.RefreshHandles(); Assert.IsEmpty(_editor.HandlesNow, "the face tool hides them");
        }

        private Vector2 Panel(Vector3 world) { var s = _camera.WorldToScreenPoint(world); return new Vector2(s.x, Screen.height - s.y); }

        [Test]
        public void DraggingAlongTheVerticalRingTurnsTheObjectTheWayTheMouseWent()
        {
            var id = Cube(); _editor.Select(new[] { id }); LookDown(); _editor.Mode = BuildEditor.GizmoMode.Rotate; _editor.RefreshHandles();
            // the point of the ring furthest to the right of the screen (+x of the world), pulled up the screen (towards +z of Unity)
            var ring = _editor.RingOf(1); var grab = ring.OrderByDescending(p => p.x).First();
            Assert.IsTrue(_editor.PressHandleForTesting(grab), "the ring is grabbed"); _editor.DragHandleForTesting(grab + new Vector2(0f, -60f), true);
            var view = _objects.ViewOf(id).transform; Assert.Greater(view.right.z, .2f, "the side that was grabbed went where the mouse went");
            var shown = _editor.DragPreviewOf(id); Assert.IsNotNull(shown); Assert.Greater(shown.RotationY, 5f, "a positive turn in the game (z is mirrored)");
            // with the step on, it lands on multiples of 15 degrees
            _editor.DragHandleForTesting(grab + new Vector2(0f, -60f), false); var stepped = _editor.DragPreviewOf(id).RotationY; Assert.AreEqual(0f, Mathf.Repeat(stepped, 15f), 1e-3f, "multiples of the step: " + stepped);
            _editor.ReleaseHandleForTesting();
            Assert.AreEqual(stepped, _editor.Latest(id).RotationY, 1e-3f, "what is sent is what was shown"); Assert.AreEqual(0f, _editor.Latest(id).RotationX, 1e-3f); Assert.AreEqual(0f, _editor.Latest(id).RotationZ, 1e-3f);
            Assert.AreEqual(1, _editor.UndoCount, "one step to undo");
        }

        [Test]
        public void TheOtherRingsTurnRoundTheWorldAxesWhateverTheObjectsTurn()
        {
            foreach (var axis in new[] { 0, 2 })
            {
                var s = new WorldObjectState { RotationY = 90f, RotationX = 10f };
                var before = GameSpace.RotationToUnity(s.RotationX, s.RotationY, s.RotationZ);
                BuildEditor.ApplyHandle(s, new BuildEditor.HandleDrag { Kind = Kind.Ring, Axis = axis, Amount = 30f });
                var unityAxis = axis == 0 ? Vector3.right : Vector3.back;   // game x and z in Unity
                var expected = Quaternion.AngleAxis(-30f, unityAxis) * before; var after = GameSpace.RotationToUnity(s.RotationX, s.RotationY, s.RotationZ);
                Assert.Less(Quaternion.Angle(expected, after), .05f, "axis " + axis);
            }
        }

        [Test]
        public void AFaceStretchesBothSidesOrOnlyTheOnePulled()
        {
            var id = Cube(); _editor.Select(new[] { id }); LookDown(); _editor.Mode = BuildEditor.GizmoMode.Scale; _editor.RefreshHandles();
            var face = HandleOf(Kind.Face, 0, 1); var middle = Panel(_objects.ViewOf(id).transform.position); var half = face.At - middle;   // half a metre on the screen
            Assert.IsTrue(_editor.PressHandleForTesting(face.At)); _editor.DragHandleForTesting(face.At + half, false);
            var both = _editor.DragPreviewOf(id); Assert.AreEqual(2f, both.ScaleX, 1e-3f, "pulled half a metre out: half a metre on each side"); Assert.AreEqual(0f, both.PositionX, 1e-3f, "and it stays in its place");
            _editor.ReleaseHandleForTesting(); Assert.AreEqual(2f, _editor.Latest(id).ScaleX, 1e-3f); Assert.AreEqual(1f, _editor.Latest(id).ScaleY, 1e-3f, "the other sides stay");

            var other = Cube(4f); _editor.Select(new[] { other }); _editor.StretchBothSides = false; _editor.RefreshHandles();
            face = HandleOf(Kind.Face, 0, -1); middle = Panel(_objects.ViewOf(other).transform.position); half = face.At - middle;
            Assert.IsTrue(_editor.SelectionCorners(other, out var start)); var still = FaceCentre(start, 1, true);
            Assert.IsTrue(_editor.PressHandleForTesting(face.At)); _editor.DragHandleForTesting(face.At + half, false);
            var one = _editor.DragPreviewOf(other); Assert.AreEqual(1.5f, one.ScaleX, 1e-3f, "only the pulled side grows"); Assert.AreEqual(3.75f, one.PositionX, 1e-3f, "so the middle goes a quarter metre that way");
            Assert.IsTrue(_editor.SelectionCorners(other, out var during)); Assert.Less(Vector3.Distance(still, FaceCentre(during, 1, true)), 1e-3f, "the opposite face does not move");
            _editor.ReleaseHandleForTesting(); Assert.AreEqual(3.75f, _editor.Latest(other).PositionX, 1e-3f); Assert.AreEqual(1.5f, _editor.Latest(other).ScaleX, 1e-3f);
        }

        [Test]
        public void AOneSidedStretchKeepsTheFarFaceOfATurnedObject()
        {
            var id = Cube(0f, 35f, 1f, 1f, 2f); _editor.Select(new[] { id }); LookFromCorner(); _editor.Mode = BuildEditor.GizmoMode.Scale; _editor.StretchBothSides = false; _editor.RefreshHandles();
            Assert.IsTrue(_editor.SelectionCorners(id, out var start)); var still = FaceCentre(start, 4, false);
            var face = HandleOf(Kind.Face, 2, 1); var middle = Panel(_objects.ViewOf(id).transform.position);
            Assert.IsTrue(_editor.PressHandleForTesting(face.At)); _editor.DragHandleForTesting(face.At + (face.At - middle) * .5f, true);
            Assert.Greater(_editor.DragPreviewOf(id).ScaleZ, 2.2f, "longer along its own z");
            Assert.IsTrue(_editor.SelectionCorners(id, out var during)); Assert.Less(Vector3.Distance(still, FaceCentre(during, 4, false)), .01f, "the face at the other end stays put");
            _editor.ReleaseHandleForTesting();
        }

        [Test]
        public void ACornerGrowsTheWholeThingInProportion()
        {
            var id = Cube(0f, 0f, 1f, 2f, .5f); _editor.Select(new[] { id }); LookFromCorner(); _editor.Mode = BuildEditor.GizmoMode.Scale; _editor.RefreshHandles();
            var corner = _editor.HandlesNow.First(h => h.Kind == Kind.Corner); var middle = Panel(_objects.ViewOf(id).transform.position);
            Assert.IsTrue(_editor.PressHandleForTesting(corner.At)); _editor.DragHandleForTesting(corner.At + (corner.At - middle), true);
            var s = _editor.DragPreviewOf(id); Assert.AreEqual(2f, s.ScaleX, .02f); Assert.AreEqual(4f, s.ScaleY, .04f); Assert.AreEqual(1f, s.ScaleZ, .01f, "twice as big, the same shape");
            Assert.AreEqual(0f, s.PositionX, 1e-3f, "round its own middle");
            _editor.ReleaseHandleForTesting(); Assert.AreEqual(s.ScaleY, _editor.Latest(id).ScaleY, 1e-4f);
            // shrinking stops where the smallest side reaches its limit, keeping the shape
            var tiny = new WorldObjectState { ScaleX = 1f, ScaleY = 2f, ScaleZ = .5f }; BuildEditor.ApplyHandle(tiny, new BuildEditor.HandleDrag { Kind = Kind.Corner, Amount = .0001f });
            Assert.AreEqual(.01f, tiny.ScaleZ, 1e-5f); Assert.AreEqual(.04f, tiny.ScaleY, 1e-4f);
            var huge = new WorldObjectState { ScaleX = 1f, ScaleY = 2f, ScaleZ = .5f }; BuildEditor.ApplyHandle(huge, new BuildEditor.HandleDrag { Kind = Kind.Corner, Amount = 100f });
            Assert.AreEqual(64f, huge.ScaleY, 1e-3f); Assert.AreEqual(32f, huge.ScaleX, 1e-3f);
        }

        [Test]
        public void SeveralObjectsTurnAndGrowRoundTheirCommonMiddle()
        {
            var a = Cube(-2f); var b = Cube(2f); _editor.Select(new[] { a, b }); LookDown(); _editor.Mode = BuildEditor.GizmoMode.Rotate;
            _editor.EndDragForTesting(1, 90f);
            Assert.AreEqual(0f, _editor.Latest(b).PositionX, 1e-3f); Assert.AreEqual(-2f, _editor.Latest(b).PositionZ, 1e-3f, "a quarter turn round the middle"); Assert.AreEqual(90f, _editor.Latest(b).RotationY, 1e-3f);
            Assert.AreEqual(2f, _editor.Latest(a).PositionZ, 1e-3f);

            var c = Cube(-2f); var d = Cube(2f); _editor.Select(new[] { c, d }); _editor.Mode = BuildEditor.GizmoMode.Scale; _editor.RefreshHandles();
            var corner = _editor.HandlesNow.First(h => h.Kind == Kind.Corner); var middle = Panel(new Vector3(0f, 1f, 0f));
            Assert.IsTrue(_editor.PressHandleForTesting(corner.At)); _editor.DragHandleForTesting(corner.At + (corner.At - middle), true); _editor.ReleaseHandleForTesting();
            Assert.AreEqual(4f, _editor.Latest(d).PositionX, .05f, "twice as far from the middle"); Assert.AreEqual(2f, _editor.Latest(d).ScaleX, .03f); Assert.AreEqual(-4f, _editor.Latest(c).PositionX, .05f);
        }

        [Test]
        public void ArrowsStillMoveAndAnObjectSomeoneElseEditsCannotBeGrabbed()
        {
            var id = Cube(); _editor.Select(new[] { id }); LookDown(); _editor.Mode = BuildEditor.GizmoMode.Move; _editor.RefreshHandles();
            var arrow = HandleOf(Kind.Arrow, 0, 0); var middle = Panel(_objects.ViewOf(id).transform.position);
            Assert.IsTrue(_editor.PressHandleForTesting(arrow.At)); _editor.DragHandleForTesting(arrow.At + (arrow.At - middle), false);
            Assert.Greater(_objects.ViewOf(id).transform.position.x, .5f, "the object follows the arrow"); _editor.ReleaseHandleForTesting();
            Assert.Greater(_editor.Latest(id).PositionX, .5f); Assert.AreEqual(0f, Mathf.Repeat(_editor.Latest(id).PositionX, _editor.Grid), 1e-3f, "on the grid");

            var other = Guid.NewGuid(); var held = Cube(5f); _editor.Select(new[] { held });
            _editor.OnOperation("{\"operation\":\"lock\",\"objectIds\":[\"" + held + "\"],\"userId\":\"" + other + "\",\"userName\":\"Ana\",\"peerId\":3}");
            _editor.Mode = BuildEditor.GizmoMode.Rotate; _editor.RefreshHandles(); var ring = _editor.RingOf(1);
            Assert.IsFalse(_editor.PressHandleForTesting(ring[0]), "Ana is editing it"); Assert.IsTrue(_editor.LastMessage.Contains("Ana"));
            Assert.IsFalse(_editor.Dragging);
        }

        [Test]
        public void AClickAwayFromTheHandlesGrabsNothing()
        {
            var id = Cube(); _editor.Select(new[] { id }); LookDown(); _editor.Mode = BuildEditor.GizmoMode.Scale; _editor.RefreshHandles();
            Assert.IsFalse(_editor.PressHandleForTesting(new Vector2(5f, 5f)));
        }
    }
}
