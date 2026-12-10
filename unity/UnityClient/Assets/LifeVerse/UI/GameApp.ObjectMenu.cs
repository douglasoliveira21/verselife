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
    /// The menu of the right button on an object of the world, in two forms that offer the same actions: the quick ring (the first seven that can be used now, and "Mais…") and the full
    /// menu (every action that fits the object, the ones that cannot be used now greyed out with the reason). Which actions fit is decided by <see cref="ObjectContextActions"/> from who
    /// the person is to the object and what its rights allow; every action calls what the game already has (the build editor, the purchase window…), and the island checks it again.
    /// </summary>
    public sealed partial class GameApp
    {
        /// <summary>What the client knows about an object for its menu: its state, every part of its linkset (it alone when it is not linked) and the facts the menu is decided from.</summary>
        public (WorldObjectState State, List<Guid> Linkset, ObjectFacts Facts) ObjectFactsOf(Guid id)
        {
            var objects = Client?.Objects; var state = objects?.StateOf(id); if (state == null) return (null, new List<Guid>(), null);
            var linkset = state.GroupId is { } group ? objects.Ids.Where(other => objects.StateOf(other)?.GroupId == group).ToList() : new List<Guid> { id };
            if (!linkset.Contains(id)) linkset.Add(id);
            var rights = ObjectContextActions.LinksetRights(linkset.Select(part => objects.StateOf(part)?.OwnerRights ?? state.OwnerRights));
            string heldBy = null; if (Builder != null) foreach (var part in linkset) if (Builder.HeldByOther(part, out var who)) { heldBy = who; break; }
            var (saleType, price) = BuildEditor.SaleOf(state);
            var facts = new ObjectFacts(Api.UserId, state.OwnerUserId, rights, linkset.Any(part => objects.StateOf(part)?.EditLocked == true), AnyoneCopy(state.PermissionsJson), saleType, price, BuildEditor.PayPriceOf(state),
                BuildCarried(state).Count, linkset.Count, heldBy, IslandAdmin, Builder != null, PhysicsRules.Read(state.PhysicsJson) is { Physical: true, Kinematic: false, Pushable: true },
                string.Equals(state.PrimitiveType, "mesh", StringComparison.OrdinalIgnoreCase) && PhysicsRules.Read(state.PhysicsJson).CollisionShape == "triangle");   // an administrator of the island may return or delete other people's objects
            return (state, linkset, facts);
        }

        private static bool AnyoneCopy(string permissionsJson)
        {
            try { return System.Text.Json.Nodes.JsonNode.Parse(string.IsNullOrWhiteSpace(permissionsJson) ? "{}" : permissionsJson)?["anyoneCopy"] is System.Text.Json.Nodes.JsonValue v && v.TryGetValue<bool>(out var on) && on; }
            catch (Exception exception) when (exception is System.Text.Json.JsonException || exception is InvalidOperationException || exception is FormatException) { return false; }
        }

        /// <summary>
        /// What a left click on the object does by itself, from the click action its owner chose in the Geral tab (like the Second Life "click action"):
        /// buy, pay, sit, open or zoom, when that action is in this person's menu and usable now (one does not buy one's own object, so its owner gets the menu).
        /// Null for "touch", for nothing chosen and for an action this person cannot use: then the click opens the menu, as before.
        /// </summary>
        public ObjectAction? PrimaryClickAction(Guid id)
        {
            var (state, _, facts) = ObjectFactsOf(id); if (state == null) return null;
            ObjectAction? wanted = state.ClickAction switch { "buy" => ObjectAction.Buy, "pay" => ObjectAction.Pay, "sit" => ObjectAction.Sit, "open" => ObjectAction.Open, "zoom" => ObjectAction.Zoom, _ => (ObjectAction?)null };
            if (wanted is not { } action) return null;
            return ObjectContextActions.For(facts).Any(choice => choice.Action == action && choice.Enabled) ? action : null;
        }

        /// <summary>The quick ring for an object: the first actions that can be used now, then "Mais…" for the full menu.</summary>
        public List<RadialItem> ObjectRadial(Guid id, Vector2 screen, UnityEngine.Bounds box, Vector3 topGame)
        {
            var (state, _, facts) = ObjectFactsOf(id); var items = new List<RadialItem>(); if (state == null) return items;
            foreach (var choice in ObjectContextActions.Quick(ObjectContextActions.For(facts))) { var action = choice.Action; items.Add(new RadialItem(choice.Label, () => RunObjectAction(action, id, box, topGame, UiPoint(screen)), choice.Enabled, choice.Hint)); }
            items.Add(new RadialItem("Mais…", () => ClickWorld(screen), true, "Todas as ações deste objeto."));
            return items;
        }

        /// <summary>The full menu: every action that fits the object, greyed out with the reason when it cannot be used now, and what its rights are.</summary>
        private void FillObjectMenu(FloatingWindow menu, Guid id, UnityEngine.Bounds box, Vector3 topGame, Vector2 at)
        {
            var (state, linkset, facts) = ObjectFactsOf(id); if (state == null) return;
            var mine = facts.Owner == facts.Me && facts.Me != Guid.Empty;
            var who = mine ? "Seu objeto" : facts.Owner == Guid.Empty ? "Sem dono" : "De outra pessoa"; var parts = linkset.Count > 1 ? " · conjunto de " + linkset.Count + " peças" : "";
            menu.Body.Add(UiKit.Text(who + parts + " · " + RightsText(facts.OwnerRights) + (facts.EditLocked ? " · bloqueado" : "") + (facts.HeldBy != null ? " · em edição por " + facts.HeldBy : ""), "lv-small"));
            foreach (var choice in ObjectContextActions.For(facts))
            {
                var action = choice.Action; var button = UiKit.Button(choice.Label, () => { menu.Close(); RunObjectAction(action, id, box, topGame, at); }, choice.Order == 0 ? "lv-btn-primary" : "lv-btn");
                button.SetEnabled(choice.Enabled); if (!string.IsNullOrEmpty(choice.Hint)) button.tooltip = choice.Hint; menu.Body.Add(button);
            }
        }

        /// <summary>The rights in words: "copiar · modificar · transferir", or what is missing.</summary>
        public static string RightsText(int rights)
        {
            var copy = LifeVerse.Shared.Items.ItemRights.Has(rights, LifeVerse.Shared.Items.Right.Copy); var modify = LifeVerse.Shared.Items.ItemRights.Has(rights, LifeVerse.Shared.Items.Right.Modify); var transfer = LifeVerse.Shared.Items.ItemRights.Has(rights, LifeVerse.Shared.Items.Right.Transfer);
            return (copy ? "copiar" : "sem cópia") + " · " + (modify ? "modificar" : "sem modificar") + " · " + (transfer ? "transferir" : "sem transferir");
        }

        /// <summary>Does one action of the menu on an object (the island refuses what the person may not do, and the refusal is said in words).</summary>
        public void RunObjectAction(ObjectAction action, Guid id, UnityEngine.Bounds box, Vector3 topGame, Vector2 at)
        {
            var (state, linkset, facts) = ObjectFactsOf(id); if (state == null) { Notices.Show("Este objeto não está mais aqui.", NoticeKind.Warn); return; }
            bool NeedBuilder() { if (Builder != null) return true; Notices.Show("Entre numa ilha para construir.", NoticeKind.Warn); return false; }
            void Edit(IReadOnlyList<Guid> ids, string tab = null) { if (!NeedBuilder()) return; if (!Builder.Active) ToggleBuild(); BuildPanel?.SetMode(BuildMode.Edit); Builder.Select(ids); if (tab != null) BuildPanel?.Show(tab); }
            void Said(string message) => Notices.Show(message, message.Contains("não") || message.Contains("recus") ? NoticeKind.Warn : NoticeKind.Good);
            switch (action)
            {
                case ObjectAction.Touch: TouchObject(id); break;
                case ObjectAction.Sit: SitOnObject(id, topGame); break;
                case ObjectAction.Hold: StartHolding(id); break;
                case ObjectAction.Zoom: ZoomTo(box); break;
                case ObjectAction.Open: OpenObjectContents(state, BuildCarried(state)); break;
                case ObjectAction.Buy: if (NeedBuilder()) new PurchaseWindow(Context, Builder, state).Open(); break;
                case ObjectAction.Pay: new PaymentWindow(Context, state).Open(); break;
                case ObjectAction.Take: if (NeedBuilder() && Builder.Take(new[] { id }, null, Said)) Notices.Show("Guardando no inventário…", NoticeKind.Info); break;
                case ObjectAction.TakeCopy: if (NeedBuilder() && Builder.TakeCopy(new[] { id }, null, Said)) Notices.Show("Guardando uma cópia no inventário…", NoticeKind.Info); break;
                case ObjectAction.Duplicate: if (NeedBuilder() && Builder.Duplicate(new[] { id }) > 0) Notices.Show("Criando a cópia…", NoticeKind.Info); break;
                case ObjectAction.Edit: case ObjectAction.EditLinkset: Edit(linkset); break;
                case ObjectAction.EditPart: Edit(new[] { id }); break;
                case ObjectAction.Properties: if (facts.Owner == facts.Me) Edit(linkset, "Geral"); else OpenInspect(state, linkset, facts, at); break;
                case ObjectAction.Inspect: OpenInspect(state, linkset, facts, at); break;
                case ObjectAction.Rename: OpenRename(state, at); break;
                case ObjectAction.Delete: if (NeedBuilder() && Builder.Delete(linkset)) Notices.Show(linkset.Count > 1 ? "Conjunto apagado (Ctrl+Z no modo construir desfaz)." : "Objeto apagado (Ctrl+Z no modo construir desfaz).", NoticeKind.Info); break;
                case ObjectAction.Protect: case ObjectAction.Unprotect: if (NeedBuilder()) Builder.Protect(linkset, action == ObjectAction.Protect); break;
                case ObjectAction.ReturnToOwner: if (NeedBuilder()) Builder.Return(linkset); break;
                case ObjectAction.Scripts: new LuaEditorWindow(Context, _island, id).Open(); break;
                case ObjectAction.AttachHud: AskHudPoint("Anexar à HUD: " + (state.Name.Length > 0 ? state.Name : "objeto"), point => TakeToHud(linkset.Count > 0 ? linkset[0] : id, point), at); break;
                case ObjectAction.AttachBody: TakeToBody(linkset.Count > 0 ? linkset[0] : id); break;
                case ObjectAction.RebuildCollision: if (NeedBuilder()) RebuildCollision(state); break;
            }
        }

        /// <summary>"Inspecionar": who made it, who owns it, what the rights let one do (as the island judges them), the parts of the linkset.</summary>
        private void OpenInspect(WorldObjectState state, List<Guid> linkset, ObjectFacts facts, Vector2 at)
        {
            var window = new FloatingWindow(Ui, "object-inspect", "Inspecionar: " + (state.Name.Length > 0 ? state.Name : "Objeto"), 360f, -1f, at); window.MoveTo(at);
            if (!string.IsNullOrWhiteSpace(state.Description)) window.Body.Add(UiKit.Text(state.Description, "lv-body"));
            var rights = UiKit.Text("Permissões: " + RightsText(facts.OwnerRights), "lv-body"); window.Body.Add(rights);
            window.Body.Add(UiKit.Text(linkset.Count > 1 ? "Conjunto de " + linkset.Count + " peças: " + string.Join(", ", linkset.Select(part => Client?.Objects?.StateOf(part)?.Name ?? "?").Take(12)) + (linkset.Count > 12 ? "…" : "") : "Peça única.", "lv-small"));
            if (facts.EditLocked) window.Body.Add(UiKit.Text("Bloqueado contra edição.", "lv-small"));
            if (facts.SaleType != "none") window.Body.Add(UiKit.Text("À venda (" + facts.SaleType + ") por VC$ " + facts.SalePrice.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")) + ".", "lv-small"));
            var creator = state.CreatorUserId; var owner = state.OwnerUserId;
            if (creator != Guid.Empty) window.Body.Add(UiKit.Button("Perfil de quem criou", () => new ProfileHubWindow(Context, creator).Open()));
            if (owner != Guid.Empty && owner != creator) window.Body.Add(UiKit.Button("Perfil do dono", () => new ProfileHubWindow(Context, owner).Open()));
            window.Open();
            if (_island == Guid.Empty) return;
            Ui.ScreenLayer.Then(Api.ApiAsync("GET", "/api/v1/worlds/islands/" + _island + "/objects/" + state.Id + "/rights"), r =>   // the rights as the island judges them (with those of the parts it hangs from)
            {
                if (r.Status != 200) return; var answer = Json.One(r.Body); var text = answer.Text("rightsText"); var next = answer.Text("nextOwnerText");
                if (!string.IsNullOrEmpty(text)) rights.text = "Permissões: " + text + (string.IsNullOrEmpty(next) ? "" : "\nPróximo dono: " + next);
            });
        }

        /// <summary>"Renomear": a new name, sent as an ordinary change of the object (the island refuses it when the object cannot be modified).</summary>
        private void OpenRename(WorldObjectState state, Vector2 at)
        {
            if (Builder == null) return; var id = state.Id;
            var window = new FloatingWindow(Ui, "object-rename", "Renomear", 300f, -1f, at); window.MoveTo(at);
            var field = UiKit.Field("Nome", false, 120, state.Name); window.Body.Add(field);
            void Save() { var name = (field.value ?? "").Trim(); if (name.Length == 0) return; if (Builder.Edit(new[] { id }, s => s.Name = name, "renomear")) { Notices.Show("Nome alterado.", NoticeKind.Good); window.Close(); } }
            field.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { Save(); e.StopPropagation(); } });
            window.Body.Add(UiKit.Button("Salvar", Save, "lv-btn-primary")); window.Open(); field.Focus();
        }
    }
}
