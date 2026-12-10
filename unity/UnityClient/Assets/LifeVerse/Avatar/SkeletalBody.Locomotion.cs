using System;
using System.Collections.Generic;
using LifeVerse.Shared.Avatar;
using LifeVerse.Shared.Networking;
using UnityEngine;

namespace LifeVerse.Unity.Avatar
{
    /// <summary>
    /// Standing, walking and running without skating. The speed is read from how the body really moves on the screen (so it holds for the person playing and for everybody else alike). Walk and run are blended in
    /// step, each recording measured on this very body so its legs and height count; the cadence and the length of the step follow the speed (<see cref="Gait"/>); the foot on the ground is held where it landed
    /// (two-bone IK) and follows the shape of the ground, the hips coming down when a leg would not reach. Moving sideways turns the legs toward the way gone while the chest keeps facing ahead; backwards uses
    /// the backward walk. Standing, the feet stay planted while the body turns and step round when it has turned too far. The upper body leans into speeding up, stopping and turning, and breathes.
    /// </summary>
    public sealed partial class SkeletalBody
    {
        /// <summary>When false the body plays one clip at a time as it was recorded (kept to compare, and for the tests of the clips).</summary>
        public bool Locomotion = true;
        /// <summary>When false a foot on the ground is not held where it landed (to measure what the pace alone does).</summary>
        public bool HoldFeet = true;
        /// <summary>How far above its lowest a foot still counts as being on the ground (metres).</summary>
        public const float ContactHeight = .035f;
        /// <summary>The height of the ground under a point of the world (where feet may go); null: the ground is flat, at the feet of the body.</summary>
        public Func<Vector3, float?> Ground;
        /// <summary>Whether the body is moving by <see cref="Gait"/> now.</summary>
        public bool Walking { get; private set; }
        /// <summary>The plan in force and the angle (degrees, right positive) the body moves at from where it faces (for the checks).</summary>
        public Gait.Plan Pace { get; private set; }
        /// <summary>The ground speeds measured on this body for the walk and the run in force (for the checks).</summary>
        public float WalkNatural { get; private set; } public float RunNatural { get; private set; } public float BackNatural { get; private set; }
        /// <summary>Whether this foot (0 left, 1 right) is held to the ground now.</summary>
        public bool Holds(int side) => _feet[side].Locked;
        /// <summary>How long the legs take to change between walking forward and backward.</summary>
        private const float ChangeOverSeconds = .18f;
        /// <summary>Where in the cycle a walk starts: the left leg in the air about to land, so the right foot (already on the ground) carries the first step.</summary>
        private const float StartPhase = .82f;
        /// <summary>How fast the legs turn toward a new way of going (degrees a second).</summary>
        private const float LegTurnSpeed = 600f;
        /// <summary>The backward and the crouched recordings barely lift the swinging foot, which then brushes the ground: it is raised by up to this (metres).</summary>
        private const float BackClearance = .06f;
        private float _backMix, _look, _wholeTurn;
        private bool _crouched;
        /// <summary>Whether the gait is drawing a crouch now.</summary>
        public bool Crouched => Walking && _crouched;
        public float MoveAngle { get; private set; }
        public bool Backwards { get; private set; }
        /// <summary>How many feet are held to the ground now (for the checks).</summary>
        public int PlantedFeet => (_feet[0].Locked ? 1 : 0) + (_feet[1].Locked ? 1 : 0);

        // while the gait mixes recordings, the one that weighs most is the one "playing"
        private string GaitClipName => DefaultClips.For(_crouched ? (Pace.Move < .5f ? "CrouchIdle" : "CrouchWalk") : Pace.Move < .5f ? "Idle" : Backwards ? "WalkBack" : _run > .5f ? "Run" : "Walk")?.Name ?? "";

        /// <summary>What a recording does on this body: the ground speed of its feet and where in its cycle the left foot lands.</summary>
        public readonly struct Stats { public readonly float Speed, LeftStrike; public Stats(float speed, float leftStrike) { Speed = speed; LeftStrike = leftStrike; } }
        // measuring takes some milliseconds, and people with legs of the same lengths walk alike: it is done once for all of them
        private static readonly Dictionary<(SkeletonClip Clip, int Thigh, int Shin), Stats> Measured = new Dictionary<(SkeletonClip, int, int), Stats>();

        private struct Foot { public bool Locked, Spent, Settling; public Vector3 At, Offset; public float Release, Ahead, Clearance; }
        /// <summary>Standing still, a foot held this far (metres) from where the stand wants it steps back under the body.</summary>
        private const float SettleBeyond = .09f, SettleSeconds = .24f, SettleLift = .06f, SettleWindow = .8f;
        // only just after moving: later, what the standing recording does with its feet is held as it is
        private float _unsettled;
        private readonly Foot[] _feet = new Foot[2];
        private static readonly string[] Sides = { "l", "r" };
        private Vector3 _lastRoot, _velocity, _lastVelocity; private float _lastYaw, _phase, _legYaw, _planted, _stepping, _pelvis, _run, _breath, _leanForward, _leanSide, _ankle = -1f;
        private bool _tracking; private float _idleTime, _idleOtherTime, _idleMix, _idleSwitch = 14f; private bool _idleOther;

        /// <summary>Measures a recording on legs like this body's: plays it through and watches the feet.</summary>
        public Stats Measure(SkeletonClip clip)
        {
            if (!_byName.TryGetValue("foot_l", out var footL) || !_byName.TryGetValue("foot_r", out var footR)) return new Stats(1.5f, 0f);
            var thigh = BoneOf("upper_leg_l"); var shin = BoneOf("lower_leg_l");
            var key = (clip, thigh != null && shin != null ? Mathf.RoundToInt(Vector3.Distance(thigh.position, shin.position) * 200f) : 0, shin != null ? Mathf.RoundToInt(Vector3.Distance(shin.position, footL.T.position) * 200f) : 0);
            if (Measured.TryGetValue(key, out var known)) return known;
            const int samples = 64; var left = new Vector3[samples]; var right = new Vector3[samples];
            var kept = new List<Quaternion>(_bones.Count); foreach (var bone in _bones) kept.Add(bone.T.localRotation);
            for (var i = 0; i < samples; i++)
            {
                ApplyClipAt(clip, clip.Duration * i / samples);
                left[i] = Quaternion.Inverse(transform.rotation) * (footL.T.position - transform.position); right[i] = Quaternion.Inverse(transform.rotation) * (footR.T.position - transform.position);
            }
            for (var i = 0; i < _bones.Count; i++) _bones[i].T.localRotation = kept[i];
            // a foot near the lowest it gets is on the ground: how fast it passes under the body then is how fast the recording walks (in a run both feet leave the ground, so only those moments count)
            var floor = float.MaxValue; for (var i = 0; i < samples; i++) floor = Mathf.Min(floor, Mathf.Min(left[i].y, right[i].y));
            var speeds = new List<float>(); var strike = -1; var step = clip.Duration / samples;
            for (var i = 0; i < samples; i++)
            {
                var j = (i + 1) % samples; var isLeft = left[i].y < right[i].y;
                foreach (var foot in new[] { left, right })
                    if (foot[i].y < floor + ContactHeight && foot[j].y < floor + ContactHeight) { var move = foot[j] - foot[i]; speeds.Add(new Vector2(move.x, move.z).magnitude / step); }
                var before = (i + samples - 1) % samples;
                if (strike < 0 && isLeft && left[before].y >= right[before].y) strike = i;
            }
            speeds.Sort();
            return Measured[key] = new Stats(speeds.Count == 0 ? 0f : speeds[speeds.Count * 2 / 3], Mathf.Max(0, strike) / (float)samples);
        }

        /// <summary>How high the ankle is over the ground when this body stands.</summary>
        private float StandingAnkle(SkeletonClip idle)
        {
            if (!_byName.TryGetValue("foot_l", out var foot)) return .08f;
            var kept = new List<Quaternion>(_bones.Count); foreach (var bone in _bones) kept.Add(bone.T.localRotation);
            Place(Sample(idle, 0f), new Vector3(0f, idle.SampleHipsOffset(0f).Y, 0f)); var height = foot.T.position.y - (transform.parent != null ? transform.parent : transform).position.y;
            for (var i = 0; i < _bones.Count; i++) _bones[i].T.localRotation = kept[i];
            return Mathf.Clamp(height, .02f, .25f);
        }

        /// <summary>Whether this frame is drawn by the gait: on foot, with the game's clips read, and nothing else asking for the body (a gesture, a moment, an animation of the inventory played while standing, or the person's own recording for this state, which plays as it was made).</summary>
        private bool CanWalk(NetworkMotionState motion, AvatarView.Gesture gesture) => Locomotion && gesture == AvatarView.Gesture.None && _moment == null
            && !(Played != null && motion == NetworkMotionState.Idle)   // standing still while an animation of the inventory plays: the animation has the body
            && (motion == NetworkMotionState.Idle || motion == NetworkMotionState.Walk || motion == NetworkMotionState.Run)
            && !(Posture != NetworkPosture.Crouching && Overrides.TryGetValue(motion.ToString(), out var own) && own != null)   // one's own walk is a standing one
            && DefaultClips.For("Idle") != null && DefaultClips.For("Walk") != null && DefaultClips.For("Run") != null;

        private void StartWalking()
        {
            Walking = true; _crouched = false; _wholeTurn = 0f; Pace = default; Backwards = false; _run = 0f; _ankle = -1f; _tracking = false; _phase = StartPhase; _backMix = 0f; _legYaw = 0f; _stepping = 0f; _pelvis = 0f; _leanForward = _leanSide = 0f; _velocity = _lastVelocity = Vector3.zero;
            _feet[0] = default; _feet[1] = default;
        }

        private void Walk(float delta, NetworkMotionState motion, bool full)
        {
            var root = transform.parent != null ? transform.parent : transform; var yaw = root.eulerAngles.y;
            if (_ankle < 0f) _ankle = StandingAnkle(DefaultClips.For("Idle"));
            // ---- how the body really moves ----
            var here = root.position;
            if (!_tracking) { _tracking = true; _lastRoot = here; _lastYaw = yaw; _planted = yaw; }
            var moved = here - _lastRoot; _lastRoot = here; moved.y = 0f;
            if (moved.magnitude > 1.5f) { moved = Vector3.zero; _velocity = Vector3.zero; _feet[0] = default; _feet[1] = default; _planted = yaw; }   // put somewhere else: nothing to hold on to
            if (delta > 1e-5f) _velocity = Vector3.Lerp(_velocity, moved / delta, 1f - Mathf.Exp(-delta / .07f));
            var speed = _velocity.magnitude; if (speed < Gait.StillSpeed) speed = 0f;
            // ---- which way, against where the body faces ----
            var angle = speed > .25f ? Vector3.SignedAngle(Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, _velocity, Vector3.up) : 0f; MoveAngle = angle;
            var crouched = Posture == NetworkPosture.Crouching && DefaultClips.For("CrouchIdle") != null && DefaultClips.For("CrouchWalk") != null;
            if (crouched != _crouched) { _crouched = crouched; CrossFade(); }
            var back = crouched ? null : DefaultClips.For("WalkBack");   // there is no recording of a crouch going backward: crouched, the whole body turns to the way gone
            Backwards = back != null && speed > .25f && Mathf.Abs(angle) > (Backwards ? 98f : 112f);
            var legsToward = Backwards ? angle - 180f * Mathf.Sign(angle) : crouched ? angle : Mathf.Clamp(angle, -95f, 95f);
            _wholeTurn = Mathf.MoveTowards(_wholeTurn, crouched && Mathf.Abs(angle) > 100f ? 1f : 0f, delta * 5f);
            _legYaw = Mathf.MoveTowardsAngle(_legYaw, legsToward, LegTurnSpeed * delta);
            // ---- standing: the feet stay where they are while the body turns, and step round when it has turned too far ----
            var twisted = 0f; var lift = Vector2.zero;
            if (speed > 0f) { _planted = yaw; _stepping = 0f; }
            else
            {
                var behind = Mathf.DeltaAngle(yaw, _planted);
                if (_stepping <= 0f && Mathf.Abs(behind) > 50f) _stepping = 1f;
                if (_stepping > 0f)
                {
                    _stepping = Mathf.Max(0f, _stepping - delta / .45f); _planted = Mathf.MoveTowardsAngle(_planted, yaw, delta * (Mathf.Abs(behind) / Mathf.Max(delta, _stepping * .45f + delta)));
                    var progress = 1f - _stepping; lift = new Vector2(progress < .5f ? Mathf.Sin(progress * 2f * Mathf.PI) : 0f, progress >= .5f ? Mathf.Sin((progress - .5f) * 2f * Mathf.PI) : 0f) * .07f;
                    _feet[0] = default; _feet[1] = default;
                }
                twisted = Mathf.Clamp(Mathf.DeltaAngle(yaw, _planted), -75f, 75f);
            }
            // ---- the pace ----
            var idle = DefaultClips.For(crouched ? "CrouchIdle" : "Idle"); var walk = DefaultClips.For(crouched ? "CrouchWalk" : "Walk"); var run = crouched ? walk : DefaultClips.For("Run");
            var walkStats = Measure(walk); var runStats = Measure(run); var backStats = back != null ? Measure(back) : default;
            WalkNatural = walkStats.Speed; RunNatural = runStats.Speed; BackNatural = backStats.Speed;
            var pace = crouched ? Gait.Crouched(speed, walkStats.Speed) : Backwards ? Gait.Backward(speed, backStats.Speed) : Gait.Forward(speed, walkStats.Speed, runStats.Speed, AuthoritativeMovement.WalkSpeed);
            Pace = pace; _run = Mathf.MoveTowards(_run, pace.Run, delta * 4f);
            _backMix = back == null ? 0f : Mathf.MoveTowards(_backMix, Backwards ? 1f : 0f, delta / ChangeOverSeconds);
            var duration = Mathf.Lerp(walk.Duration, run.Duration, _run); if (_backMix > 0f) duration = Mathf.Lerp(duration, back.Duration, _backMix);
            if (speed > 0f) _phase = Mathf.Repeat(_phase + delta * pace.Rate / Mathf.Max(.1f, duration), 1f); else _phase = StartPhase;
            // ---- the poses ----
            var other = crouched ? null : DefaultClips.For("IdleOther");
            // the crouch recordings come from another skeleton: their hips go down by the same share of this body's height
            float Height(SkeletonClip clip, float time) => crouched ? HipsOf(clip, time) : clip.SampleHipsOffset(time).Y;
            if ((_idleSwitch -= delta) <= 0f) { _idleOther = !_idleOther && other != null; _idleSwitch = _idleOther ? 6f : 14f; if (_idleOther) _idleOtherTime = 0f; }
            _idleMix = Mathf.MoveTowards(_idleMix, _idleOther && speed == 0f ? 1f : 0f, delta / .8f); _idleTime += delta; _idleOtherTime += delta;
            var pose = Sample(idle, _idleTime); var hips = Height(idle, _idleTime);
            if (_idleMix > 0f && other != null) { Mix(pose, Sample(other, _idleOtherTime), _idleMix); hips = Mathf.Lerp(hips, HipsOf(other, _idleOtherTime), _idleMix); }
            if (pace.Move > 0f)
            {
                var wt = Mathf.Repeat(_phase + walkStats.LeftStrike, 1f) * walk.Duration; var rt = Mathf.Repeat(_phase + runStats.LeftStrike, 1f) * run.Duration;
                var going = Sample(walk, wt); var height = Height(walk, wt);
                if (_run > 0f && !crouched) { Mix(going, Sample(run, rt), _run); height = Mathf.Lerp(height, Height(run, rt), _run); }
                if (_backMix > 0f) { var t = Mathf.Repeat(_phase + backStats.LeftStrike, 1f) * back.Duration; Mix(going, Sample(back, t), _backMix); height = Mathf.Lerp(height, back.SampleHipsOffset(t).Y, _backMix); }
                Mix(pose, going, pace.Move); hips = Mathf.Lerp(hips, height, pace.Move);
            }
            // ---- the legs toward the way gone (the chest keeps facing ahead), and the body into what it is doing ----
            var legs = _legYaw * pace.Move + twisted;
            if (Mathf.Abs(legs) > .01f)
            {
                Turn(pose, "hips", legs); foreach (var side in Sides) { Turn(pose, "upper_leg_" + side, legs); Turn(pose, "lower_leg_" + side, legs); Turn(pose, "foot_" + side, legs); }
                Turn(pose, "spine", legs * Mathf.Lerp(.5f, 1f, _wholeTurn)); Turn(pose, "chest", legs * Mathf.Lerp(.2f, 1f, _wholeTurn));
                if (_wholeTurn > 0f) foreach (var name in Above) Turn(pose, name, legs * _wholeTurn);
            }
            var acceleration = delta > 1e-5f ? (_velocity - _lastVelocity) / delta : Vector3.zero; _lastVelocity = _velocity;
            var turning = delta > 1e-5f ? Mathf.DeltaAngle(_lastYaw, yaw) / delta : 0f; _lastYaw = yaw;
            var ahead = Vector3.Dot(acceleration, Quaternion.Euler(0f, yaw, 0f) * Vector3.forward);
            _leanForward = Mathf.Lerp(_leanForward, Mathf.Clamp(ahead * .35f, -6f, 8f) + _run * pace.Move * (Backwards ? -2f : 5f), 1f - Mathf.Exp(-6f * delta));
            _leanSide = Mathf.Lerp(_leanSide, speed > 0f ? Mathf.Clamp(-turning * speed * .006f, -9f, 9f) : 0f, 1f - Mathf.Exp(-6f * delta));
            _breath += delta; var breath = Mathf.Sin(_breath * 1.7f) * 1.1f * (1f - pace.Move);
            // the eyes go first into a turn (not seen from inside the head, where it would move the view)
            _look = Mathf.Lerp(_look, HeadHidden ? 0f : Mathf.Clamp(turning * .12f, -28f, 28f), 1f - Mathf.Exp(-7f * delta));
            Turn(pose, "neck", _look * .4f); Turn(pose, "head", _look);
            var bend = LandingBend(pose);
            var lean = Quaternion.AngleAxis(_leanForward + bend, Vector3.right) * Quaternion.AngleAxis(_leanSide, Vector3.forward);
            foreach (var name in Upper) if (pose.TryGetValue(name, out var q)) pose[name] = lean * (name == "chest" || name == "spine" ? Quaternion.AngleAxis(breath, Vector3.right) : Quaternion.identity) * q;
            Apply(pose, new Vector3(0f, hips, 0f));
            if (full) PlaceFeet(delta, root, speed, pace, lift, yaw);
        }

        private static readonly string[] Above = { "neck", "head", "upper_arm_l", "lower_arm_l", "hand_l", "upper_arm_r", "lower_arm_r", "hand_r" };
        private static readonly string[] Upper = { "hips", "spine", "chest", "neck", "head", "upper_arm_l", "lower_arm_l", "hand_l", "upper_arm_r", "lower_arm_r", "hand_r" };

        private static Dictionary<string, Quaternion> Sample(SkeletonClip clip, float time)
        {
            var now = clip.SampleDeltas(time); var result = new Dictionary<string, Quaternion>(now.Count); foreach (var pair in now) result[pair.Key] = ToUnity(pair.Value); return result;
        }

        private static void Mix(Dictionary<string, Quaternion> into, Dictionary<string, Quaternion> toward, float amount)
        {
            foreach (var pair in toward) into[pair.Key] = into.TryGetValue(pair.Key, out var from) ? Quaternion.Slerp(from, pair.Value, amount) : pair.Value;
        }

        private static void Turn(Dictionary<string, Quaternion> pose, string bone, float degrees)
        {
            if (pose.TryGetValue(bone, out var q)) pose[bone] = Quaternion.AngleAxis(degrees, Vector3.up) * q;
        }

        /// <summary>The steps made longer or shorter along the way gone, the foot on the ground held where it landed, both on the ground's own height, and the hips low enough for the legs to reach.</summary>
        private void PlaceFeet(float delta, Transform root, float speed, Gait.Plan pace, Vector2 lift, float yaw)
        {
            if (!_byName.TryGetValue("hips", out var hips)) return;
            _unsettled = speed > 0f || Landing != Airtime.Landing.None || _stepping > 0f ? SettleWindow : Mathf.Max(0f, _unsettled - delta);
            var forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.right; var along = speed > 0f ? _velocity.normalized : Vector3.zero;
            var targets = new Vector3[2]; var turns = new Quaternion[2]; var found = new bool[2]; var drop = 0f; var lowest = 0f;
            for (var i = 0; i < 2; i++)
            {
                if (!_byName.TryGetValue("upper_leg_" + Sides[i], out var thigh) || !_byName.TryGetValue("lower_leg_" + Sides[i], out var calf) || !_byName.TryGetValue("foot_" + Sides[i], out var foot)) continue;
                found[i] = true; turns[i] = foot.T.rotation; var animated = foot.T.position; var height = animated.y - root.position.y;
                // a longer step reaches farther ahead and behind the hips, along the way gone
                if (speed > 0f) animated += along * (Vector3.Dot(animated - thigh.T.position, along) * (Mathf.Lerp(1f, pace.Stride, pace.Move) - 1f));
                var ground = Ground?.Invoke(animated) is { } y && Mathf.Abs(y - root.position.y) < .45f ? y - root.position.y : 0f; lowest = Mathf.Min(lowest, ground);
                ref var state = ref _feet[i];
                // a foot going ahead of the body, along the way gone, is in the air
                var ahead = Vector3.Dot(animated - root.position, along); var swinging = speed > 0f && delta > 1e-5f ? Mathf.Clamp01((ahead - state.Ahead) / delta / speed) : 0f; state.Ahead = ahead;
                state.Clearance = Mathf.Lerp(state.Clearance, swinging * (_crouched ? 1f : _backMix) * pace.Move * BackClearance, 1f - Mathf.Exp(-delta / .03f)); height += state.Clearance;
                var running = _run * pace.Move;
                var down = height < _ankle + (speed > 0f ? Mathf.Lerp(.055f, .04f, running) : .08f);   // on the ground, in the animation
                var length = Vector3.Distance(thigh.T.position, calf.T.position) + Vector3.Distance(calf.T.position, foot.T.position);
                var target = animated;
                if (!down || speed == 0f) state.Spent = false;
                // a held foot is let go when it lifts, when the animation has gone far from it, or when the leg would no longer reach it
                var left = state.Locked && (new Vector2(animated.x - state.At.x, animated.z - state.At.z).magnitude > Mathf.Lerp(.42f, .24f, running)
                    || Vector3.Distance(thigh.T.position + Vector3.down * .1f, new Vector3(state.At.x, animated.y + ground, state.At.z)) > length * TwoBoneIk.Reach);
                // stopped or just down from a jump, the feet may be apart as in a stride: one at a time they step back to the stand
                var settle = state.Locked && _unsettled > 0f && speed == 0f && Landing == Airtime.Landing.None && _stepping <= 0f && !_feet[1 - i].Settling && new Vector2(animated.x - state.At.x, animated.z - state.At.z).magnitude > SettleBeyond;
                // slowing to a stop (or setting off), the walk fades into the stand and the foot it leaves behind steps over, lifted, as when stopped: it used to glide on the ground
                var slow = pace.Move < 1f;
                if (speed > 0f && !slow) state.Settling = false;
                if (state.Locked && (!down || left || settle)) { state.Locked = false; state.Settling = settle || slow && left && down; state.Spent = down && speed > 0f && !state.Settling; state.Offset = state.At - animated; state.Offset.y = 0f; state.Release = 1f; }
                else if (HoldFeet && !state.Locked && down && !state.Spent && state.Release < (state.Settling ? .001f : slow ? 1.01f : .35f)) { state.Locked = true; state.At = state.Release > 0f ? animated + state.Offset * state.Release : animated; state.Release = 0f; }
                if (state.Locked) { target.x = state.At.x; target.z = state.At.z; }
                else if (state.Release > 0f) { state.Release = Mathf.Max(0f, state.Release - delta / (state.Settling ? SettleSeconds : .11f)); target += state.Offset * state.Release; if (state.Release <= 0f) state.Settling = false; }
                target.y = root.position.y + height + ground + (i == 0 ? lift.x : lift.y) + (state.Settling ? Mathf.Sin(state.Release * Mathf.PI) * SettleLift : 0f);
                targets[i] = target;
                var flat = new Vector2(target.x - thigh.T.position.x, target.z - thigh.T.position.z).magnitude;
                var vertical = Mathf.Sqrt(Mathf.Max(0f, length * length * TwoBoneIk.Reach * TwoBoneIk.Reach - flat * flat));
                drop = Mathf.Max(drop, thigh.T.position.y - target.y - vertical);
            }
            _pelvis = Mathf.Lerp(_pelvis, Mathf.Clamp(Mathf.Max(drop, -lowest * .6f), 0f, .22f), 1f - Mathf.Exp(-16f * delta));
            // landing, the hips come down farther and the knees give, the feet staying where they are
            if (_pelvis + LandingDrop > 1e-4f) hips.T.position += Vector3.down * (_pelvis + LandingDrop);
            for (var i = 0; i < 2; i++)
            {
                if (!found[i]) continue; var side = Sides[i];
                TwoBoneIk.Solve(_byName["upper_leg_" + side].T, _byName["lower_leg_" + side].T, _byName["foot_" + side].T, targets[i], forward);
                _byName["foot_" + side].T.rotation = turns[i];
            }
        }
    }
}
