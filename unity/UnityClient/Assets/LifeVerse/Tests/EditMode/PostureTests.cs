using System.Collections;
using System.Threading.Tasks;
using LifeVerse.Shared.Networking;
using LifeVerse.Unity.Avatar;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>Crouching, sitting on a chair and getting up, as everybody sees them from what the island says.</summary>
    public sealed class PostureTests
    {
        private const float Dt = 1f / 30f;

        [Test]
        public void TheSimpleBodyCrouchesAndTheNameComesDownWithIt()
        {
            var view = AvatarView.Create(5, "Eu", Color.cyan);
            try
            {
                view.External = true; for (var i = 0; i < 30; i++) view.Tick(Dt); var standing = view.Torso.localPosition.y;
                view.SetPose(Vector3.zero, 0f, Vector3.zero, NetworkMotionState.Idle, NetworkPosture.Crouching); for (var i = 0; i < 60; i++) view.Tick(Dt);
                Assert.Less(view.Torso.localPosition.y, standing - .25f); Assert.Less(view.NameTag.transform.localPosition.y, 1.7f);
                view.SetPose(Vector3.zero, 0f, Vector3.zero, NetworkMotionState.Sit, NetworkPosture.Driving); for (var i = 0; i < 60; i++) view.Tick(Dt);
                Assert.AreEqual(standing - AvatarView.DrivingDrop, view.Torso.localPosition.y, .02f, "at the wheel the car's seat is as it was");
            }
            finally { Object.DestroyImmediate(view.gameObject); }
        }

        [Test]
        public void OthersAreDrawnFacingWhereTheIslandSaysEvenStandingStill()
        {
            var view = AvatarView.Create(6, "Outro", Color.cyan);
            try
            {
                view.ApplySnapshot(new PlayerSnapshot(6, 0, 0, 0, 0, 0, 0, Mathf.PI / 2f, NetworkMotionState.Idle, 0, NetworkPosture.Standing)); for (var i = 0; i < 90; i++) view.Tick(Dt);
                Assert.AreEqual(90f, view.transform.eulerAngles.y, 1f); Assert.AreEqual(NetworkPosture.Standing, view.Posture);
            }
            finally { Object.DestroyImmediate(view.gameObject); }
        }

        private static IEnumerator Done(Task task)
        {
            var until = System.DateTime.UtcNow.AddSeconds(60); while (!task.IsCompleted) { Assert.Less(System.DateTime.UtcNow, until, "it did not load in time"); yield return null; }
            if (task.IsFaulted) throw task.Exception.GetBaseException();
        }

        [UnityTest]
        public IEnumerator TheGameBodyCrouchesWalksCrouchedSitsOnAChairAndGetsUp()
        {
            var view = AvatarView.Create(8, "Eu", Color.cyan);
            try
            {
                var clips = DefaultClips.Preload(); yield return Done(clips);
                var file = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "..", "..", "assets", "avatars", "lifeverse_man.bin"));
                var import = new GLTFast.GltfImport(deferAgent: new GLTFast.UninterruptedDeferAgent()); var load = import.LoadGltfBinary(System.IO.File.ReadAllBytes(file), new System.Uri("file:///lifeverse_man.glb")); yield return Done(load);
                var creating = SkeletalBody.CreateAsync(view.transform, import); yield return Done(creating); var body = creating.Result; view.UseSkeleton(body); view.External = true; view.Ground = point => 0f;
                var at = Vector3.zero;
                void Live(float seconds, NetworkMotionState motion, NetworkPosture posture, Vector3 velocity)
                {
                    for (var step = 0; step < Mathf.RoundToInt(seconds / Dt); step++) { at += velocity * Dt; view.SetPose(at, 0f, velocity, motion, posture); view.Tick(Dt); }
                }
                float Height(string bone) => body.BoneOf(bone).position.y;
                Live(1f, NetworkMotionState.Idle, NetworkPosture.Standing, Vector3.zero);
                var hips = Height("hips"); var head = Height("head"); var ankle = Mathf.Min(Height("foot_l"), Height("foot_r"));

                Live(1f, NetworkMotionState.Idle, NetworkPosture.Crouching, Vector3.zero);
                Assert.IsTrue(body.Crouched); Assert.AreEqual("Crouch_Idle_Loop", body.ClipName);
                Assert.Less(Height("hips"), hips - .3f, "down on the haunches"); Assert.Less(Height("head"), head - .35f); Assert.Less(Height("head"), 1.35f, "under things lower than standing height");
                Assert.That(Mathf.Min(Height("foot_l"), Height("foot_r")), Is.InRange(ankle - .08f, ankle + .08f), "the feet on the ground");

                // crouched walking, measured: the foot on the ground stays put
                var slid = 0f; var grounded = 0f; var before = new Vector3[2];
                for (var step = 0; step < 120; step++)
                {
                    Live(Dt, NetworkMotionState.Walk, NetworkPosture.Crouching, new Vector3(0f, 0f, -AuthoritativeMovement.CrouchSpeed));   // toward -z of the game is ahead for a heading of 0
                    for (var side = 0; side < 2; side++)
                    {
                        var foot = body.BoneOf(side == 0 ? "foot_l" : "foot_r").position;
                        if (step > 30 && foot.y < ankle + SkeletalBody.ContactHeight && before[side].y < ankle + SkeletalBody.ContactHeight) { slid += new Vector2(foot.x - before[side].x, foot.z - before[side].z).magnitude; grounded += Dt; }
                        before[side] = foot;
                    }
                }
                Assert.AreEqual("Crouch_Fwd_Loop", body.ClipName); Assert.Greater(grounded, .3f);
                var skate = slid / grounded; Debug.Log($"[LifeVerse] agachado andando: deslizamento {skate:0.000} m/s, gravado {body.WalkNatural:0.000} m/s, ritmo {body.Pace.Rate:0.00}, passada {body.Pace.Stride:0.00}, no chão {grounded:0.00} s"); Assert.Less(skate, .35f);
                Assert.Less(Height("hips"), hips - .2f);

                Live(1f, NetworkMotionState.Idle, NetworkPosture.Standing, Vector3.zero);
                Assert.IsFalse(body.Crouched); Assert.AreEqual(hips, Height("hips"), .05f, "up again");

                // a chair 0.45 m high
                at = new Vector3(0f, .45f, 0f);
                Live(2f, NetworkMotionState.Sit, NetworkPosture.SeatedObject, Vector3.zero);
                Assert.IsTrue(body.OnChair); Assert.AreEqual(.45f + SkeletalBody.SeatedHipsHeight, Height("hips"), .04f, "the hips rest on the seat");
                foreach (var foot in new[] { "foot_l", "foot_r" }) Assert.AreEqual(ankle, Height(foot), .05f, "the feet on the floor");
                Assert.Greater(body.BoneOf("foot_l").position.z, body.BoneOf("hips").position.z + .2f, "the legs go forward and down");
                Debug.Log($"[LifeVerse] sentado na cadeira: quadril {Height("hips"):0.000}, pé {Height("foot_l"):0.000} (em pé {hips:0.000}/{ankle:0.000})");

                at = Vector3.zero;
                Live(Dt * 4f, NetworkMotionState.Idle, NetworkPosture.Standing, Vector3.zero); Assert.IsTrue(body.GettingUp); Assert.Less(Height("hips"), hips - .15f, "starts from the seat");
                Live(1.5f, NetworkMotionState.Idle, NetworkPosture.Standing, Vector3.zero); Assert.IsFalse(body.GettingUp); Assert.IsFalse(body.OnChair); Assert.AreEqual(hips, Height("hips"), .05f);

                // on a wide thing with no floor below the legs: they lie ahead on it
                view.Ground = point => .45f; at = new Vector3(0f, .45f, 0f);
                Live(1.5f, NetworkMotionState.Sit, NetworkPosture.SeatedObject, Vector3.zero);
                Assert.IsFalse(body.OnChair); Assert.AreEqual(.45f + SkeletalBody.SeatedHipsHeight, Height("hips"), .04f);
                Assert.That(Height("foot_l"), Is.InRange(.38f, .7f), "the legs on the surface");
            }
            finally { Object.DestroyImmediate(view.gameObject); }
        }
    }
}
