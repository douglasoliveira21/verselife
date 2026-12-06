using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using LifeVerse.Shared.Avatar;
using LifeVerse.Unity.Avatar;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>The controls of "Editar forma" on the man of LifeVerse and on a garment he wears: every one moves the body, the shared mesh is never touched, the default costs nothing.</summary>
    public sealed class ShapeDeformerTests
    {
        private static string ManPath => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "assets", "avatars", "lifeverse_man.bin"));
        private static GLTFast.GltfImport _man;

        private static IEnumerator Done(Task task)
        {
            var until = System.DateTime.UtcNow.AddSeconds(120); while (!task.IsCompleted) { Assert.Less(System.DateTime.UtcNow, until, "the model did not load in time"); yield return null; }
            if (task.IsFaulted) throw task.Exception.GetBaseException();
        }

        private static IEnumerator Man()
        {
            if (_man != null) yield break;
            Assume.That(File.Exists(ManPath), "the man of LifeVerse is in assets/avatars");
            var import = new GLTFast.GltfImport(deferAgent: new GLTFast.UninterruptedDeferAgent());
            var load = import.LoadGltfBinary(File.ReadAllBytes(ManPath), new System.Uri("file:///lifeverse_man.glb")); yield return Done(load); Assert.IsTrue(load.Result); _man = import;
        }

        /// <summary>A shape from the numbers the editor shows (0 to 100) by key.</summary>
        private static (Dictionary<string, float> Body, Dictionary<string, float> Face) Shape(params (string Key, float Shown)[] values)
        {
            var body = new Dictionary<string, float>(); var face = new Dictionary<string, float>();
            foreach (var (key, shown) in values) { var p = ShapeCatalog.Find(key); Assert.IsNotNull(p, key); (p.Body ? body : face)[key] = p.Saved(shown); }
            return (body, face);
        }

        private static SkinnedMeshRenderer[] Skins(SkeletalBody body) => body.Content.GetComponentsInChildren<SkinnedMeshRenderer>().Where(body.IsOwnPart).ToArray();

        [UnityTest]
        public IEnumerator TheManHasEveryLandmarkAndEveryControlMovesHim()
        {
            yield return Man(); var parent = new GameObject("shape");
            try
            {
                var creating = SkeletalBody.CreateAsync(parent.transform, _man); yield return Done(creating); var body = creating.Result; Assert.IsNotNull(body);
                var deformer = ShapeDeformer.For(body); var marks = deformer.Landmarks;
                Assert.IsNotNull(marks, "the frame of the body was found");
                Assert.IsEmpty(marks.Missing, "nothing missing on the man: " + string.Join(", ", marks.Missing));
                foreach (var point in new[] { "nose", "eye_l", "eye_r", "mouth", "chin", "ear_l", "ear_r", "forehead", "jaw_l", "jaw_r" }) Assert.IsTrue(marks.Has(point), point);
                Assert.Greater(marks.Points["head_top"].Y, .9f, "the top of the head near the top of the body"); Assert.Greater(marks.Points["nose"].Z, marks.Points["head"].Z, "the nose in front of the head bone");
                var silent = ShapeFields.Regions.Keys.Where(k => !deformer.CanShow(k)).ToList();
                Assert.IsEmpty(silent, "controls without effect on the man: " + string.Join(", ", silent));
                Debug.Log($"[shape] man: {deformer.Meshes} meshes, head {marks.HeadHeight:0.000} of the height, nose {marks.Points["nose"]}, eyes {marks.Points["eye_l"]} {marks.Points["eye_r"]}");
            }
            finally { Object.DestroyImmediate(parent); }
        }

        [UnityTest]
        public IEnumerator AShapeAwayFromTheDefaultGivesAPersonTheirOwnMeshAndTheDefaultGivesItBack()
        {
            yield return Man(); var parent = new GameObject("shape"); var other = new GameObject("other");
            try
            {
                var a = SkeletalBody.CreateAsync(parent.transform, _man); yield return Done(a); var b = SkeletalBody.CreateAsync(other.transform, _man); yield return Done(b);
                var body = a.Result; var shared = Skins(body).Select(s => s.sharedMesh).ToArray(); var sharedVertices = shared.Select(m => m.vertices).ToArray();
                body.ApplyShape(new Dictionary<string, float>(), new Dictionary<string, float>()); var deformer = ShapeDeformer.For(body); deformer.ApplyNow();
                Assert.AreEqual(0, deformer.Copies, "the default shape keeps the shared mesh");
                var (fat, face) = Shape(("bodyFat", 100f), ("belly", 100f), ("noseWidth", 100f));
                body.ApplyShape(fat, face); deformer.ApplyNow();
                Assert.Greater(deformer.Copies, 0, "a shape of their own"); Assert.IsTrue(Skins(body).Any(s => !shared.Contains(s.sharedMesh)));
                Assert.IsTrue(Skins(b.Result).All(s => shared.Contains(s.sharedMesh)), "the other person keeps the shared mesh");
                for (var i = 0; i < shared.Length; i++) Assert.IsTrue(shared[i].vertices.SequenceEqual(sharedVertices[i]), "the shared mesh is never written");
                var moved = Skins(body).Sum(s => { var orig = shared.First(m => m.vertexCount == s.sharedMesh.vertexCount && s.sharedMesh.name.StartsWith(m.name)); var now = s.sharedMesh.vertices; var was = orig.vertices; return Enumerable.Range(0, now.Length).Count(i => (now[i] - was[i]).sqrMagnitude > 1e-10f); });
                Assert.Greater(moved, 500, "the fat, the belly and the nose moved vertices");
                body.ApplyShape(new Dictionary<string, float>(), new Dictionary<string, float>()); deformer.ApplyNow();
                Assert.AreEqual(0, deformer.Copies); Assert.IsTrue(Skins(body).All(s => shared.Contains(s.sharedMesh)), "back to the shared mesh");
            }
            finally { Object.DestroyImmediate(parent); Object.DestroyImmediate(other); }
        }

        [UnityTest]
        public IEnumerator TheBellyGoesForwardAndTheNoseGetsWider()
        {
            yield return Man(); var parent = new GameObject("shape");
            try
            {
                var creating = SkeletalBody.CreateAsync(parent.transform, _man); yield return Done(creating); var body = creating.Result; var deformer = ShapeDeformer.For(body); var marks = deformer.Landmarks;
                Vector3[] Surface() => Skins(body).SelectMany(s => body.RestPositions(s)).ToArray();
                var rest = Surface(); var toLocal = (System.Func<Vector3, System.Numerics.Vector3>)(v => marks.ToLocal(new System.Numerics.Vector3(v.x, v.y, v.z)));
                float Front(Vector3[] at, float y0, float y1) => at.Select(toLocal).Where(l => l.Y > y0 && l.Y < y1 && System.Math.Abs(l.X) < .05f).Select(l => l.Z).DefaultIfEmpty(0f).Max();
                float Width(Vector3[] at, System.Numerics.Vector3 near, float r) { var picked = Enumerable.Range(0, rest.Length).Where(i => System.Numerics.Vector3.Distance(toLocal(rest[i]), near) < r).ToList(); return picked.Count == 0 ? 0f : picked.Average(i => System.Math.Abs(toLocal(at[i]).X - near.X)); }   // how far from the middle of the face the same vertices are
                var hips = marks.Points["hips"].Y; var chest = marks.Points["chest"].Y; var nose = marks.Points["nose"];
                var bellyBefore = Front(rest, hips, chest); var noseBefore = Width(rest, nose, .012f);
                var (b, f) = Shape(("belly", 100f), ("noseWidth", 100f)); body.ApplyShape(b, f); deformer.ApplyNow();
                var now = Surface(); var bellyAfter = Front(now, hips, chest); var noseAfter = Width(now, nose, .012f);
                Debug.Log($"[shape] belly front {bellyBefore:0.0000}→{bellyAfter:0.0000} of the height; nose width {noseBefore:0.0000}→{noseAfter:0.0000}");
                Assert.Greater(bellyAfter - bellyBefore, .01f, "the belly at 100 comes forward at least 1.8 cm");
                Assert.Greater(noseAfter, noseBefore * 1.08f, "the nose at 100 is wider");
            }
            finally { Object.DestroyImmediate(parent); }
        }

        [UnityTest]
        public IEnumerator BoneControlsLengthenTheNeckGrowTheHandsAndLiftTheBody()
        {
            yield return Man(); var parent = new GameObject("shape");
            try
            {
                var creating = SkeletalBody.CreateAsync(parent.transform, _man); yield return Done(creating); var body = creating.Result;
                body.ApplyShape(new Dictionary<string, float>()); var head = body.BoneOf("head").position.y; var hand = body.BoneOf("hand_l").lossyScale.x; var root = body.transform.position.y;
                var (b, f) = Shape(("neckLength", 100f), ("handSize", 100f), ("hover", 100f)); body.ApplyShape(b, f);
                Assert.Greater(body.BoneOf("head").position.y - (body.transform.position.y - root), head + .01f, "a longer neck raises the head");
                Assert.Greater(body.BoneOf("hand_l").lossyScale.x, hand * 1.15f, "bigger hands");
                Assert.Greater(body.transform.position.y, root + .1f, "hover lifts the body");
                body.ApplyShape(new Dictionary<string, float>()); Assert.AreEqual(head, body.BoneOf("head").position.y, .001f, "the default brings everything back");
            }
            finally { Object.DestroyImmediate(parent); }
        }

        [UnityTest]
        public IEnumerator AGarmentOnTheBodyTakesTheShapeToo()
        {
            var parent = new GameObject("shape"); var garment = new GameObject("garment");
            try
            {
                var bodyImport = new GLTFast.GltfImport(deferAgent: new GLTFast.UninterruptedDeferAgent()); var bodyLoad = bodyImport.LoadGltfBinary(HumanoidTemplate.Build()); yield return Done(bodyLoad);
                var creating = SkeletalBody.CreateAsync(parent.transform, bodyImport); yield return Done(creating); var body = creating.Result;
                var import = new GLTFast.GltfImport(deferAgent: new GLTFast.UninterruptedDeferAgent()); var load = import.LoadGltfBinary(WearableTemplate.Clothing("shirt", WearableTemplate.ShirtBones)); yield return Done(load);
                var placing = import.InstantiateMainSceneAsync(garment.transform); yield return Done(placing);
                var skin = garment.GetComponentsInChildren<SkinnedMeshRenderer>().Single(); Assert.IsTrue(AvatarWardrobe.Bind(new[] { skin }, body, garment.transform)); garment.transform.SetParent(body.Content, false);
                var deformer = ShapeDeformer.For(body); deformer.Rescan(); var before = skin.sharedMesh.vertices;
                var (b, f) = Shape(("bodyFat", 100f)); body.ApplyShape(b, f); deformer.ApplyNow();
                Assert.GreaterOrEqual(deformer.Meshes, 2, "the body and the shirt");
                var after = skin.sharedMesh.vertices; Assert.IsTrue(Enumerable.Range(0, after.Length).Any(i => (after[i] - before[i]).sqrMagnitude > 1e-8f), "the shirt follows the fat body");
                body.ApplyShape(new Dictionary<string, float>()); deformer.ApplyNow();
                var back = skin.sharedMesh.vertices; Assert.IsTrue(Enumerable.Range(0, back.Length).All(i => (back[i] - before[i]).sqrMagnitude < 1e-10f), "and comes back with the default");
            }
            finally { Object.DestroyImmediate(parent); Object.DestroyImmediate(garment); }
        }

        [UnityTest]
        public IEnumerator EveryControlAtOnceIsAppliedQuickly()
        {
            yield return Man(); var parent = new GameObject("shape");
            try
            {
                var creating = SkeletalBody.CreateAsync(parent.transform, _man); yield return Done(creating); var body = creating.Result; var deformer = ShapeDeformer.For(body);
                var all = ShapeCatalog.All.Select(p => (p.Key, 90f)).ToArray(); var (b, f) = Shape(all);
                var watch = System.Diagnostics.Stopwatch.StartNew(); body.ApplyShape(b, f); deformer.ApplyNow(); var first = watch.Elapsed.TotalMilliseconds;   // the fields of the man are computed once (then shared)
                var times = new List<double>();
                for (var i = 0; i < 10; i++) { var (bi, fi) = Shape(ShapeCatalog.All.Select(p => (p.Key, 20f + i * 6f)).ToArray()); watch.Restart(); body.ApplyShape(bi, fi); deformer.ApplyNow(); times.Add(watch.Elapsed.TotalMilliseconds); }
                times.Sort(); var median = times[times.Count / 2];
                Debug.Log($"[shape] all {ShapeCatalog.All.Count} controls: first {first:0} ms (fields), then median {median:0.0} ms per change ({deformer.Meshes} meshes)");
                Assert.Less(median, 25.0, "a change of every slider rewrites the man in a frame's budget");
            }
            finally { Object.DestroyImmediate(parent); }
        }
    

        [UnityTest]
        public IEnumerator ABodyWithItsOwnBlendShapeGrowsByItAndShrinksByTheField()
        {
            yield return Man(); var parent = new GameObject("shape");
            try
            {
                var creating = SkeletalBody.CreateAsync(parent.transform, _man); yield return Done(creating); var body = creating.Result;
                // the biggest skin of the man, given a "Breast_Size" sculpt of its own the way an imported body would bring one (all vertices forward by 3 cm)
                var skin = Skins(body).OrderByDescending(s => s.sharedMesh.vertexCount).First(); var sculpted = Object.Instantiate(skin.sharedMesh); sculpted.name = "imported body";
                var deltas = Enumerable.Repeat(new Vector3(0f, 0f, .03f), sculpted.vertexCount).ToArray(); sculpted.AddBlendShapeFrame("Body_Breast_Size", 100f, deltas, null, null); skin.sharedMesh = sculpted;
                var deformer = ShapeDeformer.For(body);
                var report = deformer.Compatibility(false);
                Assert.AreEqual(ShapeAdapters.WithBlendShapes, report.Adapter); Assert.AreEqual(ShapeRoute.BlendShape, report.Routes["breast"]); Assert.AreEqual(ShapeRoute.Field, report.Routes["bodyFat"]);
                Assert.AreEqual(ShapeRoute.Bone, report.Routes["legs"]); CollectionAssert.Contains(report.BlendShapes, "Body_Breast_Size"); Assert.IsEmpty(report.MissingBones);
                var index = sculpted.GetBlendShapeIndex("Body_Breast_Size");
                var big = Shape(("breast", 100f)); deformer.Set(ShapeCatalog.Strengths(big.Body, big.Face)); deformer.ApplyNow();
                Assert.AreEqual(100f, skin.GetBlendShapeWeight(index), .01f, "the artist's sculpt"); Assert.AreSame(sculpted, skin.sharedMesh, "no field, no copy");
                var small = Shape(("breast", 0f)); deformer.Set(ShapeCatalog.Strengths(small.Body, small.Face)); deformer.ApplyNow();
                Assert.AreEqual(0f, skin.GetBlendShapeWeight(index), .01f); Assert.AreNotSame(sculpted, skin.sharedMesh, "shrinking goes through the field, on a copy");
                deformer.Set(new Dictionary<string, float>()); deformer.ApplyNow(); Assert.AreSame(sculpted, skin.sharedMesh); Assert.AreEqual(0f, skin.GetBlendShapeWeight(index), .01f);
                Assert.AreEqual(ShapeAdapters.LifeVerseMan, ShapeDeformer.For(body).Compatibility(true).Adapter);
                Object.DestroyImmediate(sculpted);
            }
            finally { Object.DestroyImmediate(parent); }
        }
    }
}
