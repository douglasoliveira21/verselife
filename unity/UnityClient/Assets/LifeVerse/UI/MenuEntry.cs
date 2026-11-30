using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.InputSystem;

namespace LifeVerse.Unity.UI
{
    /// <summary>A key with Ctrl, Shift or Alt that runs an entry of the menu from anywhere in the game, as the Second Life viewer's (Ctrl+I the inventory, Ctrl+M the map).</summary>
    public sealed class MenuShortcut
    {
        public Key Key; public bool Ctrl, Shift, Alt;
        /// <summary>Only shown on the entry: another part of the game already answers the key (Ctrl+Z in the building), so the menu must not run it a second time.</summary>
        public bool ShownOnly;

        public MenuShortcut(Key key, bool ctrl = true, bool shift = false, bool alt = false) { Key = key; Ctrl = ctrl; Shift = shift; Alt = alt; }

        public string Text => (Ctrl ? "Ctrl+" : "") + (Alt ? "Alt+" : "") + (Shift ? "Shift+" : "") + KeyWord(Key);

        public bool SameAs(MenuShortcut other) => other != null && other.Key == Key && other.Ctrl == Ctrl && other.Shift == Shift && other.Alt == Alt;

        /// <summary>The key as written on the menu ("I", "0", "F12", ".").</summary>
        public static string KeyWord(Key key)
        {
            if (key >= Key.A && key <= Key.Z) return ((char)('A' + (key - Key.A))).ToString();
            if (key >= Key.Digit1 && key <= Key.Digit9) return ((char)('1' + (key - Key.Digit1))).ToString();
            switch (key) { case Key.Digit0: return "0"; case Key.Period: return "."; case Key.Comma: return ","; case Key.Home: return "Home"; case Key.Escape: return "Esc"; }
            return key.ToString();
        }
    }

    /// <summary>
    /// One entry of the menu ⋮: what it says, its picture, what it does, and the rules that draw it — the key, a mark when it is on, why it is grey, whether it shows at all, and the entries of
    /// its submenu. The entries only call what the game already has (a window, the camera, the avatar); the menu never keeps a second copy of a feature.
    /// </summary>
    public sealed class MenuEntry
    {
        public string Id, Label, Icon; public Action Run;
        /// <summary>A key of the game shown at the end of the line ("B", "F12"), read when the menu opens so a key changed in the settings shows as it is.</summary>
        public Func<string> KeyText;
        public MenuShortcut Shortcut;
        /// <summary>Not null: the entry has a mark, on when this says so.</summary>
        public Func<bool> Checked;
        /// <summary>Not null and saying something: the entry is grey and this is why (shown as its tip).</summary>
        public Func<string> Unavailable;
        /// <summary>Not null and false: the entry is not drawn.</summary>
        public Func<bool> Visible;
        /// <summary>Not null: the entry opens a submenu with these entries (asked when it opens).</summary>
        public Func<IReadOnlyList<MenuEntry>> Children;
        public string Tip;
        public bool IsLine { get; private set; }

        public const string LineLabel = "-";
        public static MenuEntry Line() => new MenuEntry { IsLine = true, Label = LineLabel };

        public static MenuEntry Do(string id, string label, string icon, Action run) => new MenuEntry { Id = id, Label = label, Icon = icon, Run = run };
        public static MenuEntry Sub(string id, string label, string icon, Func<IReadOnlyList<MenuEntry>> children) => new MenuEntry { Id = id, Label = label, Icon = icon, Children = children };

        public MenuEntry Keys(Key key, bool ctrl = true, bool shift = false, bool alt = false) { Shortcut = new MenuShortcut(key, ctrl, shift, alt); return this; }
        public MenuEntry KeysShown(Key key, bool ctrl = true, bool shift = false, bool alt = false) { Shortcut = new MenuShortcut(key, ctrl, shift, alt) { ShownOnly = true }; return this; }
        public MenuEntry GameKey(Func<string> text) { KeyText = text; return this; }
        public MenuEntry Mark(Func<bool> on) { Checked = on; return this; }
        public MenuEntry GreyWhen(Func<string> why) { Unavailable = why; return this; }
        public MenuEntry ShowWhen(Func<bool> shown) { Visible = shown; return this; }
        public MenuEntry WithTip(string tip) { Tip = tip; return this; }

        public bool IsSubmenu => Children != null;
        public bool Shown => !IsLine && (Visible == null || Safe(Visible, true));
        public string WhyGrey => Unavailable == null ? null : Safe(Unavailable, null);
        public bool IsOn => Checked != null && Safe(Checked, false);
        public string KeyWords => Shortcut != null ? Shortcut.Text : KeyText != null ? Safe(KeyText, "") : "";

        /// <summary>The entries of the submenu that show, with no line at the start, at the end or twice in a row.</summary>
        public IReadOnlyList<MenuEntry> ShownChildren() => Tidy(Children == null ? null : Safe(Children, null));

        /// <summary>The entries that show, lines only between two groups.</summary>
        public static IReadOnlyList<MenuEntry> Tidy(IEnumerable<MenuEntry> entries)
        {
            var list = new List<MenuEntry>(); if (entries == null) return list;
            foreach (var e in entries)
            {
                if (e == null) continue;
                if (e.IsLine) { if (list.Count > 0 && !list[list.Count - 1].IsLine) list.Add(e); continue; }
                if (e.Shown) list.Add(e);
            }
            while (list.Count > 0 && list[list.Count - 1].IsLine) list.RemoveAt(list.Count - 1);
            return list;
        }

        /// <summary>Every entry under these, submenus included (to look up a shortcut or an id).</summary>
        public static IEnumerable<MenuEntry> All(IEnumerable<MenuEntry> entries)
        {
            foreach (var e in entries ?? Enumerable.Empty<MenuEntry>())
            {
                if (e == null || e.IsLine) continue; yield return e;
                if (e.Children != null) foreach (var c in All(Safe(e.Children, null))) yield return c;
            }
        }

        /// <summary>Runs the entry if it can: a grey entry or a submenu does nothing. True when it ran.</summary>
        public bool TryRun() { if (IsLine || IsSubmenu || Run == null || !string.IsNullOrEmpty(WhyGrey)) return false; Run(); return true; }

        /// <summary>An older entry written as (words, picture, action), with the key after three spaces ("Construir   B").</summary>
        public static MenuEntry FromWords(string label, string icon, Action run)
        {
            if (label == LineLabel) return Line();
            var parts = label.Split(new[] { "   " }, StringSplitOptions.RemoveEmptyEntries); var words = parts.Length > 0 ? parts[0].Trim() : label;
            var entry = Do(words, words, icon, run); if (parts.Length > 1) { var key = parts[parts.Length - 1].Trim(); entry.KeyText = () => key; }
            return entry;
        }

        private static T Safe<T>(Func<T> f, T fallback) { try { return f(); } catch (Exception) { return fallback; } }
    }
}

namespace LifeVerse.Unity.UI
{
    /// <summary>Finds the entry of the menu whose key (with Ctrl, Shift and Alt exactly as held) went down this frame.</summary>
    public static class MenuShortcuts
    {
        public static MenuEntry Find(IEnumerable<MenuEntry> entries, Keyboard board)
        {
            if (board == null) return null;
            bool ctrl = board.ctrlKey.isPressed, shift = board.shiftKey.isPressed, alt = board.altKey.isPressed;
            foreach (var entry in entries)
            {
                var s = entry.Shortcut; if (s == null || s.ShownOnly || s.Ctrl != ctrl || s.Shift != shift || s.Alt != alt) continue;
                var key = board[s.Key]; if (key != null && key.wasPressedThisFrame) return entry;
            }
            return null;
        }

        /// <summary>Two different entries answering the same key (an entry shown in two menus, with the same id, is one).</summary>
        public static IEnumerable<(MenuEntry First, MenuEntry Second)> Clashes(IEnumerable<MenuEntry> entries)
        {
            var seen = new List<MenuEntry>();
            foreach (var e in entries)
            {
                if (e.Shortcut == null) continue;
                var other = seen.FirstOrDefault(o => o.Shortcut.SameAs(e.Shortcut) && o.Id != e.Id); if (other != null) yield return (other, e);
                if (seen.All(o => o.Id != e.Id)) seen.Add(e);
            }
        }
    }
}
