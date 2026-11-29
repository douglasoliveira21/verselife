using UnityEngine;

namespace LifeVerse.Unity.Avatar
{
    /// <summary>Bends a limb of two bones (thigh and calf, upper and lower arm) so that its end reaches a point, keeping the direction the joint already bends to.</summary>
    public static class TwoBoneIk
    {
        /// <summary>How straight a limb may get: fully straight, a knee snaps.</summary>
        public const float Reach = .998f;

        /// <summary>Moves <paramref name="end"/> to <paramref name="target"/> (or as near as the limb reaches) by turning <paramref name="upper"/> and <paramref name="lower"/>. <paramref name="bendAxis"/> is used when the limb is straight and its own bend cannot be told.</summary>
        public static void Solve(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 bendAxis)
        {
            Vector3 a = upper.position, b = lower.position, c = end.position;
            float ab = Vector3.Distance(a, b), bc = Vector3.Distance(b, c);
            if (ab < 1e-5f || bc < 1e-5f) return;
            var wanted = Mathf.Clamp(Vector3.Distance(a, target), Mathf.Abs(ab - bc) + 1e-4f, (ab + bc) * Reach);
            // the angle at the joint that puts the end that far from the root (law of cosines)
            var now = Vector3.Angle(a - b, c - b);
            var then = Mathf.Acos(Mathf.Clamp((ab * ab + bc * bc - wanted * wanted) / (2f * ab * bc), -1f, 1f)) * Mathf.Rad2Deg;
            var axis = Vector3.Cross(a - b, c - b);
            if (axis.sqrMagnitude < 1e-8f) axis = bendAxis;
            lower.rotation = Quaternion.AngleAxis(then - now, axis.normalized) * lower.rotation;
            // and the whole limb swings so the end points at the target
            upper.rotation = Quaternion.FromToRotation(end.position - a, target - a) * upper.rotation;
        }
    }
}
