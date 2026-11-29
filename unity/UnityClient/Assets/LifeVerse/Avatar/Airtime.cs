using LifeVerse.Shared.Networking;
using UnityEngine;

namespace LifeVerse.Unity.Avatar
{
    /// <summary>
    /// How a jump, a fall and a landing look, from what the physics does: how fast the body goes up or down and how far the ground is. Nothing here moves anybody (the island decides that) and nothing here knows
    /// about the engine's objects, so the rules are tested on their own. A landing is as hard as the speed of the fall: there is no damage.
    /// </summary>
    public static class Airtime
    {
        public enum Landing { None, Soft, Medium, Hard }

        /// <summary>How fast the island's physics pulls down (m/s²), to know how fast a fall from a height ends.</summary>
        public const float Gravity = 9.8f;
        /// <summary>Under <see cref="NoticedSpeed"/> (m/s downward) a step down is not a landing; a jump on flat ground comes down at about 5.2; from <see cref="MediumSpeed"/> (a fall of 2 m) and
        /// <see cref="HardSpeed"/> (5 m) the body gives more.</summary>
        public const float NoticedSpeed = 2.5f, MediumSpeed = 6.3f, HardSpeed = 10f;
        /// <summary>This long before touching the ground the legs reach for it.</summary>
        public const float ReachSeconds = .24f;
        /// <summary>From this downward speed the arms and legs start to spread, and from the second the body is in free fall.</summary>
        public const float DiveFrom = 8f, DiveFull = 13f;
        /// <summary>Where in the recording of the start of a jump the push is, and where the legs are tucked (seconds).</summary>
        public const float PushAt = .12f, TuckedAt = .62f;
        /// <summary>A landing while walking or running goes only this deep, and is over sooner.</summary>
        public const float MovingShare = .45f, MovingTime = .6f;

        public static Landing Classify(float downward) => downward < NoticedSpeed ? Landing.None : downward < MediumSpeed ? Landing.Soft : downward < HardSpeed ? Landing.Medium : Landing.Hard;

        /// <summary>How far the hips of a person 1.8 m tall come down at the deepest point of a landing (metres).</summary>
        public static float Depth(Landing landing) => landing switch { Landing.Soft => .11f, Landing.Medium => .25f, Landing.Hard => .42f, _ => 0f };

        /// <summary>How far the back bends forward at that point (degrees).</summary>
        public static float Bend(Landing landing) => landing switch { Landing.Soft => 7f, Landing.Medium => 16f, Landing.Hard => 30f, _ => 0f };

        /// <summary>How long taking the blow and getting up again lasts (seconds).</summary>
        public static float Seconds(Landing landing, bool moving) => (landing switch { Landing.Soft => .4f, Landing.Medium => .65f, Landing.Hard => 1.1f, _ => 0f }) * (moving ? MovingTime : 1f);

        /// <summary>How much of the crouch is on at a point of the landing (0 to 1): down quickly, up slowly.</summary>
        public static float Envelope(float progress)
        {
            const float bottom = .22f;
            if (progress <= 0f || progress >= 1f) return 0f;
            return progress < bottom ? Mathf.Sin(progress / bottom * Mathf.PI * .5f) : 1f - Mathf.SmoothStep(0f, 1f, (progress - bottom) / (1f - bottom));
        }

        /// <summary>What a body in the air shows: the point of the start of the jump, and how much of floating, of free fall and of reaching for the ground (each 0 to 1, laid one over the other in this order).</summary>
        public readonly struct Pose
        {
            public readonly float Start, Float, Dive, Reach;
            public Pose(float start, float floating, float dive, float reach) { Start = start; Float = floating; Dive = dive; Reach = reach; }
        }

        /// <param name="vertical">Speed up (positive) or down, m/s.</param>
        /// <param name="jumped">Whether the person left the ground upward (false: walked off a ledge).</param>
        /// <param name="height">How far the feet are over the ground under them (metres).</param>
        public static Pose InAir(float vertical, bool jumped, float height)
        {
            var start = Mathf.Lerp(PushAt, TuckedAt, 1f - Mathf.Clamp01(vertical / AuthoritativeMovement.JumpVelocity));
            var floating = jumped ? Mathf.InverseLerp(1.8f, -1.2f, vertical) : 1f;
            var dive = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(DiveFrom, DiveFull, -vertical));
            var reach = 0f;
            if (vertical < -1f) reach = 1f - Mathf.Clamp01((Mathf.Max(0f, height) / -vertical - .05f) / (ReachSeconds - .05f));
            return new Pose(start, floating, dive, Mathf.SmoothStep(0f, 1f, reach));
        }
    }
}
