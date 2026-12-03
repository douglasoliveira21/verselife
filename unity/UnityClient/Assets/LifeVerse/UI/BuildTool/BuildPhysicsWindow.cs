using System;
using System.Collections.Generic;
using System.Linq;
using LifeVerse.Shared.Building;
using LifeVerse.Unity.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// "Mais sobre a física": what the Recursos tab has no room for: the drag of a moving body, where its weight is centred and the drawing of the physics solid over the selected objects.
    /// Everything goes through the same edit of the object as the rest of the panel (<c>EditPhysics</c>): the island checks it and saves it.
    /// </summary>
    public sealed class BuildPhysicsWindow : FloatingWindow
    {
        /// <summary>What the island uses when the object says nothing: the drag of a body and its turning.</summary>
        public const float DefaultDrag = .05f, DefaultAngularDrag = 1f;

        private readonly BuildEditor _b; private bool _filling;
        public BuildSpinner Drag { get; }
        public BuildSpinner AngularDrag { get; }
        public BuildSpinner[] Centre { get; } = new BuildSpinner[3];
        public Button CentreReset { get; }
        public Toggle Solids { get; }

        public BuildPhysicsWindow(ApiContext context, BuildEditor editor, Action<Func<PhysicsSettings, PhysicsSettings>> edit) : base(context.Ui, "build-physics", "Mais sobre a física", 340f, -1f, new Vector2(492, 200))
        {
            _b = editor;
            BuildSpinner Row(string label, string title, float min, float max, float step, string format) { var s = new BuildSpinner(label, 150f, title) { Min = min, Max = max, Step = step, Format = format }; s.style.height = 27; s.style.marginTop = 4; Body.Add(s); return s; }
            Drag = Row("Arrasto (freia o movimento)", "Arrasto", 0f, PhysicsRules.MaxDrag, .05f, "0.00"); Drag.Committed += v => { if (!_filling) edit(p => p with { Drag = v }); };
            AngularDrag = Row("Arrasto ao girar", "Arrasto ao girar", 0f, PhysicsRules.MaxDrag, .1f, "0.00"); AngularDrag.Committed += v => { if (!_filling) edit(p => p with { AngularDrag = v }); };
            var where = UiKit.Text("Centro de massa, em partes do tamanho do objeto (0 = no meio; para baixo e para os lados ele tomba menos).", "lv-small", "lv-muted"); where.style.whiteSpace = WhiteSpace.Normal; where.style.marginTop = 8; Body.Add(where);
            for (var axis = 0; axis < 3; axis++)
            {
                var a = axis; Centre[a] = Row(new[] { "Lado (X)", "Altura (Y)", "Fundo (Z)" }[a], "Centro de massa", -PhysicsRules.MaxCenter, PhysicsRules.MaxCenter, .05f, "0.00");
                Centre[a].Committed += v => { if (!_filling) edit(p => { var c = p.CenterOfMass ?? System.Numerics.Vector3.Zero; var next = a == 0 ? new System.Numerics.Vector3(v, c.Y, c.Z) : a == 1 ? new System.Numerics.Vector3(c.X, v, c.Z) : new System.Numerics.Vector3(c.X, c.Y, v); return p with { CenterOfMass = next }; }); };
            }
            CentreReset = UiKit.Button("Centro de massa no meio", () => edit(p => p with { CenterOfMass = null })); CentreReset.style.marginTop = 4; Body.Add(CentreReset);
            Solids = UiKit.Check("Mostrar o sólido de colisão dos selecionados", editor.ShowColliders, v => { if (!_filling) editor.ShowColliders = v; }); Solids.style.marginTop = 10; Body.Add(Solids);
            var key = UiKit.Text("Azul: fixo · laranja: físico · violeta: cinemático · verde: gatilho. Em um modelo importado, a forma pode ser mais simples que o desenho.", "lv-small", "lv-muted"); key.style.whiteSpace = WhiteSpace.Normal; key.style.marginTop = 4; Body.Add(key);
            _b.Changed += Refresh; Closed += () => _b.Changed -= Refresh; Refresh();
        }

        private void Refresh()
        {
            var states = _b.Selection.Select(id => _b.Latest(id)).Where(s => s != null).ToList(); var has = states.Count > 0;
            var physics = states.Select(s => PhysicsRules.Read(s.PhysicsJson)).ToList();
            float? Same(Func<PhysicsSettings, float> read) => physics.Count == 0 ? null : physics.Select(read).Distinct().Count() > 1 ? (float?)null : read(physics[0]);
            _filling = true;
            try
            {
                foreach (var s in new[] { Drag, AngularDrag }.Concat(Centre)) s.SetEnabled(has); CentreReset.SetEnabled(has);
                Drag.Show(has ? Same(p => p.Drag ?? DefaultDrag) : null); AngularDrag.Show(has ? Same(p => p.AngularDrag ?? DefaultAngularDrag) : null);
                Centre[0].Show(has ? Same(p => p.CenterOfMass?.X ?? 0f) : null); Centre[1].Show(has ? Same(p => p.CenterOfMass?.Y ?? 0f) : null); Centre[2].Show(has ? Same(p => p.CenterOfMass?.Z ?? 0f) : null);
                Solids.SetValueWithoutNotify(_b.ShowColliders);
            }
            finally { _filling = false; }
        }
    }
}
