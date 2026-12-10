using System;
using System.Collections.Generic;
using LifeVerse.Shared.Networking;
using LifeVerse.Shared.Terrain;
using LifeVerse.Unity.World;
using LifeVerse.Wire;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LifeVerse.Unity.Avatar
{
    /// <summary>What the person asks for in one instant: a direction relative to the camera and the buttons.</summary>
    public struct PlayerInputSample
    {
        public float Forward, Right;                    // -1..1, relative to where the camera looks
        public bool Run, Jump, Descend, Fly, Sit, Typing; // Fly and Sit are one-shot toggles: true for a single step
        /// <summary>The run key itself (and a double tap), for flying fast: "always run" does not mean always flying fast.</summary>
        public bool Fast;
    }

    /// <summary>
    /// The person playing: reads the keyboard, sends the movement to the island server 60 times a second and moves its own body with the same rules at once (the server's
    /// <see cref="AuthoritativeMovement"/>, from the shared code), so the avatar answers without waiting for the network. Every snapshot says where the server put the
    /// avatar after the last input it processed; the position the player had at that same input is compared with it, and the difference is closed (gently when small, at
    /// once when large), which is what keeps walls, other people's obstacles and a bad connection from drifting the two apart. The server decides; this only predicts.
    /// Sitting on an object is decided by the island: the game asks (<see cref="SitOnObject"/>) and draws the person where the island puts them.
    /// Whatever puts the person down (X, a chair, a script, a vehicle), <see cref="Seating"/> knows it: while seated the walking keys move the camera, not the body, and the HUD shows "Levantar".
    /// </summary>
    public sealed class LocalPlayer : MonoBehaviour
    {
        public const float Step = 1f / 60f;
        private int _landingsSeen;

        public WorldClient Client; public TerrainView Terrain; public PlayerViews Views; public FollowCamera Follow; public VehicleViews Vehicles;
        /// <summary>Sitting and getting up, whatever caused it (see <see cref="AvatarSeating"/>).</summary>
        public readonly AvatarSeating Seating = new AvatarSeating();
        /// <summary>What the walking keys asked of the camera in the last step while seated: x right, y up, z forward (each -1..1).</summary>
        public Vector3 SeatedCameraInput { get; private set; }
        /// <summary>True while the person types in the chat: the avatar types on a keyboard for everybody to see (set by the chat window).</summary>
        public bool Typing;
        /// <summary>Running is the normal pace and Shift walks (settings).</summary>
        public bool AlwaysRun;
        /// <summary>The vehicle this person drives now, or null.</summary>
        public VehicleView Driving { get; private set; }
        public float LastHeadPitchSent { get; private set; }
        private float _headSentAt = -10f;
        /// <summary>When set it replaces the keyboard (tests and scripted walks).</summary>
        public Func<PlayerInputSample> Scripted;
        /// <summary>The movement buttons on screen (the "Mover" window): what it says is added to the keyboard. Null when there are none.</summary>
        public Func<PlayerInputSample> Pad;

        /// <summary>What the keyboard and the buttons on screen ask for together: the directions add up (never past 1), a button pressed in either counts.</summary>
        public static PlayerInputSample Merge(PlayerInputSample keys, PlayerInputSample pad)
        {
            keys.Forward = Mathf.Clamp(keys.Forward + pad.Forward, -1f, 1f); keys.Right = Mathf.Clamp(keys.Right + pad.Right, -1f, 1f);
            keys.Run |= pad.Run; keys.Fast |= pad.Fast; keys.Jump |= pad.Jump; keys.Descend |= pad.Descend; return keys;
        }

        private PlayerInputSample Sample()
        {
            var sample = Scripted != null ? Scripted() : Pad == null ? ReadKeyboard() : Merge(ReadKeyboard(), Pad());
            if (!Seating.KeysToCamera) { ReleaseSeatKeys(); return sample; }
            var body = ToCamera(sample, out var camera);
            SeatedCameraInput = SplitSeatKeys(camera, SeatControlsNow, out var held); SendSeatKeys(held); return body;
        }

        /// <summary>What the walking keys do on the seat now: the camera (a chair, and any seat whose script chose nothing), a vehicle's script, or the keys a custom seat registered. The island tells it when sitting.</summary>
        public LifeVerse.Shared.Building.SeatControlSet SeatControlsNow { get; private set; } = LifeVerse.Shared.Building.SeatControlSet.Default;
        public Guid? SeatControlsObject { get; private set; }
        /// <summary>The seat keys held now (bits in the order of SeatControls.Keys) and how many presses and releases went to the island.</summary>
        public int SeatKeysHeld { get; private set; }
        public int SeatKeysSent { get; private set; }

        /// <summary>The island said what the keys do on a seat ("seat_controls"); anything else is ignored.</summary>
        public bool OnSeatControls(string json)
        {
            if (!(LifeVerse.Shared.Building.SeatControls.Parse(json) is { } told)) return false;
            ReleaseSeatKeys(); SeatControlsNow = told.Set; SeatControlsObject = told.ObjectId; return true;
        }

        /// <summary>Takes out of the camera's vector the keys the seat gives to its script (registered first, then the mode's default); the bits say which of those are held.
        /// A key goes one place only: the camera never moves with a key the script hears.</summary>
        public static Vector3 SplitSeatKeys(Vector3 camera, LifeVerse.Shared.Building.SeatControlSet set, out int held)
        {
            held = 0; var keys = LifeVerse.Shared.Building.SeatControls.Keys;
            bool[] down = { camera.z > .5f, camera.z < -.5f, camera.x < -.5f, camera.x > .5f, camera.y > .5f, camera.y < -.5f };   // W S A D UP DOWN
            for (var i = 0; i < keys.Length; i++)
            {
                if (LifeVerse.Shared.Building.SeatControls.ActionFor(set, keys[i]) == null) continue;
                if (down[i]) held |= 1 << i;
                if (i == 0 && camera.z > 0f || i == 1 && camera.z < 0f) camera.z = 0f;
                if (i == 2 && camera.x < 0f || i == 3 && camera.x > 0f) camera.x = 0f;
                if (i == 4 && camera.y > 0f || i == 5 && camera.y < 0f) camera.y = 0f;
            }
            return camera;
        }

        private void SendSeatKeys(int held)
        {
            var changed = held ^ SeatKeysHeld; if (changed == 0) return;
            var keys = LifeVerse.Shared.Building.SeatControls.Keys;
            for (var i = 0; i < keys.Length; i++)
                if ((changed & (1 << i)) != 0 && Client != null && Client.SendScriptResponse("{\"seat_input\":true,\"key\":\"" + keys[i] + "\",\"pressed\":" + ((held & (1 << i)) != 0 ? "true" : "false") + "}")) SeatKeysSent++;
            SeatKeysHeld = held;
        }

        /// <summary>Got up, or the seat changed: whatever the script was told is held is let go.</summary>
        private void ReleaseSeatKeys()
        {
            if (SeatKeysHeld != 0) SendSeatKeys(0);
        }
        private bool _seatedBefore;

        /// <summary>Seated (not driving), the directions go to the camera (x right, y up, z forward) and the body gets none: it stays on the seat, whatever is held.</summary>
        public static PlayerInputSample ToCamera(PlayerInputSample sample, out Vector3 camera)
        {
            camera = new Vector3(Mathf.Clamp(sample.Right, -1f, 1f), (sample.Jump ? 1f : 0f) - (sample.Descend ? 1f : 0f), Mathf.Clamp(sample.Forward, -1f, 1f));
            sample.Forward = 0f; sample.Right = 0f; sample.Jump = false; sample.Descend = false; sample.Run = false; sample.Fast = false; return sample;
        }

        public AuthoritativePlayerState State { get; } = new AuthoritativePlayerState();
        public NetworkMotionState Motion { get; private set; }
        public bool Spawned { get; private set; }
        public uint Sequence { get; private set; }
        public int Corrections { get; private set; }
        public float LastError { get; private set; }
        public float HeadingDegrees { get; private set; }
        /// <summary>How quickly one's own drawn body turns to where it goes (per second, easing out): about a quarter of a second for most of a turn.</summary>
        public const float BodyTurnRate = 9f;
        /// <summary>Where one's own body is drawn facing now, on its way to <see cref="HeadingDegrees"/>.</summary>
        public float DrawnHeading => _drawnHeading;
        private float _drawnHeading; private bool _drawnHeadingSet;
        public Vector3 GamePosition => new Vector3(State.X, State.Y, State.Z);

        // ---- walking to a point (a double click on the ground) ----
        /// <summary>Where the person is walking to by themselves (game space), or null. Walking, jumping, flying or sitting by hand ends it.</summary>
        public Vector3? WalkTarget { get; private set; }
        /// <summary>How near is "there", and how long without getting nearer before giving up (a wall, an object in the way).</summary>
        public const float ArriveDistance = .35f, GiveUpSeconds = 1.5f;
        private float _nearest, _noCloser;

        /// <summary>Walks to a point of the ground. False while sitting or driving.</summary>
        public bool WalkTo(Vector3 gamePoint)
        {
            if (!Spawned || State.Seated || ServerSeated || OnObjectSeat || Driving != null) return false;
            WalkTarget = gamePoint; _nearest = float.MaxValue; _noCloser = 0f; return true;
        }

        public void StopWalking() => WalkTarget = null;

        /// <summary>The direction of this step toward the point being walked to, or false when the walk is over.</summary>
        private bool Toward(out float x, out float z)
        {
            x = z = 0f; if (!(WalkTarget is { } goal)) return false;
            var dx = goal.x - State.X; var dz = goal.z - State.Z; var left = Mathf.Sqrt(dx * dx + dz * dz);
            if (left < _nearest - .05f) { _nearest = left; _noCloser = 0f; } else _noCloser += Step;
            if (left < ArriveDistance || _noCloser > GiveUpSeconds || State.Seated) { StopWalking(); return false; }
            x = dx / left; z = dz / left; return true;
        }

        /// <summary>Double tap forward to run, hold jump to fly.</summary>
        public readonly MoveGestures Gestures = new MoveGestures();
        private float _accumulator, _flightAsked; private bool _flyEdge, _sitEdge, _flightWanted;
        private readonly Dictionary<uint, Vector3> _history = new Dictionary<uint, Vector3>();

        // ---- what is drawn: the movement is computed 60 times a second and the screen draws at its own pace ----
        private Vector3 _before, _ease; private readonly List<uint> _since = new List<uint>();
        /// <summary>Where the body is drawn: between the last two steps, so it advances on every frame, with what the island corrected spread over a few frames.</summary>
        public Vector3 DrawnPosition { get; private set; }
        /// <summary>How far the island may disagree before the prediction moves toward it, running and standing (metres), and which part of the difference each answer closes.</summary>
        public const float MovingTolerance = .3f, RestTolerance = .08f, CorrectionShare = .12f;

        public void Attach(WorldClient client, TerrainView terrain, PlayerViews views, FollowCamera follow)
        {
            Client = client; Terrain = terrain; Views = views; Follow = follow; views.SelfIsExternal = true;
            client.PlayerSpawned += OnSpawn; client.SnapshotReceived += OnSnapshot;
            // attached after joining: start from where the server last put this body
            var self = client.SelfPeerId >= 0 ? views.ViewOf(client.SelfPeerId) : null;
            if (self != null) { State.X = self.TargetGame.x; State.Y = self.TargetGame.y; State.Z = self.TargetGame.z; Spawned = true; if (follow != null) follow.Snap(GamePosition); }
        }

        private void OnSpawn(SpawnPlayerMessage spawn)
        {
            if (spawn.PeerId != Client.SelfPeerId) return;
            State.X = spawn.X; State.Y = spawn.Y; State.Z = spawn.Z; State.VelocityX = State.VelocityY = State.VelocityZ = 0f; Spawned = true; StopWalking();
            if (Follow != null) Follow.Snap(GamePosition);
        }

        private PlayerInputSample ReadKeyboard()
        {
            var sample = new PlayerInputSample(); var keyboard = Keyboard.current; if (keyboard == null || (Follow != null && Follow.Detached)) return sample;   // the detached camera takes the walking keys
            sample.Forward = (KeyBindings.Held(GameAction.Forward) ? 1f : 0f) - (KeyBindings.Held(GameAction.Back) ? 1f : 0f);
            sample.Right = (KeyBindings.Held(GameAction.Right) ? 1f : 0f) - (KeyBindings.Held(GameAction.Left) ? 1f : 0f);
            sample.Run = (KeyBindings.Held(GameAction.Run) ^ AlwaysRun) || Gestures.Running; sample.Fast = KeyBindings.Held(GameAction.Run) || Gestures.Running; sample.Jump = KeyBindings.Held(GameAction.Jump); sample.Descend = KeyBindings.Held(GameAction.Descend);
            return sample;
        }

        private void Update()
        {
            if (!Typing) { if (KeyBindings.Pressed(GameAction.Fly)) _flyEdge = true; if (KeyBindings.Pressed(GameAction.Sit)) RequestSit(); if (KeyBindings.Pressed(GameAction.Vehicle)) ToggleVehicle(); }   // seated, the walking keys move the camera (see Sample)
            if (Gestures.Tick(Time.deltaTime, Time.unscaledTime, KeyBindings.Held(GameAction.Forward), KeyBindings.Held(GameAction.Jump), Typing || (Follow != null && Follow.Detached), Spawned && !State.Flying && !State.Swimming && !State.Seated && Driving == null)) _flyEdge = true;
            GestureKeys();
            Advance(Time.deltaTime);
        }

        /// <summary>Runs as many 1/60 s steps as the elapsed time holds (the game calls it every frame, tests with a chosen time).</summary>
        public void Advance(float delta)
        {
            if (!Spawned || Client == null || !Client.Authenticated) return;
            _accumulator = Mathf.Min(_accumulator + delta, .25f);
            var driving = Vehicles != null ? Vehicles.DrivenBy(Client.SelfPeerId) : null;
            if (driving != null && Driving == null) { _history.Clear(); StopWalking(); State.Flying = false; State.VelocityX = State.VelocityY = State.VelocityZ = 0f; }
            Driving = driving;
            while (_accumulator >= Step) { _accumulator -= Step; _before = GamePosition; if (Driving != null) DriveOnce(); else StepOnce(); }
            if (Driving != null) { State.X = Driving.GamePosition.x; State.Y = Driving.GamePosition.y + LifeVerse.Shared.Vehicles.VehicleFleet.DriverHeight; State.Z = Driving.GamePosition.z; State.Seated = true; Motion = NetworkMotionState.Sit; HeadingDegrees = -Driving.Yaw * Mathf.Rad2Deg; }
            SendHeadLook();
            KeepAskingForSeat();
            Seating.Observe(Posture, Time.realtimeSinceStartup);
            if (_seatedBefore && !Seating.Seated) { ReleaseSeatKeys(); SeatControlsNow = LifeVerse.Shared.Building.SeatControlSet.Default; SeatControlsObject = null; }   // up: the next seat says its own
            _seatedBefore = Seating.Seated;
            if (!Seating.KeysToCamera) SeatedCameraInput = Vector3.zero;
            else if (Follow != null && SeatedCameraInput != Vector3.zero) Follow.MoveSeated(SeatedCameraInput, delta);   // the body stays, the view moves
            _ease = Vector3.Lerp(_ease, Vector3.zero, 1f - Mathf.Exp(-14f * delta));
            DrawnPosition = Driving == null && (GamePosition - _before).sqrMagnitude < 1f ? Vector3.Lerp(_before, GamePosition, Mathf.Clamp01(_accumulator / Step)) + _ease : GamePosition;
            var posture = Posture; var shown = DrawnPosition;
            // the body turns round to where it goes in a moment, as the others' do, instead of facing the new way at once (seated or driving it faces at once)
            if (!_drawnHeadingSet || Driving != null || State.Seated || ServerSeated || OnObjectSeat) { _drawnHeading = HeadingDegrees; _drawnHeadingSet = true; }
            else _drawnHeading = Mathf.LerpAngle(_drawnHeading, HeadingDegrees, 1f - Mathf.Exp(-BodyTurnRate * delta));
            var shownHeading = _drawnHeading;
            var view = Views != null ? Views.ViewOf(Client.SelfPeerId) : null;
            if (view != null)
            {
                var inside = Follow != null && Follow.FirstPerson;
                // from inside the head the body turns with the look, so that looking down shows it where it should be
                view.External = true; view.SetPose(shown, inside && !AvatarSeating.IsSeated(posture) ? Follow.Yaw : shownHeading, new Vector3(State.VelocityX, State.VelocityY, State.VelocityZ), Motion, posture);
                if (Follow != null) view.SetFirstPersonView(inside);
            }
            if (Follow != null)
            {
                var h = Follow.Yaw * Mathf.Deg2Rad; var strafe = State.VelocityX * Mathf.Cos(h) + State.VelocityZ * Mathf.Sin(h);   // the part of the velocity along the camera's right
                Follow.Crouched = posture == NetworkPosture.Crouching;
                Follow.Speeding = State.Flying && State.VelocityX * State.VelocityX + State.VelocityZ * State.VelocityZ > (AuthoritativeMovement.FlySpeed + 1f) * (AuthoritativeMovement.FlySpeed + 1f);
                if (view != null && view.Landings != _landingsSeen) { _landingsSeen = view.Landings; Follow.Land(view.Landing); }
                var eyes = Follow.FirstPerson && view != null ? view.EyeOffset() : null;
                if (eyes.HasValue && !Follow.LandingMotion) eyes = eyes.Value + Vector3.up * view.LandingDrop;   // asked not to move on landing: the eyes stay up
                Follow.Follow(shown, Mathf.Sqrt(State.VelocityX * State.VelocityX + State.VelocityZ * State.VelocityZ), State.Grounded, strafe, eyes);
            }
        }

        // ---- sitting ----
        /// <summary>What the island last said about sitting (the prediction can flicker between a toggle and its confirmation; this does not).</summary>
        public bool ServerSeated { get; private set; }
        /// <summary>The posture the island last told for this person.</summary>
        public NetworkPosture ServerPosture { get; private set; }
        /// <summary>Whether the island has this person sitting on an object.</summary>
        public bool OnObjectSeat => ServerPosture == NetworkPosture.SeatedObject;
        /// <summary>How the own body is held, as drawn now: what the island says for seats, the prediction for the rest.</summary>
        public NetworkPosture Posture => Driving != null ? NetworkPosture.Driving : OnObjectSeat && State.Seated ? NetworkPosture.SeatedObject : State.Seated ? NetworkPosture.SeatedGround : State.Crouching ? NetworkPosture.Crouching : NetworkPosture.Standing;
        public int SeatRetries => _retries; public bool WantSeat => _wantSeat.HasValue;
        private bool? _wantSeat; private float _retryAt; private int _retries; private uint _askSeq, _lastProcessed; private bool _asking;
        /// <summary>A sit toggle can still be lost on the way (the island keeps one input per tick): while the island has not confirmed what was asked, ask again, a few times.</summary>
        private void KeepAskingForSeat()
        {
            if (!_wantSeat.HasValue) return; if (ServerSeated == _wantSeat.Value) { _wantSeat = null; return; }
            if (Time.realtimeSinceStartup < _retryAt || _askSeq == 0 || _lastProcessed < _askSeq) return;   // only when the island has used the input that carried the toggle and still disagrees
            if (_retries >= 4) { _wantSeat = null; return; }
            _retries++; _retryAt = Time.realtimeSinceStartup + 1.2f; _sitEdge = true; _askSeq = 0;
        }
        /// <summary>Asks the island for a place on an object. False while flying, swimming, driving or already sitting (the island may still refuse: see <c>WorldClient.SeatRejected</c>).</summary>
        public bool SitOnObject(Guid objectId)
        {
            if (!Spawned || Client == null || State.Seated || ServerSeated || State.Flying || State.Swimming || Driving != null) return false;
            StopWalking(); _wantSeat = null; Seating.AskedForObject(Time.realtimeSinceStartup); return Client.Send(new SitOnObjectMessage(objectId.ToString()));
        }

        /// <summary>Gets up, however the person sat down: the "Levantar" button, X, the menu. Out of a vehicle when driving. False when not seated or already getting up (pressing twice sends one request).</summary>
        public bool StandUp()
        {
            var now = Time.realtimeSinceStartup;
            if (!Seating.RequestStand(now))
            {
                if (Seating.Seated || !(ServerSeated || State.Seated || Driving != null)) return false;
                Seating.Observe(Posture, now); if (!Seating.RequestStand(now)) return false;   // sat down this very frame: the controller has not seen it yet
            }
            if (Driving != null || Seating.Origin == SeatOrigin.Vehicle) { if (Client != null) Client.Send(new ExitVehicleMessage()); return true; }
            _sitEdge = true; _wantSeat = false; _retries = 0; _retryAt = now + 1.2f; return true;
        }

        /// <summary>Asks to start or stop flying (the F key, the radial menu).</summary>
        public void RequestFlight() => _flyEdge = true;
        /// <summary>Sits where the person is, or stands up (the X key).</summary>
        public void RequestSit() { if (Seating.Seated || ServerSeated || State.Seated) StandUp(); else _sitEdge = true; }

        // ---- vehicles: the server drives the car and pins the driver to it; the client sends the throttle, the steering and the brake ----

        /// <summary>E: get into the nearest vehicle (within 4 m), or out of the one being driven.</summary>
        public bool ToggleVehicle()
        {
            if (!Spawned || Client == null || Vehicles == null) return false;
            if (Driving != null) { Client.Send(new ExitVehicleMessage()); return true; }
            var car = Vehicles.Nearest(GamePosition, LifeVerse.Shared.Vehicles.VehicleFleet.EnterRange); if (car == null) return false;
            State.Flying = false; Client.Send(new EnterVehicleMessage(car.Id)); return true;
        }

        private void DriveOnce()
        {
            var sample = Sample();
            Sequence++; Client.Send(new SubmitVehicleInputMessage(Mathf.Clamp(sample.Forward, -1f, 1f), Mathf.Clamp(sample.Right, -1f, 1f), sample.Jump));
        }

        /// <summary>Tells the others how far up or down the person looks (only through their own eyes), as the shared rules allow: when it changed enough, and again every second.</summary>
        private void SendHeadLook()
        {
            var pitch = Follow != null && Follow.FirstPerson ? Mathf.Clamp(-Follow.Pitch * Mathf.Deg2Rad, -HeadLook.AcceptedPitch, HeadLook.AcceptedPitch) : 0f;
            Views?.ViewOf(Client.SelfPeerId)?.ApplyHeadLook(pitch);
            var since = Time.realtimeSinceStartup - _headSentAt;
            if (!HeadLook.ShouldSend(LastHeadPitchSent, pitch, TimeSpan.FromSeconds(since))) return;
            _headSentAt = Time.realtimeSinceStartup; LastHeadPitchSent = pitch; Client.Send(new HeadLookMessage(pitch));
        }

        // ---- gestures: wave and dance are input flags the server turns into a motion state (sent every step while they last); the others are told once ----
        private float _waveLeft, _danceLeft;
        public const float WaveSeconds = 2.5f, DanceSeconds = 5f;
        public bool Gesturing => _waveLeft > 0f || _danceLeft > 0f || (Views != null && Views.ViewOf(Client.SelfPeerId) is { } own && own.ActiveGesture != AvatarView.Gesture.None);

        /// <summary>Starts a gesture by name: wave, dance, applaud, point, greet, laugh, sitfloor. Not while sitting, flying, swimming or moving.</summary>
        public bool StartGesture(string name)
        {
            if (!Spawned || State.Seated || State.Flying || State.Swimming) return false;
            switch (name)
            {
                case "wave": _waveLeft = WaveSeconds; _danceLeft = 0f; return true;
                case "dance": _danceLeft = DanceSeconds; _waveLeft = 0f; return true;
            }
            var id = System.Array.IndexOf(new[] { "applaud", "point", "greet", "laugh", "sitfloor" }, name); if (id < 0) return false;
            _waveLeft = _danceLeft = 0f; Client.Send(new GestureMessage(id)); Views?.ViewOf(Client.SelfPeerId)?.PlayGesture(id, ExtraGestures.Seconds); return true;
        }

        /// <summary>Avatar › Parar animações: ends the wave or the dance (the others see it end) and the short gesture on the own body. A short gesture already sent ends by itself on the others' screens: the island has no message to stop it.</summary>
        public void StopGestures()
        {
            _waveLeft = _danceLeft = 0f;
            if (Client != null) Views?.ViewOf(Client.SelfPeerId)?.StopGesture();
            Views?.StopSelfPlayed();   // and an animation of the inventory played in the world
        }

        private void GestureKeys()
        {
            if (Typing) return;   // letters typed in the chat are not gestures
            if (KeyBindings.Pressed(GameAction.Wave)) StartGesture("wave"); if (KeyBindings.Pressed(GameAction.Dance)) StartGesture("dance");
            if (KeyBindings.Pressed(GameAction.Applaud)) StartGesture("applaud"); if (KeyBindings.Pressed(GameAction.Point)) StartGesture("point");
            if (KeyBindings.Pressed(GameAction.Greet)) StartGesture("greet"); if (KeyBindings.Pressed(GameAction.Laugh)) StartGesture("laugh");
        }

        private void StepOnce()
        {
            var sample = Sample();
            sample.Typing |= Typing;
            if (_flyEdge) { sample.Fly = true; _flyEdge = false; }
            if (_sitEdge) { sample.Sit = true; _sitEdge = false; _asking = true; }
            if (sample.Forward != 0f || sample.Right != 0f || sample.Jump || sample.Descend || sample.Fly || sample.Sit) StopWalking();   // doing it by hand ends the walk to a point
            // flying is a state the server is asked for (reliable, idempotent), not a per-step input: ask, and take it at once locally as the server will
            if (sample.Fly && !State.Seated)
            {
                var wanted = !State.Flying; State.Flying = wanted; if (wanted) { State.Swimming = false; State.VelocityY = Mathf.Max(State.VelocityY, 2f); }
                _flightWanted = wanted; _flightAsked = Time.realtimeSinceStartup; Client.Send(new SetFlightMessage(wanted));
            }
            sample.Fly = false;
            // the direction relative to the camera: the camera's heading h (Unity, degrees) looks along game (sin h, -cos h); right of it is (cos h, sin h)
            var h = (Follow != null ? Follow.Yaw : 0f) * Mathf.Deg2Rad; float fx = Mathf.Sin(h), fz = -Mathf.Cos(h), rx = Mathf.Cos(h), rz = Mathf.Sin(h);
            var x = fx * sample.Forward + rx * sample.Right; var z = fz * sample.Forward + rz * sample.Right;
            if (Toward(out var tx, out var tz)) { x = tx; z = tz; }
            var length = Mathf.Sqrt(x * x + z * z); if (length > 1f) { x /= length; z /= length; }
            var flags = InputFlags.None;
            // on the ground the key that goes down crouches
            if (sample.Descend && !State.Flying && !State.Swimming && !State.Seated) flags |= InputFlags.Crouch;
            // moving, jumping, flying or sitting ends a gesture
            if (length > .05f || sample.Jump || sample.Fly || sample.Sit || State.Flying || State.Seated || State.Swimming) { _waveLeft = _danceLeft = 0f; Views?.ViewOf(Client.SelfPeerId)?.StopGesture(); }
            if (_waveLeft > 0f) { flags |= InputFlags.Wave; _waveLeft -= Step; } else if (_danceLeft > 0f) { flags |= InputFlags.Dance; _danceLeft -= Step; }
            if (State.Flying ? sample.Fast : sample.Run) flags |= InputFlags.Run; if (sample.Jump) flags |= InputFlags.Jump; if (sample.Descend) flags |= InputFlags.Descend;
            if (sample.Fly) flags |= InputFlags.Fly; if (sample.Sit) flags |= InputFlags.Sit; if (sample.Typing) flags |= InputFlags.Typing;
            // the way the body faces, as everybody will see it: where it walks, or where one looks from inside the head
            var facing = Mathf.DeltaAngle(0f, Follow != null && Follow.FirstPerson && !Seating.Seated ? Follow.Yaw : HeadingDegrees) * Mathf.Deg2Rad;
            Sequence++; if (_asking) { _askSeq = Sequence; _asking = false; } Client.SendInput(Sequence, x, z, flags, facing);
            var map = Terrain != null ? Terrain.Map : null;
            Motion = AuthoritativeMovement.Step(State, new MovementInput(Sequence, x, z, flags), Step, map != null ? map.SampleHeight : (Func<float, float, float>)null,
                map != null ? map.SeaLevel : float.NegativeInfinity, map != null ? map.HalfExtent + TerrainMap.OceanMargin : float.PositiveInfinity, Client != null && Client.Objects != null ? Client.Objects.Obstacles : null);
            Remember(Sequence, GamePosition); if (Sequence > 240) _history.Remove(Sequence - 240);
            if (State.VelocityX * State.VelocityX + State.VelocityZ * State.VelocityZ > .09f) HeadingDegrees = Mathf.Atan2(State.VelocityX, -State.VelocityZ) * Mathf.Rad2Deg;
        }

        private void OnSnapshot(WorldSnapshot snapshot)
        {
            if (!Spawned) return;
            foreach (var player in snapshot.Players)
            {
                if (player.PeerId != Client.SelfPeerId) continue;
                Reconcile(player); return;
            }
        }

        /// <summary>Closes the gap between what the server decided and what was predicted at the same input.</summary>
        public void Reconcile(PlayerSnapshot server)
        {
            var served = new Vector3(server.X, server.Y, server.Z);
            var then = _history.TryGetValue(server.LastProcessedInput, out var past) ? past : GamePosition;
            var error = served - then; LastError = error.magnitude;
            // flight and sitting are toggles the server may have refused or that a lost packet missed: the server's word wins
            var serverFlying = server.Motion == NetworkMotionState.Fly;
            if (_flightAsked > 0f) { if (serverFlying == _flightWanted || Time.realtimeSinceStartup - _flightAsked > 1.5f) { _flightAsked = 0f; State.Flying = serverFlying; } }
            else State.Flying = serverFlying;
            State.Seated = server.Motion == NetworkMotionState.Sit; ServerSeated = State.Seated; _lastProcessed = server.LastProcessedInput;
            var was = ServerPosture; ServerPosture = server.Posture;
            // onto a seat and off it the island puts the person somewhere else: go there at once, gliding on the screen
            if (server.Posture == NetworkPosture.SeatedObject || was == NetworkPosture.SeatedObject)
            {
                var jump = served - GamePosition; State.X = server.X; State.Y = server.Y; State.Z = server.Z; State.VelocityX = State.VelocityY = State.VelocityZ = 0f;
                _before = GamePosition; _ease -= jump; _history.Clear(); StopWalking();
                if (server.Posture == NetworkPosture.SeatedObject) HeadingDegrees = server.Yaw * Mathf.Rad2Deg;
                return;
            }
            if (LastError > 3f) { StopWalking(); Shift(error, server.LastProcessedInput); _ease = Vector3.zero;State.VelocityX = server.VelocityX; State.VelocityY = server.VelocityY; State.VelocityZ = server.VelocityZ; Corrections++; return; }
            var running = State.VelocityX * State.VelocityX + State.VelocityZ * State.VelocityZ > .25f;
            if (LastError <= (running ? MovingTolerance : RestTolerance)) return;   // over the internet the island is a few centimetres off all the time: chasing that shakes the run
            var part = error * CorrectionShare; Shift(part, server.LastProcessedInput); _ease -= part; Corrections++;
        }

        /// <summary>Where the prediction was after an input was applied: what the island's answer to that input is compared with.</summary>
        public void Remember(uint sequence, Vector3 position) => _history[sequence] = position;

        /// <summary>Moves the prediction, and what it remembers since the answered input: a difference once corrected is not corrected again by the next answer.</summary>
        private void Shift(Vector3 by, uint answered)
        {
            State.X += by.x; State.Y += by.y; State.Z += by.z; _before += by;
            _since.Clear(); foreach (var sequence in _history.Keys) if (sequence >= answered) _since.Add(sequence);
            foreach (var sequence in _since) _history[sequence] += by;
        }

        private void OnDestroy() { if (Client != null) { Client.PlayerSpawned -= OnSpawn; Client.SnapshotReceived -= OnSnapshot; } }
    }
}
