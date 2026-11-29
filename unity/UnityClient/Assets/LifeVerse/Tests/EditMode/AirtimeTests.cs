using System.Collections;
using System.Threading.Tasks;
using LifeVerse.Shared.Networking;
using LifeVerse.Unity.Avatar;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>Jumping, falling and landing follow what the island's physics does, and nobody is moved or hurt by it.</summary>
    public sealed class AirtimeTests
    {
        private const float Dt = 1f / 60f;

        [Test]
        public void ALandingIsAsHardAsTheFallWasFast()
        {
            Assert.AreEqual(Airtime.Landing.None, Airtime.Classify(1.5f), "a step down");
            Assert.AreEqual(Airtime.Landing.Soft, Airtime.Classify(AuthoritativeMovement.JumpVelocity), "a jump on flat ground");
            Assert.AreEqual(Airtime.Landing.Medium, Airtime.Classify(Mathf.Sqrt(2f * Airtime.Gravity * 3f)), "3 m");
            Assert.AreEqual(Airtime.Landing.Hard, Airtime.Classify(Mathf.Sqrt(2f * Airtime.Gravity * 8f)), "8 m");
            Assert.Less(Airtime.Depth(Airtime.Landing.Soft), Airtime.Depth(Airtime.Landing.Medium)); Assert.Less(Airtime.Depth(Airtime.Landing.Medium), Airtime.Depth(Airtime.Landing.Hard));
            Assert.Less(Airtime.Seconds(Airtime.Landing.Hard, true), Airtime.Seconds(Airtime.Landing.Hard, false), "walking away gets up sooner");
            Assert.AreEqual(0f, Airtime.Envelope(0f)); Assert.AreEqual(0f, Airtime.Envelope(1f)); Assert.AreEqual(1f, Airtime.Envelope(.22f), 1e-3f);
            var before = 0f; for (var t = .01f; t <= .22f; t += .01f) { Assert.GreaterOrEqual(Airtime.Envelope(t), before); before = Airtime.Envelope(t); }
        }

        [Test]
        public void InTheAirThePoseFollowsTheSpeedAndTheGround()
        {
            var push = Airtime.InAir(AuthoritativeMovement.JumpVelocity, true, .05f);
            Assert.AreEqual(Airtime.PushAt, push.Start, 1e-4f); Assert.AreEqual(0f, push.Float); Assert.AreEqual(0f, push.Reach, "going up, the legs do not reach for the ground");
            var rising = Airtime.InAir(2f, true, 1f); Assert.Greater(rising.Start, push.Start, "tucking");
            var top = Airtime.InAir(0f, true, 1.3f); Assert.That(top.Float, Is.InRange(.3f, .9f)); Assert.AreEqual(0f, top.Dive);
            var near = Airtime.InAir(-5f, true, .15f); Assert.Greater(near.Reach, .9f, "about to touch");
            Assert.Less(Airtime.InAir(-5f, true, 4f).Reach, .01f);
            var ledge = Airtime.InAir(-.5f, false, 3f); Assert.AreEqual(1f, ledge.Float, "walking off a ledge there is no push");
            Assert.AreEqual(1f, Airtime.InAir(-14f, false, 30f).Dive, 1e-4f, "free fall"); Assert.AreEqual(0f, Airtime.InAir(-6f, false, 30f).Dive);
        }

        /// <summary>Runs the island's physics and tells a view what happens, as the game does for one's own body.</summary>
        private static Airtime.Landing Live(AvatarView view, AuthoritativePlayerState state, float seconds, bool jump)
        {
            var landed = Airtime.Landing.None; var landings = view.Landings;
            for (var step = 0; step < Mathf.RoundToInt(seconds / Dt); step++)
            {
                var motion = AuthoritativeMovement.Step(state, new MovementInput(0, 0f, 0f, jump && step == 5 ? InputFlags.Jump : InputFlags.None), Dt);
                view.SetPose(new Vector3(state.X, state.Y, state.Z), 0f, new Vector3(state.VelocityX, state.VelocityY, state.VelocityZ), motion); view.Tick(Dt);
                if (view.Landings != landings) { landings = view.Landings; landed = view.Landing; }
            }
            return landed;
        }

        [Test]
        public void AJumpLandsSoftlyOnceAndAHighFallLandsHard()
        {
            var view = AvatarView.Create(3, "Eu", Color.cyan);
            try
            {
                view.External = true; var state = new AuthoritativePlayerState(); view.PlaceAt(Vector3.zero);
                Assert.AreEqual(Airtime.Landing.Soft, Live(view, state, 2f, true)); Assert.AreEqual(1, view.Landings); Assert.That(view.LandingSpeed, Is.InRange(4.6f, 5.8f));
                Assert.AreEqual(Airtime.Landing.None, view.Landing, "over by now"); Assert.AreEqual(0f, view.LandingWeight);
                state = new AuthoritativePlayerState { Y = 2.5f }; view.PlaceAt(new Vector3(0f, 2.5f, 0f)); Assert.AreEqual(Airtime.Landing.Medium, Live(view, state, 2f, false));
                state = new AuthoritativePlayerState { Y = 12f }; view.PlaceAt(new Vector3(0f, 12f, 0f)); Assert.AreEqual(Airtime.Landing.Hard, Live(view, state, 3f, false)); Assert.Greater(view.LandingSpeed, 13f);
                Assert.AreEqual(0f, state.Y, 1e-4f, "the physics put the person on the ground and nothing else moved them");
                Assert.AreEqual(LandingDust.CountFor(Airtime.Landing.Hard, 1f), view.GetComponent<LandingDust>().LastCount); Assert.AreEqual(2, view.GetComponent<LandingDust>().Puffs, "no dust for a small jump");
                // being put somewhere lower is not a fall
                var count = view.Landings; view.SetPose(new Vector3(0f, 40f, 0f), 0f, Vector3.zero, NetworkMotionState.Fall); view.Tick(Dt);
                view.SetPose(new Vector3(0f, 0f, 0f), 0f, Vector3.zero, NetworkMotionState.Idle); view.Tick(Dt); Assert.AreEqual(count, view.Landings);
            }
            finally { Object.DestroyImmediate(view.gameObject); }
        }

        [Test]
        public void TheCameraDipsOnHardLandingsOnlyAndOnlyWhenWanted()
        {
            var host = new GameObject("dip");
            try
            {
                var follow = host.AddComponent<FollowCamera>(); follow.Camera = host.AddComponent<Camera>(); follow.Interactive = false;
                follow.Land(Airtime.Landing.Soft); Assert.AreEqual(0f, follow.Dip);
                follow.Land(Airtime.Landing.Hard); Assert.AreEqual(0f, follow.Dip, "starts from nothing");
                follow.LandingMotion = false; Assert.AreEqual(0f, follow.Dip);
            }
            finally { Object.DestroyImmediate(host); }
        }

        private static IEnumerator Done(Task task)
        {
            var until = System.DateTime.UtcNow.AddSeconds(60); while (!task.IsCompleted) { Assert.Less(System.DateTime.UtcNow, until, "it did not load in time"); yield return null; }
            if (task.IsFaulted) throw task.Exception.GetBaseException();
        }

        [UnityTest]
        public IEnumerator TheGameBodyTucksInTheAirAndBendsItsKneesWhereItLandsWithTheFeetOnTheGround()
        {
            var view = AvatarView.Create(4, "Eu", Color.cyan);
            try
            {
                var clips = DefaultClips.Preload(); yield return Done(clips);
                var file = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "..", "..", "assets", "avatars", "lifeverse_man.bin"));
                var import = new GLTFast.GltfImport(deferAgent: new GLTFast.UninterruptedDeferAgent()); var load = import.LoadGltfBinary(System.IO.File.ReadAllBytes(file), new System.Uri("file:///lifeverse_man.glb")); yield return Done(load);
                var creating = SkeletalBody.CreateAsync(view.transform, import); yield return Done(creating); var body = creating.Result; view.UseSkeleton(body); view.External = true; view.Ground = point => 0f;
                float Hips() => body.BoneOf("hips").position.y - view.transform.position.y;
                float Foot() => Mathf.Min(body.BoneOf("foot_l").position.y, body.BoneOf("foot_r").position.y) - view.transform.position.y;
                var state = new AuthoritativePlayerState(); view.PlaceAt(Vector3.zero); Live(view, state, 1f, false); var standing = Hips(); var ankle = Foot();
                // a jump, watched step by step
                var highestFoot = 0f; var lowest = standing; var lowestFoot = 10f; var inAir = false;
                for (var step = 0; step < 150; step++)
                {
                    var motion = AuthoritativeMovement.Step(state, new MovementInput(0, 0f, 0f, step == 2 ? InputFlags.Jump : InputFlags.None), Dt);
                    view.SetPose(new Vector3(state.X, state.Y, state.Z), 0f, new Vector3(state.VelocityX, state.VelocityY, state.VelocityZ), motion); view.Tick(Dt);
                    if (body.InAir) { inAir = true; highestFoot = Mathf.Max(highestFoot, Foot()); Assert.IsTrue(body.UsingClip); }
                    else if (view.Landing != Airtime.Landing.None) { lowest = Mathf.Min(lowest, Hips()); if (view.LandingWeight > .8f) lowestFoot = Mathf.Min(lowestFoot, Foot()); }
                }
                Assert.IsTrue(inAir, "drawn in the air"); Assert.Greater(highestFoot, ankle + .12f, "the legs tuck");
                Assert.Less(lowest, standing - Airtime.Depth(Airtime.Landing.Soft) * .6f, "the knees give");
                Assert.That(lowestFoot - ankle, Is.InRange(-.06f, .09f), "the feet stay on the ground");
                Assert.AreEqual(standing, Hips(), .05f, "up again");
                // from high: deeper
                state = new AuthoritativePlayerState { Y = 10f }; view.PlaceAt(new Vector3(0f, 10f, 0f)); var deepest = standing; var dived = 0f;
                for (var step = 0; step < 200; step++)
                {
                    var motion = AuthoritativeMovement.Step(state, new MovementInput(0, 0f, 0f, InputFlags.None), Dt);
                    view.SetPose(new Vector3(state.X, state.Y, state.Z), 0f, new Vector3(state.VelocityX, state.VelocityY, state.VelocityZ), motion); view.Tick(Dt);
                    if (body.InAir) dived = Mathf.Max(dived, body.AirPose.Dive); else deepest = Mathf.Min(deepest, Hips());
                }
                Assert.Greater(dived, .8f, "a long fall spreads the body"); Assert.Less(deepest, standing - .3f, "a hard landing goes deep");
                Debug.Log($"[LifeVerse] quadril no pouso do teste: em pé {standing:0.000}, pulo {lowest:0.000}, queda alta {deepest:0.000} m");
                // one's own animation for jumping plays as recorded
                var bytes = Resources.Load<TextAsset>("Animations/default_avatar_animations").bytes; body.Overrides["Jump"] = LifeVerse.Shared.Avatar.SkeletonClip.Read(bytes, "Jump");
                view.SetPose(new Vector3(0f, 1f, 0f), 0f, new Vector3(0f, 3f, 0f), NetworkMotionState.Jump); view.Tick(Dt); Assert.IsFalse(body.InAir); Assert.AreEqual("Jump", body.OwnState);
            }
            finally { Object.DestroyImmediate(view.gameObject); }
        }
    }
}
