using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using LifeVerse.Unity.Models;
using LifeVerse.Unity.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>Phase 6 of the edit mode: a Wavefront OBJ (with its .mtl and pictures from its own folder) becomes one GLB the game stores, shows and paints by parts.</summary>
    public sealed class ObjImportTests
    {
        private string _root, _folder;

        [SetUp]
        public void Make() { _root = Path.Combine(Path.GetTempPath(), "lv-obj-" + Guid.NewGuid().ToString("N")); _folder = Path.Combine(_root, "modelo"); Directory.CreateDirectory(_folder); }

        [TearDown] public void Clean() { if (Directory.Exists(_root)) Directory.Delete(_root, true); }

        private string Put(string relative, string text) => Put(relative, Encoding.UTF8.GetBytes(text));
        private string Put(string relative, byte[] bytes) { var path = Path.GetFullPath(Path.Combine(_folder, relative)); Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllBytes(path, bytes); return path; }

        private static byte[] Png() { var t = new Texture2D(2, 2, TextureFormat.RGBA32, false); t.SetPixels32(new[] { new Color32(255, 0, 0, 255), new Color32(0, 255, 0, 255), new Color32(0, 0, 255, 255), new Color32(255, 255, 255, 255) }); t.Apply(); var png = t.EncodeToPNG(); Object.DestroyImmediate(t); return png; }
        private static JsonObject Json(byte[] glb) => (JsonObject)JsonNode.Parse(Encoding.UTF8.GetString(glb, 20, BitConverter.ToInt32(glb, 12)));

        // a table: a top (a quad written with negative indices) and a leg (a box), each a group with its own material; the top has a picture with options before its name
        private const string Table = @"# exported by hand
mtllib mesa.mtl
o Tampo
v -1 1 -1
v 1 1 -1
v 1 1 1
v -1 1 1
vt 0 0
vt 1 0
vt 1 1
vt 0 1
vn 0 1 0
usemtl madeira
f -4/-4/-1 -1/-1/-1 -2/-2/-1 -3/-3/-1
o Perna
v -0.1 0 -0.1
v 0.1 0 -0.1
v 0.1 1 -0.1
v -0.1 1 -0.1
v -0.1 0 0.1
v 0.1 0 0.1
v 0.1 1 0.1
v -0.1 1 0.1
usemtl metal
s 1
f 5 8 7 6
f 9 10 11 12
f 5 6 10 9
f 8 12 11 7
f 5 9 12 8
f 6 7 11 10
l 5 6
";
        private const string Materials = @"newmtl madeira
Kd 0.8 0.6 0.4
Ns 250
map_Kd -s 1 1 1 -bm 0.5 texturas/veio da madeira.png
newmtl metal
Kd 0.2 0.4 0.8
d 0.5
Pm 1
Pr 0.3
";

        [Test]
        public void AnObjWithItsMaterialsAndPictureBecomesOneFile()
        {
            Put("texturas/veio da madeira.png", Png()); Put("mesa.mtl", Materials); var path = Put("mesa.obj", Table);
            Assert.IsTrue(ObjUploadPackager.TryPack(path, File.ReadAllBytes(path), out var glb, out var error, out var warnings), error);
            Assert.AreEqual(1, warnings.Count, "only the line element is passed over: " + string.Join(" | ", warnings)); StringAssert.Contains("linhas", warnings[0]);
            var report = ModelInspector.Inspect(glb); Assert.IsTrue(report.Valid, report.Error);
            Assert.AreEqual(2 + 12, report.Triangles, "a quad is two triangles, a box twelve"); Assert.AreEqual(1, report.Textures, "the picture named after options, with spaces in its name");

            var json = Json(glb); var nodes = (JsonArray)json["nodes"];
            CollectionAssert.AreEqual(new[] { "Tampo", "Perna" }, nodes.Select(n => n["name"].GetValue<string>()), "each object of the file is a part of its own");
            var materials = (JsonArray)json["materials"]; var wood = materials.First(m => m["name"].GetValue<string>() == "madeira"); var metal = materials.First(m => m["name"].GetValue<string>() == "metal");
            Assert.AreEqual(.8, wood["pbrMetallicRoughness"]["baseColorFactor"][0].GetValue<double>(), 1e-6); Assert.IsNotNull(wood["pbrMetallicRoughness"]["baseColorTexture"]);
            Assert.AreEqual(1 - Math.Sqrt(.25), wood["pbrMetallicRoughness"]["roughnessFactor"].GetValue<double>(), 1e-6, "shine becomes roughness");
            Assert.AreEqual("BLEND", metal["alphaMode"].GetValue<string>()); Assert.AreEqual(.5, metal["pbrMetallicRoughness"]["baseColorFactor"][3].GetValue<double>(), 1e-6, "half see-through");
            Assert.AreEqual(1.0, metal["pbrMetallicRoughness"]["metallicFactor"].GetValue<double>(), 1e-6); Assert.AreEqual(.3, metal["pbrMetallicRoughness"]["roughnessFactor"].GetValue<double>(), 1e-6, "the PBR lines win");

            // the top: four corners, the picture's v counted from the top as glTF does; the box without normals in the file gets flat ones, so its corners are not shared between sides
            var top = (JsonObject)((JsonArray)json["meshes"])[0]["primitives"][0]; var leg = (JsonObject)((JsonArray)json["meshes"])[1]["primitives"][0];
            Assert.AreEqual(4, json["accessors"][top["attributes"]["POSITION"].GetValue<int>()]["count"].GetValue<int>());
            Assert.AreEqual(24, json["accessors"][leg["attributes"]["POSITION"].GetValue<int>()]["count"].GetValue<int>(), "four corners on each of six flat sides");
            Assert.IsNotNull(leg["attributes"]["NORMAL"]); Assert.IsNull(leg["attributes"]["TEXCOORD_0"], "no picture points in the file, none made up");
            var uv = Floats(glb, json, top["attributes"]["TEXCOORD_0"].GetValue<int>()); Assert.AreEqual(1f, uv[1], 1e-6f, "OBJ v = 0 is glTF v = 1"); Assert.AreEqual(0f, uv[3], 1e-6f, "and OBJ v = 1 is glTF v = 0");
            // corners taken counter-clockwise seen from outside, as OBJ and glTF both mean it: the top faces up
            var p = Floats(glb, json, top["attributes"]["POSITION"].GetValue<int>()); var tri = Ints(glb, json, top["indices"].GetValue<int>());
            Vector3 P(int i) => new Vector3(p[tri[i] * 3], p[tri[i] * 3 + 1], p[tri[i] * 3 + 2]); Assert.Greater(Vector3.Cross(P(1) - P(0), P(2) - P(0)).y, 0f, "the order of the file is kept");
        }

        private static float[] Floats(byte[] glb, JsonObject json, int accessor)
        {
            var a = json["accessors"][accessor]; var view = json["bufferViews"][a["bufferView"].GetValue<int>()]; var start = 20 + BitConverter.ToInt32(glb, 12) + 8 + view["byteOffset"].GetValue<int>();
            var n = a["count"].GetValue<int>() * (a["type"].GetValue<string>() == "VEC2" ? 2 : 3); var values = new float[n]; for (var i = 0; i < n; i++) values[i] = BitConverter.ToSingle(glb, start + i * 4); return values;
        }

        private static int[] Ints(byte[] glb, JsonObject json, int accessor)
        {
            var a = json["accessors"][accessor]; var view = json["bufferViews"][a["bufferView"].GetValue<int>()]; var start = 20 + BitConverter.ToInt32(glb, 12) + 8 + view["byteOffset"].GetValue<int>();
            var values = new int[a["count"].GetValue<int>()]; for (var i = 0; i < values.Length; i++) values[i] = BitConverter.ToInt32(glb, start + i * 4); return values;
        }

        [Test]
        public void WhatIsMissingWarnsAndWhatIsBrokenIsRefused()
        {
            var path = Put("mesa.obj", Table);
            Assert.IsTrue(ObjUploadPackager.TryPack(path, File.ReadAllBytes(path), out var glb, out _, out var warnings), "without its .mtl the model still comes");
            Assert.IsTrue(warnings.Any(w => w.Contains("mesa.mtl")), string.Join(" | ", warnings)); Assert.IsTrue(ModelInspector.Inspect(glb).Valid);

            bool Fails(string text, string expected)
            {
                var ok = ObjConverter.TryConvert(Encoding.UTF8.GetBytes(text), _ => null, _ => null, out _, out var error, out _);
                StringAssert.Contains(expected, error ?? "(nenhum erro)"); return !ok;
            }
            Assert.IsTrue(Fails("v 0 0 0\nv 1 0 0\n", "nenhuma face"));
            Assert.IsTrue(Fails("v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 4\n", "não existe"), "a face pointing past the vertices");
            Assert.IsTrue(Fails("v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 -9\n", "não existe"));
            Assert.IsTrue(Fails("v 0 0 x\nv 1 0 0\nv 0 1 0\nf 1 2 3\n", "não é número"));
            Assert.IsTrue(Fails("glTF\0\0\0binário", "binário"));
            // the .mtl and the pictures come only from the model's folder
            Put("../fora.mtl", Materials); var outside = Put("fora.obj", "mtllib ../fora.mtl\nv 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n");
            Assert.IsTrue(ObjUploadPackager.TryPack(outside, File.ReadAllBytes(outside), out _, out _, out var lonely)); Assert.IsTrue(lonely.Any(w => w.Contains("fora.mtl")), "a .mtl outside the folder is not read");
        }

        [UnityTest]
        public IEnumerator AnImportedObjIsShownAndPaintedByParts()
        {
            Put("texturas/veio da madeira.png", Png()); Put("mesa.mtl", Materials); var path = Put("mesa.obj", Table);
            Assert.IsTrue(ObjUploadPackager.TryPack(path, File.ReadAllBytes(path), out var glb, out var error, out _), error);
            var agent = new GLTFast.UninterruptedDeferAgent(); GLTFast.GltfImport.SetDefaultDeferAgent(agent);
            var host = new GameObject("obj test"); var objects = host.AddComponent<WorldObjects>(); objects.AssetLoader = _ => Task.FromResult(glb);
            try
            {
                var id = Guid.NewGuid(); var asset = Guid.NewGuid();
                string State(string material, int revision, string operation) => "{\"operation\":\"" + operation + "\",\"objectState\":{\"id\":\"" + id + "\",\"primitiveType\":\"mesh\",\"geometryJson\":\"{\\\"assetId\\\":\\\"" + asset + "\\\"}\",\"materialJson\":\"" + material.Replace("\"", "\\\"")
                    + "\",\"positionX\":0,\"positionY\":1,\"positionZ\":0,\"scaleX\":1,\"scaleY\":1,\"scaleZ\":1,\"revision\":" + revision + "}}";
                Assert.IsTrue(objects.ApplyOperation(State("{}", 1, "create")));
                var clock = System.Diagnostics.Stopwatch.StartNew(); while (!objects.ModelLoadedOf(id) && clock.Elapsed.TotalSeconds < 60) yield return null;
                Assert.IsTrue(objects.ModelLoadedOf(id), "glTFast reads the converted file");
                CollectionAssert.AreEquivalent(new[] { 1000, 2000 }, objects.FacesOf(id), "the top and the leg are two parts to paint");
                Assert.IsTrue(objects.ApplyOperation(State("{\"faces\":[{\"index\":2000,\"color\":\"#FF0000\"}]}", 2, "update"))); Assert.AreEqual(1, objects.ModelFacesPainted, "the leg is painted alone");
            }
            finally { Object.DestroyImmediate(host); GLTFast.GltfImport.UnsetDefaultDeferAgent(agent); }
        }
    }
}
