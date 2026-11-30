using System;
using System.Collections.Generic;
using System.Linq;
using LifeVerse.Unity.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>The menu ⋮ organised as the Second Life viewer's: entries with keys, marks, grey states and submenus, drawn in the sheet of menus and walked with the keyboard.</summary>
    public sealed class MenuTests
    {
        private UiRoot _ui;
        [SetUp] public void Make() => _ui = UiRoot.Create(new UserSettings());
        [TearDown] public void Clean() { if (_ui != null) UnityEngine.Object.DestroyImmediate(_ui.gameObject); }

        /// <summary>What a click does (the action the button keeps), as the self-check presses buttons.</summary>
        private static void Press(Button button)
        {
            var clicked = typeof(Clickable).GetField("clicked", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(button.clickable) as Action;
            Assert.IsNotNull(clicked, "the button does something"); clicked();
        }

        private Hud Bar()
        {
            var hud = new Hud(_ui, new NotificationCenter(_ui));
            hud.Register("Mais", Hud.FixedTool, () => { hud.ToggleSheet(); return null; });
            return hud;
        }

        [Test]
        public void LinesOnlySeparateGroupsAndHiddenEntriesAreLeftOut()
        {
            var tidy = MenuEntry.Tidy(new[] { MenuEntry.Line(), MenuEntry.Do("a", "A", "", null), MenuEntry.Line(), MenuEntry.Line(), MenuEntry.Do("b", "B", "", null).ShowWhen(() => false), MenuEntry.Line(), MenuEntry.Do("c", "C", "", null), MenuEntry.Line() });
            CollectionAssert.AreEqual(new[] { "A", "-", "C" }, tidy.Select(e => e.Label));
        }

        [Test]
        public void KeysMarksAndGreyEntries()
        {
            Assert.AreEqual("Ctrl+Shift+F", MenuEntry.Do("x", "X", "", null).Keys(Key.F, shift: true).KeyWords);
            Assert.AreEqual("Alt+Shift+S", MenuEntry.Do("x", "X", "", null).Keys(Key.S, ctrl: false, shift: true, alt: true).KeyWords);
            Assert.AreEqual("Ctrl+0", MenuEntry.Do("x", "X", "", null).Keys(Key.Digit0).KeyWords);
            var old = MenuEntry.FromWords("Construir   B", "hammer", null); Assert.AreEqual("Construir", old.Label); Assert.AreEqual("B", old.KeyWords);
            var ran = 0; var on = false; var why = "Escolha um objeto primeiro.";
            var entry = MenuEntry.Do("x", "X", "", () => ran++).Mark(() => on).GreyWhen(() => why);
            Assert.IsFalse(entry.TryRun(), "a grey entry does nothing"); Assert.AreEqual(0, ran); Assert.IsFalse(entry.IsOn);
            why = null; on = true; Assert.IsTrue(entry.TryRun()); Assert.AreEqual(1, ran); Assert.IsTrue(entry.IsOn);
            var broken = MenuEntry.Do("y", "Y", "", null).Mark(() => throw new InvalidOperationException()); Assert.IsFalse(broken.IsOn, "a rule that fails reads as off, the menu still opens");
        }

        [Test]
        public void TheSameKeyTwiceIsAClashUnlessItIsTheSameEntry()
        {
            var one = MenuEntry.Do("gestures", "Gestos", "", null).Keys(Key.G); var again = MenuEntry.Do("gestures", "Gestos", "", null).Keys(Key.G);
            Assert.IsEmpty(MenuShortcuts.Clashes(new[] { one, again }), "one entry in two menus");
            var other = MenuEntry.Do("groups", "Grupos", "", null).Keys(Key.G);
            Assert.AreEqual(1, MenuShortcuts.Clashes(new[] { one, other }).Count());
            Assert.IsEmpty(MenuShortcuts.Clashes(new[] { one, MenuEntry.Do("groups", "Grupos", "", null).Keys(Key.G, shift: true) }), "Shift makes another key");
        }

        [Test]
        public void TheSheetDrawsMarksGreyEntriesSubmenusAndHidesAHiddenMenu()
        {
            var hud = Bar(); var ran = ""; var developer = false;
            hud.AddMenu("Eu", new List<MenuEntry>
            {
                MenuEntry.Do("me.inventory", "Inventário", "bag", () => ran = "inventário").Keys(Key.I).Mark(() => true),
                MenuEntry.Do("me.grey", "Cinza", "", () => ran = "cinza").GreyWhen(() => "Porque sim."),
                MenuEntry.Sub("me.sub", "Tirar", "minus", () => new List<MenuEntry> { MenuEntry.Do("me.sub.a", "Camiseta", "", () => ran = "camiseta"), MenuEntry.Sub("me.sub.deep", "Mais", "", () => new List<MenuEntry> { MenuEntry.Do("me.sub.deep.b", "Fundo", "", () => ran = "fundo") }) }),
            });
            hud.AddMenu("Desenvolver", new List<MenuEntry> { MenuEntry.Do("de.x", "Diagnóstico", "", null) }, () => developer);
            hud.OpenSheet();
            Assert.IsNull(hud.Sheet.Q<Button>("menu-Desenvolver"), "hidden until turned on"); CollectionAssert.AreEqual(new[] { "Eu", "Desenvolver" }, hud.MenuTitles);
            var inventory = hud.Sheet.Q<Button>("item-Inventário"); Assert.IsTrue(inventory.ClassListContains("lv-sheet-item-on")); Assert.IsNotNull(inventory.Q<Icon>(), "the mark");
            CollectionAssert.AreEqual(new[] { "Inventário", "Ctrl+I" }, inventory.Query<Label>().ToList().Select(l => l.text));
            var grey = hud.Sheet.Q<Button>("item-Cinza"); Assert.IsTrue(grey.ClassListContains("lv-sheet-item-off")); Assert.AreEqual("Porque sim.", grey.tooltip);
            Press(grey);
            Assert.AreEqual("", ran, "a grey entry does nothing"); Assert.IsTrue(hud.Sheet.IsOpen, "and the sheet stays");
            var sub = hud.Sheet.Q<Button>("item-Tirar"); Assert.IsTrue(sub.ClassListContains("lv-sheet-item-sub"));
            var first = hud.Sheet.OpenFlyout((MenuEntry)sub.userData, sub, 1); Assert.AreEqual(1, hud.Sheet.Flyouts.Count); Assert.IsNotNull(first.Q<Button>("item-Camiseta"));
            var deep = first.Q<Button>("item-Mais"); hud.Sheet.OpenFlyout((MenuEntry)deep.userData, deep, 2); Assert.AreEqual(2, hud.Sheet.Flyouts.Count, "a submenu of a submenu");
            hud.Sheet.CloseFlyouts(1); Assert.AreEqual(1, hud.Sheet.Flyouts.Count);
            Press(first.Q<Button>("item-Camiseta"));
            Assert.AreEqual("camiseta", ran); Assert.IsFalse(hud.Sheet.IsOpen, "doing it closes the sheet"); Assert.AreEqual(0, hud.Sheet.Flyouts.Count, "and its submenus");
            developer = true; hud.OpenSheet(); Assert.IsNotNull(hud.Sheet.Q<Button>("menu-Desenvolver"), "turned on, it shows");
            Assert.AreEqual("me.sub.deep.b", hud.EntryOf("me.sub.deep.b")?.Id, "the entries of the submenus are found by their id (for the keys)");
            hud.CloseSheet();
        }

        [Test]
        public void TheWindowOfAnEntryOpensOnceAndComesToTheFront()
        {
            var hud = Bar(); var made = 0;
            FloatingWindow Make() { made++; return new FloatingWindow(_ui, "menu-test", "Teste", 200f, 100f, Vector2.zero); }
            var first = hud.Show("menu-test", Make); var second = hud.Show("menu-test", Make);
            Assert.AreSame(first, second); Assert.AreEqual(1, made); Assert.IsTrue(hud.IsOpen("menu-test"));
            first.Close(); Assert.IsFalse(hud.IsOpen("menu-test")); hud.Show("menu-test", Make); Assert.AreEqual(2, made, "closed, it opens again");
        }
    }
}
