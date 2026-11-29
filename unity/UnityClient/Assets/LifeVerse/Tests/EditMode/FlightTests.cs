using System.Collections;
using System.Threading.Tasks;
using LifeVerse.Shared.Networking;
using LifeVerse.Unity.Avatar;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>The body in flight follows how the island moves it, and the island alone moves it.</summary>
    public sealed class FlightTests
    {
        private const float Dt = 1f / 60f;

        [Test]
        public void HoveringIsUprightGoingForwardLiesAlongTheWayAndBackingLeansBack()
        {
            var hover = Flight.Of(0f, 0f, 0f, 0f, 0f, 10f);
            Assert.AreEqual(0f, hover.Prone); Assert.AreEqual(0f, hover.Pitch, 1e-4f); Assert.AreEqual(0f, hover.Roll, 1e-4f);
            var ahead = Flight.Of(AuthoritativeMovement.FlySpeed, 0f, 0f, 0f, 0f, 10f);
            Assert.AreEqual(1f, ahead.Prone, 1e-3f); Assert.AreEqual(0f, ahead.ArmsAhead, "not fast yet");
            var fast = Flight.Of(AuthoritativeMovement.FlyFastSpeed, 0f, 0f, 0f, 0f, 10f); Assert.AreEqual(1f, fast.ArmsAhead, 1e-3f);
            Assert.Less(Flight.Of(7f, 0f, 7f, 0f, 0f, 10f).Pitch, -20f, "climbing along the way: head up");
            Assert.Greater(Flight.Of(7f, 0f, -7f, 0f, 0f, 30f).Pitch, 20f, "sinking along the way: head down");
            var back = Flight.Of(-7.5f, 0f, 0f, 0f, 0f, 10f); Assert.AreEqual(0f, back.Prone); Assert.Less(back.Pitch, -15f);
        }

        [Test]
        public void ItLeansIntoTurnsAndSidewaysFlaresToBrakeAndPutsTheLegsDownNearTheGround()
        {
            Assert.Greater(Flight.Of(10f, 0f, 0f, 0f, 60f, 10f).Roll, 10f, "a turn to the right rolls right"); Assert.Less(Flight.Of(10f, 0f, 0f, 0f, -60f, 10f).Roll, -10f);
            Assert.LessOrEqual(Mathf.Abs(Flight.Of(14f, 7.5f, 0f, 0f, 400f, 10f).Roll), Flight.MaxBank + Flight.MaxSideLean);
            Assert.Greater(Flight.Of(0f, 7.5f, 0f, 0f, 0f, 10f).Roll, 15f); Assert.Less(Flight.Of(0f, -7.5f, 0f, 0f, 0f, 10f).Roll, -15f);
            var braking = Flight.Of(9f, 0f, 0f, -40f, 0f, 10f); Assert.AreEqual(1f, braking.Brake, 1e-3f); Assert.Less(braking.Pitch, -20f); Assert.Less(braking.Prone, .4f);
            Assert.AreEqual(1f, Flight.Of(0f, 0f, 7.5f, 0f, 0f, 10f).ArmUp, 1e-3f, "climbing, an arm up"); Assert.AreEqual(1f, Flight.Of(0f, 0f, -7.5f, 0f, 0f, 40f).ArmsOut, 1e-3f);
            var landing = Flight.Of(0f, 0f, -7.5f, 0f, 0f, .4f); Assert.Greater(landing.Reach, .9f); Assert.Less(landing.ArmsOut, .1f);
            Assert.Less(Flight.Of(7.5f, 0f, 0f, 0f, 0f, .4f).Prone, .05f, "no room to lie flat over the ground");
        }

        [Test]
        public void TheRunKeyFliesFasterAndTheDrawingNeverMovesThePerson()
        {
            var state = new AuthoritativePlayerState { Y = 20f };
            AuthoritativeMovement.Step(state, new MovementInput(0, 0f, 0f, InputFlags.Fly), Dt);
            for (var i = 0; i < 60; i++) AuthoritativeMovement.Step(state, new MovementInput(0, 1f, 0f, InputFlags.None), Dt);
            Assert.AreEqual(AuthoritativeMovement.FlySpeed, state.VelocityX, .01f);
            for (var i = 0; i < 60; i++) AuthoritativeMovement.Step(state, new MovementInput(0, 1f, 0f, InputFlags.Run), Dt);
            Assert.AreEqual(AuthoritativeMovement.FlyFastSpeed, state.VelocityX, .01f);
        }

        private static IEnumerator Done(Task task)
        {
            var until = System.DateTime.UtcNow.AddSeconds(60); while (!task.IsCompleted) { Assert.Less(System.DateTime.UtcNow, until, "it did not load in time"); yield return null; }
            if (task.IsFaulted) throw task.Exception.GetBaseException();
        }

        [UnityTest]
        public IEnumerator TheGameBodyTakesOffHoversStretchesOutBanksFallsAndLandsGently()
        {
            var view = AvatarView.Create(9, "Eu", Color.cyan);
            try
            {
                var clips = DefaultClips.Preload(); yield return Done(clips);
                var file = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "..", "..", "assets", "avatars", "lifeverse_man.bin"));
                var import = new GLTFast.GltfImport(deferAgent: new GLTFast.UninterruptedDeferAgent()); var load = import.LoadGltfBinary(System.IO.File.ReadAllBytes(file), new System.Uri("file:///lifeverse_man.glb")); yield return Done(load);
                var creating = SkeletalBody.CreateAsync(view.transform, import); yield return Done(creating); var body = creating.Result; view.UseSkeleton(body); view.External = true; view.Ground = point => 0f;
                var state = new AuthoritativePlayerState(); view.PlaceAt(Vector3.zero); var heading = 0f; var motion = NetworkMotionState.Idle;
                void Fly(float seconds, float ahead, InputFlags keys, float turning = 0f, bool toggle = false)
                {
                    for (var step = 0; step < Mathf.RoundToInt(seconds / Dt); step++)
                    {
                        heading += turning * Dt; var h = heading * Mathf.Deg2Rad;
                        motion = AuthoritativeMovement.Step(state, new MovementInput(0, Mathf.Sin(h) * ahead, -Mathf.Cos(h) * ahead, keys | (toggle && step == 0 ? InputFlags.Fly : InputFlags.None)), Dt);
                        var where = new Vector3(state.X, state.Y, state.Z); view.SetPose(where, heading, new Vector3(state.VelocityX, state.VelocityY, state.VelocityZ), motion); view.Tick(Dt);
                        Assert.AreEqual(where, view.GamePosition, "the drawing does not move the person");
                    }
                }
                // how far from upright the trunk is, and how far it leans to the right of the way faced
                float Tilt() => Vector3.Angle(body.BoneOf("head").position - body.BoneOf("hips").position, Vector3.up);
                Fly(1f, 0f, InputFlags.None);
                Fly(1.2f, 0f, InputFlags.Jump, 0f, true); Assert.IsTrue(body.Soaring); Assert.AreEqual("FlyIdle", body.ClipName);
                Fly(1.5f, 0f, InputFlags.None); Assert.Less(Tilt(), 15f, "hovering upright"); Assert.Greater(state.Y, 4f);
                Fly(2f, 1f, InputFlags.Run); Assert.AreEqual("FlyMove", body.ClipName); Assert.Greater(Tilt(), 65f, "stretched along the way");
                var hand = body.BoneOf("hand_r").position; var head = body.BoneOf("head").position;
                Assert.Greater(Vector3.Dot(hand - head, view.transform.forward), .2f, "fast, the arms reach past the head");
                Fly(1.2f, 1f, InputFlags.Run, 70f); Assert.Greater(body.FlightPose.Roll, 12f, "banking into the turn");
                var up = body.BoneOf("upper_arm_r").position - body.BoneOf("upper_arm_l").position; Assert.Less(up.normalized.y, -.12f, "the right shoulder is lower");
                Fly(.25f, 0f, InputFlags.None); Assert.Greater(body.FlightPose.Brake, .3f, "flaring to stop");
                Fly(1.5f, 0f, InputFlags.None); Assert.Less(Tilt(), 20f);
                // letting go of the flight high up: a fall, drawn as one, and a landing by its speed
                var landings = view.Landings; Fly(.4f, 0f, InputFlags.None, 0f, true); Assert.IsTrue(body.InAir); Assert.IsFalse(body.Soaring);
                Fly(3f, 0f, InputFlags.None); Assert.AreEqual(landings + 1, view.Landings); Assert.Greater(view.LandingSpeed, 7f);
                // flying down to the ground: the legs reach and the landing is soft
                Fly(2f, 0f, InputFlags.None); Fly(1f, 0f, InputFlags.Jump, 0f, true); landings = view.Landings; var reached = 0f;
                for (var i = 0; i < 90 && motion != NetworkMotionState.Idle; i++) { Fly(Dt, 0f, InputFlags.Descend); if (body.Soaring) reached = Mathf.Max(reached, body.FlightPose.Reach); }
                Assert.Greater(reached, .5f, "the legs came down for the ground"); Assert.AreEqual(NetworkMotionState.Idle, motion); Assert.IsFalse(state.Flying);
                Assert.AreEqual(landings + 1, view.Landings); Assert.AreEqual(Airtime.Landing.Soft, view.Landing, "a flown landing is gentle however fast the descent");
            }
            finally { Object.DestroyImmediate(view.gameObject); }
        }
    }
}
