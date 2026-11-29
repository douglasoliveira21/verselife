using UnityEngine;

namespace LifeVerse.Unity.Avatar
{
    /// <summary>
    /// How a walking body matches the speed it really has: which part is walk and which is run, how much faster than recorded the steps are played and how much longer each step is made. Nothing here knows about
    /// the engine's objects, so the rules are tested on their own. A clip's "natural speed" is the ground speed its feet were recorded at, measured on the body that plays it (its legs and height count).
    /// </summary>
    public static class Gait
    {
        /// <summary>Under this speed (m/s) the body stands; from <see cref="MovingSpeed"/> on it walks fully.</summary>
        public const float StillSpeed = .12f, MovingSpeed = .8f;
        /// <summary>How far the steps may be played faster or slower than recorded, and made longer or shorter. Beyond this a movement looks wrong, so the rest is left to the other gait.</summary>
        public const float MinRate = .7f, MaxRate = 1.45f, MinStride = .55f, MaxStride = 1.45f;
        /// <summary>Walking backwards has only a slow recording: it may stretch farther, mostly by quicker steps (a very long step backwards looks like a lunge).</summary>
        public const float MaxBackRate = 1.85f, MaxBackStride = 1.5f;

        public readonly struct Plan
        {
            /// <summary>0 standing to 1 moving; and, of the moving, 0 all walk to 1 all run.</summary>
            public readonly float Move, Run;
            /// <summary>How fast the steps play (1: as recorded) and how much longer each step is than recorded.</summary>
            public readonly float Rate, Stride;
            public Plan(float move, float run, float rate, float stride) { Move = move; Run = run; Rate = rate; Stride = stride; }
        }

        private static float Smooth(float from, float to, float value) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, value));

        /// <summary>Splits a ratio between the ground speed wanted and the recorded one into a faster cadence and a longer step, as a person does both, within the limits.</summary>
        public static (float Rate, float Stride) Split(float ratio, float maxRate = MaxRate, float maxStride = MaxStride)
        {
            var rate = Mathf.Clamp(Mathf.Sqrt(Mathf.Max(0f, ratio)), MinRate, maxRate);
            var stride = Mathf.Clamp(ratio / rate, MinStride, maxStride);
            // what the step cannot give, the cadence does, while it can
            rate = Mathf.Clamp(ratio / stride, MinRate, maxRate);
            return (rate, stride);
        }

        /// <summary>The walk may stretch this far to cover the game's walking speed, which is quick for a person.</summary>
        public const float MaxWalkRate = 1.6f, MaxWalkStride = 1.28f;

        /// <summary>The plan for going forward (or sideways) at <paramref name="speed"/> with a walk and a run recorded at these ground speeds. Up to <paramref name="walkSpeed"/> (what the game calls walking) it is a walk.</summary>
        public static Plan Forward(float speed, float walkNatural, float runNatural, float walkSpeed)
        {
            walkNatural = Mathf.Max(.3f, walkNatural); runNatural = Mathf.Max(walkNatural + .5f, runNatural);
            // up to the walking speed the walk alone covers it; above, it turns into the run
            var walkTop = walkSpeed * 1.05f; var runBottom = walkTop + 1.4f;
            var run = Smooth(walkTop, runBottom, speed);
            var (rate, stride) = Split(speed / Mathf.Lerp(walkNatural, runNatural, run), Mathf.Lerp(MaxWalkRate, MaxRate, run), Mathf.Lerp(MaxWalkStride, MaxStride, run));
            return new Plan(Smooth(StillSpeed, MovingSpeed, speed), run, rate, stride);
        }

        /// <summary>The plan for going backwards: one recording, stretched farther than the others.</summary>
        public static Plan Backward(float speed, float natural)
        {
            var (rate, stride) = Split(speed / Mathf.Max(.3f, natural), MaxBackRate, MaxBackStride);
            return new Plan(Smooth(StillSpeed, MovingSpeed, speed), 0f, rate, stride);
        }

        /// <summary>The plan for moving crouched: one recording, whatever the way gone.</summary>
        public static Plan Crouched(float speed, float natural)
        {
            var (rate, stride) = Split(speed / Mathf.Max(.3f, natural), MaxWalkRate, MaxWalkStride);
            return new Plan(Smooth(StillSpeed, MovingSpeed, speed), 0f, rate, stride);
        }

        /// <summary>The ground speed a plan's feet cover (what is left of the real speed is closed by holding the planted foot).</summary>
        public static float Covered(Plan plan, float walkNatural, float runNatural) => Mathf.Lerp(walkNatural, runNatural, plan.Run) * plan.Rate * plan.Stride;
    }
}
