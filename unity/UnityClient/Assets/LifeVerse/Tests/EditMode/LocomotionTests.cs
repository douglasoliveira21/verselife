using System.Collections;
using System.Threading.Tasks;
using LifeVerse.Shared.Avatar;
using LifeVerse.Shared.Networking;
using LifeVerse.Unity.Avatar;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>Walking and running: the pace follows the speed, a leg reaches where it is told to, and a foot on the ground stays where it is.</summary>
    public sealed class LocomotionTests
    {
        private const float WalkNatural = 1.6f, RunNatural = 5.3f;

        [Test]
        public void AtTheWalkingSpeedOfTheGameThePersonWalksAndAtTheRunningSpeedRuns()
        {
            var walking = Gait.Forward(AuthoritativeMovement.WalkSpeed, WalkNatural, RunNatural, AuthoritativeMovement.WalkSpeed);
            Assert.AreEqual(0f, walking.Run, "walking is drawn as a walk"); Assert.AreEqual(1f, walking.Move);
            Assert.AreEqual(AuthoritativeMovement.WalkSpeed, Gait.Covered(walking, WalkNatural, RunNatural), AuthoritativeMovement.WalkSpeed * .05f, "the feet cover the speed");
            var running = Gait.Forward(AuthoritativeMovement.RunSpeed, WalkNatural, RunNatural, AuthoritativeMovement.WalkSpeed);
            Assert.AreEqual(1f, running.Run); Assert.AreEqual(AuthoritativeMovement.RunSpeed, Gait.Covered(running, WalkNatural, RunNatural), AuthoritativeMovement.RunSpeed * .05f);
            Assert.AreEqual(0f, Gait.Forward(0f, WalkNatural, RunNatural, AuthoritativeMovement.WalkSpeed).Move, "standing");
        }

        [Test]
        public void NoSpeedAsksForMoreThanTheStepsMayStretchAndTheRunComesInSmoothly()
        {
            var before = 0f;
            for (var speed = 0f; speed <= 9f; speed += .05f)
            {
                var plan = Gait.Forward(speed, WalkNatural, RunNatural, AuthoritativeMovement.WalkSpeed);
                Assert.That(plan.Rate, Is.InRange(Gait.MinRate, Mathf.Max(Gait.MaxRate, Gait.MaxWalkRate) + 1e-4f), "rate at " + speed);
                Assert.That(plan.Stride, Is.InRange(Gait.MinStride, Mathf.Max(Gait.MaxStride, Gait.MaxWalkStride) + 1e-4f), "stride at " + speed);
                Assert.GreaterOrEqual(plan.Run, before - 1e-5f); Assert.Less(plan.Run - before, .1f, "no jump into the run at " + speed); before = plan.Run;
                var back = Gait.Backward(speed, 1.2f); Assert.AreEqual(0f, back.Run);
                Assert.That(back.Rate, Is.InRange(Gait.MinRate, Gait.MaxBackRate + 1e-4f)); Assert.That(back.Stride, Is.InRange(Gait.MinStride, Gait.MaxBackStride + 1e-4f));
            }
        }

        [Test]
        public void ALegReachesItsTargetKeepingItsLengthsWithTheKneeForward()
        {
            var hip = new GameObject("hip"); var knee = new GameObject("knee"); var foot = new GameObject("foot");
            try
            {
                knee.transform.SetParent(hip.transform, false); foot.transform.SetParent(knee.transform, false);
                hip.transform.position = new Vector3(0f, 1f, 0f); knee.transform.position = new Vector3(0f, .5f, .02f); foot.transform.position = new Vector3(0f, .02f, 0f);
                var upper = Vector3.Distance(hip.transform.position, knee.transform.position); var lower = Vector3.Distance(knee.transform.position, foot.transform.position);
                var target = new Vector3(.1f, .25f, .3f);
                TwoBoneIk.Solve(hip.transform, knee.transform, foot.transform, target, Vector3.right);
                Assert.Less(Vector3.Distance(target, foot.transform.position), .002f, "the foot is on the target");
                Assert.AreEqual(upper, Vector3.Distance(hip.transform.position, knee.transform.position), 1e-4f); Assert.AreEqual(lower, Vector3.Distance(knee.transform.position, foot.transform.position), 1e-4f);
                Assert.Greater(knee.transform.position.z, Vector3.Lerp(hip.transform.position, target, upper / (upper + lower)).z, "the knee goes forward");
                // out of reach: the leg points at it, nearly straight
                var far = new Vector3(0f, -3f, 1f); TwoBoneIk.Solve(hip.transform, knee.transform, foot.transform, far, Vector3.right);
                Assert.Less(Vector3.Angle(foot.transform.position - hip.transform.position, far - hip.transform.position), 1f);
                Assert.AreEqual((upper + lower) * TwoBoneIk.Reach, Vector3.Distance(hip.transform.position, foot.transform.position), .01f);
            }
            finally { Object.DestroyImmediate(hip); }
        }

        private static IEnumerator Done(Task task)
        {
            var until = System.DateTime.UtcNow.AddSeconds(60); while (!task.IsCompleted) { Assert.Less(System.DateTime.UtcNow, until, "it did not load in time"); yield return null; }
            if (task.IsFaulted) throw task.Exception.GetBaseException();
        }

        /// <summary>Moves the person at this velocity (in their own frame: x right, z ahead) and says how fast a foot on the ground goes over it, once under way.</summary>
        private static float Slide(SkeletalBody body, Transform person, NetworkMotionState motion, Vector3 velocity, float seconds, float ankle)
        {
            const float dt = 1f / 30f; var slid = 0f; var grounded = 0f; var before = new Vector3[2];
            for (var step = 0; step < Mathf.RoundToInt(seconds / dt); step++)
            {
                person.position += person.rotation * velocity * dt;
                body.Tick(dt, motion, AvatarView.Gesture.None, velocity.magnitude, 0f, new PoseValues(), 0f, true);
                for (var side = 0; side < 2; side++)
                {
                    var foot = body.BoneOf(side == 0 ? "foot_l" : "foot_r").position;
                    if (step > 18 && foot.y < ankle + SkeletalBody.ContactHeight && before[side].y < ankle + SkeletalBody.ContactHeight) { slid += new Vector2(foot.x - before[side].x, foot.z - before[side].z).magnitude; grounded += dt; }
                    before[side] = foot;
                }
            }
            return grounded > 0f ? slid / grounded : 0f;
        }

        [UnityTest]
        public IEnumerator TheGameBodyStandsWalksRunsAndGoesBackwardWithoutSkating()
        {
            var person = new GameObject("walker");
            try
            {
                var clips = DefaultClips.Preload(); yield return Done(clips);
                // the man of the game, from the original in the repository (the copy next to a build may not be there)
                var file = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "..", "..", "assets", "avatars", "lifeverse_man.bin"));
                var import = new GLTFast.GltfImport(deferAgent: new GLTFast.UninterruptedDeferAgent()); var load = import.LoadGltfBinary(System.IO.File.ReadAllBytes(file), new System.Uri("file:///lifeverse_man.glb")); yield return Done(load); Assert.IsTrue(load.Result);
                var creating = SkeletalBody.CreateAsync(person.transform, import); yield return Done(creating); var body = creating.Result; Assert.IsNotNull(body);
                const float dt = 1f / 30f;
                // standing
                for (var step = 0; step < 30; step++) body.Tick(dt, NetworkMotionState.Idle, AvatarView.Gesture.None, 0f, 0f, new PoseValues(), 0f, true);
                Assert.IsTrue(body.Walking, "standing is drawn by the gait too"); Assert.AreEqual(2, body.PlantedFeet, "both feet on the ground");
                var ankle = Mathf.Min(body.BoneOf("foot_l").position.y, body.BoneOf("foot_r").position.y);
                // turning on the spot: the feet step round and end up planted again
                var wasAt = body.BoneOf("foot_l").position; person.transform.rotation = Quaternion.Euler(0f, 120f, 0f);
                for (var step = 0; step < 45; step++) body.Tick(dt, NetworkMotionState.Idle, AvatarView.Gesture.None, 0f, 0f, new PoseValues(), 0f, true);
                Assert.Greater(Vector3.Distance(wasAt, body.BoneOf("foot_l").position), .05f, "the foot stepped round"); Assert.AreEqual(2, body.PlantedFeet);
                person.transform.rotation = Quaternion.identity;
                for (var step = 0; step < 45; step++) body.Tick(dt, NetworkMotionState.Idle, AvatarView.Gesture.None, 0f, 0f, new PoseValues(), 0f, true);
                var walking = Slide(body, person.transform, NetworkMotionState.Walk, new Vector3(0f, 0f, AuthoritativeMovement.WalkSpeed), 3f, ankle);
                Assert.AreEqual(0f, body.Pace.Run, "a walk"); Assert.IsFalse(body.Backwards); Assert.IsTrue(body.UsingClip); Assert.AreEqual("Walk", body.ClipName); Assert.Greater(body.WalkNatural, .8f); Assert.Greater(body.RunNatural, body.WalkNatural + 1.5f);
                var running = Slide(body, person.transform, NetworkMotionState.Run, new Vector3(0f, 0f, AuthoritativeMovement.RunSpeed), 3f, ankle);
                Assert.AreEqual(1f, body.Pace.Run, "a run"); Assert.AreEqual("Run", body.ClipName);
                var backward = Slide(body, person.transform, NetworkMotionState.Walk, new Vector3(0f, 0f, -AuthoritativeMovement.WalkSpeed), 3f, ankle);
                Assert.IsTrue(body.Backwards);
                Debug.Log($"[LifeVerse] deslizamento no teste: andando {walking:0.000} correndo {running:0.000} de costas {backward:0.000} m/s");
                Assert.Less(walking, WalkLimit, "walking"); Assert.Less(running, RunLimit, "running"); Assert.Less(backward, BackLimit, "backward");
                // sitting: down on the surface sat on, not floating over it
                for (var step = 0; step < 45; step++) body.Tick(dt, NetworkMotionState.Sit, AvatarView.Gesture.None, 0f, 0f, new PoseValues { LegL = -85f, LegR = -85f, ArmL = -35f, ArmR = -35f, Drop = AvatarView.SeatedDrop }, 0f, true);
                var seat = person.transform.position.y;
                Assert.AreEqual(SkeletalBody.SeatedHipsHeight, body.BoneOf("hips").position.y - seat, .03f, "the hips are on the seat");
                foreach (var foot in new[] { "foot_l", "foot_r" }) Assert.That(body.BoneOf(foot).position.y - seat, Is.InRange(-.08f, .22f), "the legs lie along the seat");
                // swimming is not the gait's business
                body.Tick(dt, NetworkMotionState.Swim, AvatarView.Gesture.None, 2f, 0f, new PoseValues(), 0f, true); Assert.IsFalse(body.Walking);
            }
            finally { Object.DestroyImmediate(person); }
        }

        /// <summary>What the gait costs: twenty-four bodies walking, timed against the same bodies playing one clip.</summary>
        [UnityTest]
        public IEnumerator TheGaitIsCheapEnoughForACrowd()
        {
            var people = new System.Collections.Generic.List<GameObject>(); var bodies = new System.Collections.Generic.List<SkeletalBody>();
            try
            {
                var clips = DefaultClips.Preload(); yield return Done(clips);
                var file = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "..", "..", "assets", "avatars", "lifeverse_man.bin"));
                var import = new GLTFast.GltfImport(deferAgent: new GLTFast.UninterruptedDeferAgent()); var load = import.LoadGltfBinary(System.IO.File.ReadAllBytes(file), new System.Uri("file:///lifeverse_man.glb")); yield return Done(load);
                for (var i = 0; i < 24; i++)
                {
                    var person = new GameObject("crowd " + i); people.Add(person); person.transform.position = new Vector3(i * 2f, 0f, 0f);
                    var creating = SkeletalBody.CreateAsync(person.transform, import); yield return Done(creating); bodies.Add(creating.Result);
                }
                const float dt = 1f / 60f; const int frames = 240;
                double Run(bool gait, bool full)
                {
                    var watch = new System.Diagnostics.Stopwatch();
                    for (var frame = -30; frame < frames; frame++)
                    {
                        if (frame == 0) watch.Start();
                        for (var i = 0; i < bodies.Count; i++)
                        {
                            people[i].transform.position += new Vector3(0f, 0f, AuthoritativeMovement.WalkSpeed * dt); bodies[i].Locomotion = gait;
                            bodies[i].Tick(dt, NetworkMotionState.Walk, AvatarView.Gesture.None, AuthoritativeMovement.WalkSpeed, 0f, new PoseValues(), 0f, full);
                        }
                    }
                    watch.Stop(); return watch.Elapsed.TotalMilliseconds / frames;
                }
                var first = System.Diagnostics.Stopwatch.StartNew(); bodies[0].Tick(dt, NetworkMotionState.Walk, AvatarView.Gesture.None, 3.2f, 0f, new PoseValues(), 0f, true); first.Stop();
                var second = System.Diagnostics.Stopwatch.StartNew(); bodies[1].Tick(dt, NetworkMotionState.Walk, AvatarView.Gesture.None, 3.2f, 0f, new PoseValues(), 0f, true); second.Stop();
                var plain = Run(false, true); var near = Run(true, true); var far = Run(true, false);
                Debug.Log(System.FormattableString.Invariant($"[LifeVerse] custo por quadro de 24 corpos andando: um clipe {plain:0.00} ms, passada completa {near:0.00} ms, passada sem pés {far:0.00} ms; primeiro passo do primeiro corpo {first.Elapsed.TotalMilliseconds:0.0} ms, do segundo {second.Elapsed.TotalMilliseconds:0.0} ms"));
                Assert.Less(near, 12.0, "24 bodies with the whole gait");
            }
            finally { foreach (var person in people) Object.DestroyImmediate(person); }
        }

        /// <summary>The most a grounded foot may go over the ground (m/s); the recordings played as they are slid 1.6 walking, 1.2 running and 4.8 backward.</summary>
        private const float WalkLimit = .15f, RunLimit = .3f, BackLimit = .2f;
    }
}
