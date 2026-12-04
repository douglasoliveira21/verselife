using UnityEngine;

namespace LifeVerse.Unity.Avatar
{
    /// <summary>
    /// The arm raised towards what the person is editing, as in the classic build tool: after the clip has posed the body, the right arm is turned (by the same two-bone IK the legs use)
    /// so the hand points at the object, nearly straight, and the index finger points. Only the arm is touched, so walking, sitting and the rest of the body keep their own animation;
    /// the weight lets it come in and go back smoothly.
    /// </summary>
    public sealed partial class SkeletalBody
    {
        /// <summary>The hand points (index finger out) while the arm is being aimed.</summary>
        public bool Pointing { get; private set; }

        /// <summary>The tip of the right hand (Unity space), where the editing beam starts; null when the body has no right hand.</summary>
        public Vector3? HandTip
        {
            get
            {
                if (!_byName.TryGetValue("hand_r", out var hand) || !_byName.TryGetValue("lower_arm_r", out var lower)) return null;
                var along = hand.T.position - lower.T.position; return hand.T.position + (along.sqrMagnitude > 1e-8f ? along.normalized * .09f : Vector3.zero);
            }
        }

        /// <summary>Turns the right arm towards a point (Unity space) by this much (0 leaves the clip's pose, 1 points straight at it). Call after <see cref="Tick"/>.</summary>
        public bool AimRightArm(Vector3 target, float weight)
        {
            Pointing = weight > .5f;
            if (weight <= 0f || !_byName.TryGetValue("upper_arm_r", out var upper) || !_byName.TryGetValue("lower_arm_r", out var lower) || !_byName.TryGetValue("hand_r", out var hand)) return false;
            Quaternion upperBefore = upper.T.rotation, lowerBefore = lower.T.rotation;
            var shoulder = upper.T.position; var length = Vector3.Distance(shoulder, lower.T.position) + Vector3.Distance(lower.T.position, hand.T.position);
            var toward = target - shoulder; if (toward.sqrMagnitude < 1e-6f) return false;
            // a little short of full reach, so the elbow keeps a soft bend instead of locking
            TwoBoneIk.Solve(upper.T, lower.T, hand.T, shoulder + toward.normalized * length * .96f, transform.right);
            if (weight < 1f) { upper.T.rotation = Quaternion.Slerp(upperBefore, upper.T.rotation, weight); lower.T.rotation = Quaternion.Slerp(lowerBefore, lower.T.rotation, weight); }
            return true;
        }
    }
}
