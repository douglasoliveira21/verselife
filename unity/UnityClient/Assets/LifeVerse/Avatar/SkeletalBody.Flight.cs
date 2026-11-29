using LifeVerse.Shared.Networking;
using UnityEngine;

namespace LifeVerse.Unity.Avatar
{
    /// <summary>
    /// In flight: the game's two recordings (hovering upright and flying stretched out) blended by how the body moves, tipped and rolled about the hips, with the arms reaching where <see cref="Flight"/> says.
    /// Leaving the ground starts with a push; coming down to it the legs reach first. The person's own animations for flying play instead, as recorded.
    /// </summary>
    public sealed partial class SkeletalBody
    {
        /// <summary>Whether the body is drawn by the rules of <see cref="Flight"/> now.</summary>
        public bool Soaring { get; private set; }
        /// <summary>The pose in use, eased (for the checks).</summary>
        public Flight.Pose FlightPose { get; private set; }
        private float _prone, _pitch, _roll, _armsAhead, _armUp, _armsOut, _brake, _legsDown, _takeOff, _flyClock, _flyYaw, _ahead, _aheadBefore;
        private Vector3 _flyRoot, _flyVelocity;

        private bool CanSoar(NetworkMotionState motion, AvatarView.Gesture gesture) => Locomotion && gesture == AvatarView.Gesture.None && motion == NetworkMotionState.Fly
            && !(Overrides.ContainsKey("FlyIdle") || Overrides.ContainsKey("FlyMove"))
            && DefaultClips.For("FlyIdle") != null && DefaultClips.For("FlyMove") != null && DefaultClips.For("JumpStart") != null && DefaultClips.For("JumpLand") != null;

        private void StartSoaring()
        {
            Soaring = true; Walking = false; InAir = false; OnChair = false; _gettingUp = 0f; LandingDrop = 0f;
            _flyClock = 0f; _takeOff = HeightOverGround < .8f ? Flight.TakeOffSeconds : 0f;
            _prone = _pitch = _roll = _armsAhead = _armUp = _armsOut = _brake = _legsDown = 0f; _ahead = _aheadBefore = 0f;
            _flyRoot = Root.position; _flyYaw = Root.eulerAngles.y; _flyVelocity = Vector3.zero; _feet[0] = default; _feet[1] = default;
        }

        private void Soar(float delta)
        {
            _flyClock += delta; var root = Root;
            // how the body really moves on the screen, so that it holds for the person playing and for everybody else alike
            var moved = root.position - _flyRoot; _flyRoot = root.position; moved.y = 0f; if (moved.magnitude > 3f) moved = Vector3.zero;
            if (delta > 1e-5f) _flyVelocity = Vector3.Lerp(_flyVelocity, moved / delta, 1f - Mathf.Exp(-delta / .08f));
            var yaw = root.eulerAngles.y; var turning = delta > 1e-5f ? Mathf.DeltaAngle(_flyYaw, yaw) / delta : 0f; _flyYaw = yaw;
            var facing = Quaternion.Euler(0f, yaw, 0f); _ahead = Vector3.Dot(_flyVelocity, facing * Vector3.forward); var side = Vector3.Dot(_flyVelocity, facing * Vector3.right);
            var acceleration = delta > 1e-5f ? (_ahead - _aheadBefore) / delta : 0f; _aheadBefore = _ahead;
            var wanted = Flight.Of(_ahead, side, VerticalSpeed, acceleration, turning, HeightOverGround);
            float Ease(float from, float to, float rate) => Mathf.Lerp(from, to, 1f - Mathf.Exp(-rate * delta));
            _prone = Ease(_prone, wanted.Prone, 5f); _pitch = Ease(_pitch, wanted.Pitch, 6f); _roll = Ease(_roll, wanted.Roll, 5f); _armsAhead = Ease(_armsAhead, wanted.ArmsAhead, 5f);
            _armUp = Ease(_armUp, wanted.ArmUp, 5f); _armsOut = Ease(_armsOut, wanted.ArmsOut, 5f); _brake = Ease(_brake, wanted.Brake, 9f); _legsDown = Ease(_legsDown, wanted.Reach, 14f);
            FlightPose = new Flight.Pose(_prone, _pitch, _roll, _armsAhead, _armUp, _armsOut, _brake, _legsDown);
            var hover = DefaultClips.For("FlyIdle"); var stretched = DefaultClips.For("FlyMove");
            var pose = Sample(hover, _flyClock); var hips = hover.SampleHipsOffset(_flyClock).Y;
            if (_prone > 0f) { Mix(pose, Sample(stretched, _flyClock), _prone); hips = Mathf.Lerp(hips, stretched.SampleHipsOffset(_flyClock).Y, _prone); }
            var down = DefaultClips.For("JumpLand"); if (_legsDown > 0f) { Mix(pose, Sample(down, 0f), _legsDown); hips = Mathf.Lerp(hips, 0f, _legsDown); }
            if (_takeOff > 0f)
            {
                _takeOff = Mathf.Max(0f, _takeOff - delta); var gone = 1f - _takeOff / Flight.TakeOffSeconds;
                var push = DefaultClips.For("JumpStart"); var weight = 1f - Mathf.SmoothStep(.35f, 1f, gone);
                Mix(pose, Sample(push, Mathf.Lerp(0f, .35f, gone)), weight); hips = Mathf.Lerp(hips, 0f, weight);
            }
            // the whole body tips and rolls about the hips
            var tip = Quaternion.AngleAxis(_pitch, Vector3.right) * Quaternion.AngleAxis(-_roll, Vector3.forward);
            foreach (var name in new System.Collections.Generic.List<string>(pose.Keys)) if (name != "root") pose[name] = tip * pose[name];
            Apply(pose, new Vector3(0f, hips, 0f));
            Reach();
        }

        // the arms, aimed over the recorded pose: ahead when fast, one up when climbing, out when sinking
        private void Reach()
        {
            if (_armsAhead < .01f && _armUp < .01f && _armsOut < .01f) return;
            if (!_byName.TryGetValue("hips", out var hips) || !_byName.TryGetValue("head", out var head)) return;
            var along = (head.T.position - hips.T.position).normalized; var right = Root.right;
            foreach (var side in Sides)
            {
                var out_ = side == "l" ? -right : right;
                if (_armsAhead > .01f) Aim(side, (along + out_ * .12f).normalized, _armsAhead);
                if (_armsOut > .01f) Aim(side, (out_ + Vector3.up * .25f).normalized, _armsOut * .7f);
                if (_armUp > .01f && side == "r") Aim(side, (Vector3.up + out_ * .12f + Root.forward * .1f).normalized, _armUp * .85f);
            }
        }

        private void Aim(string side, Vector3 direction, float weight)
        {
            if (!_byName.TryGetValue("upper_arm_" + side, out var upper) || !_byName.TryGetValue("lower_arm_" + side, out var lower) || !_byName.TryGetValue("hand_" + side, out var hand)) return;
            upper.T.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(lower.T.position - upper.T.position, direction), weight) * upper.T.rotation;
            lower.T.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(hand.T.position - lower.T.position, direction), weight) * lower.T.rotation;
        }
    }
}
