using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using LifeVerse.IslandServer.Core;
using LifeVerse.Shared.Platform;

namespace LifeVerse.Unity.Server
{
    /// <summary>
    /// An island API that lives in memory: accepts the tickets it was given, serves an empty world and remembers nothing. It lets an island server run inside the Unity
    /// process (the self-checks, a local test island) without the real API.
    /// </summary>
    public sealed class LocalIslandApi : IIslandApi
    {
        private sealed class NotFound : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }

        private readonly Dictionary<string, Admission> _tickets = new Dictionary<string, Admission>();
        private readonly Guid _island = Guid.NewGuid();
        private HttpClient _http;
        public Guid IslandId => _island;
        public string TerrainJson = "{}";
        public HttpClient Http => _http ??= new HttpClient(new NotFound()) { BaseAddress = new Uri("http://local/") };

        /// <summary>Accepts the token as a ticket for a player with that name (and the right to sculpt the island when <paramref name="canEdit"/>).</summary>
        public Admission Issue(string token, bool canEdit, float spawnX = 0, float spawnZ = 0, string appearanceJson = "{}", Guid? userId = null)
        {
            var admission = new Admission(userId ?? Guid.NewGuid(), Guid.NewGuid(), _island, Guid.NewGuid(), Guid.NewGuid(), 11, DateTimeOffset.UtcNow.AddHours(1), token, appearanceJson, canEdit, spawnX, spawnZ, 256, null, null, null, null);
            lock (_tickets) _tickets[token] = admission;
            return admission;
        }

        public Task RegisterAsync(IslandServerConfig config, CancellationToken ct) => Task.CompletedTask;
        public Task<Admission> ValidateTicketAsync(string token, Guid islandId, CancellationToken ct)
        {
            lock (_tickets)
            {
                if (!_tickets.TryGetValue(token, out var admission)) return Task.FromResult<Admission>(null);
                _tickets[token] = admission with { TokenId = Guid.NewGuid() }; // a ticket is for one entry; the same name can come back
                return Task.FromResult(admission with { TokenId = Guid.NewGuid() });
            }
        }
        public Task<IslandWorldSnapshot> LoadWorldAsync(CancellationToken ct) => Task.FromResult(new IslandWorldSnapshot(_island, 1, TerrainJson, "{}", ""));
        public Task<SaveWorldResult> SaveWorldAsync(long expectedVersion, string terrainJson, string environmentJson, string integrityHash, CancellationToken ct) => Task.FromResult(new SaveWorldResult(true, false, expectedVersion + 1));
        public Task<IReadOnlyList<ServerCommand>> HeartbeatAsync(int players, ServerReport report, CancellationToken ct) => Task.FromResult<IReadOnlyList<ServerCommand>>(Array.Empty<ServerCommand>());
        public Task<LocationAnswer> SaveLocationsAsync(IReadOnlyList<PlayerLocation> players, CancellationToken ct) => Task.FromResult(new LocationAnswer(players.Count, null));
        public Task<int> ConfirmArrivalAsync(Guid transferId, CancellationToken ct) => Task.FromResult(204);
        /// <summary>The vehicles this island has (the tests put one near the spawn point).</summary>
        public readonly List<VehicleRow> Vehicles = new List<VehicleRow>();
        public Task<IReadOnlyList<VehicleRow>> GetVehiclesAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<VehicleRow>>(Vehicles.ToArray());
                /// <summary>Accepts create, update and delete the way the real API answers them: the object as the island will see it ("objectState"), or the id of what went away.</summary>
        public Task<(int Status, string Body)> BuildOperationAsync(string json, CancellationToken ct)
        {
            using var document = System.Text.Json.JsonDocument.Parse(json); var root = document.RootElement; var operation = root.GetProperty("operation").GetString();
            if (operation == "delete") { _known.Remove(root.GetProperty("objectId").GetGuid()); return Task.FromResult((200, "{\"operation\":\"delete\",\"objectId\":\"" + root.GetProperty("objectId").GetGuid() + "\"}")); }
            if (operation == "duplicate") return Task.FromResult(Duplicate(root));
            if (operation != "create" && operation != "update") return Task.FromResult((404, "{}"));
            var id = operation == "create" ? Guid.NewGuid() : root.GetProperty("objectId").GetGuid(); var fields = new Dictionary<string, object>();
            foreach (var property in root.GetProperty("object").EnumerateObject()) fields[property.Name] = property.Value.ValueKind == System.Text.Json.JsonValueKind.Number ? (object)property.Value.GetDouble() : property.Value.ValueKind == System.Text.Json.JsonValueKind.String ? property.Value.GetString() : null;
            fields["id"] = id; fields["ownerUserId"] = root.GetProperty("userId").GetGuid(); fields["creatorUserId"] = root.GetProperty("userId").GetGuid(); fields["revision"] = root.TryGetProperty("expectedRevision", out var seen) && seen.ValueKind == System.Text.Json.JsonValueKind.Number ? seen.GetInt32() + 1 : 1; _known[id] = new Dictionary<string, object>(fields);
            return Task.FromResult((200, System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object> { ["operation"] = operation, ["objectId"] = id, ["objectState"] = fields })));
        }
        /// <summary>What the objects made through this fake look like, so "Criar cópia" can copy them as the real API does (a copy beside the original, moved by the offset asked for).</summary>
        private readonly Dictionary<Guid, Dictionary<string, object>> _known = new Dictionary<Guid, Dictionary<string, object>>();

        private (int Status, string Body) Duplicate(System.Text.Json.JsonElement root)
        {
            var copies = new List<Dictionary<string, object>>(); var sources = new List<Guid>(); var actor = root.GetProperty("userId").GetGuid();
            double Offset(string name) => root.TryGetProperty(name, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.Number ? v.GetDouble() : 0;
            foreach (var item in root.GetProperty("objectIds").EnumerateArray())
            {
                if (!Guid.TryParse(item.GetString(), out var source) || !_known.TryGetValue(source, out var fields)) continue;
                var copy = new Dictionary<string, object>(fields) { ["id"] = Guid.NewGuid(), ["ownerUserId"] = actor, ["creatorUserId"] = actor, ["revision"] = 1 };
                foreach (var (key, by) in new[] { ("positionX", Offset("originX")), ("positionY", Offset("originY")), ("positionZ", Offset("originZ")) }) if (copy.TryGetValue(key, out var at) && at is double d) copy[key] = d + by;
                _known[(Guid)copy["id"]] = new Dictionary<string, object>(copy); copies.Add(copy); sources.Add(source);
            }
            if (copies.Count == 0) return (404, "{}");
            return (200, System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object> { ["operation"] = "duplicate", ["actorUserId"] = actor, ["sourceIds"] = sources, ["objects"] = copies, ["scripts"] = 0 }));
        }

        public Task<string> LandSyncAsync(long cursor, CancellationToken ct) => Task.FromResult<string>(null);
        /// <summary>What the platform answers when the island asks how an avatar looks now (null: it does not know the avatar).</summary>
        public Func<Guid, string> Appearance;
        public Task<(int Status, string Body)> GetAppearanceAsync(Guid avatarId, CancellationToken ct) => Task.FromResult(Appearance != null ? (200, Appearance(avatarId)) : (404, "{}"));
        public Task DeregisterAsync(CancellationToken ct) => Task.CompletedTask;
        public void Dispose() { _http?.Dispose(); }
    }
}
