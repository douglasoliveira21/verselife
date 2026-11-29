using LifeVerse.Shared.Avatar;
using LifeVerse.Shared.Networking;
using UnityEngine;

namespace LifeVerse.Unity.Avatar
{
    /// <summary>
    /// Sitting on an object with room for the legs below (a chair, a bench, a ledge): the person lowers onto it and rests with the feet on the ground, whatever the height of the seat, and gets up the same
    /// way. On a surface with no room below (the ground, a wide platform) the legs lie ahead instead. The person's own animations for sitting and getting up play in place of these.
    /// </summary>
    public sealed partial class SkeletalBody
    {
        /// <summary>How the body is held, told by the avatar before each <see cref="Tick"/>.</summary>
        public NetworkPosture Posture;
        /// <summary>A seat this far over the ground ahead is sat on as a chair (metres).</summary>
        public const float LowestChair = .22f, HighestChair = .85f;
        private const float ChairAhead = .55f, SitDownSeconds = 1f, SettleOnSeatSeconds = .35f, GetUpSeconds = .8f;
        /// <summary>Whether the body is drawn on a chair now, and whether it is getting up from one.</summary>
        public bool OnChair { get; private set; }
        public bool GettingUp => _gettingUp > 0f;
        private float _chairClock, _gettingUp, _chairFloor;

        private Transform Root => transform.parent != null ? transform.parent : transform;

        // the ground in front of the seat: asked from below the seat, so that the seat itself does not count
        private bool FloorBeforeSeat(out float floor)
        {
            var root = Root; var ahead = root.position + root.forward * ChairAhead; ahead.y = root.position.y - .5f;
            var found = Ground?.Invoke(ahead); floor = found ?? 0f; var over = root.position.y - floor;
            return found.HasValue && over >= LowestChair && over <= HighestChair;
        }

        private bool CanSitOnChair(NetworkMotionState motion)
        {
            if (!Locomotion || motion != NetworkMotionState.Sit || Posture != NetworkPosture.SeatedObject || Overrides.ContainsKey("Sit")) return false;
            if (DefaultClips.For("SitEnter") == null || DefaultClips.For("SitIdle") == null || DefaultClips.For("Idle") == null) return false;
            if (!FloorBeforeSeat(out var floor)) return false; _chairFloor = floor; return true;
        }

        /// <summary>The height of the hips a recording asks for, as an offset of this body: the same share of the way down as in the file, whatever the sizes of the two skeletons.</summary>
        private float HipsOf(SkeletonClip clip, float time, bool loop = true)
        {
            var offset = clip.SampleHipsOffset(time, loop).Y;
            return clip.RestHipsHeight > 1e-4f ? offset / clip.RestHipsHeight * HipsRestHeight() / Mathf.Max(_unit, 1e-4f) : offset;
        }

        private void SitOnChair(float delta, bool full)
        {
            if (!OnChair) { CrossFade(); OnChair = true; _chairClock = 0f; _gettingUp = 0f; Walking = false; InAir = false; LandingDrop = 0f; }
            _chairClock += delta;
            var enter = DefaultClips.For("SitEnter"); var rest = DefaultClips.For("SitIdle");
            var pose = Sample(enter, Mathf.Min(_chairClock, SitDownSeconds));
            if (_chairClock > SitDownSeconds) Mix(pose, Sample(rest, _chairClock - SitDownSeconds), Mathf.Clamp01((_chairClock - SitDownSeconds) / SettleOnSeatSeconds));
            // the hips travel from standing on the floor to resting on the seat
            var root = Root; var down = Mathf.SmoothStep(0f, 1f, _chairClock / SitDownSeconds); var standing = HipsRestHeight();
            var hips = Mathf.Lerp(_chairFloor + standing, root.position.y + SeatedHipsHeight, down);
            Apply(pose, new Vector3(0f, (hips - root.position.y - standing) / Mathf.Max(_unit, 1e-4f), 0f));
            if (full) FeetTo(_chairFloor);
        }

        private void StartGettingUp() { OnChair = false; _gettingUp = DefaultClips.For("SitExit") != null && !Overrides.ContainsKey("StandUp") ? GetUpSeconds : 0f; CrossFade(); }

        private void GetUp(float delta, bool full)
        {
            _gettingUp = Mathf.Max(0f, _gettingUp - delta);
            var exit = DefaultClips.For("SitExit"); var time = (1f - _gettingUp / GetUpSeconds) * exit.Duration * .99f;
            Apply(Sample(exit, time), new Vector3(0f, HipsOf(exit, time, false), 0f));
            if (full) FeetTo(Root.position.y);
        }

        // both feet flat on a floor of this height, under where the pose puts them
        private void FeetTo(float floor)
        {
            if (_ankle < 0f) _ankle = StandingAnkle(DefaultClips.For("Idle"));
            foreach (var side in Sides)
            {
                if (!_byName.TryGetValue("upper_leg_" + side, out var thigh) || !_byName.TryGetValue("lower_leg_" + side, out var calf) || !_byName.TryGetValue("foot_" + side, out var foot)) continue;
                var turn = foot.T.rotation; var target = foot.T.position; target.y = floor + _ankle;
                TwoBoneIk.Solve(thigh.T, calf.T, foot.T, target, Root.right); foot.T.rotation = turn;
            }
        }
    }
}
