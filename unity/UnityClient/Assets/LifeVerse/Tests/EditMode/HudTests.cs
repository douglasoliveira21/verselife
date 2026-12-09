using System;
using System.Linq;
using LifeVerse.Shared.Avatar;
using LifeVerse.Shared.Building;
using LifeVerse.Shared.Items;
using LifeVerse.Unity.Avatar;
using LifeVerse.Unity.UI;
using NUnit.Framework;
using UnityEngine;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>The HUDs (objects worn on the screen): their space, their settings from the platform, the editor's numbers and the menus that offer them.</summary>
    public sealed class HudTests
    {
        private static readonly Vector2[] Screens = { new Vector2(1280, 720), new Vector2(1366, 768), new Vector2(1920, 1080), new Vector2(2560, 1440), new Vector2(3840, 2160), new Vector2(2560, 1080), new Vector2(5120, 1440) };

        [Test]
        public void EveryPointIsOnEveryScreenAndTheOffsetIsInHudMetres()
        {
            foreach (var screen in Screens)
                foreach (var point in HudLayout.Points)
                {
                    var (x, y) = HudLayout.Center(point, 0f, 0f, screen.x, screen.y);
                    Assert.IsTrue(x - HudLayout.Cell / 2f >= 0f && x + HudLayout.Cell / 2f <= screen.x && y - HudLayout.Cell / 2f >= 0f && y + HudLayout.Cell / 2f <= screen.y, point + " fora de " + screen);
                    Assert.IsTrue(HudLayout.IsReachable(point, 0f, 0f, 1f, 1f, screen.x, screen.y));
                    var (mx, my) = HudLayout.Center(point, 1f, 1f, screen.x, screen.y); Assert.AreEqual(x + HudLayout.PixelsPerMetre, mx, .01f); Assert.AreEqual(y - HudLayout.PixelsPerMetre, my, .01f);   // X right, Y up
                    var (ox, oy) = HudLayout.OffsetFor(point, mx, my, screen.x, screen.y); Assert.AreEqual(1f, ox, 1e-4f); Assert.AreEqual(1f, oy, 1e-4f);
                    var shown = HudAttachments.ScreenPoint(new AttachmentData { Point = point, Position = new[] { 1f, 1f, 0f } }, screen); Assert.AreEqual(mx, shown.x, .01f); Assert.AreEqual(screen.y - my, shown.y, .01f);
                }
            var top = HudLayout.Center("hud_top_left", 0, 0, 1920, 1080); var right = HudLayout.Center("hud_bottom_right", 0, 0, 1920, 1080);
            Assert.Less(top.X, 960f); Assert.Less(top.Y, 540f); Assert.Greater(right.X, 960f); Assert.Greater(right.Y, 540f);
            Assert.Greater(HudLayout.Center("hud_center2", 0, 0, 1920, 1080).Y, HudLayout.Center("hud_center", 0, 0, 1920, 1080).Y, "o segundo centro fica logo abaixo do primeiro");
        }

        [Test]
        public void AHudPushedOffTheScreenComesBack()
        {
            foreach (var screen in Screens)
                foreach (var point in HudLayout.Points)
                {
                    var (x, y) = HudLayout.Recover(point, 24f, -24f, 1f, 1f, screen.x, screen.y); Assert.IsTrue(HudLayout.IsReachable(point, x, y, 1f, 1f, screen.x, screen.y), point + " em " + screen);
                    var kept = HudLayout.Recover(point, .1f, .1f, 1f, 1f, screen.x, screen.y); Assert.AreEqual(.1f, kept.X, 1e-5f, "uma HUD ao alcance fica onde está"); Assert.AreEqual(.1f, kept.Y, 1e-5f);
                }
            // made on a 4K screen at the right edge, seen on a small one: reachable again after recovering
            var far = HudLayout.OffsetFor("hud_top_left", 3700, 100, 3840, 2160); Assert.IsFalse(HudLayout.IsReachable("hud_top_left", far.X, far.Y, 1, 1, 1280, 720));
            var back = HudLayout.Recover("hud_top_left", far.X, far.Y, 1, 1, 1280, 720); Assert.IsTrue(HudLayout.IsReachable("hud_top_left", back.X, back.Y, 1, 1, 1280, 720));
        }

        [Test]
        public void TheSettingsComeFromTheAttachmentAndMissingOnesAreTheDefault()
        {
            var id = Guid.NewGuid();
            var json = "{\"attachments\":[{\"id\":\"" + id + "\",\"assetId\":\"" + Guid.NewGuid() + "\",\"name\":\"Medidor\",\"point\":\"hud_top_right\",\"pointName\":\"HUD\",\"position\":[0.5,-0.25,2],\"rotation\":[0,0,45],\"scale\":[1,1,1],\"equipped\":true,\"order\":3," +
                       "\"hud\":{\"visible\":false,\"locked\":true,\"opacity\":0.4,\"layer\":7,\"minimized\":true,\"label\":\"Meu medidor\",\"interactive\":false}}," +
                       "{\"id\":\"" + Guid.NewGuid() + "\",\"assetId\":\"" + Guid.NewGuid() + "\",\"name\":\"Outro\",\"point\":\"hud_center\",\"position\":[0,0,0],\"rotation\":[0,0,0],\"scale\":[1,1,1],\"equipped\":true,\"hud\":null}]}";
            var list = AttachmentData.ParseList(json, out _); Assert.AreEqual(2, list.Count);
            var a = list[0]; Assert.IsTrue(a.IsHud); Assert.IsFalse(a.Hud.Visible); Assert.IsTrue(a.Hud.Locked); Assert.AreEqual(.4f, a.Hud.Opacity, 1e-4f); Assert.AreEqual(7, a.Hud.Layer); Assert.IsTrue(a.Hud.Minimized); Assert.IsFalse(a.Hud.Interactive);
            Assert.AreEqual("Meu medidor", a.Label); Assert.AreEqual(2f, a.Position[2]);
            Assert.AreEqual(HudSettings.Default, list[1].Hud); Assert.AreEqual("Outro", list[1].Label);
            var copy = a.Copy(); copy.Position[0] = 9f; Assert.AreEqual(.5f, a.Position[0], "a cópia do editor não mexe no original");
        }

        [Test]
        public void TheOneOnTopIsTheBiggerLayerThenTheBiggerDepthThenTheLaterOne()
        {
            Assert.Greater(HudLayout.Compare((1, 0f, 0), (0, 9f, 9)), 0); Assert.Greater(HudLayout.Compare((0, 2f, 0), (0, 1f, 9)), 0); Assert.Greater(HudLayout.Compare((0, 1f, 2), (0, 1f, 1)), 0); Assert.AreEqual(0, HudLayout.Compare((0, 1f, 1), (0, 1f, 1)));
        }

        [Test]
        public void TheEditorMovesInHudMetresTurnsInDegreesAndKeepsTheLimits()
        {
            Assert.AreEqual(1f, HudEditor.AmountFor(AttachmentEditRules.Tool.Move, HudLayout.PixelsPerMetre), 1e-5f);
            Assert.AreEqual(45f, HudEditor.AmountFor(AttachmentEditRules.Tool.Rotate, 90f), 1e-5f);
            Assert.AreEqual(1f, HudEditor.AmountFor(AttachmentEditRules.Tool.Scale, HudLayout.Cell), 1e-5f);
            var rules = new AttachmentEditRules(new Placement(new float[3], new float[3], new[] { 1f, 1f, 1f })) { Reach = HudLayout.MaxOffset, PositionStep = 0f, RotationStep = 0f };
            var moved = rules.Dragged(rules.Now, AttachmentEditRules.Tool.Move, 0, 6f); Assert.AreEqual(6f, moved.P[0], 1e-5f, "a HUD vai mais longe que os 2 m do corpo");
            Assert.AreEqual(HudLayout.MaxOffset, rules.Dragged(rules.Now, AttachmentEditRules.Tool.Move, 1, 100f).P[1], 1e-5f);
            rules.KeepProportions = true; var bigger = rules.Dragged(rules.Now, AttachmentEditRules.Tool.Scale, 0, 1f); Assert.AreEqual(2f, bigger.S[0], 1e-4f); Assert.AreEqual(2f, bigger.S[1], 1e-4f);
            rules.KeepProportions = false; var wide = rules.Dragged(rules.Now, AttachmentEditRules.Tool.Scale, 0, 1f); Assert.AreEqual(2f, wide.S[0], 1e-4f); Assert.AreEqual(1f, wide.S[1], 1e-4f, "por eixo, só aquele eixo muda");
            var limited = HudEditor.Limit(new Placement(new[] { 99f, -99f, 50f }, new[] { 270f, -190f, 10f }, new[] { 0f, 99f, 1f }));
            Assert.AreEqual(HudLayout.MaxOffset, limited.P[0]); Assert.AreEqual(-HudLayout.MaxOffset, limited.P[1]); Assert.AreEqual(HudLayout.MaxDepth, limited.P[2], "a profundidade tem o seu próprio limite");
            Assert.AreEqual(-90f, limited.R[0], 1e-4f); Assert.AreEqual(170f, limited.R[1], 1e-4f); Assert.AreEqual(.05f, limited.S[0], 1e-5f); Assert.AreEqual(10f, limited.S[1], 1e-5f);
            var body = new AttachmentEditRules(new Placement(new float[3], new float[3], new[] { 1f, 1f, 1f })) { PositionStep = 0f }; Assert.AreEqual(AttachmentEditRules.MaxOffset, body.Dragged(body.Now, AttachmentEditRules.Tool.Move, 0, 6f).P[0], 1e-5f, "no corpo o limite segue 2 m");
        }

        [Test]
        public void TheMenusOfferTheScreenForOnesOwnThings()
        {
            var mine = Guid.NewGuid();
            var own = ObjectContextActions.For(new ObjectFacts(mine, mine, ItemRights.All));
            Assert.IsTrue(own.Any(c => c.Action == ObjectAction.AttachHud && c.Enabled && c.Label == "Anexar à HUD")); Assert.IsTrue(own.Any(c => c.Action == ObjectAction.AttachBody && c.Enabled && c.Label == "Anexar ao avatar"));
            Assert.IsTrue(own.Any(c => c.Action == ObjectAction.Take)); Assert.IsTrue(own.Any(c => c.Action == ObjectAction.Edit)); Assert.IsTrue(own.Any(c => c.Action == ObjectAction.Inspect)); Assert.IsTrue(own.Any(c => c.Action == ObjectAction.Delete));
            var locked = ObjectContextActions.For(new ObjectFacts(mine, mine, ItemRights.All, EditLocked: true)); Assert.IsFalse(locked.First(c => c.Action == ObjectAction.AttachHud).Enabled, "bloqueado não sai do mundo");
            var others = ObjectContextActions.For(new ObjectFacts(mine, Guid.NewGuid(), ItemRights.All)); Assert.IsFalse(others.Any(c => c.Action == ObjectAction.AttachHud || c.Action == ObjectAction.AttachBody), "o objeto de outra pessoa não vai para a sua tela");
            var package = InventoryContextActions.For(new InventoryFacts("packages", ItemRights.All)); Assert.IsTrue(package.Any(c => c.Action == InventoryAction.AttachHud));
            var model = InventoryContextActions.For(new InventoryFacts("models", ItemRights.All, Attachable: true)); Assert.IsTrue(model.Any(c => c.Action == InventoryAction.AttachHud)); Assert.IsTrue(model.Any(c => c.Action == InventoryAction.Attach));
            var worn = InventoryContextActions.For(new InventoryFacts("packages", ItemRights.All, Attached: true)); Assert.IsFalse(worn.Any(c => c.Action == InventoryAction.AttachHud)); Assert.IsTrue(worn.Any(c => c.Action == InventoryAction.Detach));
        }

        [Test]
        public void ThePointChoiceOffersTheEightPointsInTheirPlaces()
        {
            var points = HudPointPicker.Places.Select(p => p.Point).ToList();
            CollectionAssert.AreEquivalent(HudLayout.Points, points);
            foreach (var place in HudPointPicker.Places) Assert.IsTrue(place.X is >= 0f and <= 1f && place.Y is >= 0f and <= 1f && place.Top.Length > 0 && place.Bottom.Length > 0, place.Point);
            var place2 = HudPointPicker.Places.First(p => p.Point == "hud_top_right"); Assert.AreEqual(1f, place2.X); Assert.AreEqual(0f, place2.Y);
            Assert.Greater(HudPointPicker.ScreenWidth, HudPointPicker.ButtonWidth * 3f + HudPointPicker.Gap * 2f - 1f, "three buttons fit across the drawing");
            Assert.Greater(HudPointPicker.ScreenHeight, HudPointPicker.ButtonHeight * 3f + HudPointPicker.Gap * 2f - 1f, "three buttons fit down the drawing");
        }
    }
}
