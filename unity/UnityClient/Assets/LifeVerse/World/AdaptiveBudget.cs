using UnityEngine;

namespace LifeVerse.Unity.World
{
    /// <summary>
    /// Watches how long the frames take (the processor's and the graphics card's own time, not the wait for the screen) and, when they pass the goal, eases the world's work in steps:
    /// fewer objects drawn per frame, fewer full pictures, lighter detail sooner, small far things left out. When the frames are short again for a while, the steps go back one by one.
    /// It never changes the resolution, the graphics preset or anything the person chose (LIRSS, phase 9).
    /// </summary>
    public static class AdaptiveBudget
    {
        /// <summary>The frame the game aims at (milliseconds): 60 per second.</summary>
        public static float GoalMs = 1000f / 60f;
        /// <summary>Off: the world always works at step 0.</summary>
        public static bool On = true;
        /// <summary>0: everything as set; 3: the most eased.</summary>
        public static int Step { get; private set; }
        public static float AverageMs { get; private set; }

        private static readonly float[] BuildMs = { 4f, 3f, 2.5f, 2f };   // the queue keeps a fair share even eased, or a large island takes very long to come in
        private static readonly float[] FullShares = { .05f, .08f, .12f, .18f };
        private static readonly float[] LodScales = { 1f, .85f, .7f, .55f };
        private static readonly float[] TinyShares = { .002f, .003f, .004f, .006f };
        private static float _over, _under; private static int _frame = -1;
        private static readonly FrameTiming[] Timings = new FrameTiming[1];

        /// <summary>How much sooner the lighter levels of detail come in (the share of the range is multiplied by it).</summary>
        public static float LodScale => LodScales[Step];

        /// <summary>The time of the frame that counts: the processor's and the graphics card's own, when Unity measures them; otherwise the frame itself.</summary>
        private static float FrameMs(float delta)
        {
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, Timings) > 0 && Timings[0].cpuMainThreadFrameTime > 0) return (float)System.Math.Max(Timings[0].cpuMainThreadFrameTime, Timings[0].gpuFrameTime);
            return delta * 1000f;
        }

        /// <summary>Called once a frame by the world.</summary>
        public static void Tick(float delta)
        {
            if (delta <= 0f || Time.frameCount == _frame) return; _frame = Time.frameCount;   // several worlds (the checks) tick it once a frame
            var ms = FrameMs(delta); AverageMs = AverageMs <= 0f ? ms : Mathf.Lerp(AverageMs, ms, .05f);
            if (!On) { Set(0); return; }
            if (AverageMs > GoalMs * 1.1f) { _over += delta; _under = 0f; } else if (AverageMs < GoalMs * .85f) { _under += delta; _over = 0f; } else { _over = 0f; _under = 0f; }
            if (_over > 1f && Step < 3) { Set(Step + 1); _over = 0f; }   // a second over the goal: one step lighter
            if (_under > 4f && Step > 0) { Set(Step - 1); _under = 0f; }   // four seconds well under: one step back
        }

        public static void Set(int step)
        {
            Step = Mathf.Clamp(step, 0, 3);
            WorldObjects.BuildMilliseconds = BuildMs[Step]; WorldObjects.FullShare = FullShares[Step]; WorldObjects.TinyShare = TinyShares[Step];
        }
    }
}
