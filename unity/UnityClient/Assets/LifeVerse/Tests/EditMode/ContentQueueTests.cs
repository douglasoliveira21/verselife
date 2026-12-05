using System;
using LifeVerse.Unity.World;
using NUnit.Framework;
using UnityEngine;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>The order the island is filled in (LIRSS): the classes P0 to P3, and the queue of objects drawn a few per frame.</summary>
    public sealed class ContentQueueTests
    {
        private static ContentPriority.Facts At(float distance, float radius = .5f, bool inView = true) => new ContentPriority.Facts { CameraDistance = distance, FocusDistance = distance, Radius = radius, InView = inView, Cached = true };

        [Test]
        public void TheClassesFollowNearnessSizeOnScreenAndUse()
        {
            Assert.AreEqual(ContentClass.P0, ContentPriority.ClassOf(At(3f)), "beside the person");
            var far = At(300f); far.Pinned = true; Assert.AreEqual(ContentClass.P0, ContentPriority.ClassOf(far), "selected, wherever it is");
            Assert.AreEqual(ContentClass.P1, ContentPriority.ClassOf(At(30f, 5f)), "a house in view");
            var seat = At(60f, .4f); seat.Interactive = true; Assert.AreEqual(ContentClass.P1, ContentPriority.ClassOf(seat), "a seat that can be used, in view");
            Assert.AreEqual(ContentClass.P2, ContentPriority.ClassOf(At(60f, .4f)), "a small thing in view");
            Assert.AreEqual(ContentClass.P3, ContentPriority.ClassOf(At(200f, .3f)), "a pebble far away");
            Assert.AreEqual(ContentClass.P3, ContentPriority.ClassOf(At(100f, 5f, false)), "behind the camera, far");
            Assert.Less(ContentPriority.Score(At(20f, 2f)), ContentPriority.Score(At(20f, .2f)), "larger on screen goes first");
            var download = At(30f, 5f); download.Cached = false; download.DownloadMb = 40f; Assert.Less(ContentPriority.Score(At(30f, 5f)), ContentPriority.Score(download), "what is already here goes before a download of the same class");
            Assert.That(ContentPriority.ScreenShare(1f, 10f, 60f), Is.EqualTo(1f / (10f * Mathf.Tan(30f * Mathf.Deg2Rad))).Within(1e-4f));
        }

        [Test]
        public void EnteringKnowsEveryObjectAndDrawsThemAFewAtATimeNearestFirst()
        {
            var host = new GameObject("queue test"); var camera = new GameObject("eye").AddComponent<Camera>();
            try
            {
                var objects = host.AddComponent<WorldObjects>(); camera.transform.position = Vector3.zero; camera.transform.forward = Vector3.forward;
                var near = Guid.NewGuid(); var far = Guid.NewGuid(); var list = "[";
                for (var i = 0; i < 300; i++) list += (i > 0 ? "," : "") + "{\"id\":\"" + (i == 0 ? far : i == 1 ? near : Guid.NewGuid()) + "\",\"primitiveType\":\"cube\",\"materialJson\":\"{\\\"color\\\":\\\"#336699\\\"}\",\"positionX\":0,\"positionY\":0,\"positionZ\":" + (i == 0 ? -500 : i == 1 ? -4 : -(40 + i)) + "}";
                Assert.AreEqual(300, objects.Load(list + "]"));
                Assert.AreEqual(300, objects.Count); Assert.AreEqual(300, objects.PendingCount, "known, not drawn yet");
                Assert.IsNotNull(objects.StateOf(far));
                WorldObjects.BuildMilliseconds = .5f; objects.DrainQueue(camera, .02f);
                Assert.IsFalse(objects.IsPending(near), "the nearest is drawn in the first frame"); Assert.IsTrue(objects.IsPending(far), "the farthest waits");
                Assert.Less(objects.PendingCount, 300); Assert.Greater(objects.PendingCount, 0, "not everything in one frame");
                Assert.IsNotNull(objects.ViewOf(far).GetComponent<MeshFilter>().sharedMesh, "asking for an object draws it on the spot"); Assert.IsFalse(objects.IsPending(far));
                objects.BuildPending(); Assert.AreEqual(0, objects.PendingCount);
            }
            finally { WorldObjects.BuildMilliseconds = 4f; UnityEngine.Object.DestroyImmediate(host); UnityEngine.Object.DestroyImmediate(camera.gameObject); }
        }

        [Test]
        public void FacesThatLookTheSameShareOneMaterialAndOneDraw()
        {
            var host = new GameObject("faces test");
            try
            {
                var objects = host.AddComponent<WorldObjects>(); var a = Guid.NewGuid(); var b = Guid.NewGuid(); var painted = Guid.NewGuid();
                objects.Load("[{\"id\":\"" + a + "\",\"primitiveType\":\"cube\",\"materialJson\":\"{\\\"color\\\":\\\"#336699\\\"}\"},"
                    + "{\"id\":\"" + b + "\",\"primitiveType\":\"cube\",\"materialJson\":\"{ \\\"roughness\\\": 0.7, \\\"color\\\": \\\"#336699\\\" }\"},"
                    + "{\"id\":\"" + painted + "\",\"primitiveType\":\"cube\",\"materialJson\":\"{\\\"color\\\":\\\"#336699\\\",\\\"faces\\\":[{\\\"index\\\":0,\\\"color\\\":\\\"#FF0000\\\"}]}\"}]");
                var ra = objects.ViewOf(a).GetComponent<MeshRenderer>(); var rb = objects.ViewOf(b).GetComponent<MeshRenderer>(); var rp = objects.ViewOf(painted).GetComponent<MeshRenderer>();
                Assert.AreEqual(1, ra.sharedMaterials.Length, "six equal faces: one material"); Assert.AreEqual(1, objects.ViewOf(a).GetComponent<MeshFilter>().sharedMesh.subMeshCount);
                Assert.AreSame(ra.sharedMaterial, rb.sharedMaterial, "the same look written another way is the same material");
                Assert.AreEqual(6, rp.sharedMaterials.Length, "a face painted apart keeps its faces"); Assert.AreSame(ra.sharedMaterial, rp.sharedMaterials[1]);
                Assert.AreEqual(6, objects.FacesOf(a).Length, "the faces can still be chosen on a joined object");
                Assert.IsTrue(objects.PickFace(a, new Ray(objects.ViewOf(a).transform.position + new Vector3(0f, 3f, 0f), Vector3.down), out var top) && top >= 0, "and picked");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }
    }
}
