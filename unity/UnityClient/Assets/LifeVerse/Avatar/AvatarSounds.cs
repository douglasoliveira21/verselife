using System;
using System.Collections.Generic;
using LifeVerse.Shared.Avatar;
using LifeVerse.Shared.Networking;
using LifeVerse.Unity.Audio;
using UnityEngine;

namespace LifeVerse.Unity.Avatar
{
    /// <summary>
    /// The sounds of a body, at the avatar, in 3D (they fade with distance, so the people near are heard and the others are not):
    /// <list type="bullet">
    /// <item>one step each time a foot comes down (when the body holds the foot on the ground; a body drawn without feet keeps the pace of its speed), from the recordings of what is under that foot:
    /// grass and sand, rock, gravel, mud, a built floor, or a splash in shallow water. Running steps are heavier, crouched ones softer, and no two steps in a row are the same recording;</item>
    /// <item>a rustle of clothes and a push off the ground when jumping, and a thud with both feet when landing, louder and lower the harder the fall;</item>
    /// <item>the air rushing past in flight (and in a fast fall), louder and higher the faster;</item>
    /// <item>a stroke in the water while swimming, quicker when swimming fast;</item>
    /// <item>the keyboard while typing a message.</item>
    /// </list>
    /// The state comes from the island, so it is the same on everybody's screen.
    /// </summary>
    public sealed class AvatarSounds : MonoBehaviour
    {
        public const float StepsLoud = .42f, TypingLoud = .4f, TypingFadePerSecond = 3f, StepsRange = 28f;
        public const float RunHeavier = 1.3f, CrouchSofter = .55f, SettleSofter = .5f, WaterLoud = .5f;
        public const float SoftLoud = .22f, MediumLoud = .5f, HardLoud = .85f;
        public const float RushLoud = .55f, RushFadePerSecond = 2.5f, StrokeLoud = .45f;
        /// <summary>Steps a second when a body is drawn without feet (or held none for a while): walking, and at a run.</summary>
        public const float WalkCadence = 1.9f, RunCadence = 2.8f;
        public static bool FootstepsEnabled = true, TypingSoundEnabled = true;

        /// <summary>What is under a place of the game (a <see cref="StepSet"/> name). Set by the game for the avatars it shows; without it the steps are of a built floor.</summary>
        public Func<Vector3, string> SurfaceAt;

        private AvatarView _view; private BusSource _typing, _rush; private bool _typingWanted, _rushWanted;
        private readonly BusSource[] _feet = new BusSource[3]; private int _nextFoot;
        private readonly bool[] _held = new bool[2]; private float _sinceFootDown = 10f, _sinceStep, _sinceStroke = 10f; private int _landingsHeard, _jumpsHeard; private bool _started;
        private readonly Dictionary<string, int> _lastClip = new Dictionary<string, int>();
        private BusSource _landing;

        public bool TypingPlaying => _typing != null && _typing.Source.isPlaying && _typingWanted;
        public bool TypingWanted => _typingWanted;
        public float TypingVolume => _typing != null ? _typing.Fade : 0f;
        /// <summary>How many steps were sounded, and the last one's ground, loudness and pitch (for the checks).</summary>
        public int StepsSounded { get; private set; }
        public string LastStepSet { get; private set; }
        public float LastStepLoud { get; private set; }
        public float LastStepPitch { get; private set; }
        /// <summary>How many steps came from a foot held on the ground (the rest kept the pace of the speed).</summary>
        public int StepsFromFeet { get; private set; }
        public int LandingsSounded { get; private set; }
        public int JumpsSounded { get; private set; }
        public int StrokesSounded { get; private set; }
        public bool RushPlaying => _rush != null && _rush.Source.isPlaying && _rushWanted;
        public float RushVolume => _rush != null ? _rush.Base * _rush.Fade : 0f;
        public float RushPitch => _rush != null ? _rush.Source.pitch : 0f;

        /// <summary>The set of steps for a layer of the terrain's paint (the order of <see cref="LifeVerse.Unity.World.TerrainView.Layers"/>).</summary>
        public static string SetOfLayer(int layer)
        {
            switch (layer)
            {
                case 3: return StepSet.Hard;     // rock
                case 4: return StepSet.Gravel;   // gravel
                case 6: return StepSet.Mud;      // mud
                default: return StepSet.Soft;    // grass, earth, sand, snow, dry grass
            }
        }

        private void Awake() { _view = GetComponent<AvatarView>(); }

        private bool Shown => _view.Visible && _view.Detail != AvatarDetail.Hidden;

        private void Update()
        {
            if (_view == null) return; var delta = Time.deltaTime; var motion = _view.Motion;
            if (!_started) { _started = true; _landingsHeard = _view.Landings; _jumpsHeard = _view.Jumps; }   // what happened before this sound was there is not heard
            Jump(); Land(); Steps(motion, delta); Strokes(motion, delta);
            var velocity = _view.GameVelocity; var fast = velocity.magnitude;
            var rushing = FootstepsEnabled && Shown && (motion == NetworkMotionState.Fly && fast > .5f || motion == NetworkMotionState.Fall && velocity.y < -6f);
            FollowRush(rushing, fast);
            FollowTyping(TypingSoundEnabled && motion == NetworkMotionState.Typing && Shown);
        }

        // ---- steps ----
        private void Steps(NetworkMotionState motion, float delta)
        {
            var walking = motion == NetworkMotionState.Walk || motion == NetworkMotionState.Run; var standing = walking || motion == NetworkMotionState.Idle || motion == NetworkMotionState.Typing;
            var skeleton = _view.Skeleton; var feetSeen = false;
            _sinceStep += delta; _sinceFootDown += delta;
            if (skeleton != null && skeleton.Locomotion && skeleton.HoldFeet && _view.Detail >= AvatarDetail.Reduced)
                for (var side = 0; side < 2; side++)
                {
                    var held = skeleton.Holds(side);
                    if (held && !_held[side]) { _sinceFootDown = 0f; feetSeen = true; if (standing) Step(motion, Foot(skeleton, side), walking ? 1f : SettleSofter, true); }
                    _held[side] = held;
                }
            // no foot came down for a while (a body without feet, or too far to hold them): the steps keep the pace of the speed
            if (walking && !feetSeen && _sinceFootDown > .8f)
            {
                var cadence = motion == NetworkMotionState.Run ? RunCadence : WalkCadence; var speed = new Vector2(_view.GameVelocity.x, _view.GameVelocity.z).magnitude;
                if (speed > .3f && _sinceStep >= 1f / cadence) Step(motion, _view.GamePosition, 1f, false);
            }
        }

        private Vector3 Foot(SkeletalBody skeleton, int side)
        {
            var bone = skeleton.BoneOf(side == 0 ? "foot_l" : "foot_r"); return bone != null ? LifeVerse.Unity.World.GameSpace.ToGame(bone.position) : _view.GamePosition;
        }

        private void Step(NetworkMotionState motion, Vector3 where, float loudness, bool fromFoot)
        {
            _sinceStep = 0f; if (!FootstepsEnabled || !Shown) return;
            var set = SurfaceAt != null ? SurfaceAt(where) : StepSet.Floor;
            var running = motion == NetworkMotionState.Run; var crouched = _view.Posture == NetworkPosture.Crouching;
            var loud = StepsLoud * loudness * (running ? RunHeavier : 1f) * (crouched ? CrouchSofter : 1f); var pitch = (running ? .94f : 1f) * UnityEngine.Random.Range(.93f, 1.07f);
            AudioClip clip;
            if (set == StepSet.Water) { clip = SoundLibrary.Splash(); loud *= WaterLoud / StepsLoud; pitch *= 1.15f; }
            else clip = Pick(set) ?? Pick(StepSet.Floor);
            if (clip == null) return;
            Play(clip, loud * UnityEngine.Random.Range(.85f, 1f), pitch);
            StepsSounded++; if (fromFoot) StepsFromFeet++; LastStepSet = set; LastStepLoud = loud; LastStepPitch = pitch;
        }

        /// <summary>A recording of the set, never the one played last from it.</summary>
        private AudioClip Pick(string set)
        {
            var clips = SoundLibrary.Set(set); if (clips.Count == 0) return null; if (clips.Count == 1) return clips[0];
            _lastClip.TryGetValue(set, out var last); var index = UnityEngine.Random.Range(0, clips.Count - 1); if (index >= last) index++;
            _lastClip[set] = index; return clips[index];
        }

        private void Play(AudioClip clip, float loud, float pitch)
        {
            var slot = _nextFoot; _nextFoot = (_nextFoot + 1) % _feet.Length; var source = _feet[slot];   // a few sources in turn, so a step does not cut the one before
            if (source == null)
            {
                var host = new GameObject("Sound_step"); host.transform.SetParent(transform, false);
                source = _feet[slot] = BusSource.Make(host, Bus.Effects, 1f, true, StepsRange);
            }
            source.Source.pitch = pitch; source.Apply(); source.Source.PlayOneShot(clip, Mathf.Clamp01(loud));
        }

        // ---- jumping and landing ----
        private void Jump()
        {
            if (_view.Jumps == _jumpsHeard) return; _jumpsHeard = _view.Jumps;
            if (!FootstepsEnabled || !Shown) return;
            var cloth = Pick(StepSet.Cloth); if (cloth != null) Play(cloth, .55f, UnityEngine.Random.Range(.95f, 1.08f));
            Step(NetworkMotionState.Walk, _view.GamePosition, .8f, false); JumpsSounded++;
        }

        // a thud where the feet come down, louder and lower the harder the fall, and both feet on what is there
        private void Land()
        {
            if (_view.Landings == _landingsHeard) return; _landingsHeard = _view.Landings;
            if (!FootstepsEnabled || !Shown || _view.Landing == Airtime.Landing.None) return;
            if (_landing == null)
            {
                var host = new GameObject("Sound_landing"); host.transform.SetParent(transform, false);
                _landing = BusSource.Make(host, Bus.Effects, SoftLoud, true, 32f); _landing.Source.clip = SoundLibrary.Thud();
            }
            var kind = _view.Landing;
            _landing.Base = kind == Airtime.Landing.Hard ? HardLoud : kind == Airtime.Landing.Medium ? MediumLoud : SoftLoud;
            _landing.Source.pitch = kind == Airtime.Landing.Hard ? .8f : kind == Airtime.Landing.Medium ? 1f : 1.2f;
            _landing.Apply(); _landing.Source.Play(); LandingsSounded++;
            var feet = kind == Airtime.Landing.Hard ? 1.5f : kind == Airtime.Landing.Medium ? 1.2f : .8f;
            Step(NetworkMotionState.Walk, _view.GamePosition, feet, false); Step(NetworkMotionState.Walk, _view.GamePosition, feet * .7f, false);
        }

        // ---- water ----
        private void Strokes(NetworkMotionState motion, float delta)
        {
            _sinceStroke += delta;
            var speed = new Vector2(_view.GameVelocity.x, _view.GameVelocity.z).magnitude;
            if (motion != NetworkMotionState.Swim || speed < .5f || !FootstepsEnabled || !Shown) return;
            var every = speed > AuthoritativeMovement.SwimSpeed + .2f ? .72f : 1.05f;
            if (_sinceStroke < every) return; _sinceStroke = 0f;
            Play(SoundLibrary.Splash(), StrokeLoud * UnityEngine.Random.Range(.85f, 1f), UnityEngine.Random.Range(.9f, 1.1f)); StrokesSounded++;
        }

        // ---- the air in flight ----
        private void FollowRush(bool wanted, float speed)
        {
            _rushWanted = wanted;
            if (wanted && _rush == null)
            {
                var host = new GameObject("Sound_rush"); host.transform.SetParent(transform, false);
                _rush = BusSource.Make(host, Bus.Effects, 0f, true, 30f, true); _rush.Source.clip = SoundLibrary.Rush(); _rush.FadeSeconds = 1f / RushFadePerSecond; _rush.Fade = 0f;
                _rush.Source.time = UnityEngine.Random.value * Mathf.Max(0f, _rush.Source.clip.length - .5f);
            }
            if (_rush == null) return;
            var share = Mathf.Clamp01(speed / AuthoritativeMovement.FlyFastSpeed);
            if (wanted) { _rush.Base = RushLoud * Mathf.Lerp(.25f, 1f, share); _rush.Source.pitch = Mathf.Lerp(.75f, 1.35f, share); }
            _rush.FadeTarget = wanted ? 1f : 0f;
            if (wanted && !_rush.Source.isPlaying) _rush.Source.Play();
            if (!wanted && _rush.Source.isPlaying && _rush.Fade <= .01f) _rush.Source.Stop();
        }

        // ---- typing ----
        private void FollowTyping(bool wanted)
        {
            _typingWanted = wanted;
            if (wanted && _typing == null)
            {
                var clip = SoundLibrary.Get(SoundLibrary.Typing); if (clip == null) { _typingWanted = false; return; }
                var host = new GameObject("Sound_" + SoundLibrary.Typing); host.transform.SetParent(transform, false); host.transform.localPosition = new Vector3(0f, 1.1f, .25f);
                _typing = BusSource.Make(host, Bus.Effects, TypingLoud, true, 24f, true); _typing.Source.clip = clip; _typing.FadeSeconds = 1f / TypingFadePerSecond; _typing.FadeTarget = 0f; _typing.Source.time = UnityEngine.Random.value * Mathf.Max(0f, clip.length - 1f);   // each avatar starts at another point
            }
            if (_typing == null) return;
            _typing.FadeTarget = wanted ? 1f : 0f;
            if (wanted && !_typing.Source.isPlaying) _typing.Source.Play();
            if (!wanted && _typing.Source.isPlaying && _typing.Fade <= .01f) _typing.Source.Stop();
        }
    }
}
