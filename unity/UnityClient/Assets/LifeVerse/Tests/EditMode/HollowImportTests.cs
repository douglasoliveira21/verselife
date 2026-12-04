using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using LifeVerse.Shared.Building;
using LifeVerse.Shared.Networking;
using LifeVerse.Unity.Models;
using LifeVerse.Unity.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using V3 = System.Numerics.Vector3;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>A house as a real .glb, imported the way the upload window does it, and walked into: only what is drawn is a wall, the doorway is not.</summary>
    public sealed class HollowImportTests
    {
        // metres, glTF space (= game space): floor on y = 0, 10 along x, 8 along z; the door is in the west wall (x = -5), off to the -z side so a mirrored axis cannot pass
        private const float DoorZ = -1.93f, DoorHeight = 2.3f;

        private static List<(V3 Min, V3 Max)> Boxes(float door)
        {
            float a = DoorZ - door / 2f, b = DoorZ + door / 2f;
            return new List<(V3, V3)>
            {
                (new V3(-5f, 0f, -4f), new V3(5f, .2f, 4f)),                       // floor
                (new V3(-5f, 3f, -4f), new V3(5f, 3.2f, 4f)),                      // roof
                (new V3(4.75f, .2f, -4f), new V3(5f, 3f, 4f)),                     // east
                (new V3(-5f, .2f, 3.75f), new V3(5f, 3f, 4f)),                     // north (+z)
                (new V3(-5f, .2f, -4f), new V3(5f, 3f, -3.75f)),                   // south
                (new V3(-5f, .2f, -4f), new V3(-4.75f, 3f, a)),                    // west, one side of the door
                (new V3(-5f, .2f, b), new V3(-4.75f, 3f, 4f)),                     // west, the other side
                (new V3(-5f, .2f + DoorHeight, a), new V3(-4.75f, 3f, b)),         // above the door
            };
        }

        /// <summary>One unit cube, drawn once per box by a node that moves and stretches it (how modelling tools write instances).</summary>
        private static byte[] HouseGlb(float door)
        {
            var corners = new float[] { -.5f, -.5f, -.5f, .5f, -.5f, -.5f, .5f, .5f, -.5f, -.5f, .5f, -.5f, -.5f, -.5f, .5f, .5f, -.5f, .5f, .5f, .5f, .5f, -.5f, .5f, .5f };
            var indices = new ushort[] { 0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7, 0, 1, 5, 0, 5, 4, 3, 7, 6, 3, 6, 2, 0, 4, 7, 0, 7, 3, 1, 2, 6, 1, 6, 5 };
            using var bin = new MemoryStream(); using var writer = new BinaryWriter(bin);
            foreach (var value in corners) writer.Write(value);
            foreach (var value in indices) writer.Write(value);
            var binary = bin.ToArray();
            string F(float v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            var boxes = Boxes(door);
            var nodes = string.Join(",", boxes.Select(x => { var c = (x.Min + x.Max) / 2f; var s = x.Max - x.Min; return "{\"mesh\":0,\"translation\":[" + F(c.X) + "," + F(c.Y) + "," + F(c.Z) + "],\"scale\":[" + F(s.X) + "," + F(s.Y) + "," + F(s.Z) + "]}"; }));
            var json = "{\"asset\":{\"version\":\"2.0\"},\"scene\":0,\"scenes\":[{\"nodes\":[" + string.Join(",", Enumerable.Range(0, boxes.Count)) + "]}],\"nodes\":[" + nodes + "],\"meshes\":[{\"primitives\":[{\"attributes\":{\"POSITION\":0},\"indices\":1}]}],"
                + "\"accessors\":[{\"bufferView\":0,\"componentType\":5126,\"count\":8,\"type\":\"VEC3\",\"min\":[-0.5,-0.5,-0.5],\"max\":[0.5,0.5,0.5]},{\"bufferView\":1,\"componentType\":5123,\"count\":36,\"type\":\"SCALAR\"}],"
                + "\"bufferViews\":[{\"buffer\":0,\"byteOffset\":0,\"byteLength\":96,\"target\":34962},{\"buffer\":0,\"byteOffset\":96,\"byteLength\":72,\"target\":34963}],\"buffers\":[{\"byteLength\":" + binary.Length + "}]}";
            var text = Encoding.UTF8.GetBytes(json); var padded = (text.Length + 3) / 4 * 4; var chunk = Enumerable.Repeat((byte)0x20, padded).ToArray(); text.CopyTo(chunk, 0);
            using var file = new MemoryStream(); using var output = new BinaryWriter(file);
            output.Write(0x46546C67u); output.Write(2u); output.Write((uint)(12 + 8 + chunk.Length + 8 + binary.Length));
            output.Write((uint)chunk.Length); output.Write(0x4E4F534Au); output.Write(chunk);
            output.Write((uint)binary.Length); output.Write(0x004E4942u); output.Write(binary);
            return file.ToArray();
        }

        /// <summary>What the upload window does with the file: read, work out the collision, write the settings, place it standing on the ground.</summary>
        private static (ObstacleField Field, string Physics) Import(float door)
        {
            var scene = ModelScene.Read(HouseGlb(door));
            Assert.IsTrue(scene.Usable, string.Join(" | ", scene.Errors));
            var size = scene.Size; Assert.AreEqual(10f, size.x, .001f); Assert.AreEqual(3.2f, size.y, .001f); Assert.AreEqual(8f, size.z, .001f);
            var geometry = CollisionBuilder.Build(scene, "triangle"); Assert.IsNotNull(geometry?.Voxels);
            Assert.IsNull(CollisionGeometry.Validate(geometry.ToJson()));
            var physics = geometry.WriteInto(PhysicsRules.ForImport(size.x, size.y, size.z, "triangle"));
            Assert.IsTrue(ObstacleField.Blocks(physics, "mesh"), physics.Substring(0, 80));
            var field = new ObstacleField();
            field.Set(System.Guid.NewGuid(), ObstacleField.For("mesh", physics, new V3(0f, size.y / 2f, 0f), V3.Zero, new V3(10f, 10f, 10f)));
            return (field, physics);
        }

        [Test]
        public void RebuildingTheCollisionAwayFromTheMainThreadPutsTheFeetOnTheRealFloor()
        {
            // "Refazer colisão" reads the file and works the shape out on a worker thread, as here; the floor of the house is .2 m thick
            var geometry = Task.Run(() => CollisionBuilder.Build(ModelScene.Read(HouseGlb(1.2f)), "triangle")).Result; Assert.IsNotNull(geometry?.Voxels); Assert.IsTrue(geometry.Voxels.HasTops);
            var physics = geometry.WriteInto(PhysicsRules.ForImport(10f, 3.2f, 8f, "triangle")); var field = new ObstacleField();
            field.Set(System.Guid.NewGuid(), ObstacleField.For("mesh", physics, new V3(0f, 1.6f, 0f), V3.Zero, new V3(10f, 10f, 10f)));
            var inside = Walk(field, 0f, 0f, 0f, 0f, 180, 1f);
            Assert.AreEqual(.2f, inside.Y, .02f, "on the floor of the house, not a cube above it"); Assert.IsTrue(inside.Grounded);
        }

        private static AuthoritativePlayerState Walk(ObstacleField field, float x, float z, float dx, float dz, int steps = 420, float y = 0f)
        {
            var state = new AuthoritativePlayerState { X = x, Y = y, Z = z };
            for (var i = 0; i < steps; i++) AuthoritativeMovement.Step(state, new MovementInput((uint)i, dx, dz, InputFlags.Run), 1f / 60f, null, float.NegativeInfinity, float.PositiveInfinity, field);
            return state;
        }

        private static string At(AuthoritativePlayerState s) => "(" + s.X.ToString("F2") + ", " + s.Y.ToString("F2") + ", " + s.Z.ToString("F2") + ")";

        [TestCase(1.15f)]
        [TestCase(1.4f)]
        public void TheAvatarEntersByTheDoorAndOnlyByTheDoor(float door)
        {
            var (field, _) = Import(door);
            var inside = Walk(field, -9f, DoorZ, 1f, 0f, 200);
            Assert.Greater(inside.X, -3.5f, "entered by the door " + At(inside));
            Assert.Less(inside.Y, .6f, "on the floor " + At(inside));
            var mirrored = Walk(field, -9f, -DoorZ, 1f, 0f);
            Assert.Less(mirrored.X, -5f, "no door on the other side of the same wall " + At(mirrored));
            Assert.Greater(Walk(field, 9f, DoorZ, -1f, 0f).X, 5f, "the east wall is whole");
            Assert.Greater(Walk(field, 0f, 8f, 0f, -1f).Z, 4f, "the north wall is whole");
            Assert.Less(Walk(field, 0f, -8f, 0f, 1f).Z, -4f, "the south wall is whole");
        }

        [Test]
        public void FromInsideTheWallsHoldAndTheDoorLetsOut()
        {
            var (field, _) = Import(1.4f);
            var north = Walk(field, 0f, 0f, 0f, 1f, y: .45f); Assert.Less(north.Z, 3.75f, At(north)); Assert.Greater(north.Z, 2.5f, "right up to the wall " + At(north));
            var east = Walk(field, 0f, 0f, 1f, 0f, y: .45f); Assert.Less(east.X, 4.75f, At(east)); Assert.Greater(east.X, 3.5f, At(east));
            var south = Walk(field, 0f, 0f, 0f, -1f, y: .45f); Assert.Greater(south.Z, -3.75f, At(south));
            var west = Walk(field, 0f, 1.5f, -1f, 0f, y: .45f); Assert.Greater(west.X, -4.75f, At(west));
            var outside = Walk(field, 0f, DoorZ, -1f, 0f, y: .45f); Assert.Less(outside.X, -6f, "out by the door " + At(outside));
        }

        [Test]
        public void TheSettingsOfAPlacedHouseFitWhatTheApiAccepts()
        {
            var (_, physics) = Import(1.4f);
            Assert.Less(physics.Length, 32768, "physics settings of " + physics.Length + " characters");
        }

        /// <summary>The walls the avatar meets are where the game draws them: no axis mirrored or turned between the reader (collision) and glTFast (picture).</summary>
        [UnityTest]
        public IEnumerator TheCollisionStandsWhereTheModelIsDrawn()
        {
            var bytes = HouseGlb(1.4f);
            // outside play mode glTFast cannot keep its frame pacer alive between scenes: read in one go
            var agent = new GLTFast.UninterruptedDeferAgent(); GLTFast.GltfImport.SetDefaultDeferAgent(agent);
            var host = new GameObject("host"); var objects = host.AddComponent<WorldObjects>();
            var load = (Task<GameObject>)typeof(WorldObjects).GetMethod("ImportModel", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(objects, new object[] { bytes });
            var limit = System.Diagnostics.Stopwatch.StartNew();
            while (!load.IsCompleted && limit.Elapsed.TotalSeconds < 60) yield return null;
            Assert.IsTrue(load.IsCompleted, "glTFast finished reading");
            Assert.IsNull(load.Exception, load.Exception?.ToString());
            Assert.IsTrue(load.Result != null, "glTFast read the file");
            var holder = load.Result;
            var drawn = holder.GetComponentsInChildren<MeshFilter>(true).SelectMany(f => f.sharedMesh.vertices.Select(v => holder.transform.InverseTransformPoint(f.transform.TransformPoint(v)))).ToList();
            var read = ModelScene.Read(bytes).Parts.SelectMany(p => p.Positions).Select(v => GameSpace.ToUnity(v)).ToList();
            Object.DestroyImmediate(holder); Object.DestroyImmediate(host); GLTFast.GltfImport.UnsetDefaultDeferAgent(agent);
            foreach (var p in read) Assert.Less(drawn.Min(d => Vector3.Distance(d, p)), .01f, "read but not drawn there: " + p);
            foreach (var d in drawn) Assert.Less(read.Min(p => Vector3.Distance(d, p)), .01f, "drawn but not read there: " + d);
        }
    }
}
