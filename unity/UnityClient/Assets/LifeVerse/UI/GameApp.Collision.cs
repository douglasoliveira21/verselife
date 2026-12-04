using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using LifeVerse.Shared.Building;
using LifeVerse.Unity.Models;
using LifeVerse.Unity.World;
using UnityEngine;

namespace LifeVerse.Unity.UI
{
    public sealed partial class GameApp
    {
        private bool _rebuildingCollision;

        /// <summary>
        /// "Refazer colisão": works out again, from the model's own file, the shape people walk on and bump into (as the upload does), keeps it with the asset, and sends each copy of the
        /// model the person owns here as an ordinary change, so the island takes the new shape at once. For models sent by an older game, whose floors stood a cube above the real one.
        /// </summary>
        private async void RebuildCollision(WorldObjectState state)
        {
            if (_rebuildingCollision) { Notices.Show("A colisão de um modelo já está sendo refeita.", NoticeKind.Info); return; }
            var asset = ModelAssetOf(state.GeometryJson); var objects = Client?.Objects;
            if (asset == null || objects?.AssetLoader == null || Api == null) { Notices.Show("Este objeto não tem um modelo para refazer a colisão.", NoticeKind.Warn); return; }
            _rebuildingCollision = true; Notices.Show("Refazendo a colisão de «" + (state.Name.Length > 0 ? state.Name : "Modelo") + "»…", NoticeKind.Info);
            try
            {
                var bytes = await objects.AssetLoader(asset.Value); if (bytes == null) { Notices.Show("Não foi possível baixar o modelo.", NoticeKind.Warn); return; }
                CollisionGeometry geometry;
                try { geometry = await Task.Run(() => CollisionBuilder.Build(ModelScene.Read(bytes), "triangle")); }
                catch (UnityException) { geometry = CollisionBuilder.Build(ModelScene.Read(bytes), "triangle"); }   // the reading needed the main thread after all
                if (geometry == null) { Notices.Show("O modelo não tem uma superfície para a colisão.", NoticeKind.Warn); return; }
                var (status, _) = await Api.ApiAsync("PUT", "/api/v1/assets/" + asset.Value.ToString().ToLowerInvariant() + "/collision", "{\"geometry\":" + geometry.ToJson() + "}");
                if (status == 404) { Notices.Show("Só quem enviou o modelo pode refazer a colisão dele.", NoticeKind.Warn); return; }
                if (status < 200 || status >= 300) { Notices.Show("A plataforma não guardou a nova colisão (" + status + ").", NoticeKind.Warn); return; }
                // every copy of the model here that is the person's: an unchanged edit, which the platform answers with the asset's new shape (the island then enforces it)
                var copies = objects.Ids.Select(objects.StateOf).Where(s => s != null && s.OwnerUserId == Api.UserId && !s.EditLocked && ModelAssetOf(s.GeometryJson) == asset).Select(s => s.Id).ToList();
                if (!copies.Contains(state.Id)) copies.Add(state.Id);
                var sent = Builder != null && Builder.Edit(copies, _ => { }, "refazer colisão", false);
                Notices.Show(sent ? "Colisão refeita" + (copies.Count > 1 ? " em " + copies.Count + " cópias." : ".") : "A colisão foi guardada; ela vale quando o objeto for mudado ou a ilha reiniciar.", sent ? NoticeKind.Good : NoticeKind.Info);
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException)) { Debug.LogWarning("[LifeVerse] refazer colisão: " + exception.Message); Notices.Show("Não foi possível refazer a colisão.", NoticeKind.Warn); }
            finally { _rebuildingCollision = false; }
        }

        private static Guid? ModelAssetOf(string geometryJson)
        {
            try { using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(geometryJson) ? "{}" : geometryJson); return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("assetId", out var value) && value.ValueKind == JsonValueKind.String && Guid.TryParse(value.GetString(), out var id) ? id : (Guid?)null; }
            catch (JsonException) { return null; }
        }
    }
}
