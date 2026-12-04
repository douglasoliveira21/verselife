using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using LifeVerse.Unity.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>
    /// Phase 4 of the edit mode: faces of imported models. The test model is a real .glb read by glTFast the way the game reads it:
    /// a "table" whose four legs are one mesh with one material and a picture (four islands of one part), and a block with two materials (two parts).
    /// </summary>
    public sealed class ModelFacesTests
    {
        private GameObject _host; private WorldObjects _objects; private GLTFast.UninterruptedDeferAgent _agent; private Guid _id; private readonly Guid _asset = Guid.NewGuid();
        private static readonly float[] Legs = { -3f, -1f, 1f, 3f };
        private static readonly Color BlockColour = new Color(.2f, .4f, .8f, 1f);

        [SetUp]
        public void Make()
        {
            _agent = new GLTFast.UninterruptedDeferAgent(); GLTFast.GltfImport.SetDefaultDeferAgent(_agent);
            _host = new GameObject("model faces test"); _objects = _host.AddComponent<WorldObjects>(); var bytes = Glb(); _objects.AssetLoader = _ => Task.FromResult(bytes);
            _id = Guid.NewGuid();
        }

        [TearDown]
        public void Clean() { Object.DestroyImmediate(_host); GLTFast.GltfImport.UnsetDefaultDeferAgent(_agent); }

        private string State(string material, int revision, string operation = "create") =>
            "{\"operation\":\"" + operation + "\",\"objectState\":{\"id\":\"" + _id + "\",\"primitiveType\":\"mesh\",\"geometryJson\":" + Quote("{\"assetId\":\"" + _asset + "\"}") + ",\"materialJson\":" + Quote(material)
            + ",\"positionX\":0,\"positionY\":1,\"positionZ\":0,\"scaleX\":1,\"scaleY\":1,\"scaleZ\":1,\"revision\":" + revision + "}}";
        private static string Quote(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

        private IEnumerator Loaded(string material = "{}")
        {
            Assert.IsTrue(_objects.ApplyOperation(State(material, 1)));
            var clock = System.Diagnostics.Stopwatch.StartNew(); while (!_objects.ModelLoadedOf(_id) && clock.Elapsed.TotalSeconds < 60) yield return null;
            Assert.IsTrue(_objects.ModelLoadedOf(_id), "the model loaded");
        }

        private int _revision = 1;
        private void Paint(string material) => Assert.IsTrue(_objects.ApplyOperation(State(material, ++_revision, "update")));

        private Transform Model => _objects.ViewOf(_id).transform.Find("Model");
        private MeshFilter[] Filters => Model.GetComponentsInChildren<MeshFilter>(true).Where(f => f.name != "Face mark").ToArray();
        private MeshFilter Legs4 => Filters.First(f => f.sharedMesh.vertexCount >= 32 || f.sharedMesh.name.Contains("(faces)"));
        private MeshFilter Block => Filters.First(f => f != Legs4);

        [UnityTest]
        public IEnumerator AModelIsCutIntoPartsAndTheIslandsOfEachPart()
        {
            yield return Loaded();
            var faces = _objects.FacesOf(_id);
            CollectionAssert.IsSubsetOf(new[] { 1001, 1002, 1003, 1004 }, faces, "the four legs of one mesh and one material are four faces: " + string.Join(",", faces));
            Assert.AreEqual(6, faces.Length, "and the block's two materials are two more: " + string.Join(",", faces));
            Assert.IsTrue(faces.Where(f => f >= 2000).All(f => WorldObjects.IslandOf(f) == 0), "a block in one piece is one face per material");
            // a seam (the same corner written twice) does not cut an island in two
            var seam = new[] { new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 1, 0), new Vector3(1, 0, 0), new Vector3(1, 1, 0), new Vector3(0, 1, 0) };
            Assert.AreEqual(1, WorldObjects.IslandsOf(seam, new[] { 0, 1, 2, 3, 4, 5 }).Count);
            Assert.AreEqual(2, WorldObjects.IslandsOf(seam.Concat(new[] { new Vector3(5, 5, 5), new Vector3(6, 5, 5), new Vector3(5, 6, 5) }).ToArray(), new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8 }).Count);
        }

        [UnityTest]
        public IEnumerator OneLegIsPaintedAloneAndTheFileIsLeftAsItWas()
        {
            yield return Loaded();
            var model = Model.gameObject; var loads = _objects.ModelsLoaded; var original = Legs4.sharedMesh; var originalTriangles = original.GetTriangles(0).Length;
            var originalMaterial = Legs4.GetComponent<MeshRenderer>().sharedMaterials[0]; var picture = originalMaterial.HasProperty("baseColorTexture") ? originalMaterial.GetTexture("baseColorTexture") : originalMaterial.GetTexture("_BaseColorMap"); Assert.IsNotNull(picture, "the legs have a picture in the file");
            Paint("{\"faces\":[{\"index\":1002,\"color\":\"#FF0000\"}]}");
            Assert.AreSame(model, Model.gameObject, "not read again: painted on the model already there"); Assert.AreEqual(loads, _objects.ModelsLoaded);
            var mesh = Legs4.sharedMesh; Assert.AreNotSame(original, mesh, "a copy of the mesh"); Assert.AreEqual(originalTriangles, original.GetTriangles(0).Length, "the mesh of the file is untouched");
            Assert.AreEqual(original.subMeshCount + 1, mesh.subMeshCount, "the leg has a slot of its own");
            Assert.AreEqual(36, mesh.GetTriangles(mesh.subMeshCount - 1).Length, "one leg: twelve triangles"); Assert.AreEqual(originalTriangles - 36, mesh.GetTriangles(0).Length, "the other three stay together");
            var materials = Legs4.GetComponent<MeshRenderer>().sharedMaterials; Assert.AreSame(originalMaterial, materials[0], "the other legs keep the file's material");
            var red = materials[materials.Length - 1]; Assert.AreEqual(Color.red.r, red.GetColor("_BaseColor").r, .01f); Assert.AreEqual(0f, red.GetColor("_BaseColor").g, .01f);
            Assert.AreSame(picture, red.GetTexture("_BaseColorMap"), "the leg keeps the file's picture, tinted");
            Assert.AreEqual(1, _objects.ModelFacesPainted);
            // painting it again with the same thing changes nothing; taking the paint off puts the file's mesh and material back
            Paint("{\"faces\":[{\"index\":1002,\"color\":\"#FF0000\"}]}"); Assert.AreSame(mesh, Legs4.sharedMesh);
            Paint("{}");
            Assert.AreSame(original, Legs4.sharedMesh, "the original mesh is back"); Assert.AreSame(originalMaterial, Legs4.GetComponent<MeshRenderer>().sharedMaterials[0]); Assert.AreEqual(1, Legs4.GetComponent<MeshRenderer>().sharedMaterials.Length);
            Assert.IsTrue(mesh == null, "the copy is gone");
        }

        [UnityTest]
        public IEnumerator TheWholeObjectAPartAndAnIslandLayerLikeTheFacesOfAPrimitive()
        {
            yield return Loaded();
            var blockOriginal = Block.GetComponent<MeshRenderer>().sharedMaterials.ToArray();
            Color Own(Material m) => m.HasProperty("baseColorFactor") ? m.GetColor("baseColorFactor") : m.GetColor("_BaseColor");
            var fileBlue = Own(blockOriginal[blockOriginal.Length - 1]).b; Assert.Greater(fileBlue, .7f, "the block's own colour in the file");
            // the object: rougher everywhere; part 2000 green; one leg red and repeated twice
            Paint("{\"roughness\":0.9,\"faces\":[{\"index\":2000,\"color\":\"#00FF00\"},{\"index\":1003,\"color\":\"#FF0000\",\"uvRepeatX\":2,\"uvRepeatY\":2}]}");
            var legs = Legs4.GetComponent<MeshRenderer>().sharedMaterials; var block = Block.GetComponent<MeshRenderer>().sharedMaterials;
            foreach (var m in legs.Concat(block)) { Assert.AreEqual("Model face", m.name, "every part is painted by the object's look"); Assert.AreEqual(.1f, m.GetFloat("_Smoothness"), .01f, "rough everywhere"); }
            Assert.AreEqual(1f, block[0].GetColor("_BaseColor").g, .01f, "part 2000 green");
            var other = block.Length > 1 ? block[1] : null; if (other != null) Assert.AreEqual(fileBlue, other.GetColor("_BaseColor").b, .01f, "the part without a colour keeps the file's colour");
            var leg = legs[legs.Length - 1]; Assert.AreEqual(1f, leg.GetColor("_BaseColor").r, .01f); Assert.AreEqual(new Vector2(2f, 2f), leg.GetTextureScale("_BaseColorMap"), "the picture repeated on that leg only");
            Assert.AreEqual(Vector2.one, legs[0].GetTextureScale("_BaseColorMap"), "not on the others");
            Assert.AreEqual(3 + 1, _objects.ModelFacesPainted, "three parts and one island");
        }

        [UnityTest]
        public IEnumerator AClickChoosesTheLegUnderTheCursorAndOnlyItLightsUp()
        {
            yield return Loaded();
            _objects.ShowFace(_id, 1003); Assert.IsTrue(_objects.FaceShown); Assert.AreEqual(12, _objects.FaceMarkTriangles, "only that leg lights up");
            var mark = _objects.ViewOf(_id).GetComponentsInChildren<MeshRenderer>(true).First(r => r.name == "Face mark");
            Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.Off, mark.shadowCastingMode);
            var centre = mark.transform.TransformPoint(mark.GetComponent<MeshFilter>().sharedMesh.bounds.center);   // (a renderer's bounds are not brought up to date outside play)

            Assert.IsTrue(_objects.PickFace(_id, new Ray(centre + Vector3.up * 3f, Vector3.down), out var face)); Assert.AreEqual(1003, face, "the click above that leg chooses it");
            _objects.ShowFace(_id, 1001); Assert.AreEqual(12, _objects.FaceMarkTriangles); Assert.AreEqual(1, _objects.ViewOf(_id).GetComponentsInChildren<MeshRenderer>(true).Count(r => r.name == "Face mark"), "one mark at a time");
            _objects.HideFace(); Assert.IsFalse(_objects.FaceShown); Assert.AreEqual(0, _objects.ViewOf(_id).GetComponentsInChildren<MeshRenderer>(true).Count(r => r.name == "Face mark"));
            // a painted model still picks and marks by the same ids
            Paint("{\"faces\":[{\"index\":1003,\"color\":\"#FF0000\"}]}");
            Assert.IsTrue(_objects.PickFace(_id, new Ray(centre + Vector3.up * 3f, Vector3.down), out face)); Assert.AreEqual(1003, face);
        }

        [UnityTest]
        public IEnumerator APaintedModelLoadsPaintedForSomeoneArrivingLater()
        {
            yield return Loaded("{\"faces\":[{\"index\":1004,\"color\":\"#0000FF\"}]}");
            var materials = Legs4.GetComponent<MeshRenderer>().sharedMaterials; Assert.AreEqual(2, materials.Length); Assert.AreEqual(1f, materials[1].GetColor("_BaseColor").b, .01f);
            Assert.AreEqual(1, _objects.ModelFacesPainted);
        }

        [UnityTest]
        public IEnumerator OneLegTurnsItsPictureAndAnotherMirrorsItWithoutTouchingTheFile()
        {
            yield return Loaded();
            var original = Legs4.sharedMesh; var count = original.vertexCount; var uv0 = original.uv; var all = original.GetTriangles(0);
            Paint("{\"faces\":[{\"index\":1002,\"uvRotation\":90},{\"index\":1003,\"flipU\":true}]}");
            var mesh = Legs4.sharedMesh; Assert.AreNotSame(original, mesh); Assert.AreEqual(count, original.vertexCount, "the file's mesh is untouched");
            Assert.AreEqual(count + 8, mesh.vertexCount, "the turned leg got corners of its own (the others may share them)");
            // the second leg is the second box of the file: its corners, in the order they first appear, are the new ones
            var leg = all.Skip(36).Take(36).ToArray(); var order = leg.Distinct().ToList(); var slot = mesh.GetTriangles(1);
            Assert.AreEqual(36, slot.Length); Assert.IsTrue(slot.All(i => i >= count), "the turned leg draws with its own corners");
            var min = order.Aggregate(uv0[order[0]], (a, i) => Vector2.Min(a, uv0[i])); var max = order.Aggregate(uv0[order[0]], (a, i) => Vector2.Max(a, uv0[i])); var centre = (min + max) / 2f; var uv = mesh.uv;
            for (var k = 0; k < order.Count; k++) { var d = uv0[order[k]] - centre; Assert.Less((uv[count + k] - (centre + new Vector2(d.y, -d.x))).magnitude, 1e-4f, "a quarter turn around the middle of that leg's picture"); }
            for (var i = 0; i < count; i++) Assert.AreEqual(uv0[i], uv[i], "the corners the others use are as in the file");
            var mirrored = Legs4.GetComponent<MeshRenderer>().sharedMaterials[2];
            Assert.AreEqual(-1f, mirrored.GetTextureScale("_BaseColorMap").x, 1e-4f, "the third leg's picture runs backwards"); Assert.AreEqual(1f, mirrored.GetTextureOffset("_BaseColorMap").x, 1e-4f);
            Paint("{}"); Assert.AreSame(original, Legs4.sharedMesh, "restored: the file's mesh again");
        }

        [Test]
        public void FaceNumbersOfModelsReadAsPartsAndIslands()
        {
            Assert.AreEqual(1000, WorldObjects.ModelFaceId(0, 0)); Assert.AreEqual(4003, WorldObjects.ModelFaceId(3, 3));
            Assert.AreEqual(3, WorldObjects.PartOf(4003)); Assert.AreEqual(3, WorldObjects.IslandOf(4003)); Assert.IsFalse(WorldObjects.IsModelFace(5)); Assert.IsTrue(WorldObjects.IsModelFace(1000));
            Assert.AreEqual("Peça 4, parte 3", LifeVerse.Unity.UI.BuildWindow.FaceName(4003)); Assert.AreEqual("Peça 1", LifeVerse.Unity.UI.BuildWindow.FaceName(1000)); Assert.AreEqual("Topo (0)", LifeVerse.Unity.UI.BuildWindow.FaceName(0));
            Assert.Less(WorldObjects.ModelFaceId(WorldObjects.MaxModelParts - 1, 999), 512000, "inside what the API accepts");
            // what still rebuilds a model: not its colours, pictures or faces
            Assert.AreEqual(WorldObjects.WithoutFaces("{\"animation\":{\"speed\":1}}"), WorldObjects.WithoutFaces("{\"animation\":{\"speed\":1},\"color\":\"#FF0000\",\"faces\":[{\"index\":1000}]}"));
        }

        // ---- the test model ----

        private static byte[] Glb()
        {
            var cube = new float[] { -.5f, -.5f, -.5f, .5f, -.5f, -.5f, .5f, .5f, -.5f, -.5f, .5f, -.5f, -.5f, -.5f, .5f, .5f, -.5f, .5f, .5f, .5f, .5f, -.5f, .5f, .5f };
            var tris = new ushort[] { 0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7, 0, 1, 5, 0, 5, 4, 3, 7, 6, 3, 6, 2, 0, 4, 7, 0, 7, 3, 1, 2, 6, 1, 6, 5 };
            var views = new List<(int Offset, int Length, int? Target)>(); var accessors = new List<string>(); var bin = new MemoryStream(); var w = new BinaryWriter(bin);
            int View(Action write, int? target) { var start = (int)bin.Length; write(); var length = (int)bin.Length - start; while (bin.Length % 4 != 0) w.Write((byte)0); views.Add((start, length, target)); return views.Count - 1; }
            string F(float v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            int Positions(float[] xyz)
            {
                var v = View(() => { foreach (var f in xyz) w.Write(f); }, 34962); var min = new float[3]; var max = new float[3];
                for (var c = 0; c < 3; c++) { min[c] = float.MaxValue; max[c] = float.MinValue; for (var i = c; i < xyz.Length; i += 3) { min[c] = Math.Min(min[c], xyz[i]); max[c] = Math.Max(max[c], xyz[i]); } }
                accessors.Add("{\"bufferView\":" + v + ",\"componentType\":5126,\"count\":" + xyz.Length / 3 + ",\"type\":\"VEC3\",\"min\":[" + string.Join(",", min.Select(F)) + "],\"max\":[" + string.Join(",", max.Select(F)) + "]}"); return accessors.Count - 1;
            }
            int Uvs(float[] xyz) { var v = View(() => { for (var i = 0; i < xyz.Length; i += 3) { w.Write(xyz[i] - Mathf.Floor(xyz[i]) ); w.Write(xyz[i + 1] + .5f); } }, 34962); accessors.Add("{\"bufferView\":" + v + ",\"componentType\":5126,\"count\":" + xyz.Length / 3 + ",\"type\":\"VEC2\"}"); return accessors.Count - 1; }
            int Indices(ushort[] list) { var v = View(() => { foreach (var i in list) w.Write(i); }, 34963); accessors.Add("{\"bufferView\":" + v + ",\"componentType\":5123,\"count\":" + list.Length + ",\"type\":\"SCALAR\"}"); return accessors.Count - 1; }
            // the four legs: one mesh, one primitive, four separate boxes
            var legXyz = Legs.SelectMany(x => cube.Select((c, i) => i % 3 == 0 ? c + x : c)).ToArray(); var legTris = Enumerable.Range(0, 4).SelectMany(k => tris.Select(t => (ushort)(t + k * 8))).ToArray();
            int legPos = Positions(legXyz), legUv = Uvs(legXyz), legIdx = Indices(legTris);
            // the block: one mesh, two primitives (two materials) over the same corners
            int blockPos = Positions(cube), blockUv = Uvs(cube), blockA = Indices(tris.Take(18).ToArray()), blockB = Indices(tris.Skip(18).ToArray());
            // a 2×2 picture
            var picture = new Texture2D(2, 2, TextureFormat.RGBA32, false); picture.SetPixels32(new[] { new Color32(255, 255, 255, 255), new Color32(80, 80, 80, 255), new Color32(80, 80, 80, 255), new Color32(255, 255, 255, 255) }); picture.Apply(); var png = picture.EncodeToPNG(); Object.DestroyImmediate(picture);
            var image = View(() => w.Write(png), null);
            var binary = bin.ToArray();
            var json = "{\"asset\":{\"version\":\"2.0\"},\"scene\":0,\"scenes\":[{\"nodes\":[0,1]}],"
                + "\"nodes\":[{\"mesh\":0},{\"mesh\":1,\"translation\":[0,2.5,0]}],"
                + "\"meshes\":[{\"primitives\":[{\"attributes\":{\"POSITION\":" + legPos + ",\"TEXCOORD_0\":" + legUv + "},\"indices\":" + legIdx + ",\"material\":0}]},"
                + "{\"primitives\":[{\"attributes\":{\"POSITION\":" + blockPos + ",\"TEXCOORD_0\":" + blockUv + "},\"indices\":" + blockA + ",\"material\":1},{\"attributes\":{\"POSITION\":" + blockPos + ",\"TEXCOORD_0\":" + blockUv + "},\"indices\":" + blockB + ",\"material\":2}]}],"
                + "\"materials\":[{\"pbrMetallicRoughness\":{\"baseColorTexture\":{\"index\":0},\"roughnessFactor\":0.4,\"metallicFactor\":0}},"
                + "{\"pbrMetallicRoughness\":{\"baseColorFactor\":[" + F(BlockColour.r) + "," + F(BlockColour.g) + "," + F(BlockColour.b) + ",1],\"metallicFactor\":0}},{\"pbrMetallicRoughness\":{\"baseColorFactor\":[" + F(BlockColour.r) + "," + F(BlockColour.g) + "," + F(BlockColour.b) + ",1],\"metallicFactor\":0.5}}],"
                + "\"textures\":[{\"source\":0}],\"images\":[{\"bufferView\":" + image + ",\"mimeType\":\"image/png\"}],"
                + "\"accessors\":[" + string.Join(",", accessors) + "],"
                + "\"bufferViews\":[" + string.Join(",", views.Select(v => "{\"buffer\":0,\"byteOffset\":" + v.Offset + ",\"byteLength\":" + v.Length + (v.Target is int t ? ",\"target\":" + t : "") + "}")) + "],"
                + "\"buffers\":[{\"byteLength\":" + binary.Length + "}]}";
            var text = Encoding.UTF8.GetBytes(json); var padded = (text.Length + 3) / 4 * 4; var chunk = Enumerable.Repeat((byte)0x20, padded).ToArray(); text.CopyTo(chunk, 0);
            using var file = new MemoryStream(); using var output = new BinaryWriter(file);
            output.Write(0x46546C67u); output.Write(2u); output.Write((uint)(12 + 8 + chunk.Length + 8 + binary.Length));
            output.Write((uint)chunk.Length); output.Write(0x4E4F534Au); output.Write(chunk);
            output.Write((uint)binary.Length); output.Write(0x004E4942u); output.Write(binary);
            return file.ToArray();
        }
    }
}
