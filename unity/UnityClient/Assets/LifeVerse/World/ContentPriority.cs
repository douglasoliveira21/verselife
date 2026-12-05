using UnityEngine;

namespace LifeVerse.Unity.World
{
    /// <summary>The four classes of what the world has to prepare: P0 cannot wait (the person's own surroundings, what is selected), P3 can wait the longest.</summary>
    public enum ContentClass { P0 = 0, P1 = 1, P2 = 2, P3 = 3 }

    /// <summary>
    /// How urgent it is to prepare a thing of the world (draw an object, load its pictures or its model), from where it is and how it is seen. A lower score goes first. Pure rules, so
    /// they are tested apart: the queue of <see cref="WorldObjects"/> and the picture store use them.
    /// </summary>
    public static class ContentPriority
    {
        /// <summary>Metres around the person where everything is P0 (what is touched and walked on).</summary>
        public const float CriticalRadius = 8f;
        /// <summary>The share of the screen's height (0 to 1) from which an object counts as large in view.</summary>
        public const float LargeOnScreen = .08f, SmallOnScreen = .01f;

        /// <summary>What one thing is, as the queue sees it.</summary>
        public struct Facts
        {
            /// <summary>Metres from the camera and from the place the person is going to (where they will be soon).</summary>
            public float CameraDistance, FocusDistance;
            /// <summary>The radius of its box (metres).</summary>
            public float Radius;
            /// <summary>In front of the camera (inside a cone a bit wider than what is seen, so turning does not show holes).</summary>
            public bool InView;
            /// <summary>Selected or being edited: always first.</summary>
            public bool Pinned;
            /// <summary>Something a person can use (a seat, a script, a click action).</summary>
            public bool Interactive;
            /// <summary>Its files are already on the disk: it costs only the time to build.</summary>
            public bool Cached;
            /// <summary>Megabytes still to download for it (0 when nothing).</summary>
            public float DownloadMb;
        }

        /// <summary>How tall it looks: the share of the screen's height its radius covers at that distance, for a vertical field of view in degrees.</summary>
        public static float ScreenShare(float radius, float distance, float fieldOfView = 60f)
        {
            var half = Mathf.Tan(Mathf.Clamp(fieldOfView, 1f, 179f) * .5f * Mathf.Deg2Rad);
            return Mathf.Clamp01(Mathf.Max(radius, .01f) / (Mathf.Max(distance, .05f) * half));
        }

        public static ContentClass ClassOf(Facts f, float fieldOfView = 60f)
        {
            if (f.Pinned || Mathf.Min(f.CameraDistance, f.FocusDistance) <= CriticalRadius + f.Radius) return ContentClass.P0;
            var share = ScreenShare(f.Radius, f.CameraDistance, fieldOfView);
            if (f.InView && (share >= LargeOnScreen || f.Interactive && share >= SmallOnScreen)) return ContentClass.P1;
            if (f.InView && share >= SmallOnScreen || f.FocusDistance <= 40f) return ContentClass.P2;
            return ContentClass.P3;
        }

        /// <summary>The order inside the queue: the class first, then the size on screen and the nearness, then what is cheap to have. Lower goes first.</summary>
        public static float Score(Facts f, float fieldOfView = 60f)
        {
            var kind = (int)ClassOf(f, fieldOfView);
            var share = ScreenShare(f.Radius, Mathf.Min(f.CameraDistance, f.FocusDistance), fieldOfView);
            var within = 1f - share;                                              // larger on screen: sooner
            var cost = f.Cached ? 0f : Mathf.Clamp01(f.DownloadMb / 20f) * .25f;   // a big download waits a little behind cheap things of the same class
            return kind * 10f + within * 4f + cost + Mathf.Min(f.FocusDistance, 1000f) * .001f;
        }
    }
}
