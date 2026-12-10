using System;
using System.Text.Json;
using LifeVerse.Shared.Building;
using LifeVerse.Unity.World;
using UnityEngine;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// Dropping an item of the inventory in the world (the Second Life viewer's drag and drop): what is under the cursor decides what
    /// happens (see <see cref="InventoryDrop.ActionFor"/>). Nothing here is a permission: the island refuses a build where the person
    /// may not build, and the API refuses contents or scripts the person may not put there; the refusal comes back as words.
    /// </summary>
    public sealed partial class BuildEditor
    {
        /// <summary>The last drop, in words (for the checks).</summary>
        public string LastDrop { get; private set; } = "";
        /// <summary>The script made in an object by the last drop of a script (for the checks).</summary>
        public Guid LastDroppedScript { get; private set; }
        /// <summary>The face the last picture dropped went on (-1: the whole object), for the checks.</summary>
        public int LastDropFace { get; private set; } = -1;
        /// <summary>Asked before each drop: true puts a picture on the whole object instead of the face under the cursor (Shift held).</summary>
        public static Func<bool> WholeObjectHeld = () => false;
        private static bool WholeObject => WholeObjectHeld?.Invoke() == true;

        /// <summary>Drops an item where a ray of the screen meets the world. <paramref name="ctrl"/> puts any item into the contents of the object under it.</summary>
        public DropAction DropItem(DroppedItem item, Ray ray, bool ctrl, Action<string, bool> say)
        {
            void Tell(string text, bool bad) { LastDrop = text; Say(text); say?.Invoke(text, bad); }
            if (item == null || item.ItemId == Guid.Empty) return DropAction.None;
            if (_client() == null || _c.CurrentIsland() == Guid.Empty) { Tell("Entre numa ilha para pôr itens no mundo.", true); return DropAction.None; }
            Hook(); // the answers of the island (the object made, a refusal) arrive even when the build mode is closed

            var terrain = _terrain(); var ground = terrain != null ? terrain.Raycast(ray) : null; var reach = ground is { } below ? Mathf.Min(PlaceReach, Vector3.Distance(ray.origin, below)) : PlaceReach;
            var overObject = Objects != null && Objects.Pick(ray, reach, out var target, out _) ? target : Guid.Empty;
            var action = InventoryDrop.ActionFor(item.Category, overObject != Guid.Empty, ctrl);
            switch (action)
            {
                case DropAction.None: Tell(InventoryDrop.GroundRefusal(item.Category), true); return action;
                case DropAction.Script: ScriptInto(item, overObject, Tell); return action;
                case DropAction.Texture:
                    // on the face under the cursor (Second Life); with Shift, or when no face is found, on the whole object
                    var face = !WholeObject && Objects.PickFace(overObject, ray, out var hit) ? hit : -1; LastDropFace = face;
                    if (!Edit(new[] { overObject }, s => s.MaterialJson = InventoryDrop.WithFaceTexture(s.MaterialJson, item.AssetId, face), "textura " + item.Name)) { Tell("Não deu para mudar a textura desse objeto agora.", true); return DropAction.None; }
                    Tell("Textura «" + item.Name + "» aplicada " + (face >= 0 ? "na face " + BuildWindow.FaceName(face).ToLowerInvariant() + " de " : "em ") + NameOf(overObject) + ".", false); return action;
                case DropAction.Content: return ContentInto(item, overObject, Tell) ? action : DropAction.None;
            }
            if (!SurfaceAt(ray, out var point, out var normal)) { Tell("Solte no chão ou num objeto.", true); return DropAction.None; }
            if (item.Category == "packages") { PlacePackage(item.ItemId, text => Tell(text, text.StartsWith("Não", StringComparison.Ordinal) || text.StartsWith("Construção inválida", StringComparison.Ordinal)), point); return action; }
            var state = BuildCommands.NewState("mesh", point); state.Name = string.IsNullOrWhiteSpace(item.Name) ? "Modelo" : item.Name; state.MaterialJson = "{}"; state.PhysicsJson = PhysicsRules.ForImport(1f, 1f, 1f, ModelUploadWindow.CollisionShape);
            state.GeometryJson = JsonSerializer.Serialize(new { assetId = item.AssetId.ToString().ToLowerInvariant() });
            var middle = RestingOn(point, normal, Vector3.one); state.PositionX = middle.x; state.PositionY = middle.y; state.PositionZ = middle.z;
            if (!CreateState(state, made => Tell("«" + made.Name + "» colocado.", false))) { Tell("Entre numa ilha para pôr itens no mundo.", true); return DropAction.None; }
            Tell("Colocando «" + state.Name + "»…", false); Touch(item.ItemId); return action;
        }

        private string NameOf(Guid id) => StateOf(id)?.Name is { Length: > 0 } name ? "«" + name + "»" : "o objeto";

        /// <summary>Puts an item of the inventory into the contents of an object (what the Conteúdo tab also takes).</summary>
        public bool ContentInto(DroppedItem item, Guid objectId, Action<string, bool> tell)
        {
            if (item.Category == "scripts") { ScriptInto(item, objectId, tell); return true; }
            var state = Latest(objectId); if (state == null) { tell("Esse objeto não está mais aqui.", true); return false; }
            if (InventoryDrop.WithEntry(state.ContentJson, item.AssetId, item.Name, item.Category) == null) { tell(NameOf(objectId) + " já leva esse item (ou chegou a 64 itens).", true); return false; }
            if (!Edit(new[] { objectId }, s => s.ContentJson = InventoryDrop.WithEntry(s.ContentJson, item.AssetId, item.Name, item.Category) ?? s.ContentJson, "conteúdo")) { tell("Não deu para mudar o conteúdo desse objeto agora.", true); return false; }
            tell("«" + item.Name + "» posto no conteúdo de " + NameOf(objectId) + ".", false); Touch(item.ItemId); return true;
        }

        /// <summary>A script of the inventory dropped on an object: the API makes the object a script of its own with that code (checking the rights of both).</summary>
        public void ScriptInto(DroppedItem item, Guid objectId, Action<string, bool> tell)
        {
            var island = _c.CurrentIsland(); tell("Pondo o script «" + item.Name + "» em " + NameOf(objectId) + "…", false);
            this.Then(_c.Api.ApiAsync("POST", "/api/v1/worlds/" + island + "/objects/" + objectId + "/scripts/from-inventory", JsonSerializer.Serialize(new { itemId = item.ItemId })), r =>
            {
                if (r.Status == 201 || r.Status == 200) { LastDroppedScript = Json.One(r.Body).Id("id"); tell("Script «" + item.Name + "» posto em " + NameOf(objectId) + " e rodando.", false); Touch(item.ItemId); return; }
                var body = r.Body ?? "";
                tell(r.Status == 403 && body.Contains("no_copy") ? "Este script não pode ser copiado, então não entra num objeto."
                    : r.Status == 403 && body.Contains("no_modify") ? "O script ou o objeto não pode ser modificado: um script só entra, com o código aberto, num objeto modificável."
                    : r.Status == 403 ? "Você não pode pôr scripts nos objetos desta ilha."
                    : r.Status == 400 && body.Contains("source") ? ("O script tem erros e não foi posto: abra-o no inventário e corrija. " + ScriptErrors(body)).Trim()
                    : "Não deu para pôr o script: " + UiTasks.Explain(r.Status, r.Body), true);
            });
        }

        private static string ScriptErrors(string body) { try { using var d = JsonDocument.Parse(body); if (d.RootElement.TryGetProperty("errors", out var e) && e.TryGetProperty("source", out var s) && s.ValueKind == JsonValueKind.Array && s.GetArrayLength() > 0) return s[0].GetString() ?? ""; } catch (JsonException) { } return ""; }

        private void Touch(Guid itemId) => _c.Api.ApiAsync("POST", "/api/v1/inventory/items/" + itemId + "/used", "{}");
    }
}
