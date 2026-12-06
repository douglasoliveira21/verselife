using System;
using LifeVerse.Shared.Camera;
using LifeVerse.Unity.Avatar;
using LifeVerse.Unity.World;
using NUnit.Framework;
using UnityEngine;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>The ALT camera on a real camera: it waits until the mouse moves, takes the point keeping the camera where it is, turns around it on a sphere, comes close,
    /// follows a moving thing, stops in front of a wall (not in front of what it looks at), lets go of ALT without moving, and draws its magnifier.</summary>
    public sealed class AltCameraTests
    {
        private GameObject _host, _thing; private Camera _cam; private FollowCamera _follow;

        [SetUp]
        public void SetUp()
        {
            _host = new GameObject("alt camera"); _cam = new GameObject("cam").AddComponent<Camera>(); _thing = new GameObject("thing"); _thing.transform.position = new Vector3(0, 2, 0);
            _follow = _host.AddComponent<FollowCamera>(); _follow.Camera = _cam; _follow.Interactive = false; _cam.transform.position = new Vector3(0, 2, -10); _cam.transform.rotation = Quaternion.identity;
            _follow.Inspect = new InspectOptions { Smoothing = 0f };
            _follow.PickTarget = r => new InspectTarget(_thing.transform.position, _thing.transform, "objeto");
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var o in new[] { _host, _cam != null ? _cam.gameObject : null, _thing }) if (o != null) UnityEngine.Object.DestroyImmediate(o);
            foreach (var wall in UnityEngine.Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None)) if (wall.name.StartsWith("test wall", StringComparison.Ordinal)) UnityEngine.Object.DestroyImmediate(wall.gameObject);
        }

        private void Commit() { _follow.BeginInspect(new Vector2(100, 100)); _follow.CommitInspect(new Vector2(100, 100)); }
        private float Gap => Vector3.Distance(_cam.transform.position, _follow.Focus);
        private float Facing => Vector3.Dot(_cam.transform.forward, (_follow.Focus - _cam.transform.position).normalized);

        [Test]
        public void AltShowsTheMagnifierAndMovesNothingUntilTheLeftButtonIsPressed()
        {
            _follow.BeginInspect(new Vector2(100, 100));
            Assert.IsTrue(_follow.Inspecting); Assert.IsFalse(_follow.InspectCommitted); Assert.IsTrue(FollowCamera.AltCameraActive); Assert.AreEqual("objeto", _follow.InspectKind);
            Assert.IsNotNull(_follow.Magnifier); Assert.IsTrue(_follow.Magnifier.Showing); Assert.IsFalse(_follow.ZoomTarget.HasValue, "the view has not moved yet");
            _follow.EndInspect(); Assert.IsFalse(_follow.Inspecting); Assert.IsFalse(FollowCamera.AltCameraActive); Assert.IsFalse(_follow.Magnifier.Showing); Assert.IsFalse(_follow.ZoomTarget.HasValue);
        }

        [Test]
        public void TakingThePointKeepsTheCameraWhereItIsAndLettingGoOfAltKeepsTheView()
        {
            Commit();
            Assert.IsTrue(_follow.InspectCommitted); Assert.AreEqual(new Vector3(0, 2, 0), _follow.ZoomTarget.Value); Assert.AreEqual(10f, _follow.ZoomDistance, .01f); Assert.AreSame(_thing.transform, _follow.FocusAnchor);
            Assert.AreEqual(0f, _follow.Yaw, .01f); Assert.AreEqual(0f, _follow.Pitch, .01f); Assert.IsTrue(_follow.Magnifier.Pinned);
            _follow.Snap(Vector3.zero); Assert.AreEqual(new Vector3(0, 2, -10), _cam.transform.position, "the camera did not jump");
            _follow.InspectDrag(200f, 0f, 0f); _follow.Snap(Vector3.zero); var turned = _cam.transform.position;
            _follow.EndInspect(); Assert.IsTrue(_follow.ZoomTarget.HasValue, "ALT let go: the camera stays"); _follow.Snap(Vector3.zero); Assert.AreEqual(turned, _cam.transform.position);
        }

        [Test]
        public void LettingGoOfTheButtonStopsTurningAndTheMagnifierIsTheCursorAgain()
        {
            Commit(); Assert.IsTrue(_follow.InspectDragging, "ALT + left button: turning"); Assert.IsTrue(_follow.Magnifier.Pinned);
            _follow.InspectDrag(150f, 0f, 0f); _follow.Snap(Vector3.zero); var turned = _cam.transform.position;
            _follow.ReleaseInspectDrag();
            Assert.IsFalse(_follow.InspectDragging); Assert.IsTrue(_follow.InspectCommitted, "the point is kept, so the wheel still comes closer to it"); Assert.IsTrue(_follow.Inspecting, "ALT is still held");
            Assert.IsTrue(_follow.Magnifier.Showing, "the magnifier is the cursor again"); Assert.IsFalse(_follow.Magnifier.Pinned);
            _follow.Snap(Vector3.zero); Assert.AreEqual(turned, _cam.transform.position, "nothing moved when the button was let go");
            _follow.EndInspect(); Assert.IsFalse(_follow.Magnifier.Showing);
        }

        [Test]
        public void TheWheelTakesThePointWithoutHoldingTheCursor()
        {
            _follow.BeginInspect(new Vector2(100, 100)); _follow.CommitInspect(new Vector2(100, 100), false);
            Assert.IsTrue(_follow.InspectCommitted); Assert.IsFalse(_follow.InspectDragging, "only the left button turns"); Assert.IsFalse(_follow.Magnifier.Pinned); Assert.IsTrue(_follow.Magnifier.Showing);
            _follow.InspectWheel(1f); Assert.Less(_follow.ZoomDistance, 10f);
        }

        [Test]
        public void MovingTheMouseTurnsAroundThePointOnASphereAndSeesItFromAboveAndBelow()
        {
            Commit();
            foreach (var (dx, dy) in new[] { (300f, 0f), (300f, 0f), (300f, 0f), (0f, -400f), (0f, 900f), (120f, 60f) })
            {
                _follow.InspectDrag(dx, dy, 0f); _follow.Snap(Vector3.zero);
                Assert.AreEqual(10f, Gap, .02f, "it stays as far from the point"); Assert.Greater(Facing, .999f, "and looks at it");
            }
            _follow.Pitch = 0f; _follow.Yaw = 0f; for (var i = 0; i < 20; i++) _follow.InspectDrag(0f, -100f, 0f); _follow.Snap(Vector3.zero); Assert.Greater(_cam.transform.position.y, 2f + 9.5f, "from above");
            for (var i = 0; i < 40; i++) _follow.InspectDrag(0f, 100f, 0f); _follow.Snap(Vector3.zero); Assert.Less(_cam.transform.position.y, 2f - 9.5f, "from below"); _follow.InspectDrag(0f, 50000f, 0f); Assert.AreEqual(-CameraInspectRules.PitchLimit, _follow.Pitch, .01f, "one huge jump is cut, never over the top"); Assert.AreEqual(-CameraInspectRules.PitchLimit, _follow.Pitch, .01f);
            _follow.Pitch = 0f; _follow.Yaw = 0f; for (var i = 0; i < 12; i++) _follow.InspectDrag(100f, 0f, 0f); _follow.Snap(Vector3.zero);   // 1200 px at 0.15° a pixel: half a turn
            Assert.Greater(_cam.transform.position.z, 9.9f, "half a turn: on the other side of it"); Assert.Greater(Facing, .999f);
        }

        [Test]
        public void TheWheelComesCloseEnoughForADetailAndNeverInsideThePoint()
        {
            Commit(); var before = _follow.ZoomDistance; _follow.InspectWheel(1f); Assert.Less(_follow.ZoomDistance, before);
            for (var i = 0; i < 80; i++) _follow.InspectWheel(1f);
            _follow.Snap(Vector3.zero); Assert.AreEqual(_follow.Inspect.MinDistance, Gap, .01f); Assert.Greater(Facing, .999f);
            for (var i = 0; i < 80; i++) _follow.InspectWheel(-1f); Assert.AreEqual(_follow.Inspect.MaxDistance, _follow.ZoomDistance, .01f);
            _follow.InspectDrag(0f, 0f, 200f); Assert.Less(_follow.ZoomDistance, _follow.Inspect.MaxDistance, "ALT + dragging down comes closer");
        }

        [Test]
        public void TheCameraFollowsAThingThatMovesAndKeepsThePointWhenItGoes()
        {
            Commit(); _follow.InspectDrag(150f, -60f, 0f); _follow.Snap(Vector3.zero); var offset = _cam.transform.position - _follow.Focus;
            _thing.transform.position += new Vector3(5f, 1f, -3f); _follow.Snap(Vector3.zero);
            Assert.AreEqual(new Vector3(5, 3, -3), _follow.Focus); Assert.Less((_cam.transform.position - _follow.Focus - offset).magnitude, .01f, "same distance, same angle");
            _thing.transform.Rotate(0f, 90f, 0f); _follow.Snap(Vector3.zero); Assert.AreEqual(new Vector3(5, 3, -3), _follow.Focus, "the point was the middle: turning keeps it");
            UnityEngine.Object.DestroyImmediate(_thing); _follow.Snap(Vector3.zero); Assert.AreEqual(new Vector3(5, 3, -3), _follow.Focus, "gone: the point stays where it was last");
        }

        [Test]
        public void AWallBetweenStopsTheCameraButWhatIsLookedAtDoesNot()
        {
            var own = GameObject.CreatePrimitive(PrimitiveType.Cube); own.name = "test wall own"; own.transform.position = new Vector3(0, 2, 0);   // the point is inside what it looks at
            Physics.SyncTransforms(); Commit(); _follow.Snap(Vector3.zero);
            Assert.AreEqual(10f, Gap, .02f, "what is looked at does not push the camera in: it can be seen from every side");
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube); wall.name = "test wall"; wall.transform.position = new Vector3(0, 2, -5); wall.transform.localScale = new Vector3(10, 10, .2f);
            Physics.SyncTransforms(); _follow.Snap(Vector3.zero);
            Assert.Greater(_cam.transform.position.z, -4.9f, "in front of the wall"); Assert.Less(_cam.transform.position.z, -4f); Assert.Greater(Facing, .999f);
            for (var i = 0; i < 40; i++) { _follow.InspectDrag(3f, 0f, 0f); _follow.Snap(Vector3.zero); Assert.Greater(_cam.transform.position.z, -4.9f, "never through it while turning"); }
            _follow.Collide = false; _follow.Snap(Vector3.zero); Assert.AreEqual(10f, Gap, .02f, "the setting turns it off");
            UnityEngine.Object.DestroyImmediate(own); UnityEngine.Object.DestroyImmediate(wall);
        }

        [Test]
        public void ASmallThingCanBeLookedAtFromAFewCentimetres()
        {
            var shelf = GameObject.CreatePrimitive(PrimitiveType.Cube); shelf.name = "test wall shelf"; shelf.transform.position = new Vector3(0, 1.5f, 0); shelf.transform.localScale = new Vector3(2, .05f, 2);
            Physics.SyncTransforms(); _thing.transform.position = new Vector3(0, 1.56f, 0);   // a ring lying on a shelf
            Commit(); for (var i = 0; i < 80; i++) _follow.InspectWheel(1f); _follow.Snap(Vector3.zero);
            Assert.AreEqual(_follow.Inspect.MinDistance, Gap, .03f); Assert.Greater(_cam.transform.position.y, 1.525f, "above the shelf, not in it");
            UnityEngine.Object.DestroyImmediate(shelf);
        }

        [Test]
        public void TheMagnifierIsDrawnSharpWithItsPointInTheMiddleOfTheLens()
        {
            Assert.AreEqual(32, InspectCursor.SizeFor(1080)); Assert.AreEqual(48, InspectCursor.SizeFor(1440)); Assert.AreEqual(64, InspectCursor.SizeFor(2160));
            var t = InspectCursor.Make(64);
            try
            {
                Assert.AreEqual(64, t.width); Assert.AreEqual(TextureFormat.RGBA32, t.format);
                var glass = t.GetPixel(Mathf.RoundToInt(64 * InspectCursor.LensX), Mathf.RoundToInt(64 * InspectCursor.LensY)); Assert.That(glass.a, Is.InRange(.1f, .6f), "the glass shows the world through it");
                var ring = t.GetPixel(Mathf.RoundToInt(64 * InspectCursor.LensX), Mathf.RoundToInt(64 * (InspectCursor.LensY + .25f))); Assert.Greater(ring.a, .95f, "the ring is solid"); Assert.Greater(ring.r + ring.g + ring.b, 2.4f, "and light");
                Assert.Less(t.GetPixel(1, 62).a, .01f, "the corner is clear"); Assert.Greater(t.GetPixel(Mathf.RoundToInt(64 * .85f), Mathf.RoundToInt(64 * .15f)).a, .9f, "the handle");
            }
            finally { UnityEngine.Object.DestroyImmediate(t); }
        }

        [Test]
        public void GrassPhantomsAndTriggerZonesDoNotStopTheCamera()
        {
            Assert.IsTrue(WorldObjects.SolidForCamera(new WorldObjectState()));
            Assert.IsFalse(WorldObjects.SolidForCamera(new WorldObjectState { PrimitiveType = "grass" }));
            Assert.IsFalse(WorldObjects.SolidForCamera(new WorldObjectState { PhysicsJson = "{\"collision\":false}" }));
            Assert.IsFalse(WorldObjects.SolidForCamera(new WorldObjectState { PhysicsJson = "{\"trigger\":true}" }));
        }

        [Test]
        public void OnlyTheObjectsAroundThePointBecomeSolidAndOnlyOnce()
        {
            var host = new GameObject("objects"); var objects = host.AddComponent<WorldObjects>();
            try
            {
                Guid near = Guid.NewGuid(), far = Guid.NewGuid(), ghost = Guid.NewGuid();
                objects.Load("[{\"id\":\"" + near + "\",\"primitiveType\":\"cube\",\"positionX\":2},{\"id\":\"" + far + "\",\"primitiveType\":\"cube\",\"positionX\":400},{\"id\":\"" + ghost + "\",\"primitiveType\":\"cube\",\"positionX\":-2,\"physicsJson\":\"{\\\"collision\\\":false}\"}]");
                foreach (var id in new[] { near, far, ghost }) Assert.IsNotNull(objects.ViewOf(id));
                Assert.GreaterOrEqual(objects.EnsureCameraSolids(Vector3.zero, 50f), 1); Assert.AreEqual(0, objects.EnsureCameraSolids(Vector3.zero, 50f), "once");
                Assert.IsNotNull(objects.ViewOf(near).GetComponentInChildren<Collider>()); Assert.IsNull(objects.ViewOf(far).GetComponentInChildren<Collider>()); Assert.IsNull(objects.ViewOf(ghost).GetComponentInChildren<Collider>());
                Assert.IsTrue(objects.PickSurface(new Ray(new Vector3(2, 0, -10), Vector3.forward), 50f, out var at, out _, out var hit, out var part)); Assert.AreEqual(near, hit); Assert.IsNotNull(part); Assert.Less(at.z, 0f);
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }
    }
}
