using System;
using LifeVerse.Shared.Networking;

namespace LifeVerse.Unity.Avatar
{
    /// <summary>Where the own avatar is in sitting down and getting up.</summary>
    public enum SeatingState
    {
        /// <summary>On the feet: the walking keys move the body.</summary>
        Standing,
        /// <summary>Just sat down (the island put the person on a seat or the ground a moment ago).</summary>
        Sitting,
        /// <summary>Seated and settled: the walking keys move the camera, the body stays where it is.</summary>
        SeatedCamera,
        /// <summary>Asked to get up; waiting for the island to say so.</summary>
        StandingUp
    }

    /// <summary>What put the person down: the ground (X), an object they chose, an object a script chose, or the seat of a vehicle.</summary>
    public enum SeatOrigin { None, Ground, Object, Script, Vehicle }

    /// <summary>
    /// The one place that knows whether the own avatar is sitting, whatever put it there: the X key, a click on a chair, a Lua script, a vehicle, or anything else the island does.
    /// It reads the posture the island gives (the island decides who sits where); it does not move the body. While seated:
    /// - the walking keys are taken from the body and given to the camera (<see cref="KeysToCamera"/>), except in a vehicle, where they drive it;
    /// - the HUD shows the "Levantar" button (<see cref="ShowsStandButton"/>), which calls <see cref="RequestStand"/>.
    /// Getting up waits for the island; if it does not answer in <see cref="StandTimeout"/> seconds the person is still seated and may press again.
    /// </summary>
    public sealed class AvatarSeating
    {
        /// <summary>Seconds after sitting before the keys go to the camera (a key still held from walking to the chair should not swing the view).</summary>
        public const float SettleSeconds = .35f;
        /// <summary>How long a click on a seat counts as the person's own choice (the island answers well within it); after that, being put on an object is a script's doing.</summary>
        public const float AskedSeconds = 5f;
        /// <summary>How long to wait for the island to let the person get up before showing the button again.</summary>
        public const float StandTimeout = 6f;

        public SeatingState State { get; private set; } = SeatingState.Standing;
        public SeatOrigin Origin { get; private set; } = SeatOrigin.None;
        public NetworkPosture Posture { get; private set; } = NetworkPosture.Standing;
        /// <summary>How many times the person sat down and got up (for the self-check and the tests).</summary>
        public int Sittings { get; private set; }
        public int Standings { get; private set; }
        /// <summary>Asked to get up and the island did not let them in time.</summary>
        public int StandFailures { get; private set; }
        /// <summary>The state changed: the HUD shows or hides the button.</summary>
        public event Action<SeatingState> Changed;

        private float _since, _standAsked, _objectAsked = float.NegativeInfinity;

        public bool Seated => State != SeatingState.Standing;
        /// <summary>The walking keys move the camera, not the body.</summary>
        public bool KeysToCamera => Seated && Origin != SeatOrigin.Vehicle;
        /// <summary>The "Levantar" button is on the screen (it stays while getting up, unavailable, so it does not flicker).</summary>
        public bool ShowsStandButton => Seated;
        /// <summary>The button can be pressed now (not while a request is on the way).</summary>
        public bool CanStand => State == SeatingState.Sitting || State == SeatingState.SeatedCamera;

        public static bool IsSeated(NetworkPosture posture) => posture == NetworkPosture.SeatedObject || posture == NetworkPosture.SeatedGround || posture == NetworkPosture.Driving;

        /// <summary>The person clicked a seat (Sentar aqui): if the island puts them on an object soon, it was their choice.</summary>
        public void AskedForObject(float now) => _objectAsked = now;

        /// <summary>What the body does now (the island's posture), once a frame.</summary>
        public void Observe(NetworkPosture posture, float now)
        {
            Posture = posture; var seated = IsSeated(posture);
            switch (State)
            {
                case SeatingState.Standing:
                    if (!seated) return;
                    Origin = OriginOf(posture, now); _since = now; Sittings++; Set(SeatingState.Sitting); return;
                case SeatingState.Sitting:
                case SeatingState.SeatedCamera:
                    if (!seated) { Stood(); return; }   // the island stood them up: a teleport, the seat went away, a script
                    var origin = OriginOf(posture, now); if (Kind(origin) != Kind(Origin)) Origin = origin;   // from the ground onto a vehicle, say
                    if (State == SeatingState.Sitting && now - _since >= SettleSeconds) Set(SeatingState.SeatedCamera);
                    return;
                case SeatingState.StandingUp:
                    if (!seated) { Stood(); return; }
                    if (now - _standAsked > StandTimeout) { StandFailures++; _since = now; Set(SeatingState.SeatedCamera); }   // no answer: still seated, the button works again
                    return;
            }
        }

        /// <summary>The "Levantar" button (or anything else that gets the person up). True when a request should go to the island; false when not seated or already getting up.</summary>
        public bool RequestStand(float now)
        {
            if (!CanStand) return false;
            _standAsked = now; Set(SeatingState.StandingUp); return true;
        }

        /// <summary>Back to the start (leaving the island, a new connection).</summary>
        public void Reset() { Origin = SeatOrigin.None; Posture = NetworkPosture.Standing; if (State != SeatingState.Standing) Set(SeatingState.Standing); }

        private SeatOrigin OriginOf(NetworkPosture posture, float now) => posture switch
        {
            NetworkPosture.Driving => SeatOrigin.Vehicle,
            NetworkPosture.SeatedGround => SeatOrigin.Ground,
            _ => now - _objectAsked <= AskedSeconds ? SeatOrigin.Object : SeatOrigin.Script
        };

        private static int Kind(SeatOrigin origin) => origin == SeatOrigin.Vehicle ? 2 : origin == SeatOrigin.Ground ? 1 : 0;

        private void Stood() { Standings++; Origin = SeatOrigin.None; _objectAsked = float.NegativeInfinity; Set(SeatingState.Standing); }

        private void Set(SeatingState state) { if (State == state) return; State = state; Changed?.Invoke(state); }
    }
}
