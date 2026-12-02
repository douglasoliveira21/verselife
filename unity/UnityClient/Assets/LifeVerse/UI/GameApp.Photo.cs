using System;
using System.Text.Json;
using UnityEngine;

namespace LifeVerse.Unity.UI
{
    /// <summary>The person's own photo on the medallion of the bar: fetched once after signing in and again when they change it.</summary>
    public sealed partial class GameApp
    {
        private Guid _photoOf; private bool _photoAsked; private Texture2D _photo;

        /// <summary>Asks for the photo of the person signed in, once (and again after <see cref="ProfileHubWindow.OwnPhotoChanged"/>).</summary>
        private void LoadOwnPhoto()
        {
            var me = Context?.Api?.UserId ?? Guid.Empty; if (me == Guid.Empty || Hud == null) return;
            if (_photoOf != me) { _photoOf = me; _photoAsked = false; ShowPhoto(null); ProfileHubWindow.OwnPhotoChanged -= PhotoChanged; ProfileHubWindow.OwnPhotoChanged += PhotoChanged; }
            if (_photoAsked) return; _photoAsked = true;
            Ui.Root.Then(Context.Api.ApiAsync("GET", "/api/v1/users/" + me + "/profile/full"), r =>
            {
                if (r.Status != 200 || _photoOf != me) return;
                bool has; try { using var d = JsonDocument.Parse(r.Body); has = d.RootElement.TryGetProperty("hasPhoto", out var h) && h.ValueKind == JsonValueKind.True; } catch (JsonException) { return; }
                if (!has) { ShowPhoto(null); return; }
                Ui.Root.Then(Context.Api.GetBytesAsync("/api/v1/users/" + me + "/profile/photo"), b =>
                {
                    if (b.Status != 200 || b.Bytes == null || _photoOf != me) return;
                    var texture = new Texture2D(2, 2); if (LifeVerse.Unity.World.Pictures.Load(texture, b.Bytes)) ShowPhoto(texture); else Destroy(texture);
                });
            });
        }

        private void PhotoChanged() { _photoAsked = false; }

        private void ShowPhoto(Texture2D texture)
        {
            Hud.SetPhoto(texture); if (_photo != null) Destroy(_photo); _photo = texture;
        }
    }
}
