using System;
using System.Collections;
using System.Linq;
using System.Threading.Tasks;
using LifeVerse.Shared.Avatar;
using LifeVerse.Shared.Networking;
using LifeVerse.Unity.Avatar;
using LifeVerse.Unity.UI;
using LifeVerse.Unity.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>Phase 2 of the edit mode: whoever edits raises the right arm at the object, a stream of dots goes from the hand to it, and both go away when the editing ends.</summary>
    public sealed class EditPointingTests
    {
        private GameObject _root;
        [TearDown] public void Clean() { if (_root != null) Object.DestroyImmediate(_root); LandingDust.Quality = 1f; }

        private AvatarView Make() { var view = AvatarView.Create(1, "teste", Color.red); _root = view.gameObject; return view; }

        [Test]
        public void TheArmComesUpToTheObjectWithTheStreamAndGoesBackDown()
        {
            var view = Make(); view.ApplySnapshot(new PlayerSnapshot(1, 0, 0, 0, 0, 0, 0, 0f, NetworkMotionState.Idle, 0)); for (var i = 0; i < 20; i++) view.Tick(.05f);
            var rest = view.RightArm.rotation; var target = view.transform.position + new Vector3(1.5f, 1.6f, 2f);
            view.EditTarget = target; view.Tick(AvatarView.AimSeconds / 2f);
            Assert.Greater(view.AimWeight, 0f); Assert.Less(view.AimWeight, 1f, "it comes up over a moment, not at once");
            Assert.IsTrue(view.Beam == null || !view.Beam.Showing, "the dots wait for the arm to be up");
            for (var i = 0; i < 10; i++) view.Tick(.05f);
            Assert.AreEqual(1f, view.AimWeight);
            var along = view.RightArm.rotation * Vector3.down; Assert.Less(Vector3.Angle(along, target - view.RightArm.position), 2f, "the arm points at the object");
            Assert.IsNotNull(view.Beam); Assert.IsTrue(view.Beam.Showing, "the stream runs once the arm is up");
            Assert.AreEqual(Vector3.Distance(view.HandTip, target), view.Beam.Length, .01f, "from the hand to the object");
            Assert.Less(Vector3.Distance(view.Beam.transform.position, view.HandTip), .001f, "it starts at the hand");
            Assert.Less(Vector3.Angle(view.Beam.transform.forward, target - view.HandTip), .5f, "and goes straight at the object");
            // the object moves: the stream follows it in the same frame
            var moved = target + new Vector3(-2f, 0f, 1f); view.EditTarget = moved; view.Tick(.02f);
            Assert.Less(Vector3.Angle(view.Beam.transform.forward, moved - view.HandTip), .5f, "the stream bends to where the object went");
            // editing ends
            view.EditTarget = null; view.Tick(.02f); Assert.IsFalse(view.Beam.Showing, "the stream stops at once"); Assert.IsFalse(view.Beam.Particles.isEmitting);
            for (var i = 0; i < 10; i++) view.Tick(.05f);
            Assert.AreEqual(0f, view.AimWeight); Assert.Less(Quaternion.Angle(rest, view.RightArm.rotation), 5f,"the arm is back where the animation puts it");
        }

        [Test]
        public void PointingLeavesTheLegsToTheirWalk()
        {
            var view = Make(); view.ApplySnapshot(new PlayerSnapshot(1, 0, 0, 0, 0, 0, -3.2f, 0f, NetworkMotionState.Walk, 0)); view.EditTarget = view.transform.position + new Vector3(0f, 1.5f, 3f);
            var best = 0f; for (var i = 0; i < 60; i++) { view.Tick(.03f); best = Mathf.Max(best, Mathf.Abs(Mathf.DeltaAngle(0f, view.LeftLeg.localEulerAngles.x))); }
            Assert.Greater(best, 10f, "the legs still swing"); Assert.AreEqual(1f, view.AimWeight);
        }

        [Test]
        public void TheParticlesSettingThinsOrTurnsOffTheStream()
        {
            Assert.AreEqual(EditBeam.Speed / EditBeam.Spacing, EditBeam.RateFor(1f), 1e-4f, "one dot every few centimetres at full");
            Assert.AreEqual(EditBeam.RateFor(1f) / 2f, EditBeam.RateFor(.5f), 1e-4f); Assert.AreEqual(0f, EditBeam.RateFor(0f));
            var view = Make(); view.EditTarget = view.transform.position + new Vector3(0f, 1.5f, 3f); for (var i = 0; i < 10; i++) view.Tick(.05f);
            Assert.IsTrue(view.Beam.Showing); var main = view.Beam.Particles.main;
            Assert.AreEqual(view.Beam.Length / EditBeam.Speed, main.startLifetime.constant, 1e-3f, "a dot lives just long enough to reach the object");
            Assert.LessOrEqual(main.maxParticles, EditBeam.MaxDots);
            LandingDust.Quality = 0f; view.Tick(.05f); Assert.IsFalse(view.Beam.Showing, "particles off: no stream");
        }

        [Test]
        public void AHiddenBodyShowsNoStream()
        {
            var view = Make(); view.EditTarget = view.transform.position + new Vector3(0f, 1.5f, 3f); for (var i = 0; i < 10; i++) view.Tick(.05f); Assert.IsTrue(view.Beam.Showing);
            view.SetDetail(AvatarDetail.Hidden); view.Tick(.05f); Assert.IsFalse(view.Beam.Showing);
        }

        [Test]
        public void TheIslandsLeaseSaysWhichBodyPointsAndAtWhat()
        {
            var host = new GameObject("edit test"); _root = host;
            var objects = host.AddComponent<WorldObjects>(); var client = host.AddComponent<WorldClient>(); client.Objects = objects;
            using var api = new IslandEntryClient("http://127.0.0.1:9");
            var editor = new BuildEditor(new ApiContext { Api = api }, () => client, () => null, () => Vector3.zero, () => null);
            var id = Guid.NewGuid(); var other = Guid.NewGuid();
            objects.ApplyOperation("{\"operation\":\"create\",\"objectState\":{\"id\":\"" + id + "\",\"primitiveType\":\"cube\",\"positionX\":4,\"positionY\":1,\"positionZ\":2,\"scaleX\":1,\"scaleY\":1,\"scaleZ\":1,\"revision\":1}}");
            Assert.IsEmpty(editor.EditorsPointing(5), "nobody edits yet, and I am not in the tool");
            editor.OnOperation("{\"operation\":\"lock\",\"objectIds\":[\"" + id + "\"],\"userId\":\"" + other + "\",\"userName\":\"Ana\",\"peerId\":7,\"expiresAtMs\":0}");
            var pointing = editor.EditorsPointing(5); Assert.AreEqual(1, pointing.Count); Assert.AreEqual(7, pointing[0].Key, "Ana's body");
            Assert.Less(Vector3.Distance(objects.ViewOf(id).transform.position, pointing[0].Value), .01f, "at the middle of what she holds");
            editor.OnOperation("{\"operation\":\"unlock\",\"objectIds\":[\"" + id + "\"],\"userId\":\"" + other + "\"}");
            Assert.IsEmpty(editor.EditorsPointing(5), "the lease ends (even without the connection named): her arm comes down");
            // an older island that does not name the connection: nobody is pointed at by mistake
            editor.OnOperation("{\"operation\":\"lock\",\"objectIds\":[\"" + id + "\"],\"userId\":\"" + other + "\",\"userName\":\"Ana\"}");
            Assert.IsEmpty(editor.EditorsPointing(5)); Assert.IsTrue(editor.HeldByOther(id, out var who) && who == "Ana", "the lease itself still holds");
        }

        private static IEnumerator Done(Task task)
        {
            var until = DateTime.UtcNow.AddSeconds(60); while (!task.IsCompleted) { Assert.Less(DateTime.UtcNow, until, "it did not load in time"); yield return null; }
            if (task.IsFaulted) throw task.Exception.GetBaseException();
        }

        [UnityTest]
        public IEnumerator TheGameBodyPointsWithTheRightArmAndIndexFingerOnly()
        {
            var person = new GameObject("pointer"); _root = person;
            var clips = DefaultClips.Preload(); yield return Done(clips);
            var file = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "..", "..", "assets", "avatars", "lifeverse_man.bin"));
            var import = new GLTFast.GltfImport(deferAgent: new GLTFast.UninterruptedDeferAgent()); var load = import.LoadGltfBinary(System.IO.File.ReadAllBytes(file), new Uri("file:///lifeverse_man.glb")); yield return Done(load); Assert.IsTrue(load.Result);
            var creating = SkeletalBody.CreateAsync(person.transform, import); yield return Done(creating); var body = creating.Result; Assert.IsNotNull(body);
            const float dt = 1f / 30f; for (var step = 0; step < 30; step++) body.Tick(dt, NetworkMotionState.Idle, AvatarView.Gesture.None, 0f, 0f, new PoseValues(), 0f, true);
            string[] others = { "foot_l", "foot_r", "hand_l", "head", "lower_arm_l" }; var before = others.Select(n => body.BoneOf(n).position).ToArray();
            var shoulder = body.BoneOf("upper_arm_r").position; var target = shoulder + new Vector3(.8f, .4f, 2.5f);
            Assert.IsTrue(body.AimRightArm(target, 1f)); Assert.IsTrue(body.Pointing);
            var hand = body.BoneOf("hand_r").position; Assert.Less(Vector3.Angle(hand - shoulder, target - shoulder), 3f, "the hand is on the line from the shoulder to the object");
            Assert.Less(Vector3.Angle(body.HandTip.Value - hand, target - hand), 25f, "and the hand looks at it");
            for (var i = 0; i < others.Length; i++) Assert.Less(Vector3.Distance(before[i], body.BoneOf(others[i]).position), 1e-4f, others[i] + " keeps its animation");
            for (var step = 0; step < 40; step++) { body.Tick(dt, NetworkMotionState.Idle, AvatarView.Gesture.None, 0f, 0f, new PoseValues(), 0f, true); body.AimRightArm(target, 1f); }
            Assert.IsTrue(body.Fingers != null && body.Fingers.HasFingers, "the game body has fingers");
            Assert.Less(body.Fingers.CurlOf('r', Finger.Index), .15f, "the index finger points"); Assert.Greater(body.Fingers.CurlOf('r', Finger.Middle), .7f, "the others close");
            Assert.Greater(body.Fingers.CurlOf('l', Finger.Middle), body.Fingers.CurlOf('r', Finger.Index) + .1f, "the left hand is not pointing");
            body.AimRightArm(target, 0f); Assert.IsFalse(body.Pointing);
        }
    }
}
