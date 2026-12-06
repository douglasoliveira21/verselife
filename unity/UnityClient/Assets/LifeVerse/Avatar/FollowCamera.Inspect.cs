using System;
using LifeVerse.Shared.Camera;
using LifeVerse.Unity.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LifeVerse.Unity.Avatar
{
    /// <summary>What the ALT camera found under the cursor: the point, what carries it when it moves (a bone of a person, the part of an object that was hit; null for the ground) and what it is.</summary>
    public readonly struct InspectTarget
    {
        public readonly Vector3 Point; public readonly Transform Anchor; public readonly string Kind;
        public InspectTarget(Vector3 point, Transform anchor, string kind) { Point = point; Anchor = anchor; Kind = kind ?? ""; }
    }

    /// <summary>
    /// The ALT camera, as the inspection camera of the Second Life viewer. Holding ALT (alone) only shows the magnifier: moving the mouse moves the magnifier, nothing else.
    /// Pressing the left button with ALT takes the point under the magnifier (a person, an object, the ground) and, while the button is held, moving the mouse turns around it
    /// both ways. Letting go of the button stops the turning and the magnifier is the cursor again (while ALT is held); the next ALT + click takes a new point. The wheel with ALT
    /// comes closer and goes away. The camera follows the point when it moves. Letting go of ALT leaves the camera where it is; walking (or Esc, or R) brings it back behind
    /// the avatar, as in Second Life. CTRL + ALT + left button turns both ways too, CTRL + ALT + SHIFT + left button slides the point. Only this computer moves: nothing is sent.
    /// </summary>
    public sealed partial class FollowCamera
    {
        /// <summary>The choices of the settings (Câmera livre › Câmera ALT).</summary>
        public InspectOptions Inspect = new InspectOptions();
        /// <summary>ALT is held and the camera is the inspection camera (the magnifier is showing).</summary>
        public bool Inspecting { get; private set; }
        /// <summary>The camera has taken the point (the left button was pressed or the wheel turned with ALT): until then nothing moved.</summary>
        public bool InspectCommitted { get; private set; }
        /// <summary>The left button is held with ALT: moving the mouse turns around the point, the cursor is held still and the magnifier is drawn where the click was.</summary>
        public bool InspectDragging { get; private set; }
        /// <summary>True while the ALT camera holds the mouse: the tools (build, attachments) leave the clicks to it. One camera plays at a time.</summary>
        public static bool AltCameraActive { get; private set; }
        /// <summary>What the magnifier is over ("pessoa", "objeto", "chão"…) and where on the screen ALT went down (the magnifier stays there while the camera turns).</summary>
        public string InspectKind { get; private set; } = "";
        public Vector2 InspectCursorAt { get; private set; }
        /// <summary>What is under a ray for the ALT camera (set by the game); without it the free camera's <see cref="PickPoint"/> is used, without following.</summary>
        public Func<Ray, InspectTarget?> PickTarget;
        /// <summary>True while the keyboard belongs to the interface (typing in a field, the menu ⋮ or the radial menu open): ALT is then not the camera's.</summary>
        public Func<bool> KeyboardTaken;
        /// <summary>Asked to make the things around a point solid for the camera (the game adds colliders to the objects there, a few at a time). True when some are still left to do.</summary>
        public Func<Vector3, float, bool> PrepareSolids;
        /// <summary>What carries the point looked at (a bone, a part of an object), or null when the point stands still.</summary>
        public Transform FocusAnchor => _anchor;
        /// <summary>How far from the point the camera stands now (metres), after walls pulled it in.</summary>
        public float OrbitDistanceShown => _orbitClear;
        public InspectCursor Magnifier => _magnifier;

        private Transform _anchor; private Vector3 _anchorLocal;
        private InspectTarget? _prepared; private Vector2 _pressAt; private bool _altRefused, _locked; private int _skipInput;
        private Vector3 _solidsAt = new Vector3(float.NaN, 0f, 0f); private float _solidsTime; private bool _solidsMore;
        private float _orbitYaw, _orbitPitch, _orbitDistance, _orbitClear; private bool _orbitShown;
        private Vector3 _aimFrom; private float _aimTime = 1f, _aimSeconds;
        private InspectCursor _magnifier;

        /// <summary>One frame of the ALT camera. True when it took the mouse this frame (the rest of the camera then leaves it alone).</summary>
        private bool InspectUpdate(Mouse mouse, Keyboard keys)
        {
            var alt = keys != null && keys.altKey.isPressed;
            if (!alt || !Focused) { if (Inspecting) EndInspect(); _altRefused = false; return false; }
            if (_altRefused) return false;
            var ctrl = keys.ctrlKey.isPressed; var shift = keys.shiftKey.isPressed;
            if (!Inspecting)
            {
                var at = mouse.position.ReadValue();
                var gate = new InspectGate(Inspect.Enabled && Camera != null, KeyboardTaken?.Invoke() ?? false, ctrl, shift, AnyButton(mouse), OverInterface?.Invoke(at) ?? false, FirstPerson, Detached, Focused, Gesture != CameraGesture.None);
                if (!CameraInspectRules.CanStart(gate)) { _altRefused = true; return false; }   // this press of ALT is not the camera's: not until it is let go
                BeginInspect(at);
            }
            if (!InspectCommitted)
            {
                // another key with ALT before the camera moved (a key of the menu, ALT + V…): the press was for that, the view stays as it was
                if (ctrl || shift || OtherKeyWentDown(keys)) { EndInspect(); _altRefused = true; return false; }
                var wheel = mouse.scroll.ReadValue().y;
                if (mouse.leftButton.wasPressedThisFrame) CommitInspect(mouse.position.ReadValue());
                else if (Mathf.Abs(wheel) > .01f) CommitInspect(mouse.position.ReadValue(), false);   // the wheel comes closer to the point under the magnifier, the cursor stays free
                if (!InspectCommitted) return true;   // the magnifier is showing and follows the mouse: nothing turns without the click
            }
            if (!_zoomTarget.HasValue) { EndInspect(); _altRefused = true; return false; }   // Esc took the point away
            InspectInput(mouse, ctrl, shift);
            return true;
        }

        /// <summary>The game is in front (or the input is told to ignore the focus, as the self-check does).</summary>
        private static bool Focused => Application.isFocused || InputSystem.settings.backgroundBehavior == InputSettings.BackgroundBehavior.IgnoreFocus;

        private static bool AnyButton(Mouse mouse) => mouse.leftButton.isPressed || mouse.rightButton.isPressed || mouse.middleButton.isPressed;

        private static bool OtherKeyWentDown(Keyboard keys) => keys.anyKey.wasPressedThisFrame && !keys.leftAltKey.wasPressedThisFrame && !keys.rightAltKey.wasPressedThisFrame;

        /// <summary>ALT went down over the world: the magnifier shows and the point under it is found (once: nothing is searched again while the camera turns).</summary>
        public void BeginInspect(Vector2 screen)
        {
            if (Inspecting) return;
            Inspecting = true; InspectCommitted = false; AltCameraActive = true; InspectCursorAt = screen; _pressAt = screen;
            _prepared = PickInspect(screen); InspectKind = _prepared?.Kind ?? "";
            if (_magnifier == null) _magnifier = gameObject.AddComponent<InspectCursor>();
            _magnifier.Show();
        }

        /// <summary>The camera takes the point: it stays where it is and turns to look at it (gliding), and from now on turns around it.</summary>
        public void CommitInspect(Vector2 screen, bool hold = true)
        {
            if (!Inspecting || InspectCommitted) return;
            TakePoint(screen, hold);
        }

        /// <summary>ALT + left button (again): the point under the magnifier becomes the camera's point and, with <paramref name="hold"/>, the mouse turns around it until the button is let go.</summary>
        private void TakePoint(Vector2 screen, bool hold)
        {
            var target = (screen - _pressAt).sqrMagnitude > CameraInspectRules.CommitPixels * CameraInspectRules.CommitPixels || _prepared == null ? PickInspect(screen) : _prepared;
            _prepared = null; _pressAt = screen; InspectCursorAt = screen;
            if (target is { } t) { LookAtTarget(t); InspectKind = t.Kind; }
            InspectCommitted = true; _skipInput = 1;
            if (hold)
            {
                InspectDragging = true;
                if (Interactive) { UnityEngine.Cursor.lockState = CursorLockMode.Locked; _locked = true; }   // the mouse turns the camera without the cursor running off the window
                _magnifier?.Pin(InspectCursorAt);
            }
            MakeSolid(true);
        }

        /// <summary>The left button was let go with ALT still held: the turning stops, the cursor comes back where the click was and the magnifier is the cursor again.</summary>
        public void ReleaseInspectDrag()
        {
            if (!InspectDragging) return;
            InspectDragging = false;
            if (_locked) { _locked = false; UnityEngine.Cursor.lockState = CursorLockMode.None; Mouse.current?.WarpCursorPosition(InspectCursorAt); }
            _magnifier?.Unpin();
        }

        /// <summary>ALT was let go (or the game lost the focus): the magnifier goes, the cursor comes back where it was, and the camera stays where it is.</summary>
        public void EndInspect()
        {
            if (!Inspecting) return;
            Inspecting = false; InspectCommitted = false; InspectDragging = false; AltCameraActive = false; _prepared = null;
            if (_locked) { _locked = false; UnityEngine.Cursor.lockState = CursorLockMode.None; Mouse.current?.WarpCursorPosition(InspectCursorAt); }
            _magnifier?.Hide();
        }

        /// <summary>Puts the camera's point on what was found, keeping the camera where it is: the distance is how far it is, the angles point from the camera at it.</summary>
        public void LookAtTarget(InspectTarget target)
        {
            var camera = Camera != null ? Camera : UnityEngine.Camera.main; var from = camera != null ? camera.transform.position : target.Point - Vector3.forward * 5f;
            var aimDepth = Vector3.Distance(from, target.Point);
            _aimFrom = camera != null ? from + camera.transform.forward * Mathf.Max(.1f, aimDepth) : target.Point; _aimTime = 0f; _aimSeconds = .08f + .3f * Inspect.Smoothing;
            _zoomTarget = target.Point; _anchor = target.Anchor; _anchorLocal = _anchor != null ? _anchor.InverseTransformPoint(target.Point) : Vector3.zero;
            ZoomDistance = Mathf.Clamp(aimDepth, Inspect.MinDistance, Inspect.MaxDistance);
            var look = target.Point - from;
            if (look.sqrMagnitude > 1e-6f) { look.Normalize(); Yaw = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg; Pitch = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(look.y, -1f, 1f)) * Mathf.Rad2Deg, -CameraInspectRules.PitchLimit, CameraInspectRules.PitchLimit); }
        }

        private InspectTarget? PickInspect(Vector2 screen)
        {
            var camera = Camera != null ? Camera : UnityEngine.Camera.main; if (camera == null) return null;
            var ray = camera.ScreenPointToRay(screen);
            if (PickTarget?.Invoke(ray) is { } found) return found;
            if (PickPoint?.Invoke(ray) is { } point) return new InspectTarget(point, null, "ponto");
            return new InspectTarget(ray.GetPoint(10f), null, "vazio");   // nothing under the cursor: a point 10 m ahead, so the camera still turns
        }

        /// <summary>The mouse while the camera holds the point: only with the left button held does moving turn around it (both ways); letting go stops it and shows the
        /// magnifier again; a new click takes a new point. CTRL + SHIFT slides the point instead. The wheel comes closer.</summary>
        private void InspectInput(Mouse mouse, bool ctrl, bool shift)
        {
            if (!InspectDragging && mouse.leftButton.wasPressedThisFrame) TakePoint(mouse.position.ReadValue(), true);
            else if (InspectDragging && !mouse.leftButton.isPressed) ReleaseInspectDrag();
            var d = mouse.delta.ReadValue(); if (_skipInput > 0) { _skipInput--; d = Vector2.zero; }
            if (InspectDragging)
            {
                if (ctrl && shift) Drag(CameraGesture.Pan, d.x, d.y);
                else if (!shift) InspectDrag(d.x, d.y, 0f);
            }
            var wheel = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(wheel) > .01f) InspectWheel(Mathf.Sign(wheel) * (ctrl ? FreeOptions.PrecisionZoomSpeed : 1f));
            if (_solidsMore || Time.unscaledTime - _solidsTime > .5f) MakeSolid(false);
        }

        /// <summary>A movement of the mouse (pixels): <paramref name="dx"/> and <paramref name="dy"/> turn around the point, <paramref name="dolly"/> (a vertical drag) comes closer.</summary>
        public void InspectDrag(float dx, float dy, float dolly)
        {
            if (!_zoomTarget.HasValue) return;
            var (yaw, pitch) = CameraInspectRules.Orbit(Yaw, Pitch, dx, dy, Sensitivity, Inspect, InvertY); Yaw = yaw; Pitch = pitch;
            if (Mathf.Abs(dolly) > 0f) ZoomDistance = CameraInspectRules.Dolly(ZoomDistance, dolly, Inspect);
        }

        /// <summary>Wheel notches (positive: closer), towards the point.</summary>
        public void InspectWheel(float notches)
        {
            if (!_zoomTarget.HasValue) return; ZoomDistance = CameraInspectRules.Zoom(ZoomDistance, notches, Inspect);
        }

        /// <summary>Asks the game to make the objects around the point solid for the camera: on taking the point, and then when the point has moved away from where it was asked.</summary>
        private void MakeSolid(bool now)
        {
            if (PrepareSolids == null || !_zoomTarget.HasValue) return; var at = _zoomTarget.Value;
            if (!now && !_solidsMore && !float.IsNaN(_solidsAt.x) && (at - _solidsAt).sqrMagnitude < 4f) { _solidsTime = Time.unscaledTime; return; }
            _solidsAt = at; _solidsTime = Time.unscaledTime; _solidsMore = PrepareSolids(at, Mathf.Min(Inspect.MaxDistance, 80f));
        }

        /// <summary>The camera looking at a point of the world: it glides around the point on a sphere (never cutting across it), follows the thing carrying the point,
        /// stands in front of walls and above the ground, and turns to the point without a jump.</summary>
        private void PlaceOrbit(Camera camera, bool snap, float dt)
        {
            if (_anchor != null) _zoomTarget = _anchor.TransformPoint(_anchorLocal);   // a destroyed thing reads as null: the point then stays where it was last
            var focus = _zoomTarget.Value; Focus = focus; Roll = 0f;
            if (!_orbitShown || snap)
            {
                var off = _position - focus; var length = off.magnitude;
                if (snap || length < 1e-3f) { _orbitYaw = Yaw; _orbitPitch = Pitch; _orbitDistance = ZoomDistance; }
                else { var look = -off / length; _orbitYaw = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg; _orbitPitch = -Mathf.Asin(Mathf.Clamp(look.y, -1f, 1f)) * Mathf.Rad2Deg; _orbitDistance = length; }
                _orbitClear = _orbitDistance; _orbitShown = true;
            }
            var rate = CameraInspectRules.Rate(Inspect.Smoothing);
            _orbitYaw = CameraInspectRules.GlideAngle(_orbitYaw, Yaw, dt, rate); _orbitPitch = CameraInspectRules.Glide(_orbitPitch, Pitch, dt, rate); _orbitDistance = CameraInspectRules.Glide(_orbitDistance, ZoomDistance, dt, rate);
            var back = -(Quaternion.Euler(_orbitPitch, _orbitYaw, 0f) * Vector3.forward);
            var safe = Collide ? SafeOrbitDistance(focus, back, _orbitDistance) : _orbitDistance;
            _orbitClear = snap ? safe : CameraInspectRules.FollowObstruction(_orbitClear, safe, dt, rate);
            var wanted = focus + back * _orbitClear;
            if (Terrain != null && Terrain.Map != null) { var game = GameSpace.ToGame(wanted); var ground = Terrain.Map.SampleHeight(game.x, game.z) + ClearGround * .5f; if (wanted.y < ground && Terrain.Map.SeaLevel < ground) wanted.y = ground; }
            _position = wanted;
            var aim = focus; if (_aimTime < _aimSeconds && !snap) { _aimTime += dt; var k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_aimTime / Mathf.Max(1e-3f, _aimSeconds))); aim = Vector3.Lerp(_aimFrom, focus, k); }
            camera.transform.position = _position; var view = aim - _position;
            if (view.sqrMagnitude > 1e-8f) camera.transform.rotation = Quaternion.LookRotation(view, Vector3.up);
        }

        /// <summary>How far from the point the camera may stand along <paramref name="back"/>: a sphere is swept from the point (what the point itself is on does not count, so it can be
        /// looked at from every side) and the ground is checked; the sphere is smaller close up, so a small thing can still be looked at from a few centimetres.</summary>
        public float SafeOrbitDistance(Vector3 focus, Vector3 back, float distance)
        {
            if (distance <= 1e-3f) return distance; float? hit = null; var radius = CameraInspectRules.ProbeRadius(distance);
            if (Physics.SphereCast(focus, radius, back, out var h, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) hit = h.distance;
            if (Terrain != null && Terrain.Map != null && Terrain.Raycast(new Ray(focus, back), distance) is { } ground) { var at = Vector3.Distance(focus, ground) - radius; if (at > .05f && (hit == null || at < hit.Value)) hit = at; }
            return CameraInspectRules.SafeDistance(distance, hit, .02f, Mathf.Min(Inspect.MinDistance, .1f));
        }

        private void OnApplicationFocus(bool focused) { if (!focused && !Focused) EndInspect(); }

        private void OnDisable() { EndInspect(); }
    }
}
