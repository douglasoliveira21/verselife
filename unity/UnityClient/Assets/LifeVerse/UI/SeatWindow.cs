using System;
using System.Collections.Generic;
using LifeVerse.Shared.Building;
using LifeVerse.Unity.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// Where people sit on one object: how many places side by side, how high over the bottom of the object, how far forward and which way they face. Saved inside the object, so the island and everybody use
    /// the same places. The island decides who may change the object.
    /// </summary>
    public sealed class SeatWindow : FloatingWindow
    {
        private static readonly List<string> Places = new List<string> { "Nenhum definido (sentam no topo)", "1 lugar", "2 lugares", "3 lugares", "4 lugares" };
        private static readonly List<string> Directions = new List<string> { "Frente do objeto", "Girado 90°", "Costas do objeto", "Girado 270°" };

        private readonly BuildEditor _builder; private readonly Guid _object;
        public readonly DropdownField Count, Facing;
        public readonly Slider Height, Forward;
        private readonly Label _height, _forward;

        public SeatWindow(UiRoot ui, BuildEditor builder, WorldObjectState state, Vector2 at) : base(ui, "object-seats", "Assentos — " + (state.Name.Length > 0 ? state.Name : "Objeto"), 340f, -1f, at)
        {
            _builder = builder; _object = state.Id;
            var now = SeatRules.Read(state.PhysicsJson);
            Body.Add(UiKit.Text("Onde as pessoas se sentam neste objeto. Todos veem os mesmos lugares.", "lv-body"));
            Count = new DropdownField("Lugares", Places, now?.Count ?? 0); Body.Add(Count);
            _height = UiKit.Text("", "lv-body"); Height = new Slider(SeatRules.MinHeight, 2f) { value = Mathf.Min(2f, now?.Height ?? .45f) }; Body.Add(_height); Body.Add(Height);
            _forward = UiKit.Text("", "lv-body"); Forward = new Slider(-1.5f, 1.5f) { value = Mathf.Clamp(now?.Forward ?? 0f, -1.5f, 1.5f) }; Body.Add(_forward); Body.Add(Forward);
            Facing = new DropdownField("Virados para", Directions, (now?.Facing ?? 0) / 90); Body.Add(Facing);
            Count.RegisterValueChangedCallback(_ => Show()); Height.RegisterValueChangedCallback(_ => Show()); Forward.RegisterValueChangedCallback(_ => Show());
            Body.Add(UiKit.Button("Salvar", () => { if (Save()) Close(); }, "lv-btn-primary"));
            Show();
        }

        private void Show()
        {
            var defined = Count.index > 0; Height.SetEnabled(defined); Forward.SetEnabled(defined); Facing.SetEnabled(defined);
            var culture = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");
            _height.text = "Altura do assento, a partir da base: " + Height.value.ToString("0.00", culture) + " m";
            _forward.text = "Mais para a frente (ou para trás): " + Forward.value.ToString("0.00", culture) + " m";
        }

        /// <summary>The seats as the window shows them (null: none defined).</summary>
        public SeatSettings Chosen => Count.index <= 0 ? null : new SeatSettings(Count.index, Height.value, Forward.value, Mathf.Max(0, Facing.index) * 90);

        /// <summary>Sends the change to the island. False when it could not even be sent (somebody else is editing the object).</summary>
        public bool Save()
        {
            var seat = Chosen;
            return _builder.Edit(new[] { _object }, s => s.PhysicsJson = SeatRules.Write(s.PhysicsJson, seat), "assentos");
        }
    }
}
