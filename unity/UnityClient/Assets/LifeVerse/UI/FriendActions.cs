using System;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// What can be done with a friend from any place that shows one (the friend list, the right-button menu, the person's window, the people on the map): go to them, mark them
    /// as a favourite and open their settings. One implementation, so every place does the same thing and the server's answer is said in the same words.
    /// </summary>
    public static class FriendActions
    {
        public const string Route = "/api/v1/social/friends";

        /// <summary>The words for the server's refusal to take a person to a friend.</summary>
        public static string GoToRefusal(string name, int status, string body)
        {
            body ??= "";
            return body.Contains("friend_permission") ? name + " não deixa ninguém ir até ela ou ele." : body.Contains("offline") ? name + " não está em nenhuma ilha agora." : UiTasks.Explain(status, body);
        }

        private static float? Coordinate(string text) => float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : (float?)null;

        /// <summary>Asks where the friend lets this person go and goes there: the exact spot when the friend shares it, the island otherwise. <paramref name="say"/> gets the words.</summary>
        public static void GoTo(ApiContext c, Guid id, string name, Action<string, bool> say)
        {
            c.Ui.ScreenLayer.Then(c.Api.ApiAsync("GET", Route + "/" + id + "/teleport-target"), r =>
            {
                if (r.Status != 200) { say?.Invoke(GoToRefusal(name, r.Status, r.Body), true); return; }
                var place = Json.One(r.Body); if (!Guid.TryParse(place.Text("islandId"), out var island)) { say?.Invoke("Não deu para saber onde " + name + " está.", true); return; }
                var x = Coordinate(place.Text("x")); var z = Coordinate(place.Text("z"));
                say?.Invoke("Indo até " + name + "…", false);
                if (x != null && z != null) Arrival.Go(c, island, x.Value, z.Value, say); else if (c.TravelTo != null) c.TravelTo(island, null, null); else c.EnterIsland?.Invoke(island);
            });
        }

        /// <summary>Marks a friend as a favourite, or takes the mark off.</summary>
        public static void SetFavorite(ApiContext c, Guid id, string name, bool on, Action<string, bool> say, Action done = null) =>
            c.Ui.ScreenLayer.Then(c.Api.ApiAsync("PUT", Route + "/" + id + "/settings", JsonSerializer.Serialize(new { favorite = on })), r =>
            {
                if (r.Status >= 200 && r.Status < 300) { say?.Invoke(on ? name + " entrou nos favoritos." : name + " saiu dos favoritos.", false); done?.Invoke(); } else say?.Invoke(UiTasks.Explain(r.Status, r.Body), true);
            });

        /// <summary>Opens the settings of a friend (list, silenced notices and what they may see and do), read from the friend list.</summary>
        public static FriendSettingsWindow OpenSettings(ApiContext c, Row friend, Action reload = null)
        {
            var grants = friend.Child("grants"); var window = new FriendSettingsWindow(c, friend.Id("id"), friend.First("displayName", "username"), friend.Flag("favorite"), friend.Text("category"), friend.Flag("muteNotifications"), key => grants.Flag(key), reload); window.Open(); return window;
        }

        /// <summary>Opens the settings of a friend by their id (reads the friend list first).</summary>
        public static void OpenSettings(ApiContext c, Guid id, string name, Action<string, bool> say, Action<FriendSettingsWindow> opened = null) =>
            c.Ui.ScreenLayer.Then(c.Api.ApiAsync("GET", Route + "/detailed"), r =>
            {
                if (r.Status != 200) { say?.Invoke(UiTasks.Explain(r.Status, r.Body), true); return; }
                var row = Json.Rows(r.Body).Where(x => x.Id("id") == id).Select(x => (Row?)x).FirstOrDefault();
                if (row == null) { say?.Invoke(name + " não está na sua lista de amigos.", true); return; }
                opened?.Invoke(OpenSettings(c, row.Value));
            });
    }
}
