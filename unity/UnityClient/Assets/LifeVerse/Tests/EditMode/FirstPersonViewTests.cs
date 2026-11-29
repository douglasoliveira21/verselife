using System.Collections;
using System.Threading.Tasks;
using LifeVerse.Shared.Avatar;
using LifeVerse.Shared.Camera;
using LifeVerse.Shared.Networking;
using LifeVerse.Unity.Avatar;
using LifeVerse.Unity.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>The first person looks from where the animated head is, in every movement, over a body drawn without its head.</summary>
    public sealed class FirstPersonViewTests
    {
        [Test]
        public void TheEyesGoWithTheHeadAndNeverFallBehindAPersonOnTheMove()
        {
            var host = new GameObject("eyes");
            try
            {
                var camera = host.AddComponent<Camera>(); var follow = host.AddComponent<FollowCamera>(); follow.Camera = camera; follow.Interactive = false;
                follow.Options = new FirstPersonOptions { HeadBob = false, Sway = false, Collision = false };
                follow.SetFirstPerson(true); follow.Yaw = 90f; follow.Pitch = 0f;
                // flying: the head is low and well ahead of the feet (the body lies flat), not 1.62 m above them
                var offset = Quaternion.Euler(0f, 90f, 0f) * new Vector3(0f, 1.13f, .59f);
                var feet = new Vector3(0f, 10f, 0f);
                for (var step = 0; step < 20; step++) { feet.x += .5f; follow.Follow(feet, 7.5f, false, 0f, offset); }
                var expected = GameSpace.ToUnity(feet) + offset + Quaternion.Euler(0f, 90f, 0f) * Vector3.forward * FollowCamera.EyesForward;
                Assert.Less(Vector3.Distance(expected, camera.transform.position), .01f, "moving fast, the eyes are still at the head: " + camera.transform.position);
                // looking down, they come farther forward (the head bends), so the chest is not in the way of the legs. A view just opened looks where the mouse points at once; one already open catches up
                // over some frames, which here would depend on how long the editor's last frame took
                follow.SetFirstPerson(false); follow.SetFirstPerson(true); follow.Pitch = 80f; follow.Follow(feet, 0f, false, 0f, offset);
                var ahead = camera.transform.position.x - (GameSpace.ToUnity(feet) + offset).x;
                Assert.AreEqual(FollowCamera.EyesForward + FollowCamera.LookDownReach * Mathf.Sin(80f * Mathf.Deg2Rad), ahead, .01f);
                // without a body to follow, standing height
                follow.Pitch = 0f; follow.Snap(feet); Assert.AreEqual(feet.y + FollowCamera.EyeHeight, camera.transform.position.y, .01f);
            }
            finally { Object.DestroyImmediate(host); }
        }

        [Test]
        public void SwimmingAtTheSurfaceTheEyesStayOverTheWavesAndDivingTheyGoUnder()
        {
            const float sea = -.8f; var atSurface = new Vector3(0f, sea - AuthoritativeMovement.SwimFloatDepth, 0f); var low = new Vector3(0f, sea - .4f, 0f);
            Assert.AreEqual(sea + .3f + FollowCamera.SwimEyeAboveWater, FollowCamera.KeepEyesAboveWater(low, atSurface, sea, sea - 5f, .3f).y, 1e-4f, "on top of the wave");
            Assert.AreEqual(low.y, FollowCamera.KeepEyesAboveWater(low, atSurface + Vector3.down * 1.5f, sea, sea - 5f, .3f).y, "diving");
            Assert.AreEqual(low.y, FollowCamera.KeepEyesAboveWater(low, atSurface, sea, sea - .5f, .3f).y, "wading in the shallows");
            var high = new Vector3(0f, sea + 3f, 0f); Assert.AreEqual(high, FollowCamera.KeepEyesAboveWater(high, atSurface, sea, sea - 5f), "never pulled down");
        }

        [Test]
        public void TheSimpleBodySaysWhereItsEyesAreAndLiesHigherInTheWater()
        {
            var view = AvatarView.Create(7, "Eu", Color.cyan);
            try
            {
                view.External = true;
                Assert.AreEqual(1.67f + AvatarView.EyesAboveHead, view.EyeOffset().Value.y, .02f);
                view.SetPose(Vector3.zero, 0f, new Vector3(0f, 0f, 3f), NetworkMotionState.Swim);
                for (var step = 0; step < 120; step++) view.Tick(1f / 30f);
                var eyes = view.EyeOffset().Value;
                Assert.Greater(eyes.y, AuthoritativeMovement.SwimFloatDepth, "the head is out of the water, which is this far above the feet");
                Assert.Greater(eyes.z, .8f, "lying flat, the head is ahead of the feet");
            }
            finally { Object.DestroyImmediate(view.gameObject); }
        }

        private static IEnumerator Done(Task task)
        {
            var until = System.DateTime.UtcNow.AddSeconds(30); while (!task.IsCompleted) { Assert.Less(System.DateTime.UtcNow, until, "the model did not load in time"); yield return null; }
            if (task.IsFaulted) throw task.Exception.GetBaseException();
        }

        [UnityTest]
        public IEnumerator FromInsideOnlyTheHeadOfACustomBodyGoesAndTheNeckKeepsItsShape()
        {
            var parent = new GameObject("first-person-body");
            try
            {
                var import = new GLTFast.GltfImport(deferAgent: new GLTFast.UninterruptedDeferAgent()); var load = import.LoadGltfBinary(HumanoidTemplate.Build()); yield return Done(load);
                var creating = SkeletalBody.CreateAsync(parent.transform, import); yield return Done(creating); var body = creating.Result; Assert.IsNotNull(body);
                var neck = body.BoneOf("neck"); var neckWas = neck != null ? neck.localScale : Vector3.one;
                body.HideHead(true); Assert.Less(body.HeadSize, .01f); Assert.Less(body.BoneOf("head").localScale.x, .01f);
                if (neck != null) Assert.AreEqual(neckWas, neck.localScale);
                body.HideHead(false); Assert.AreEqual(1f, body.HeadSize, 1e-4f);
            }
            finally { Object.DestroyImmediate(parent); }
        }
    }
}
