using System;
using System.Collections.Generic;
using LifeVerse.Unity.Avatar;
using LifeVerse.Unity.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>The hour and the weather as this person wants to see them: only on their own screen, nobody else notices. "Da ilha" goes back to what the island (or the parcel) says.</summary>
    public sealed class LocalSkyWindow : FloatingWindow
    {
        public static readonly (string Name, float? Hour)[] Hours = { ("Da ilha", null), ("Nascer do sol", 6.3f), ("Meio-dia", 12f), ("Pôr do sol", 17.7f), ("Meia-noite", 0f) };
        public static readonly (string Name, string Weather)[] Weathers = { ("Da ilha", null), ("Limpo", "clear"), ("Nublado", "cloudy"), ("Chuva", "rain"), ("Tempestade", "storm"), ("Neblina", "fog") };
        private readonly Func<IslandEnvironment> _environment;
        private readonly List<Button> _hours = new List<Button>(), _weathers = new List<Button>();

        public LocalSkyWindow(UiRoot ui, Func<IslandEnvironment> environment) : base(ui, "local-sky", "Hora e clima só para você", 360f, -1f, new Vector2(430, 110))
        {
            _environment = environment;
            var note = UiKit.Text("Muda só a sua tela, até você sair da ilha. As outras pessoas continuam vendo a ilha como ela está.", "lv-small", "lv-muted"); note.style.whiteSpace = WhiteSpace.Normal; Body.Add(note);
            Body.Add(UiKit.Text("Hora", "lv-bold", "lv-accent")); var hours = Wrapped(); Body.Add(hours);
            for (var i = 0; i < Hours.Length; i++) { var n = i; var button = UiKit.Button(Hours[i].Name, () => ChooseHour(n)); _hours.Add(button); hours.Add(button); }
            Body.Add(UiKit.Text("Clima", "lv-bold", "lv-accent")); var weathers = Wrapped(); Body.Add(weathers);
            for (var i = 0; i < Weathers.Length; i++) { var n = i; var button = UiKit.Button(Weathers[i].Name, () => ChooseWeather(n)); _weathers.Add(button); weathers.Add(button); }
            Mark();
        }

        private static VisualElement Wrapped() { var row = new VisualElement(); row.style.flexDirection = FlexDirection.Row; row.style.flexWrap = Wrap.Wrap; return row; }

        public void ChooseHour(int index) { var e = _environment(); if (e == null || index < 0 || index >= Hours.Length) return; e.LocalHour = Hours[index].Hour; Mark(); }
        public void ChooseWeather(int index) { var e = _environment(); if (e == null || index < 0 || index >= Weathers.Length) return; e.LocalWeather = Weathers[index].Weather; Mark(); }

        private void Mark()
        {
            var e = _environment();
            for (var i = 0; i < _hours.Count; i++) _hours[i].EnableInClassList("lv-btn-primary", e != null && Nullable.Equals(e.LocalHour, Hours[i].Hour));
            for (var i = 0; i < _weathers.Count; i++) _weathers[i].EnableInClassList("lv-btn-primary", e != null && e.LocalWeather == Weathers[i].Weather);
        }
    }
}
