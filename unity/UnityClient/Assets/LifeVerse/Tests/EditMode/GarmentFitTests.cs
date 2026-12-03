using System.Collections;
using System.Linq;
using System.Threading.Tasks;
using LifeVerse.Shared.Avatar;
using LifeVerse.Unity.Avatar;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>A skinned garment made on one body worn by another with different proportions.</summary>
    public sealed class GarmentFitTests
    {
        private static IEnumerator Done(Task task)
        {
            var until = System.DateTime.UtcNow.AddSeconds(30); while (!task.IsCompleted) { Assert.Less(System.DateTime.UtcNow, until, "the model did not load in time"); yield return null; }
            if (task.IsFaulted) throw task.Exception.GetBaseException();
        }

        /// <summary>Where the skinning puts a vertex now (every box of the template follows one bone).</summary>
        private static Vector3 Skinned(SkinnedMeshRenderer skin, int vertex, Matrix4x4[] poses)
        {
            var weight = skin.sharedMesh.boneWeights[vertex]; var bone = weight.boneIndex0;
            return (skin.bones[bone].localToWorldMatrix * poses[bone]).MultiplyPoint3x4(skin.sharedMesh.vertices[vertex]);
        }

        [UnityTest]
        public IEnumerator AGarmentFitsTheRestPoseOfWhoeverWearsIt()
        {
            var parent = new GameObject("fit"); var garment = new GameObject("garment");
            try
            {
                var bodyImport = new GLTFast.GltfImport(deferAgent: new GLTFast.UninterruptedDeferAgent()); var bodyLoad = bodyImport.LoadGltfBinary(HumanoidTemplate.Build()); yield return Done(bodyLoad);
                var creating = SkeletalBody.CreateAsync(parent.transform, bodyImport); yield return Done(creating); var body = creating.Result; Assert.IsNotNull(body);
                // the garment was made on a body with arms a third longer
                var glb = WearableTemplate.Clothing("shirt", WearableTemplate.ShirtBones, options: new TemplateOptions { ArmStretch = 1.35f });
                var import = new GLTFast.GltfImport(deferAgent: new GLTFast.UninterruptedDeferAgent()); var load = import.LoadGltfBinary(glb); yield return Done(load);
                var placing = import.InstantiateMainSceneAsync(garment.transform); yield return Done(placing);
                var skin = garment.GetComponentsInChildren<SkinnedMeshRenderer>().Single(); var count = skin.sharedMesh.vertexCount;
                var made = Enumerable.Range(0, count).Select(i => Skinned(skin, i, skin.sharedMesh.bindposes)).Select(garment.transform.InverseTransformPoint).ToArray();   // the garment as its file shows it, in its model
                var ownPoses = skin.sharedMesh.bindposes.ToArray();

                Assert.IsTrue(AvatarWardrobe.Bind(new[] { skin }, body, garment.transform));
                Assert.IsTrue(skin.bones.All(b => b.IsChildOf(body.Content)), "the garment follows the bones of the wearer");
                var worst = 0f; var naive = 0f;
                for (var i = 0; i < count; i++)
                {
                    var wanted = body.Content.TransformPoint(made[i]);
                    worst = Mathf.Max(worst, Vector3.Distance(Skinned(skin, i, skin.sharedMesh.bindposes), wanted)); naive = Mathf.Max(naive, Vector3.Distance(Skinned(skin, i, ownPoses), wanted));
                }
                Assert.Less(worst, .002f, "at rest the garment shows where it was made");
                Assert.Greater(naive, .05f, "keeping the garment's own rest pose would have moved it: the two skeletons differ");
                // and it bends with the body from there
                var arm = body.BoneOf("upper_arm_l"); var before = Enumerable.Range(0, count).Select(i => Skinned(skin, i, skin.sharedMesh.bindposes)).ToArray(); arm.Rotate(0f, 0f, 60f, Space.World);
                Assert.IsTrue(Enumerable.Range(0, count).Any(i => Vector3.Distance(before[i], Skinned(skin, i, skin.sharedMesh.bindposes)) > .1f), "the sleeve follows the arm");
            }
            finally { Object.DestroyImmediate(parent); Object.DestroyImmediate(garment); }
        }
    
        /// <summary>Loads a body and a garment from the template and ties the garment on.</summary>
        private static IEnumerator Wear(GameObject parent, GameObject garment, TemplateOptions bodyOptions, byte[] glb, System.Action<SkeletalBody, SkinnedMeshRenderer> then)
        {
            var bodyImport = new GLTFast.GltfImport(deferAgent: new GLTFast.UninterruptedDeferAgent()); var bodyLoad = bodyImport.LoadGltfBinary(HumanoidTemplate.Build(bodyOptions)); yield return Done(bodyLoad);
            var creating = SkeletalBody.CreateAsync(parent.transform, bodyImport); yield return Done(creating); Assert.IsNotNull(creating.Result);
            var import = new GLTFast.GltfImport(deferAgent: new GLTFast.UninterruptedDeferAgent()); var load = import.LoadGltfBinary(glb); yield return Done(load);
            var placing = import.InstantiateMainSceneAsync(garment.transform); yield return Done(placing);
            var skin = garment.GetComponentsInChildren<SkinnedMeshRenderer>().Single();
            Assert.IsTrue(AvatarWardrobe.Bind(new[] { skin }, creating.Result, garment.transform)); then(creating.Result, skin);
        }

        [UnityTest]
        public IEnumerator BonesTheGameDoesNotAnimateFollowTheBodysOwnOrTheStandardBoneAbove()
        {
            var extra = new TemplateOptions { ExtraBones = true, RootBone = true };
            var glb = WearableTemplate.Clothing("top", new[] { "spine", "chest", "clavicle_l", "clavicle_r", "upper_arm_l", "hand_l", "index_01_l" }, options: extra);
            // on a body made on the same rig, the clavicles and fingers of the garment follow the body's
            var parent = new GameObject("same rig"); var garment = new GameObject("garment");
            try
            {
                yield return Wear(parent, garment, extra, glb, (body, skin) =>
                {
                    Assert.AreSame(body.ExtraBone("clavicle_l"), skin.bones.First(b => b.name == "clavicle_l"), "the clavicle follows the body's clavicle");
                    Assert.AreSame(body.ExtraBone("index_01_l"), skin.bones.First(b => b.name == "index_01_l"));
                    CollectionAssert.Contains(skin.bones, body.BoneOf("upper_arm_l"), "a standard bone follows the body's standard bone");
                });
            }
            finally { Object.DestroyImmediate(parent); Object.DestroyImmediate(garment); }
            // on a body without them, they follow the standard bone above them in the garment: the clavicle the chest, the finger the hand
            parent = new GameObject("plain body"); garment = new GameObject("garment");
            try
            {
                yield return Wear(parent, garment, new TemplateOptions(), glb, (body, skin) =>
                {
                    var garmentBones = garment.GetComponentsInChildren<Transform>();
                    var ofClavicle = AvatarWardrobe.Target(garmentBones.First(b => b.name == "clavicle_l"), null, body); var ofFinger = AvatarWardrobe.Target(garmentBones.First(b => b.name == "index_01_l"), null, body);
                    Assert.AreSame(body.BoneOf("chest"), ofClavicle); Assert.AreSame(body.BoneOf("hand_l"), ofFinger);
                    Assert.IsTrue(skin.bones.All(b => b.IsChildOf(body.Content)));
                    Assert.LessOrEqual(skin.bones.Count(b => b == body.BoneOf("hips")), 2, "nothing is left on the hips but the hips and the root (this body has none)");
                });
            }
            finally { Object.DestroyImmediate(parent); Object.DestroyImmediate(garment); }
        }

        [Test]
        public void WeightsOfAFileMadeForEightBonesAreScaledBackToOne()
        {
            var mesh = new Mesh { vertices = new[] { Vector3.zero, Vector3.one }, boneWeights = new[] { new BoneWeight { boneIndex0 = 0, weight0 = .3f, boneIndex1 = 1, weight1 = .2f }, new BoneWeight { boneIndex0 = 0, weight0 = 1f } } };
            Assert.IsTrue(AvatarWardrobe.Normalize(mesh));
            var w = mesh.boneWeights; Assert.AreEqual(.6f, w[0].weight0, 1e-4f); Assert.AreEqual(.4f, w[0].weight1, 1e-4f); Assert.AreEqual(1f, w[1].weight0, 1e-4f);
            Assert.IsFalse(AvatarWardrobe.Normalize(mesh), "already whole: nothing to do");
            Object.DestroyImmediate(mesh);
        }
    
        [Test]
        public void SkinRightUnderTheClothIsCoveredAndSkinAwayFromItIsNot()
        {
            // the skin: a strip of 4 squares along x (8 triangles); the cloth: one big square over the first two, 1 cm above
            var skin = Enumerable.Range(0, 5).SelectMany(i => new[] { new Vector3(i * .1f, 0, 0), new Vector3(i * .1f, 0, .1f) }).ToArray();
            var triangles = Enumerable.Range(0, 4).SelectMany(i => new[] { i * 2, i * 2 + 1, i * 2 + 2, i * 2 + 1, i * 2 + 3, i * 2 + 2 }).ToArray();
            Vector3[] Cloth(float height, float length) => new[] { new Vector3(-.01f, height, -.01f), new Vector3(-.01f, height, .11f), new Vector3(length, height, -.01f), new Vector3(-.01f, height, .11f), new Vector3(length, height, .11f), new Vector3(length, height, -.01f) };
            var near = BodyCover.Covered(skin, triangles, Cloth(.01f, .2f), .035f);
            Assert.AreEqual(new[] { true, true, true, true, false, false, false, false }, near, "the two squares under the cloth are hidden, the rest shows");
            Assert.IsTrue(BodyCover.Covered(skin, triangles, Cloth(-.01f, .2f), .035f).Take(4).All(h => h), "skin poking a little through the cloth is hidden too");
            Assert.IsFalse(BodyCover.Covered(skin, triangles, Cloth(.1f, .2f), .035f).Any(h => h), "a cloth 10 cm away hides nothing");
            Assert.AreEqual(2, BodyCover.Covered(skin, triangles, Cloth(.01f, .15f), .035f).Count(h => h), "a triangle half under the cloth stays (its edge is hidden by the cloth)");
            var up = Enumerable.Repeat(Vector3.up, skin.Length).ToArray();
            Assert.IsTrue(BodyCover.Covered(skin, up, triangles, Cloth(.1f, .2f), .035f, .12f, .06f).Take(4).All(h => h), "loose cloth 10 cm out along the skin's normal hides it");
            Assert.IsTrue(BodyCover.Covered(skin, up, triangles, Cloth(-.05f, .2f), .035f, .12f, .06f).Take(4).All(h => h), "skin bulging 5 cm through a garment cut for a slimmer body is hidden");
            Assert.IsFalse(BodyCover.Covered(skin, Enumerable.Repeat(Vector3.down, skin.Length).ToArray(), triangles, Cloth(.1f, .2f), .035f, .12f, .06f).Any(h => h), "cloth 10 cm behind the skin does not hide it");
            Assert.IsFalse(BodyCover.Covered(skin, up, triangles, Cloth(.2f, .2f), .035f, .12f, .06f).Any(h => h), "nor cloth farther than the reach");
        }

        [UnityTest]
        public IEnumerator TheSkinUnderAShirtIsHiddenAndComesBackWhenItIsTakenOff()
        {
            var parent = new GameObject("dressed"); var garment = new GameObject("shirt");
            try
            {
                yield return Wear(parent, garment, new TemplateOptions(), WearableTemplate.Clothing("top", WearableTemplate.ShirtBones), (body, skin) =>
                {
                    var bodySkin = body.Content.GetComponentsInChildren<SkinnedMeshRenderer>().First(s => !s.transform.IsChildOf(garment.transform)); var bare = bodySkin.sharedMesh; var all = bare.triangles.Length / 3;
                    int Above(Mesh mesh, float y) { var at = body.RestPositions(bodySkin, mesh); var t = mesh.triangles; return Enumerable.Range(0, t.Length / 3).Count(i => (at[t[i * 3]].y + at[t[i * 3 + 1]].y + at[t[i * 3 + 2]].y) / 3f > y); }
                    int Below(Mesh mesh, float y) { var at = body.RestPositions(bodySkin, mesh); var t = mesh.triangles; return Enumerable.Range(0, t.Length / 3).Count(i => (at[t[i * 3]].y + at[t[i * 3 + 1]].y + at[t[i * 3 + 2]].y) / 3f < y); }
                    var head = Above(bare, 1.55f); var legs = Below(bare, .8f);
                    body.HideUnder(new[] { skin });
                    Assert.GreaterOrEqual(body.HiddenTriangles, 6 * 12, "the boxes of the spine, the chest and the arms are under the shirt"); Assert.LessOrEqual(body.HiddenTriangles, 6 * 12 + 12);
                    Assert.AreNotSame(bare, bodySkin.sharedMesh, "the body shows a copy: the import may be shared with other people");
                    Assert.AreEqual(all - body.HiddenTriangles, bodySkin.sharedMesh.triangles.Length / 3);
                    Assert.AreEqual(head, Above(bodySkin.sharedMesh, 1.55f), "the head is not covered"); Assert.AreEqual(legs, Below(bodySkin.sharedMesh, .8f), "nor the legs");
                    body.ShowSkin();
                    Assert.AreSame(bare, bodySkin.sharedMesh); Assert.AreEqual(0, body.HiddenTriangles);
                });
            }
            finally { Object.DestroyImmediate(parent); Object.DestroyImmediate(garment); }
        }
    }
}
