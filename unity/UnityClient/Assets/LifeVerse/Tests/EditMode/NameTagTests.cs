using System.Reflection;
using LifeVerse.Unity.Avatar;
using NUnit.Framework;
using UnityEngine;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>The name over one's own head: it stays in third person even when the camera is pulled in close (the ground behind it, looking up from below), and goes in first person.</summary>
    public sealed class NameTagTests
    {
        private static void Tick(AvatarView view) => typeof(AvatarView).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(view, null);

        [Test]
        public void OwnNameStaysWhenTheCameraComesCloseAndGoesInFirstPerson()
        {
            var view = AvatarView.Create(1, "eu", Color.cyan); var eye = new GameObject("Camera") { tag = "MainCamera" }; eye.AddComponent<Camera>();
            bool own = AvatarView.ShowOwnName, others = AvatarView.ShowNames; AvatarView.ShowOwnName = AvatarView.ShowNames = true;
            var elsewhere = new System.Collections.Generic.List<Camera>();   // a main camera another test left behind would be the one Camera.main finds
            foreach (var other in Camera.allCameras) if (other.gameObject != eye && other.CompareTag("MainCamera")) { elsewhere.Add(other); other.tag = "Untagged"; }
            try
            {
                Assert.AreSame(eye.GetComponent<Camera>(), Camera.main);
                view.External = true; var tag = view.NameTag.position;
                eye.transform.position = tag + new Vector3(0f, -.35f, -.5f); Tick(view);   // .6 m away: the camera pulled in by the ground behind
                Assert.IsTrue(view.NameShown, "in third person, one's own name stays with the camera close");
                view.SetFirstPersonView(true); Tick(view); Assert.IsFalse(view.NameShown, "in first person it goes");
                view.SetFirstPersonView(false); eye.transform.position = tag + new Vector3(0f, 0f, -.1f); Tick(view); Assert.IsFalse(view.NameShown, "with the camera inside the name it goes");
                eye.transform.position = tag + new Vector3(0f, 0f, -4f); Tick(view); Assert.IsTrue(view.NameShown, "at the usual distance it shows");

                view.External = false; eye.transform.position = tag + new Vector3(0f, -.35f, -.5f); Tick(view);
                Assert.IsFalse(view.NameShown, "somebody else's name still hides with the camera at their head, as before");
            }
            finally { foreach (var other in elsewhere) if (other != null) other.tag = "MainCamera"; AvatarView.ShowOwnName = own; AvatarView.ShowNames = others; Object.DestroyImmediate(view.gameObject); Object.DestroyImmediate(eye); }
        }
    }
}
