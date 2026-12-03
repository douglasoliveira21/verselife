using System;
using LifeVerse.Unity.World;
using NUnit.Framework;
using UnityEngine;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>The poses the island sends ten times a second: how the objects glide between them, when they jump instead, and what "rest" (the island kept the object there) does.</summary>
    public sealed class PhysicsGlideTests
    {
        private WorldObjects _objects; private Guid _id;

        [SetUp]
        public void Make()
        {
            _objects = new GameObject("glide test").AddComponent<WorldObjects>(); _id = Guid.NewGuid();
            Assert.IsTrue(_objects.ApplyOperation("{\"operation\":\"create\",\"objectState\":{\"id\":\"" + _id + "\",\"primitiveType\":\"sphere\",\"physicsJson\":\"{}\",\"positionX\":0,\"positionY\":5,\"positionZ\":0,\"scaleX\":1,\"scaleY\":1,\"scaleZ\":1,\"revision\":1}}"));
        }

        [TearDown] public void Clean() => UnityEngine.Object.DestroyImmediate(_objects.gameObject);

        private string Pose(float x, float y, float z = 0f) => "{\"operation\":\"physics\",\"bodies\":[{\"id\":\"" + _id + "\",\"p\":[" + x.ToString(System.Globalization.CultureInfo.InvariantCulture) + "," + y.ToString(System.Globalization.CultureInfo.InvariantCulture) + "," + z.ToString(System.Globalization.CultureInfo.InvariantCulture) + "],\"q\":[0,0,0,1],\"asleep\":false}]}";
        private Vector3 Where => _objects.ViewOf(_id).transform.position;

        [Test]
        public void ABodyGlidesToEachNewPoseInsteadOfJumpingThere()
        {
            Assert.IsTrue(_objects.ApplyOperation(Pose(2, 5), 10f));
            Assert.AreEqual(0f, Where.x, 1e-4f, "nothing moves the instant the pose arrives"); Assert.AreEqual(1, _objects.GlidingCount);
            _objects.Interpolate(10.05f); Assert.AreEqual(1f, Where.x, .05f, "halfway through the interval it is halfway there");
            _objects.Interpolate(10.1f); Assert.AreEqual(2f, Where.x, 1e-3f);
            _objects.ApplyOperation(Pose(4, 5), 10.1f); _objects.Interpolate(10.15f); Assert.AreEqual(3f, Where.x, .05f, "the next pose goes on from where it was drawn: a steady speed");
        }

        [Test]
        public void ALateMessageDoesNotMakeTheObjectJumpAndALongSilenceEndsTheGlide()
        {
            _objects.ApplyOperation(Pose(1, 5), 10f); _objects.Interpolate(10.1f);
            _objects.ApplyOperation(Pose(2, 5), 10.25f); _objects.Interpolate(10.25f); Assert.AreEqual(1f, Where.x, 1e-3f, "late by 150 ms: it starts from where it is, not from where it should have been");
            _objects.Interpolate(10.5f); Assert.AreEqual(2f, Where.x, 1e-3f);
            _objects.Interpolate(11.2f); Assert.AreEqual(0, _objects.GlidingCount, "quiet for half a second: it has stopped, nothing to keep moving");
        }

        [Test]
        public void APoseFarFromWhereItIsDrawnIsAJumpAndTakesEffectAtOnce()
        {
            _objects.ApplyOperation(Pose(30, 5), 10f); Assert.AreEqual(30f, Where.x, 1e-4f, "a body put back (or moved by a script) is not shown rolling across the island"); Assert.AreEqual(0, _objects.GlidingCount);
        }

        [Test]
        public void WhatTheIslandSaysAnObjectIsEndsAGlideInProgress()
        {
            _objects.ApplyOperation(Pose(2, 5), 10f);
            _objects.ApplyOperation("{\"operation\":\"update\",\"objectState\":{\"id\":\"" + _id + "\",\"primitiveType\":\"sphere\",\"physicsJson\":\"{}\",\"positionX\":7,\"positionY\":5,\"positionZ\":0,\"scaleX\":1,\"scaleY\":1,\"scaleZ\":1,\"revision\":2}}");
            Assert.AreEqual(0, _objects.GlidingCount); Assert.AreEqual(7f, Where.x, 1e-4f); _objects.Interpolate(10.1f); Assert.AreEqual(7f, Where.x, 1e-4f);
        }

        [Test]
        public void RestTellsTheObjectItsNewRevisionWithoutMovingWhatIsDrawn()
        {
            _objects.ApplyOperation(Pose(2, 5), 10f); _objects.Interpolate(10.05f); var drawn = Where;
            Assert.IsTrue(_objects.ApplyOperation("{\"operation\":\"rest\",\"objects\":[{\"id\":\"" + _id + "\",\"primitiveType\":\"sphere\",\"physicsJson\":\"{}\",\"positionX\":2,\"positionY\":5,\"positionZ\":0,\"scaleX\":1,\"scaleY\":1,\"scaleZ\":1,\"revision\":5}]}"));
            Assert.AreEqual(5, _objects.StateOf(_id).Revision, "an edit now carries the revision the island has"); Assert.AreEqual(2f, _objects.StateOf(_id).PositionX, 1e-4f);
            Assert.AreEqual(drawn, Where, "nothing was redrawn"); Assert.AreEqual(1, _objects.GlidingCount, "and the glide goes on");
            Assert.IsFalse(_objects.ApplyOperation("{\"operation\":\"rest\",\"objects\":[{\"id\":\"" + Guid.NewGuid() + "\",\"revision\":2}]}"), "an object the player does not have is nothing to act on");
        }

        [Test]
        public void ARemovedObjectStopsGliding()
        {
            _objects.ApplyOperation(Pose(2, 5), 10f);
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true; // Remove uses Destroy, which edit mode complains about; it is the glide that is checked here
            try { _objects.Remove(_id); } finally { UnityEngine.TestTools.LogAssert.ignoreFailingMessages = false; }
            Assert.AreEqual(0, _objects.GlidingCount); _objects.Interpolate(10.1f);
        }
    }
}
