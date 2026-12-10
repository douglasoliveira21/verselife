using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LifeVerse.Unity.UI
{
    /// <summary>An item of the inventory being dragged out of its window.</summary>
    public sealed class DroppedItem
    {
        public Guid ItemId, AssetId; public string Name = "", Category = "";
        public DroppedItem() { }
        public DroppedItem(Guid item, Guid asset, string name, string category) { ItemId = item; AssetId = asset; Name = name ?? ""; Category = category ?? ""; }
    }

    /// <summary>What dropping an item does (as in the Second Life viewer).</summary>
    public enum DropAction { None, Place, Script, Texture, Content }

    /// <summary>
    /// The rules of dropping an item of the inventory in the world, kept apart from the screen so they can be tested.
    /// On the ground: a construction or a model is placed there. On an object: a script becomes a script of that object, a picture
    /// becomes its texture, a construction or model is placed on its surface, and anything else goes into its contents. Holding Ctrl
    /// puts any item into the contents (Second Life's Ctrl-drop). The island still decides whether the person may build there.
    /// </summary>
    public static class InventoryDrop
    {
        public static bool Placeable(string category) => category is "packages" or "models" or "objects";

        public static DropAction ActionFor(string category, bool overObject, bool ctrl)
        {
            if (!overObject) return Placeable(category) ? DropAction.Place : DropAction.None;
            if (category == "scripts") return DropAction.Script;
            if (ctrl) return DropAction.Content;
            if (category == "textures") return DropAction.Texture;
            return Placeable(category) ? DropAction.Place : DropAction.Content;
        }

        /// <summary>Why an item cannot go on the ground, in words.</summary>
        public static string GroundRefusal(string category) => category == "scripts" ? "Um script vai dentro de um objeto: solte-o sobre o objeto." : "Esse tipo de item não fica solto no chão: solte-o sobre um objeto para pô-lo no conteúdo dele.";

        /// <summary>The contents of an object with one more entry, or null when it is already there or full (64 items).</summary>
        public static string WithEntry(string contentJson, Guid asset, string name, string category)
        {
            JsonArray array; try { array = JsonNode.Parse(string.IsNullOrWhiteSpace(contentJson) ? "[]" : contentJson) as JsonArray ?? new JsonArray(); } catch (JsonException) { array = new JsonArray(); }
            if (array.Count >= 64 || array.OfType<JsonObject>().Any(x => x["assetId"]?.GetValue<string>() == asset.ToString())) return null;
            name = string.IsNullOrWhiteSpace(name) ? "Item" : name.Trim();
            array.Add(new JsonObject { ["assetId"] = asset.ToString(), ["name"] = name.Length > 120 ? name.Substring(0, 120) : name, ["category"] = string.IsNullOrEmpty(category) ? "objects" : category });
            return array.ToJsonString();
        }

        /// <summary>The contents with one entry swapped for another (a notecard saved inside an object), or null when the old one is not there.</summary>
        public static string Replaced(string contentJson, Guid old, Guid asset, string name)
        {
            JsonArray array; try { array = JsonNode.Parse(string.IsNullOrWhiteSpace(contentJson) ? "[]" : contentJson) as JsonArray ?? new JsonArray(); } catch (JsonException) { return null; }
            var entry = array.OfType<JsonObject>().FirstOrDefault(x => x["assetId"]?.GetValue<string>() == old.ToString()); if (entry == null) return null;
            entry["assetId"] = asset.ToString(); entry["name"] = name.Length > 120 ? name.Substring(0, 120) : name; return array.ToJsonString();
        }

        /// <summary>
        /// Whether a ray of the screen meets the own avatar: a box around the body (0,7 m wide, as tall as the person) standing on the feet. A box and not the meshes, so it works
        /// with any body, in first person (the body hidden) and while the clothes are still loading.
        /// </summary>
        public static bool HitsAvatar(UnityEngine.Ray ray, UnityEngine.Vector3 feet, float height = 1.85f)
        {
            if (height <= 0f) return false;
            return new UnityEngine.Bounds(feet + UnityEngine.Vector3.up * (height / 2f), new UnityEngine.Vector3(.7f, height, .7f)).IntersectRay(ray);
        }

        /// <summary>The material with a picture of the inventory on one face only (the face under the cursor, as in Second Life); a negative face means the whole object.</summary>
        public static string WithFaceTexture(string materialJson, Guid asset, int face)
        {
            if (face < 0) return WithTexture(materialJson, asset);
            JsonObject material; try { material = JsonNode.Parse(string.IsNullOrWhiteSpace(materialJson) ? "{}" : materialJson) as JsonObject ?? new JsonObject(); } catch (JsonException) { material = new JsonObject(); }
            BuildWindow.EditFaces(material, new[] { face }, e => { e.Remove("builtin"); e.Remove("noTexture"); e["texture"] = asset.ToString(); });
            return material.ToJsonString();
        }

        /// <summary>The material of an object with a picture of the inventory as its texture (the patterns of the system are taken off).</summary>
        public static string WithTexture(string materialJson, Guid asset)
        {
            JsonObject material; try { material = JsonNode.Parse(string.IsNullOrWhiteSpace(materialJson) ? "{}" : materialJson) as JsonObject ?? new JsonObject(); } catch (JsonException) { material = new JsonObject(); }
            material.Remove("builtin"); material.Remove("noTexture"); material["texture"] = asset.ToString(); return material.ToJsonString();
        }
    }
}
