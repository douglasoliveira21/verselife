using System;
using System.Linq;
using System.Text.Json.Nodes;
using LifeVerse.Unity.UI;
using LifeVerse.Unity.World;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>Phase 5 of the edit mode: several faces at once, the picture turned and mirrored per face, copy and paste, and "Restaurar original".</summary>
    public sealed class SurfacePanelTests
    {
        private GameObject _host; private WorldObjects _objects; private WorldClient _client; private IslandEntryClient _api; private BuildEditor _editor;

        [SetUp]
        public void Make()
        {
            _host = new GameObject("surface test"); _objects = _host.AddComponent<WorldObjects>(); _client = _host.AddComponent<WorldClient>(); _client.Objects = _objects;
            _api = new IslandEntryClient("http://127.0.0.1:9"); _editor = new BuildEditor(new ApiContext { Api = _api }, () => _client, () => null, () => Vector3.zero, () => null);
        }

        [TearDown]
        public void Clean() { Object.DestroyImmediate(_host); _api.Dispose(); }

        private Guid Cube(string material = "{}", float x = 0f)
        {
            var id = Guid.NewGuid(); var quoted = "\"" + material.Replace("\"", "\\\"") + "\"";
            Assert.IsTrue(_objects.ApplyOperation("{\"operation\":\"create\",\"objectState\":{\"id\":\"" + id + "\",\"primitiveType\":\"cube\",\"materialJson\":" + quoted + ",\"positionX\":" + x.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + ",\"positionY\":1,\"positionZ\":0,\"scaleX\":1,\"scaleY\":1,\"scaleZ\":1,\"revision\":1}}"));
            return id;
        }

        private static JsonObject Json(string text) => (JsonObject)JsonNode.Parse(text);
        private static int IndexOf(JsonObject m, int face) => ((JsonArray)m["faces"]).OfType<JsonObject>().Count(e => e["index"].GetValue<int>() == face);

        [Test]
        public void ShiftChoosesSeveralFacesAndTheyLightUpTogether()
        {
            var id = Cube(); var other = Cube(x: 3f); _editor.Select(new[] { id });
            _editor.ChooseFace(id, 0, false); _editor.ChooseFace(id, 2, true);
            CollectionAssert.AreEqual(new[] { 0, 2 }, _editor.PickedFaces, "Shift adds a face"); Assert.AreEqual(2, _editor.PickedFace, "the window shows the one chosen last");
            _editor.ChooseFace(id, 2, true); CollectionAssert.AreEqual(new[] { 0 }, _editor.PickedFaces, "Shift on a chosen face takes it off");
            _editor.ChooseFace(id, 3, true); _editor.ChooseFace(id, 5, false); CollectionAssert.AreEqual(new[] { 5 }, _editor.PickedFaces, "a click without Shift starts again");
            _editor.ChooseFace(id, 1, true); _editor.ChooseFace(other, 4, true); CollectionAssert.AreEqual(new[] { 4 }, _editor.PickedFaces, "the faces are of one object: another object starts again");
            _editor.Select(new[] { id }); Assert.IsEmpty(_editor.PickedFaces, "the object of the faces is no longer selected");

            var mesh = _objects.ViewOf(id).GetComponent<MeshFilter>().sharedMesh; var ids = _objects.FacesOf(id); int Triangles(int face) => mesh.GetTriangles(Array.IndexOf(ids, face)).Length / 3;
            _objects.ShowFaces(id, new[] { 0, 2, 4 }); Assert.AreEqual(Triangles(0) + Triangles(2) + Triangles(4), _objects.FaceMarkTriangles, "the three faces light up together, and nothing else");
            _objects.ShowFaces(id, new[] { 1 }); Assert.AreEqual(Triangles(1), _objects.FaceMarkTriangles); _objects.HideFace(); Assert.IsFalse(_objects.FaceShown);
        }

        [Test]
        public void EveryFaceCanBeChosenAtOnceAndALookBeyondTheLimitsIsCaughtBeforeSending()
        {
            Assert.IsFalse(_editor.ChooseAllFaces(), "nothing selected, nothing to choose");
            var id = Cube(); _editor.Select(new[] { id });
            Assert.IsTrue(_editor.ChooseAllFaces()); CollectionAssert.AreEquivalent(_objects.FacesOf(id), _editor.PickedFaces, "every face of the cube, so one change reaches them all");
            Assert.GreaterOrEqual(_editor.PickedFaces.Count, 6);

            Assert.IsNull(LifeVerse.Shared.Building.MaterialLimits.Problem("{\"color\":\"#FFFFFF\",\"faces\":[{\"index\":0,\"uvRotation\":90,\"flipU\":true}]}"));
            var many = "{\"faces\":[" + string.Join(",", Enumerable.Range(0, LifeVerse.Shared.Building.MaterialLimits.MaxFaces + 1).Select(i => "{\"index\":" + i + "}")) + "]}";
            StringAssert.Contains("faces", LifeVerse.Shared.Building.MaterialLimits.Problem(many), "the reason names the faces");
            Assert.IsNotNull(LifeVerse.Shared.Building.MaterialLimits.Problem("{\"n\":\"" + new string('x', LifeVerse.Shared.Building.MaterialLimits.MaxChars) + "\"}"), "too long for the island");
        }

        [Test]
        public void ANodeTriedOnTheThrowawayCopyCanStillGoIntoTheRealEdit()
        {
            // EditMaterial tries a change (like "media") on a copy before sending, then runs it again on the real state
            var media = Json("{\"url\":\"https://example.com/a.mp4\",\"face\":0}");
            var tried = Json("{\"color\":\"#FFFFFF\"}"); tried["media"] = media; tried.Clear();
            var real = Json("{\"color\":\"#FFFFFF\"}"); Assert.DoesNotThrow(() => real["media"] = media, "emptying the copy frees the node");
            StringAssert.Contains("a.mp4", real.ToJsonString());
        }

        [Test]
        public void AChangeGoesToEveryChosenFaceAndOnlyToThem()
        {
            var m = Json("{\"color\":\"#FFFFFF\",\"faces\":[{\"index\":1,\"color\":\"#00FF00\"}]}");
            BuildWindow.EditFaces(m, new[] { 0, 2, 2 }, e => e["uvRotation"] = 90);
            var faces = (JsonArray)m["faces"]; Assert.AreEqual(3, faces.Count, "one entry per face, the same face once");
            Assert.AreEqual(90, faces.OfType<JsonObject>().First(e => e["index"].GetValue<int>() == 2)["uvRotation"].GetValue<int>());
            Assert.IsNull(faces.OfType<JsonObject>().First(e => e["index"].GetValue<int>() == 1)["uvRotation"], "the face that was not chosen is untouched");
            Assert.AreEqual("#FFFFFF", m["color"].GetValue<string>(), "and so is the object");
            BuildWindow.DropFaces(m, new[] { 0, 2 }); Assert.AreEqual(1, ((JsonArray)m["faces"]).Count); BuildWindow.DropFaces(m, new[] { 1 }); Assert.IsNull(m["faces"], "no empty list is left behind");
        }

        [Test]
        public void CopyKeepsTheLookOfTheFaceAndPasteMakesAnotherTheSame()
        {
            var source = Json("{\"builtin\":\"bricks\",\"uvRepeatX\":2,\"roughness\":0.3,\"color\":\"#336699\",\"faces\":[{\"index\":3,\"flipU\":true,\"uvRotation\":45,\"color\":\"#FF0000\",\"transparency\":0.5}]}");
            var look = BuildWindow.SurfaceOf(source, 3);
            Assert.AreEqual("bricks", look["builtin"].GetValue<string>(), "what the face shows: the object's picture"); Assert.IsTrue(look["flipU"].GetValue<bool>(), "with the face's own mirror on top");
            Assert.AreEqual("#FF0000", look["color"].GetValue<string>());
            var picture = BuildWindow.Kept(look, false); var colour = BuildWindow.Kept(look, true);
            CollectionAssert.AreEquivalent(new[] { "builtin", "uvRepeatX", "roughness", "flipU", "uvRotation" }, picture.Select(p => p.Key), "the picture and how it lies");
            CollectionAssert.AreEquivalent(new[] { "color", "transparency" }, colour.Select(p => p.Key), "the colour");

            // pasted on a face of another object: those settings become exactly the copied ones, the rest stays
            var target = Json("{\"faces\":[{\"index\":5,\"texture\":\"" + Guid.NewGuid() + "\",\"uvRepeatY\":4,\"color\":\"#00FF00\"}]}");
            BuildWindow.EditFaces(target, new[] { 5 }, e => BuildWindow.Paste(e, picture, false));
            var entry = ((JsonArray)target["faces"]).OfType<JsonObject>().Single();
            Assert.IsNull(entry["texture"], "its own picture gives way to the copied one"); Assert.IsNull(entry["uvRepeatY"]); Assert.AreEqual("bricks", entry["builtin"].GetValue<string>()); Assert.AreEqual(45, entry["uvRotation"].GetValue<double>(), 1e-6);
            Assert.AreEqual("#00FF00", entry["color"].GetValue<string>(), "pasting a picture leaves the colour");
            BuildWindow.Paste(entry, colour, true); Assert.AreEqual("#FF0000", entry["color"].GetValue<string>()); Assert.AreEqual(.5, entry["transparency"].GetValue<double>(), 1e-6);
        }

        [Test]
        public void RestoreOriginalTakesOffTheLookAndKeepsTheRest()
        {
            var m = Json("{\"color\":\"#FF0000\",\"texture\":\"" + Guid.NewGuid() + "\",\"uvRotation\":30,\"flipV\":true,\"light\":{\"energy\":2,\"range\":8},\"media\":{\"type\":\"image\",\"url\":\"https://example.com/a.png\"},\"animation\":{\"speed\":1},"
                + "\"faces\":[{\"index\":1000,\"color\":\"#00FF00\"},{\"index\":2003,\"roughness\":0.1}]}");
            BuildWindow.Restore(m, new[] { 2003 });
            Assert.AreEqual(1, ((JsonArray)m["faces"]).Count, "with faces chosen: only those go back"); Assert.AreEqual(1, IndexOf(m, 1000)); Assert.AreEqual("#FF0000", m["color"].GetValue<string>());
            BuildWindow.Restore(m, Array.Empty<int>());
            foreach (var key in WorldObjects.SurfaceKeys) Assert.IsNull(m[key], key + " is gone");
            Assert.IsNull(m["faces"]); Assert.IsNotNull(m["light"], "the light stays"); Assert.IsNotNull(m["media"], "the media stays"); Assert.IsNotNull(m["animation"], "the animation stays");
        }

        [Test]
        public void APictureIsMirroredAndTurnedOnOneFaceOfAPrimitive()
        {
            var plain = Cube("{\"builtin\":\"checker\"}");
            var id = Cube("{\"builtin\":\"checker\",\"faces\":[{\"index\":2,\"flipU\":true,\"uvRepeatX\":2},{\"index\":3,\"uvRotation\":90}]}", 3f);
            var faces = _objects.FacesOf(id); int Slot(int face) => Array.IndexOf(faces, face); Assert.GreaterOrEqual(Slot(3), 0);
            var materials = _objects.ViewOf(id).GetComponent<MeshRenderer>().sharedMaterials;
            Assert.AreEqual(new Vector2(-2f, 1f), materials[Slot(2)].GetTextureScale("_BaseColorMap"), "mirrored across: the repeat runs backwards");
            Assert.AreEqual(new Vector2(2f, 0f), materials[Slot(2)].GetTextureOffset("_BaseColorMap"), "from the other edge, so the picture covers the same area");
            Assert.AreEqual(Vector2.one, materials[Slot(1)].GetTextureScale("_BaseColorMap"), "the other faces are as before");

            var before = _objects.ViewOf(plain).GetComponent<MeshFilter>().sharedMesh; var after = _objects.ViewOf(id).GetComponent<MeshFilter>().sharedMesh;
            Assert.AreNotSame(before, after, "a mesh of its own for the turned picture"); Assert.AreEqual(before.vertexCount, after.vertexCount);
            var turned = after.GetTriangles(Slot(3)).Distinct().ToArray(); var uv0 = before.uv; var uv1 = after.uv;
            var min = turned.Aggregate(uv0[turned[0]], (a, i) => Vector2.Min(a, uv0[i])); var max = turned.Aggregate(uv0[turned[0]], (a, i) => Vector2.Max(a, uv0[i])); var centre = (min + max) / 2f;
            foreach (var i in turned) { var d = uv0[i] - centre; var expected = centre + new Vector2(d.y, -d.x); Assert.Less((uv1[i] - expected).magnitude, 1e-4f, "a quarter turn around the middle of the face"); }
            foreach (var i in after.GetTriangles(Slot(2)).Distinct()) Assert.AreEqual(uv0[i], uv1[i], "the faces that are not turned keep their coordinates");
            // the cube that is not turned keeps the shared mesh, and turning back to 0 gives it again
            Assert.IsTrue(_objects.ApplyOperation("{\"operation\":\"update\",\"objectState\":{\"id\":\"" + id + "\",\"primitiveType\":\"cube\",\"materialJson\":\"{\\\"builtin\\\":\\\"checker\\\",\\\"faces\\\":[{\\\"index\\\":3,\\\"uvRotation\\\":0}]}\",\"positionX\":3,\"positionY\":1,\"positionZ\":0,\"scaleX\":1,\"scaleY\":1,\"scaleZ\":1,\"revision\":2}}"));
            Assert.AreSame(before, _objects.ViewOf(id).GetComponent<MeshFilter>().sharedMesh);
        }
    }
}
