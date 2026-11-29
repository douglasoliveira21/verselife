using LifeVerse.Shared.Networking;
using UnityEngine;

namespace LifeVerse.Unity.Avatar
{
    /// <summary>
    /// In the air and coming down. Going up the body pushes off and tucks its legs; around the top it floats; a long fall spreads it; near the ground the legs reach down. Coming down, the knees give
    /// (<see cref="SkeletalBody"/>'s gait keeps the feet on the ground while the hips drop) as much as the fall was fast. The person's own animations for jumping, falling and landing play instead, as recorded.
    /// </summary>
    public sealed partial class SkeletalBody
    {
        /// <summary>What the physics is doing, told by the avatar before each <see cref="Tick"/>.</summary>
        public float VerticalSpeed, HeightOverGround; public bool Jumped;
        /// <summary>The landing under way and how much of its crouch is on now (0 to 1), told by the avatar.</summary>
        public Airtime.Landing Landing; public float LandingWeight;
        /// <summary>Whether this body is drawn in the air by the rules of <see cref="Airtime"/> now.</summary>
        public bool InAir { get; private set; }
        /// <summary>The weights in use (for the checks).</summary>
        public Airtime.Pose AirPose { get; private set; }
        /// <summary>How far the hips are down for a landing now (metres).</summary>
        public float LandingDrop { get; private set; }
        private float _airClock, _airFloat, _airDive, _airReach, _airStart;

        private bool CanFall(NetworkMotionState motion, AvatarView.Gesture gesture) => Locomotion && gesture == AvatarView.Gesture.None
            && (motion == NetworkMotionState.Jump || motion == NetworkMotionState.Fall)
            && !(Overrides.TryGetValue(motion.ToString(), out var own) && own != null)
            && DefaultClips.For("JumpStart") != null && DefaultClips.For("JumpAir") != null && DefaultClips.For("JumpLand") != null && DefaultClips.For("Fall") != null;

        private void StartFalling()
        {
            InAir = true; _airClock = 0f; var pose = Airtime.InAir(VerticalSpeed, Jumped, HeightOverGround); _airStart = pose.Start; _airFloat = pose.Float; _airDive = pose.Dive; _airReach = pose.Reach;
            _feet[0] = default; _feet[1] = default; LandingDrop = 0f;
        }

        private void FallThrough(float delta)
        {
            _airClock += delta; var wanted = Airtime.InAir(VerticalSpeed, Jumped, HeightOverGround);
            // the snapshots of other people come twenty times a second: the weights follow them smoothly
            var ease = 1f - Mathf.Exp(-14f * delta);
            _airStart = Mathf.Lerp(_airStart, wanted.Start, ease); _airFloat = Mathf.Lerp(_airFloat, wanted.Float, ease); _airDive = Mathf.Lerp(_airDive, wanted.Dive, ease); _airReach = Mathf.Lerp(_airReach, wanted.Reach, 1f - Mathf.Exp(-24f * delta));
            AirPose = new Airtime.Pose(_airStart, _airFloat, _airDive, _airReach);
            var start = DefaultClips.For("JumpStart"); var floating = DefaultClips.For("JumpAir"); var dive = DefaultClips.For("Fall"); var land = DefaultClips.For("JumpLand");
            var pose = Sample(start, Mathf.Min(_airStart, start.Duration * .99f));
            if (_airFloat > 0f) Mix(pose, Sample(floating, _airClock), _airFloat);
            // the recording floats with the arms straight out: they hang part of the way down
            var stand = DefaultClips.For("Idle");
            if (stand != null) { var hanging = Sample(stand, 0f); var share = .45f * _airFloat * (1f - _airDive); foreach (var name in Arms) if (pose.TryGetValue(name, out var from) && hanging.TryGetValue(name, out var to)) pose[name] = Quaternion.Slerp(from, to, share); }
            if (_airDive > 0f) Mix(pose, Sample(dive, _airClock), _airDive);
            if (_airReach > 0f) Mix(pose, Sample(land, 0f), _airReach);
            Apply(pose, Vector3.zero);
        }

        private string AirClipName => DefaultClips.For(_airDive > .5f ? "Fall" : _airFloat > .5f ? "JumpAir" : "JumpStart")?.Name ?? "";

        /// <summary>The upper body of a landing over the gait's pose; the legs are left to the gait, which bends them as the hips come down.</summary>
        private float LandingBend(System.Collections.Generic.Dictionary<string, Quaternion> pose)
        {
            var weight = Landing == Airtime.Landing.None ? 0f : Mathf.Clamp01(LandingWeight); LandingDrop = Airtime.Depth(Landing) * weight * Mathf.Clamp(HipsRestHeight() / .95f, .5f, 1.5f);
            if (weight <= 0f) return 0f;
            var clip = DefaultClips.For("JumpLand"); if (clip == null) return 0f;
            // the arms of the recording go forward for balance
            var crouched = Sample(clip, clip.Duration * .2f); var share = weight * (Landing == Airtime.Landing.Soft ? .45f : .8f);
            foreach (var name in Arms) if (pose.TryGetValue(name, out var from) && crouched.TryGetValue(name, out var to)) pose[name] = Quaternion.Slerp(from, to, share);
            return Airtime.Bend(Landing) * weight;
        }

        private static readonly string[] Arms = { "upper_arm_l", "lower_arm_l", "hand_l", "upper_arm_r", "lower_arm_r", "hand_r" };
    }
}
