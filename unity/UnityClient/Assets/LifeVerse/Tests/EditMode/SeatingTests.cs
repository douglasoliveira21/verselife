using System;
using LifeVerse.Shared.Networking;
using LifeVerse.Unity.Avatar;
using LifeVerse.Unity.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>
    /// Sitting and getting up, whatever put the avatar down: the one controller (AvatarSeating), the walking keys going to the camera and not to the body, the camera moving round the seated avatar,
    /// and the "Levantar" button of the HUD appearing, waiting and going away.
    /// </summary>
    public sealed class SeatingTests
    {
        private UiRoot _ui;
        [SetUp] public void Make() => _ui = UiRoot.Create(new UserSettings());
        [TearDown] public void Clean() { if (_ui != null) UnityEngine.Object.DestroyImmediate(_ui.gameObject); }

        private static void Press(Button button)
        {
            var clicked = typeof(Clickable).GetField("clicked", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(button.clickable) as Action;
            Assert.IsNotNull(clicked, "the button does something"); clicked();
        }

        [Test]
        public void SittingSettlesIntoTheSeatedCameraAndGettingUpWaitsForTheIsland()
        {
            var seating = new AvatarSeating(); var seen = 0; seating.Changed += _ => seen++;
            seating.Observe(NetworkPosture.Standing, 0f); Assert.AreEqual(SeatingState.Standing, seating.State); Assert.IsFalse(seating.KeysToCamera); Assert.IsFalse(seating.ShowsStandButton);
            seating.Observe(NetworkPosture.SeatedObject, 1f);
            Assert.AreEqual(SeatingState.Sitting, seating.State); Assert.IsTrue(seating.KeysToCamera, "the keys leave the body at once"); Assert.IsTrue(seating.ShowsStandButton);
            seating.Observe(NetworkPosture.SeatedObject, 1f + AvatarSeating.SettleSeconds + .01f); Assert.AreEqual(SeatingState.SeatedCamera, seating.State);
            Assert.IsTrue(seating.RequestStand(2f)); Assert.AreEqual(SeatingState.StandingUp, seating.State);
            Assert.IsFalse(seating.RequestStand(2.1f), "pressing again while getting up sends nothing"); Assert.IsTrue(seating.ShowsStandButton); Assert.IsFalse(seating.CanStand);
            seating.Observe(NetworkPosture.SeatedObject, 2.5f); Assert.AreEqual(SeatingState.StandingUp, seating.State, "still waiting");
            seating.Observe(NetworkPosture.Standing, 2.7f);
            Assert.AreEqual(SeatingState.Standing, seating.State); Assert.IsFalse(seating.KeysToCamera); Assert.IsFalse(seating.ShowsStandButton);
            Assert.AreEqual(1, seating.Sittings); Assert.AreEqual(1, seating.Standings); Assert.AreEqual(4, seen, "sitting, seated, getting up, standing");
            seating.Observe(NetworkPosture.SeatedGround, 3f); Assert.IsTrue(seating.ShowsStandButton, "sitting again shows the button again"); Assert.AreEqual(2, seating.Sittings);
        }

        [Test]
        public void IfTheIslandDoesNotAnswerThePersonIsStillSeatedAndMayPressAgain()
        {
            var seating = new AvatarSeating(); seating.Observe(NetworkPosture.SeatedGround, 0f); seating.Observe(NetworkPosture.SeatedGround, 1f);
            Assert.IsTrue(seating.RequestStand(1f));
            seating.Observe(NetworkPosture.SeatedGround, 1f + AvatarSeating.StandTimeout + .1f);
            Assert.AreEqual(SeatingState.SeatedCamera, seating.State); Assert.AreEqual(1, seating.StandFailures); Assert.IsTrue(seating.CanStand);
            Assert.IsTrue(seating.RequestStand(9f));
        }

        [Test]
        public void TheOriginIsKnownWhateverPutThePersonDown()
        {
            var seating = new AvatarSeating();
            seating.Observe(NetworkPosture.SeatedGround, 0f); Assert.AreEqual(SeatOrigin.Ground, seating.Origin); seating.Observe(NetworkPosture.Standing, 1f);
            seating.AskedForObject(2f); seating.Observe(NetworkPosture.SeatedObject, 2.4f); Assert.AreEqual(SeatOrigin.Object, seating.Origin, "a chair the person clicked"); seating.Observe(NetworkPosture.Standing, 3f);
            seating.Observe(NetworkPosture.SeatedObject, 20f); Assert.AreEqual(SeatOrigin.Script, seating.Origin, "nobody asked: a script did it"); Assert.IsTrue(seating.ShowsStandButton, "and the button is there all the same"); seating.Observe(NetworkPosture.Standing, 21f);
            seating.Observe(NetworkPosture.Driving, 22f); Assert.AreEqual(SeatOrigin.Vehicle, seating.Origin); Assert.IsTrue(seating.ShowsStandButton); Assert.IsFalse(seating.KeysToCamera, "driving, the keys drive");
        }

        [Test]
        public void LosingTheSeatOnTheIslandStandsThePersonUpHere()
        {
            // a teleport, the seat deleted, a script's avatar.stand: the island stands them up without being asked
            var seating = new AvatarSeating(); seating.Observe(NetworkPosture.SeatedObject, 0f); seating.Observe(NetworkPosture.SeatedObject, 1f);
            seating.Observe(NetworkPosture.Standing, 2f);
            Assert.AreEqual(SeatingState.Standing, seating.State); Assert.IsFalse(seating.ShowsStandButton); Assert.AreEqual(SeatOrigin.None, seating.Origin);
        }

        [Test]
        public void SeatedTheWalkingKeysGoToTheCameraAndNeverToTheBody()
        {
            var held = new PlayerInputSample { Forward = 1f, Right = -1f, Jump = true, Run = true, Fast = true };
            var body = LocalPlayer.ToCamera(held, out var camera);
            Assert.AreEqual(0f, body.Forward); Assert.AreEqual(0f, body.Right); Assert.IsFalse(body.Jump); Assert.IsFalse(body.Descend); Assert.IsFalse(body.Run); Assert.IsFalse(body.Fast);
            Assert.AreEqual(new Vector3(-1f, 1f, 1f), camera, "W forward, A left, jump up");
            body = LocalPlayer.ToCamera(new PlayerInputSample { Forward = -1f, Descend = true, Sit = true }, out camera);
            Assert.AreEqual(new Vector3(0f, -1f, -1f), camera); Assert.IsTrue(body.Sit, "the sit key still gets up");
        }

        [Test]
        public void TheSeatedCameraCirclesComesCloserAndRisesButNeverMovesTheAvatar()
        {
            var root = new GameObject("seated camera"); var avatar = new GameObject("avatar"); avatar.transform.position = new Vector3(1f, 2f, 3f);
            try
            {
                var follow = root.AddComponent<FollowCamera>(); follow.Interactive = false; follow.Yaw = 0f; follow.Pitch = 14f; follow.Distance = 5f;
                follow.MoveSeated(new Vector3(-1f, 0f, 0f), 1f); Assert.AreEqual(FollowCamera.SeatedOrbitSpeed, follow.Yaw, 1e-3f, "A: round to the left");
                follow.MoveSeated(new Vector3(1f, 0f, 0f), 2f); Assert.AreEqual(-FollowCamera.SeatedOrbitSpeed, follow.Yaw, 1e-3f, "D: round to the right");
                follow.MoveSeated(new Vector3(0f, 0f, 1f), .5f); Assert.AreEqual(5f - FollowCamera.SeatedDollySpeed * .5f, follow.Distance, 1e-3f, "W: closer");
                follow.MoveSeated(new Vector3(0f, 0f, -1f), 10f); Assert.AreEqual(FollowCamera.MaxDistance, follow.Distance, 1e-3f, "S: farther, up to the limit");
                follow.MoveSeated(new Vector3(0f, 0f, 1f), 10f); Assert.AreEqual(FollowCamera.MinDistance, follow.Distance, 1e-3f, "and no closer than the limit");
                follow.MoveSeated(new Vector3(0f, 1f, 0f), 1f); Assert.AreEqual(14f + FollowCamera.SeatedPitchSpeed, follow.Pitch, 1e-3f, "up: over the avatar");
                follow.MoveSeated(new Vector3(0f, -1f, 0f), 10f); Assert.AreEqual(FollowCamera.SeatedMinPitch, follow.Pitch, 1e-3f, "down: no lower than the limit");
                follow.ZoomTarget = new Vector3(4f, 0f, 4f); follow.ZoomDistance = 6f; var distance = follow.Distance;
                follow.MoveSeated(new Vector3(0f, 0f, 1f), .5f); Assert.AreEqual(6f - FollowCamera.SeatedDollySpeed * .5f, follow.ZoomDistance, 1e-3f, "looking at a point (ALT), W comes closer to it"); Assert.AreEqual(distance, follow.Distance);
                follow.ZoomTarget = null; follow.SetFirstPerson(true); var yaw = follow.Yaw;
                follow.MoveSeated(new Vector3(1f, 0f, 1f), .5f); Assert.AreEqual(yaw + FollowCamera.SeatedOrbitSpeed * .5f, follow.Yaw, 1e-3f, "through the eyes, D turns the head"); Assert.Less(follow.Pitch, 0f, "and W looks up");
                Assert.AreEqual(new Vector3(1f, 2f, 3f), avatar.transform.position, "the avatar never moves");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(avatar); }
        }

        [Test]
        public void TheStandButtonShowsWhileSeatedWaitsWhileGettingUpAndGoesAway()
        {
            var pressed = 0; var button = new StandButton(() => pressed++); var seating = new AvatarSeating();
            button.Show(seating); Assert.IsFalse(button.Shown, "standing: no button");
            seating.Observe(NetworkPosture.SeatedObject, 0f); button.Show(seating);
            Assert.IsTrue(button.Shown); Assert.IsTrue(button.Button.enabledSelf); Assert.AreEqual("Levantar", button.Button.text); Assert.AreEqual("stand-up", button.Button.name);
            Press(button.Button); Assert.AreEqual(1, pressed); Assert.AreEqual(1, button.Presses);
            seating.RequestStand(1f); button.Show(seating); Assert.IsTrue(button.Shown); Assert.IsFalse(button.Button.enabledSelf); Assert.AreEqual(StandButton.Waiting, button.Button.text);
            seating.Observe(NetworkPosture.Standing, 1.5f); button.Show(seating); Assert.IsFalse(button.Shown, "standing again: gone");
            seating.Observe(NetworkPosture.SeatedGround, 3f); button.Show(seating); Assert.IsTrue(button.Shown, "and back when sitting again"); Assert.IsTrue(button.Button.enabledSelf);
            button.Show(null); Assert.IsFalse(button.Shown, "leaving the island");
        }

        [Test]
        public void TheHudCarriesTheButtonInTheMiddleOverTheBar()
        {
            var hud = new Hud(_ui, new NotificationCenter(_ui)); var asked = 0; hud.StandPressed = () => asked++; hud.Show();
            Assert.AreSame(_ui.HudLayer, hud.Stand.parent, "on the HUD, not in a window");
            Assert.IsTrue(hud.Stand.ClassListContains("lv-stand-wrap")); Assert.AreEqual(Hud.StandOverBar, hud.Stand.style.bottom.value.value, 1e-3f);
            Press(hud.Stand.Button); Assert.AreEqual(1, asked, "the button does what the game set");
            hud.SetToolbarEdge("left"); Assert.AreEqual(Hud.StandAlone, hud.Stand.style.bottom.value.value, 1e-3f, "with the bar on a side it stays at the bottom");
            hud.Hide(); Assert.IsNull(hud.Stand.parent);
        }

        [Test]
        public void EachSeatKeyGoesToOnePlaceTheCameraOrTheScript()
        {
            var chair = LifeVerse.Shared.Building.SeatControlSet.Default;
            Assert.AreEqual(new Vector3(-1f, 1f, 1f), LocalPlayer.SplitSeatKeys(new Vector3(-1f, 1f, 1f), chair, out var none)); Assert.AreEqual(0, none, "a chair: everything is the camera's");
            var car = new LifeVerse.Shared.Building.SeatControlSet(LifeVerse.Shared.Building.SeatControlMode.Vehicle, new System.Collections.Generic.Dictionary<string, string>());
            Assert.AreEqual(Vector3.zero, LocalPlayer.SplitSeatKeys(new Vector3(-1f, 1f, 1f), car, out var driven), "a car: the camera gets no key (the mouse still turns it)");
            Assert.AreEqual(1 << 0 | 1 << 2 | 1 << 4, driven, "W, A and Space held go to the script");
            var custom = new LifeVerse.Shared.Building.SeatControlSet(LifeVerse.Shared.Building.SeatControlMode.Custom, new System.Collections.Generic.Dictionary<string, string> { ["UP"] = "BUZINA", ["D"] = "PISCA" });
            Assert.AreEqual(new Vector3(-1f, 0f, 1f), LocalPlayer.SplitSeatKeys(new Vector3(-1f, 1f, 1f), custom, out var mine), "a custom seat takes only its keys: A and W still move the camera");
            Assert.AreEqual(1 << 4, mine);
            Assert.AreEqual(new Vector3(0f, 0f, -1f), LocalPlayer.SplitSeatKeys(new Vector3(1f, 0f, -1f), custom, out var right)); Assert.AreEqual(1 << 3, right, "D is the custom seat's, S the camera's");
        }
    }
}
