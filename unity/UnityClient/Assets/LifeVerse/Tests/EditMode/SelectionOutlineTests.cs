using System;
using System.Linq;
using LifeVerse.Unity.UI;
using LifeVerse.Unity.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>Phase 1 of the edit mode: the outline and the box round what is being edited follow the object, never touch its own mesh or material, and go away when the editing ends.</summary>
    public sealed class SelectionOutlineTests
    {
        private WorldObjects _objects; private Camera _camera;

        private static string State(Guid id, string type, float x = 0, float ry = 0, float sx = 1, float sy = 1, float sz = 1, int revision = 1, string operation = "create") =>
            "{\"operation\":\"" + operation + "\",\"objectState\":{\"id\":\"" + id + "\",\"primitiveType\":\"" + type + "\",\"positionX\":" + x + ",\"positionY\":1,\"positionZ\":0,\"rotationY\":" + ry
            + ",\"scaleX\":" + sx + ",\"scaleY\":" + sy + ",\"scaleZ\":" + sz + ",\"revision\":" + revision + "}}";

        [SetUp] public void Make() { _objects = new GameObject("outline test").AddComponent<WorldObjects>(); _camera = new GameObject("eye").AddComponent<Camera>(); _camera.fieldOfView = 60f; }
        [TearDown] public void Clean() { UnityEngine.Object.DestroyImmediate(_objects.gameObject); UnityEngine.Object.DestroyImmediate(_camera.gameObject); }

        private Transform Shell(Guid id) => _objects.ViewOf(id).GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Outline");

        [Test]
        public void APrimitiveGetsARimThatLeavesItsOwnMeshAndMaterialAlone()
        {
            var id = Guid.NewGuid(); Assert.IsTrue(_objects.ApplyOperation(State(id, "cube")));
            var view = _objects.ViewOf(id); var mesh = view.GetComponent<MeshFilter>().sharedMesh; var before = mesh.vertices; var materials = view.GetComponent<MeshRenderer>().sharedMaterials;
            _camera.transform.position = new Vector3(0, 1, -10); _camera.transform.LookAt(view.transform.position);
            _objects.ShowOutline(new[] { id }); _objects.TickOutline(_camera, 0f);
            Assert.IsTrue(_objects.IsOutlined(id)); Assert.AreEqual(1, _objects.OutlineShells);
            var shell = Shell(id); Assert.IsNotNull(shell, "a shell under the object");
            var copy = shell.GetComponent<MeshFilter>().sharedMesh; Assert.AreNotSame(mesh, copy, "a copy, not the object's mesh");
            Assert.AreEqual(before.Length, copy.vertexCount);
            Assert.Greater(copy.bounds.size.x, mesh.bounds.size.x, "pushed out round the object"); Assert.Less(copy.bounds.size.x, mesh.bounds.size.x * 1.1f, "only a thin rim");
            CollectionAssert.AreEqual(before, mesh.vertices, "the object's own mesh is untouched");
            CollectionAssert.AreEqual(materials, view.GetComponent<MeshRenderer>().sharedMaterials, "and so are its materials");
            var renderer = shell.GetComponent<MeshRenderer>(); Assert.AreEqual(ShadowCastingMode.Off, renderer.shadowCastingMode); Assert.IsFalse(renderer.receiveShadows, "no shadows: the light of the scene is the same");
            _objects.ShowOutline(Array.Empty<Guid>()); Assert.IsFalse(_objects.IsOutlined(id)); Assert.IsNull(Shell(id), "the shell goes with the editing");
        }

        [Test]
        public void TheRimAndTheFaceMarkAreNotPartOfTheObjectsBox()
        {
            // the editor's box (aligning, sizes, the pointing arm) must be the object's own, whatever is drawn over it: a rim far from the camera is centimetres wide
            var id = Guid.NewGuid(); Assert.IsTrue(_objects.ApplyOperation(State(id, "cube", sy: 3)));
            var api = new IslandEntryClient("http://127.0.0.1:9"); var client = _objects.gameObject.AddComponent<WorldClient>(); client.Objects = _objects;
            try
            {
                var editor = new LifeVerse.Unity.UI.BuildEditor(new ApiContext { Api = api }, () => client, () => _camera, () => Vector3.zero, () => null);
                Assert.IsTrue(editor.BoundsOf(id, out var plain));
                _camera.transform.position = new Vector3(0, 1, -60); _objects.ShowOutline(new[] { id }); _objects.TickOutline(_camera, 0f); _objects.ShowFaces(id, new[] { 0, 2 });
                Assert.IsNotNull(Shell(id)); Assert.IsTrue(_objects.FaceShown);
                Assert.IsTrue(editor.BoundsOf(id, out var marked));
                Assert.AreEqual(plain.min.y, marked.min.y, 1e-4f, "the base is the object's, not the rim's"); Assert.AreEqual(plain.size.x, marked.size.x, 1e-4f);
                Assert.IsTrue(WorldObjects.IsEditorMark(Shell(id).GetComponent<Renderer>())); Assert.IsFalse(WorldObjects.IsEditorMark(_objects.ViewOf(id).GetComponent<Renderer>()));
            }
            finally { api.Dispose(); }
        }

        [Test]
        public void TheRimIsCutOnTheNearSideAndHiddenBehindTheObject()
        {
            var ink = _objects.OutlineMaterial;
            foreach (var cull in new[] { "_CullMode", "_CullModeForward" }) if (ink.HasProperty(cull)) Assert.AreEqual((float)CullMode.Front, ink.GetFloat(cull), cull);
            Assert.AreEqual((float)CompareFunction.LessEqual, ink.GetFloat("_ZTestTransparent"), "tested against depth, so the object hides it except at its edges");
            Assert.IsFalse(ink.IsKeywordEnabled("_DOUBLESIDED_ON"));
        }

        [Test]
        public void TheRimKeepsItsWidthOnTheScreenAtAnyDistance()
        {
            var id = Guid.NewGuid(); _objects.ApplyOperation(State(id, "cube")); var view = _objects.ViewOf(id); _objects.ShowOutline(new[] { id });
            float Width(float distance) { _camera.transform.position = view.transform.position + new Vector3(0, 0, -distance); _objects.TickOutline(_camera, 0f); return (Shell(id).GetComponent<MeshFilter>().sharedMesh.bounds.size.x - 1f) / 2f; }
            var near = Width(5f); var far = Width(50f);
            Assert.AreEqual(10f, far / near, 1.5f, "ten times as far, ten times as wide in metres: the same on the screen (" + near + ", " + far + ")");
        }

        [Test]
        public void TheBoxTurnsAndGrowsWithTheObjectAndTheRimFollowsANewSize()
        {
            var id = Guid.NewGuid(); _objects.ApplyOperation(State(id, "cube")); _objects.ShowOutline(new[] { id }); _camera.transform.position = new Vector3(0, 1, -10); _objects.TickOutline(_camera, 0f);
            Assert.IsTrue(_objects.LocalBoundsOf(id, out var local)); Assert.AreEqual(Vector3.one, local.size);
            Assert.IsTrue(_objects.ApplyOperation(State(id, "cube", 2f, 45f, 2f, 1f, 3f, 2, "update")));
            var t = _objects.ViewOf(id).transform; Assert.IsTrue(_objects.LocalBoundsOf(id, out local));
            var corner = t.TransformPoint(local.max); var expected = t.position + t.rotation * Vector3.Scale(new Vector3(2f, 1f, 3f), Vector3.one * .5f);
            Assert.Less(Vector3.Distance(corner, expected), 1e-3f, "the corner turns and stretches with the object: " + corner + " " + expected);
            _objects.TickOutline(_camera, 1f); var shell = Shell(id).GetComponent<MeshFilter>().sharedMesh;
            var world = shell.vertices.Select(v => t.TransformPoint(v)).ToList(); var inLocal = world.Select(p => Quaternion.Inverse(t.rotation) * (p - t.position)).ToList();
            var rimX = inLocal.Max(p => p.x) - 1f; var rimZ = inLocal.Max(p => p.z) - 1.5f;
            Assert.Greater(rimX, 0f); Assert.AreEqual(rimX, rimZ, rimX * .25f, "an even rim on a stretched box (" + rimX + ", " + rimZ + ")");
        }

        [Test]
        public void EveryPieceOfAModelOrALinksetIsOutlined()
        {
            var a = Guid.NewGuid(); var b = Guid.NewGuid(); _objects.ApplyOperation(State(a, "cube")); _objects.ApplyOperation(State(b, "sphere", 3f));
            // a model shows its own pieces under the object and hides the stand-in box, as WorldObjects does when the file arrives
            var view = _objects.ViewOf(a); view.GetComponent<MeshRenderer>().enabled = false;
            var holder = new GameObject("Model"); holder.transform.SetParent(view.transform, false); holder.transform.localScale = Vector3.one * .5f;
            foreach (var x in new[] { -.6f, .6f }) { var piece = GameObject.CreatePrimitive(PrimitiveType.Cube); UnityEngine.Object.DestroyImmediate(piece.GetComponent<Collider>()); piece.transform.SetParent(holder.transform, false); piece.transform.localPosition = new Vector3(x, 0, 0); }
            _objects.ShowOutline(new[] { a, b }); _camera.transform.position = new Vector3(0, 1, -10); _objects.TickOutline(_camera, 0f);
            Assert.AreEqual(2, _objects.OutlinedObjects); Assert.AreEqual(3, _objects.OutlineShells, "two pieces of the model and the sphere; not the hidden stand-in");
            Assert.IsTrue(_objects.LocalBoundsOf(a, out var local)); Assert.AreEqual(1.1f, local.size.x, 1e-3f, "the box holds the pieces where they stand"); Assert.AreEqual(.5f, local.size.y, 1e-3f);
        }
    }
}
