using LifeVerse.Shared.Networking;
using UnityEngine;

namespace LifeVerse.Unity.Avatar
{
    /// <summary>
    /// How a body in flight holds itself, from how it moves: upright while hovering, backing or going sideways; stretched out along the way when going forward, arms ahead when fast; leaning into turns;
    /// flaring back to brake; an arm up when climbing, arms out when sinking; legs down for the ground. It only draws: where the person is comes from the island. Nothing here knows about the engine's objects.
    /// </summary>
    public static class Flight
    {
        /// <summary>Forward speed (m/s) from which the body starts to lie along the way, and from which it lies flat.</summary>
        public const float ProneFrom = 1.5f, ProneFull = 6f;
        /// <summary>From this speed the arms start to reach ahead, and are fully ahead at the second.</summary>
        public const float ArmsFrom = 8.5f, ArmsFull = 12.5f;
        /// <summary>Slowing down harder than this (m/s²) while going forward is braking: letting go of the keys (<see cref="AuthoritativeMovement.Deceleration"/>, 16) is a full flare.</summary>
        public const float BrakeFrom = 4f, BrakeFull = 13f;
        /// <summary>This long before reaching the ground the legs come down.</summary>
        public const float ReachSeconds = .4f;
        public const float TakeOffSeconds = .45f;
        /// <summary>The largest leans, degrees.</summary>
        public const float MaxBank = 38f, MaxBackLean = 20f, MaxSideLean = 24f, MaxClimb = 40f, BrakeFlare = 32f;

        public readonly struct Pose
        {
            /// <summary>0 upright to 1 lying along the way.</summary>
            public readonly float Prone;
            /// <summary>Degrees the whole body tips forward (positive: head down) and rolls (positive: right side down).</summary>
            public readonly float Pitch, Roll;
            /// <summary>0 to 1: both arms reaching ahead; one arm up (climbing); arms spread (sinking); braking; legs reaching for the ground.</summary>
            public readonly float ArmsAhead, ArmUp, ArmsOut, Brake, Reach;
            public Pose(float prone, float pitch, float roll, float armsAhead, float armUp, float armsOut, float brake, float reach) { Prone = prone; Pitch = pitch; Roll = roll; ArmsAhead = armsAhead; ArmUp = armUp; ArmsOut = armsOut; Brake = brake; Reach = reach; }
        }

        private static float Smooth(float from, float to, float value) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, value));

        /// <param name="forward">Speed ahead of the body (negative: backing), m/s.</param>
        /// <param name="side">Speed to the right of the body, m/s.</param>
        /// <param name="vertical">Speed up, m/s.</param>
        /// <param name="forwardAcceleration">Change of the speed ahead, m/s².</param>
        /// <param name="turning">How fast the body turns to the right, degrees a second.</param>
        /// <param name="height">Feet over the ground, m.</param>
        public static Pose Of(float forward, float side, float vertical, float forwardAcceleration, float turning, float height)
        {
            // close to the ground there is no room to lie flat
            var room = Smooth(.6f, 2.2f, height);
            var brake = forward > .5f ? Smooth(BrakeFrom, BrakeFull, -forwardAcceleration) : 0f;
            var reach = vertical < -1f ? 1f - Mathf.Clamp01((Mathf.Max(0f, height) / -vertical - .08f) / (ReachSeconds - .08f)) : 0f; reach = Mathf.SmoothStep(0f, 1f, reach);
            var prone = Smooth(ProneFrom, ProneFull, forward) * room * (1f - brake * .8f) * (1f - reach);
            var climbing = Smooth(1f, AuthoritativeMovement.FlySpeed, vertical); var sinking = Smooth(1f, AuthoritativeMovement.FlySpeed, -vertical);
            // lying, the body follows the slope of the way; upright it leans a little the way it goes
            var slope = forward > .5f ? Mathf.Clamp(-Mathf.Atan2(vertical, forward) * Mathf.Rad2Deg, -MaxClimb, MaxClimb) : 0f;
            var backing = Smooth(.5f, AuthoritativeMovement.FlySpeed, -forward);
            var upright = backing * -MaxBackLean + Smooth(.5f, ProneFrom, forward) * 8f + climbing * 6f - sinking * 8f;
            var pitch = Mathf.Lerp(upright, slope, prone) - brake * BrakeFlare; pitch *= 1f - reach;
            var bank = Mathf.Clamp(turning * Mathf.Abs(forward) * .035f, -MaxBank, MaxBank) * prone;
            var lean = Mathf.Clamp(side / AuthoritativeMovement.FlySpeed, -1f, 1f) * MaxSideLean * (1f - prone * .5f);
            var roll = (bank + lean) * (1f - reach) * Mathf.Lerp(.4f, 1f, room);
            var armsAhead = Smooth(ArmsFrom, ArmsFull, forward) * prone;
            return new Pose(prone, pitch, roll, armsAhead, climbing * (1f - prone) * (1f - reach), sinking * (1f - prone) * (1f - reach), brake, reach);
        }
    }
}
