using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LifeVerse.Shared.Avatar;
using LifeVerse.Unity.Models;
using LifeVerse.Unity.Server;
using LifeVerse.Unity.UI;
using LifeVerse.Unity.World;
using NUnit.Framework;
using UnityEngine;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>What the model upload window measures and changes: reading the file, editing the copy that is sent, the convex hull, the levels, the layout and the two halves of sending.</summary>
    public sealed class ModelUploadTests
    {
        private static byte[] Textured() => TestAssets.TexturedGlb(TestAssets.Png(new Color32(230, 120, 40, 255), 32), TestAssets.Png(new Color32(20, 20, 60, 255), 8));

        [Test]
        public void AModelIsMeasuredFromTheFileItself()
        {
            var box = ModelScene.Read(TestAssets.Glb());
            Assert.IsTrue(box.Usable, string.Join(" ", box.Errors.Select(i => i.Message))); Assert.AreEqual(12, box.Triangles); Assert.AreEqual(8, box.Vertices); Assert.AreEqual(1, box.Submeshes); Assert.AreEqual(1, box.MeshInstances); Assert.IsFalse(box.Rigged);
            Assert.AreEqual(new Vector3(4, 2, 2), box.Size); Assert.AreEqual(Vector3.zero, box.Centre);
            var picture = ModelScene.Read(Textured());
            Assert.IsTrue(picture.Usable); Assert.AreEqual(2, picture.Images.Count); Assert.AreEqual("PNG", picture.Images[0].Format); Assert.AreEqual(32, picture.Images[0].Width); Assert.AreEqual(8, picture.Images[1].Height);
            Assert.AreEqual("Tinta", picture.Materials[0].Name); Assert.IsTrue(picture.Materials[0].DoubleSided); CollectionAssert.AreEqual(new[] { ("Cor", 0), ("Brilho próprio", 1) }, picture.Materials[0].Maps); Assert.AreEqual(2, picture.Materials[0].Triangles); Assert.AreEqual(4, picture.Parts[0].Uv.Length);
            Assert.AreEqual(1, ModelScene.Read(TestAssets.AnimatedGlb()).Animations);
        }

        [Test]
        public void ABrokenFileIsRefusedWithAReasonAndNeverThrows()
        {
            var good = TestAssets.Glb(); var cut = good.Take(good.Length - 40).ToArray(); var random = new System.Random(3);
            foreach (var bytes in new[] { new byte[0], new byte[] { 1, 2, 3 }, System.Text.Encoding.ASCII.GetBytes("não sou um modelo, de forma alguma"), cut, good.Take(30).ToArray() })
            { var scene = ModelScene.Read(bytes); Assert.IsFalse(scene.Usable); Assert.IsNotEmpty(scene.Errors.First().Message); }
            for (var round = 0; round < 300; round++)
            {
                var damaged = (byte[])Textured().Clone(); for (var k = 0; k < 6; k++) damaged[random.Next(12, damaged.Length)] = (byte)random.Next(256);
                Assert.DoesNotThrow(() => ModelScene.Read(damaged), "round " + round); Assert.DoesNotThrow(() => GlbFile.Open(damaged), "round " + round);
            }
        }

        [Test]
        public void PicturesAreLeftOutChangedOrRemovedOnACopy()
        {
            var original = Textured(); var untouched = (byte[])original.Clone();
            var all = GlbFile.Open(original); all.RemoveAllImages(); var bare = ModelScene.Read(all.Write());
            Assert.IsTrue(bare.Usable); Assert.AreEqual(0, bare.Images.Count); Assert.AreEqual(0, bare.Materials[0].Maps.Count); Assert.AreEqual(2, bare.Triangles); Assert.Less(bare.FileSize, original.Length - 80, "the bytes of the pictures are taken out too");
            var one = GlbFile.Open(original); one.RemoveImage(0); var half = ModelScene.Read(one.Write()); CollectionAssert.AreEqual(new[] { "Brilho próprio" }, half.Materials[0].Maps.Select(m => m.Slot)); Assert.AreEqual(1, half.Images.Count, "the picture goes out of the file"); Assert.AreEqual(8, half.Images[0].Width); Assert.AreEqual(0, half.Materials[0].Maps[0].Image);
            var both = GlbFile.Open(original); both.RemoveImage(0); both.RemoveImage(1); Assert.AreEqual(0, ModelScene.Read(both.Write()).Images.Count);
            var swap = GlbFile.Open(original); Assert.IsTrue(swap.ReplaceImage(0, TestAssets.Png(new Color32(0, 255, 0, 255), 64))); Assert.IsFalse(swap.ReplaceImage(0, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 })); Assert.IsFalse(swap.ReplaceImage(9, TestAssets.Png(Color.red)));
            var changed = ModelScene.Read(swap.Write()); Assert.AreEqual(64, changed.Images[0].Width); Assert.AreEqual(8, changed.Images[1].Width); CollectionAssert.AreEqual(bare.Parts[0].Positions, changed.Parts[0].Positions);
            CollectionAssert.AreEqual(untouched, original);
            // writing without changes keeps the model: an animation too
            var same = ModelScene.Read(GlbFile.Open(TestAssets.AnimatedGlb()).Write()); Assert.AreEqual(1, same.Animations); Assert.AreEqual(12, same.Triangles);
        }

        [Test]
        public void NormalsFollowTheCreaseAngleAndCarryTheSkinAlong()
        {
            foreach (var (angle, vertices) in new[] { (30f, 24), (180f, 8) })
            {
                var file = GlbFile.Open(TestAssets.Glb()); Assert.IsTrue(file.RecomputeNormals(angle, out var problem), problem); var scene = ModelScene.Read(file.Write());
                Assert.IsTrue(scene.Usable, string.Join(" ", scene.Errors.Select(i => i.Message))); Assert.AreEqual(12, scene.Triangles); Assert.AreEqual(vertices, scene.Vertices, "angle " + angle); Assert.AreEqual(new Vector3(4, 2, 2), scene.Size);
                var part = scene.Parts[0]; Assert.AreEqual(vertices, part.Normals.Length);
                for (var t = 0; t < part.Indices.Length; t += 3)
                {
                    var face = Vector3.Cross(part.Positions[part.Indices[t + 1]] - part.Positions[part.Indices[t]], part.Positions[part.Indices[t + 2]] - part.Positions[part.Indices[t]]).normalized;
                    for (var c = 0; c < 3; c++) Assert.Greater(Vector3.Dot(face, part.Normals[part.Indices[t + c]]), angle < 90f ? .99f : .3f);
                }
            }
            var body = HumanoidTemplate.Build(); var before = ModelScene.Read(body); var rigged = GlbFile.Open(body); Assert.IsTrue(rigged.RecomputeNormals(0f, out var why), why); var bytes = rigged.Write(); var after = ModelScene.Read(bytes);
            Assert.IsTrue(after.Usable && after.Rigged); Assert.AreEqual(before.Joints.Count, after.Joints.Count); Assert.AreEqual(before.Triangles, after.Triangles); Assert.Greater(after.Vertices, before.Vertices); Assert.Less((after.Size - before.Size).magnitude, 1e-3f);
            Assert.IsTrue(AvatarModelValidator.Validate(bytes, true).Ok, "the platform still accepts the body");
        }

        [Test]
        public void ARiggedBodyShowsItsJointsAndWeights()
        {
            var body = ModelScene.Read(HumanoidTemplate.Build(new TemplateOptions { Naming = BoneNaming.Mixamo }));
            Assert.IsTrue(body.Usable && body.Rigged, string.Join(" ", body.Errors.Select(i => i.Message)));
            foreach (var needed in BoneMapper.Required) Assert.IsTrue(body.Joints.Any(j => j.Standard == needed), needed);
            var head = body.Joints.First(j => j.Standard == "head"); var hips = body.Joints.First(j => j.Standard == "hips");
            Assert.Greater(head.Position.y, hips.Position.y + .4f); Assert.Greater(body.Size.y, 1.4f); Assert.Less(body.Size.y, 2.2f); Assert.GreaterOrEqual(hips.Position.y, body.Min.y);
            Assert.IsFalse(body.Issues.Any(i => i.Code is "unweighted" or "joint_outside" or "bad_weight" or "not_normalized"));
        }

        [Test]
        public void TheConvexHullHoldsEveryPoint()
        {
            var cube = new List<Vector3>(); for (var i = 0; i < 8; i++) cube.Add(new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2 & 1) * 2 - 1));
            for (var i = 0; i < 50; i++) cube.Add(new Vector3(i % 5 - 2, i % 3 - 1, i % 7 - 3) * .2f);
            var hull = ConvexHull.Of(cube); Assert.IsNotNull(hull); Assert.AreEqual(8, hull.Points.Count); Assert.AreEqual(12, hull.Triangles);
            var random = new System.Random(11); var cloud = new List<Vector3>(); for (var i = 0; i < 4000; i++) cloud.Add(new Vector3((float)random.NextDouble() - .5f, (float)random.NextDouble() * 3f, (float)random.NextDouble() - .5f));
            var round = ConvexHull.Of(cloud); Assert.IsNotNull(round); var middle = round.Points.Aggregate(Vector3.zero, (a, b) => a + b) / round.Points.Count;
            for (var t = 0; t < round.Indices.Count; t += 3)
            {
                var a = round.Points[round.Indices[t]]; var normal = Vector3.Cross(round.Points[round.Indices[t + 1]] - a, round.Points[round.Indices[t + 2]] - a).normalized;
                Assert.Less(Vector3.Dot(normal, middle - a), 0f, "the faces look outwards");
                foreach (var p in cloud) Assert.Less(Vector3.Dot(normal, p - a), 2e-3f);
            }
            Assert.AreEqual(round.Triangles, 2 * round.Points.Count - 4, "a closed solid of triangles");
            Assert.IsNull(ConvexHull.Of(new[] { Vector3.zero, Vector3.right, Vector3.up, new Vector3(1, 1, 0) }), "a flat set has no volume"); Assert.IsNull(ConvexHull.Of(new[] { Vector3.zero, Vector3.zero, Vector3.zero, Vector3.zero })); Assert.IsNull(ConvexHull.Of(new Vector3[0]));
        }

        [Test]
        public void ALighterLevelHasToFitTheOneAbove()
        {
            var high = ModelScene.Read(TestAssets.Glb()); var same = ModelScene.Read(TestAssets.Glb()); var other = ModelScene.Read(Textured()); var broken = ModelScene.Read(new byte[] { 0 });
            Assert.AreEqual("", LevelCheck.Problem(high, high, null)); Assert.AreEqual("", LevelCheck.Problem(same, high, high));
            StringAssert.Contains("material", LevelCheck.Problem(other, high, high)); Assert.IsNotEmpty(LevelCheck.Problem(broken, high, high));
            var lighter = ModelScene.Read(TestAssets.Glb()); lighter.Outline.Triangles = 20; StringAssert.Contains("mais triângulos", LevelCheck.Problem(lighter, high, high));
            lighter.Outline.Triangles = 6; lighter.Outline.Instances = 3; StringAssert.Contains("peças", LevelCheck.Problem(lighter, high, high));
            // the platform reads the same numbers the window shows
            foreach (var bytes in new[] { TestAssets.Glb(), Textured(), HumanoidTemplate.Build() }) { var scene = ModelScene.Read(bytes); Assert.AreEqual(scene.Triangles, scene.Outline.Triangles); Assert.AreEqual(scene.MeshInstances, scene.Outline.Instances); Assert.AreEqual(scene.Submeshes, scene.Outline.Surfaces); Assert.AreEqual(scene.Rigged, scene.Outline.Rigged); }
        }

        [Test]
        public void TheLevelsGoWithTheModelInTheQuoteAndInTheForm()
        {
            var high = HumanoidTemplate.Build(); var low = HumanoidTemplate.Build(new TemplateOptions { BoxBones = new[] { "hips", "head" } });
            var platform = new Fake { Answer = (200, "{\"assetId\":\"6a1d3c7e-0000-0000-0000-000000000010\",\"charged\":7,\"result\":{\"levels\":[\"lod_low\"]}}") };
            var job = new UploadJob("corpo.glb", "models") { Levels = new[] { ("low", low) } };
            Assert.IsTrue(Wait(() => job.RunAsync(() => new MemoryStream(high), platform, (q, c) => Task.FromResult(true))), job.Problem);
            Assert.AreEqual(high.Length + low.Length, job.Total); Assert.AreEqual(job.Total, job.Sent); CollectionAssert.AreEqual(new[] { "lod_low" }, job.KeptLevels);
            Assert.AreEqual(1, platform.Others.Count); Assert.AreEqual("lodLow", platform.Others[0].Field); Assert.AreEqual("corpo-low.glb", platform.Others[0].FileName); Assert.AreSame(low, platform.Others[0].Bytes);
            using var sha = System.Security.Cryptography.SHA256.Create(); var hash = string.Concat(sha.ComputeHash(low).Select(x => x.ToString("x2")));
            StringAssert.Contains("\"levels\":[{\"level\":\"low\",\"sha256\":\"" + hash + "\",\"size\":" + low.Length + "}]", platform.Asked);
            var alone = new Fake(); Assert.IsTrue(Wait(() => new UploadJob("corpo.glb", "models") { Path = "avatar-model" }.PrepareAsync(() => new MemoryStream(high), alone))); StringAssert.DoesNotContain("levels", alone.Asked);
            foreach (var wrong in new[] { new UploadJob("corpo.glb", "models") { Path = "avatar-model", Levels = new[] { ("low", low) } }, new UploadJob("corpo.glb", "models") { Levels = new[] { ("high", low) } }, new UploadJob("corpo.glb", "models") { Levels = new[] { ("low", new byte[] { 1, 2, 3 }) } } })
            { var none = new Fake(); Assert.IsFalse(Wait(() => wrong.RunAsync(() => new MemoryStream(high), none))); CollectionAssert.IsEmpty(none.Calls); }
        }

        [Test]
        public void TheWindowKeepsItsButtonsInSightAtEverySize()
        {
            var sheet = UploadLayout.Sheet("model"); Assert.AreEqual(new Vector2(ModelUploadWindow.DesignWidth, ModelUploadWindow.DesignHeight), sheet.Size);
            var designed = ModelUploadWindow.DesignHeight;
            foreach (var (width, height) in new[] { (1421f, designed), (1421f, designed - UploadLayout.MaxMissing), (1421f, 760f), (1900f, 1076f) })
                foreach (var slot in sheet.Slots)
                {
                    var r = UploadLayout.Model(slot, sheet.Size, width, height); var what = slot.Name + " at " + width + "x" + height + ": " + r;
                    Assert.GreaterOrEqual(r.width, 0f, what); Assert.GreaterOrEqual(r.height, 0f, what); Assert.GreaterOrEqual(r.x, 0f, what); Assert.LessOrEqual(r.xMax, width, what);
                    if (slot.Tab == null && slot.Type is "button" or "check_box" or "combo_box" or "slider") { Assert.GreaterOrEqual(r.y, 30f, what); Assert.LessOrEqual(r.yMax, height + .5f, what); }
                    if (slot.Name == "preview_panel") { Assert.GreaterOrEqual(r.height, 120f, what); Assert.AreEqual(592f + height - designed, r.height, 1f, what); Assert.AreEqual(471f + width - 1421f, r.width, 3f, what); }
                }
            foreach (var name in new[] { "description_form", "import_tab", "lod_source_high", "physics_lod_combo", "import_scale", "upload_skin", "log_text", "preview_panel", "calculate_btn", "ok_btn", "cancel_btn", "reset_btn", "upload_fee" }) Assert.IsNotNull(sheet.Of(name), name);
            Assert.AreEqual(sheet.Slots.Count, sheet.Slots.Select(s => s.Name).Distinct().Count(), "every component has its own name");
        }

        private sealed class Fake : IUploadPlatform
        {
            public readonly List<string> Calls = new List<string>(); public string Asked = ""; public IReadOnlyDictionary<string, string> Fields; public IReadOnlyList<UploadFile> Others;
            public (int, string) Quote = (200, "{\"quoteId\":\"q\",\"price\":7,\"balance\":50,\"authorized\":true}"); public (int, string) Answer = (200, "{\"status\":\"done\",\"charged\":7,\"result\":{}}");
            public Task<(int Status, string Body)> QuoteAsync(string json, CancellationToken ct) { Calls.Add("quote"); Asked = json; return Task.FromResult(Quote); }
            public Task<(int Status, string Body)> SendAsync(string fileName, byte[] bytes, string category, IReadOnlyDictionary<string, string> fields, IReadOnlyList<UploadFile> others, Action<long> sent, CancellationToken ct) { Calls.Add("send"); Fields = fields; Others = others; sent?.Invoke(bytes.Length + others.Sum(o => o.Bytes.Length)); return Task.FromResult(Answer); }
            public Task<(int Status, string Body)> SendDirectAsync(string fileName, byte[] bytes, string category, Action<long> sent, CancellationToken ct) { Calls.Add("direct"); return Task.FromResult(Answer); }
        }

        private static T Wait<T>(Func<Task<T>> start) => Task.Run(start).GetAwaiter().GetResult();

        [Test]
        public void ThePriceIsAskedByItselfAndTheFileSentLater()
        {
            var glb = TestAssets.Glb(); var platform = new Fake(); var job = new UploadJob("casa.glb", "models") { Triangles = 12 };
            Assert.Throws<InvalidOperationException>(() => Wait(() => job.SendAsync(platform)));
            Assert.IsTrue(Wait(() => job.PrepareAsync(() => new MemoryStream(glb), platform)), job.Problem);
            Assert.IsTrue(job.Prepared); Assert.AreEqual(7, job.Quote.Price); CollectionAssert.AreEqual(new[] { "quote" }, platform.Calls, "asking the price sends nothing"); StringAssert.Contains("\"triangles\":12", platform.Asked); StringAssert.Contains("\"path\":\"asset\"", platform.Asked);
            platform.Answer = (200, "{\"assetId\":\"6a1d3c7e-0000-0000-0000-000000000009\",\"charged\":7}");
            Assert.IsTrue(Wait(() => job.SendAsync(platform, (q, c) => Task.FromResult(q.Price <= 7))), job.Problem); CollectionAssert.AreEqual(new[] { "quote", "send" }, platform.Calls); Assert.AreEqual(7, job.Charged);
            Assert.Throws<InvalidOperationException>(() => Wait(() => job.SendAsync(platform)), "once");
        }

        [Test]
        public void AnAvatarModelGoesByItsOwnWayAndNeedsAQuote()
        {
            var glb = HumanoidTemplate.Build(); var platform = new Fake { Quote = (200, "{\"quoteId\":\"q\",\"price\":0,\"balance\":0,\"authorized\":true}"), Answer = (200, "{\"status\":\"done\",\"charged\":0,\"assetId\":null,\"result\":{}}") };
            var job = new UploadJob("corpo.glb", "models") { Path = "avatar-model", Name = "Corpo" };
            Assert.IsTrue(Wait(() => job.RunAsync(() => new MemoryStream(glb), platform)), job.Problem); Assert.AreEqual(Guid.Empty, job.AssetId); Assert.AreEqual("avatar-model", platform.Fields["path"]); StringAssert.Contains("\"path\":\"avatar-model\"", platform.Asked);
            var old = new Fake { Quote = (404, "") }; var lost = new UploadJob("corpo.glb", "models") { Path = "avatar-model" };
            Assert.IsFalse(Wait(() => lost.RunAsync(() => new MemoryStream(glb), old))); CollectionAssert.AreEqual(new[] { "quote" }, old.Calls, "there is no older way for an avatar");
            var unclear = new Fake { Quote = platform.Quote, Answer = (200, "{}") }; var asset = new UploadJob("corpo.glb", "models") { Path = "avatar-model" };
            Assert.IsFalse(Wait(() => asset.RunAsync(() => new MemoryStream(glb), unclear)), "an answer that does not say it is done is not success");
        }
    }
}
