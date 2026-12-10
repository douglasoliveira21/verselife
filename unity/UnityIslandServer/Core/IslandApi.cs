using System.Net.Http;
using System.Text;
using System.Text.Json;
using LifeVerse.Shared.Platform;

namespace LifeVerse.IslandServer.Core;

public sealed record Admission(Guid UserId, Guid AvatarId, Guid IslandId, Guid SessionId, Guid TokenId,
    int ProtocolVersion, DateTimeOffset ExpiresAt, string DisplayName, string AppearanceJson, bool CanEditTerrain = false,
    float SpawnX = 0, float SpawnZ = 0, int IslandSize = 256, float? ResumeX = null, float? ResumeY = null, float? ResumeZ = null, Guid? TransferId = null);

public sealed record IslandWorldSnapshot(Guid IslandId, long Version, string TerrainJson, string EnvironmentJson, string IntegrityHash);

public sealed record SaveWorldResult(bool Saved, bool Conflict, long Version);

public sealed record ReleasedEntry(Guid UserId, long ArrivedAtUnixMs);

public sealed record LocationAnswer(int Kept, List<ReleasedEntry>? Release);

public sealed record VehicleRow(Guid Id, string Name, string VehicleType, float PositionX, float PositionZ, float RotationY, float MaxSpeed, Guid OwnerUserId = default);

public sealed record VehicleFeed(List<VehicleRow>? Vehicles);

public sealed record PlayerLocation(Guid UserId, float X, float Y, float Z);

/// <summary>Tudo o que o servidor de ilha pede à API. Uma interface para que os testes usem uma API de mentira sem rede.</summary>
public interface IIslandApi : IDisposable
{
    /// <summary>O cliente HTTP já autenticado com a chave de serviço (o código de scripts da ilha fala com a API por ele).</summary>
    System.Net.Http.HttpClient Http { get; }
    Task RegisterAsync(IslandServerConfig config, CancellationToken ct);
    /// <summary>Valida o bilhete de entrada. Null quando a API o recusa.</summary>
    Task<Admission?> ValidateTicketAsync(string token, Guid islandId, CancellationToken ct);
    Task<IslandWorldSnapshot> LoadWorldAsync(CancellationToken ct);
    Task<SaveWorldResult> SaveWorldAsync(long expectedVersion, string terrainJson, string environmentJson, string integrityHash, CancellationToken ct);
    Task<IReadOnlyList<ServerCommand>> HeartbeatAsync(int players, ServerReport report, CancellationToken ct);
    Task<LocationAnswer?> SaveLocationsAsync(IReadOnlyList<PlayerLocation> players, CancellationToken ct);
    /// <summary>O estado HTTP da confirmação de chegada de quem viajou (404 e 409: a viagem não vale mais).</summary>
    Task<int> ConfirmArrivalAsync(Guid transferId, CancellationToken ct);
    Task<IReadOnlyList<VehicleRow>> GetVehiclesAsync(CancellationToken ct);
    /// <summary>Repassa uma operação de construção à API em nome do jogador. Devolve o estado HTTP e o corpo (aceito ou o motivo da recusa).</summary>
    Task<(int Status, string Body)> BuildOperationAsync(string json, CancellationToken ct);
    /// <summary>O que a API diz sobre as terras desde <paramref name="cursor"/> (JSON bruto: access, terrain, teleport, rules, events, cursor). Null se a API recusar.</summary>
    Task<string?> LandSyncAsync(long cursor, CancellationToken ct);
    /// <summary>Como o avatar é agora, segundo a API (JSON com appearanceJson e displayName).</summary>
    Task<(int Status, string Body)> GetAppearanceAsync(Guid avatarId, CancellationToken ct);
    Task DeregisterAsync(CancellationToken ct);
}

/// <summary>A API real, pelas rotas /api/v1/platform/* e o cabeçalho X-LifeVerse-Service-Key (as mesmas do servidor Godot).</summary>
public sealed class HttpIslandApi : IIslandApi
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _http;
    public HttpClient Http => _http;
    private readonly IslandServerConfig _config;
    private volatile string _key;

    /// <summary>Puts the current key (the island's own credential, renewed while it runs) on every request, including the ones of the scripts that share this client.</summary>
    private sealed class KeyHeader : DelegatingHandler
    {
        private readonly Func<string> _current;
        public KeyHeader(Func<string> current) : base(new HttpClientHandler()) { _current = current; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            request.Headers.Remove("X-LifeVerse-Service-Key"); request.Headers.TryAddWithoutValidation("X-LifeVerse-Service-Key", _current());
            return base.SendAsync(request, ct);
        }
    }

    public HttpIslandApi(IslandServerConfig config)
    {
        _config = config; _key = config.ServiceKey;
        _http = new HttpClient(new KeyHeader(() => _key)) { Timeout = TimeSpan.FromSeconds(10) };
    }

    /// <summary>When the credential has less than 40 minutes left, a new one is asked with it (POST /servers/{instance}/credential). A platform key is never renewed.</summary>
    public async Task RenewCredentialIfDueAsync(DateTimeOffset now, CancellationToken ct)
    {
        if (IslandCredential.ExpiresAt(_key) is not { } expires || expires - now > TimeSpan.FromMinutes(40)) return;
        using var response = await _http.PostAsync($"{Server}/credential", new StringContent("{}", Encoding.UTF8, "application/json"), ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) return;
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        if (document.RootElement.TryGetProperty("credential", out var fresh) && fresh.GetString() is { Length: > 32 } token) _key = token;
    }

    private string Server => $"{_config.ApiBaseUrl}/api/v1/platform/servers/{_config.InstanceId}";
    private static StringContent Body(object value) => new(JsonSerializer.Serialize(value, Json), Encoding.UTF8, "application/json");

    public async Task RegisterAsync(IslandServerConfig config, CancellationToken ct)
    {
        using var response = await _http.PostAsync($"{config.ApiBaseUrl}/api/v1/platform/servers/register",
            Body(new { instanceId = config.InstanceId, islandId = config.IslandId, hostname = config.Hostname, port = config.GamePort }), ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
    }

    public async Task<Admission?> ValidateTicketAsync(string token, Guid islandId, CancellationToken ct)
    {
        using var response = await _http.PostAsync($"{_config.ApiBaseUrl}/api/v1/platform/entry-tokens/validate", Body(new { token, islandId }), ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) return null;
        return JsonSerializer.Deserialize<Admission>(await response.Content.ReadAsStringAsync().ConfigureAwait(false), Json);
    }

    public async Task<IslandWorldSnapshot> LoadWorldAsync(CancellationToken ct)
    {
        using var response = await _http.GetAsync($"{Server}/island-snapshot", ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return JsonSerializer.Deserialize<IslandWorldSnapshot>(await response.Content.ReadAsStringAsync().ConfigureAwait(false), Json) ?? throw new InvalidOperationException("Island snapshot response was empty.");
    }

    public async Task<SaveWorldResult> SaveWorldAsync(long expectedVersion, string terrainJson, string environmentJson, string integrityHash, CancellationToken ct)
    {
        using var response = await _http.PutAsync($"{Server}/island-snapshot", Body(new { expectedVersion, terrainJson, environmentJson, integrityHash }), ct).ConfigureAwait(false);
        if ((int)response.StatusCode == 409) return new SaveWorldResult(false, true, expectedVersion);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        return new SaveWorldResult(true, false, document.RootElement.TryGetProperty("version", out var version) ? version.GetInt64() : expectedVersion);
    }

    public async Task<IReadOnlyList<ServerCommand>> HeartbeatAsync(int players, ServerReport report, CancellationToken ct)
    {
        try { await RenewCredentialIfDueAsync(DateTimeOffset.UtcNow, ct).ConfigureAwait(false); }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException) { }   // tried again on the next heartbeat; the old one lasts a while
        using var response = await _http.PutAsync($"{Server}/heartbeat", new StringContent(JsonSerializer.Serialize(new { status = "healthy", players, report }, ServerChannelJson.Options), Encoding.UTF8, "application/json"), ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.StatusCode != System.Net.HttpStatusCode.OK) return Array.Empty<ServerCommand>();
        return ServerChannelJson.ParseCommands(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    }

    public async Task<LocationAnswer?> SaveLocationsAsync(IReadOnlyList<PlayerLocation> players, CancellationToken ct)
    {
        using var response = await _http.PutAsync($"{Server}/player-locations", Body(new { players = players.Select(p => new { userId = p.UserId, x = p.X, y = p.Y, z = p.Z }).ToArray() }), ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) return null;
        return JsonSerializer.Deserialize<LocationAnswer>(await response.Content.ReadAsStringAsync().ConfigureAwait(false), Json);
    }

    public async Task<int> ConfirmArrivalAsync(Guid transferId, CancellationToken ct)
    {
        using var response = await _http.PostAsync($"{Server}/transfers/{transferId}/arrived", new StringContent(string.Empty), ct).ConfigureAwait(false);
        return (int)response.StatusCode;
    }

    public async Task<(int Status, string Body)> GetAppearanceAsync(Guid avatarId, CancellationToken ct)
    {
        using var response = await _http.GetAsync($"{_config.ApiBaseUrl}/api/v1/platform/avatars/{avatarId}/appearance", ct).ConfigureAwait(false);
        return ((int)response.StatusCode, await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    }

    public async Task<string?> LandSyncAsync(long cursor, CancellationToken ct)
    {
        using var response = await _http.GetAsync($"{Server}/land-sync?since={cursor}", ct).ConfigureAwait(false);
        return response.IsSuccessStatusCode ? await response.Content.ReadAsStringAsync().ConfigureAwait(false) : null;
    }

    public async Task<(int Status, string Body)> BuildOperationAsync(string json, CancellationToken ct)
    {
        using var response = await _http.PostAsync($"{Server}/build-operations", new StringContent(json, Encoding.UTF8, "application/json"), ct).ConfigureAwait(false);
        return ((int)response.StatusCode, await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    }

    public async Task<IReadOnlyList<VehicleRow>> GetVehiclesAsync(CancellationToken ct)
    {
        using var response = await _http.GetAsync($"{Server}/vehicles", ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) return Array.Empty<VehicleRow>();
        return JsonSerializer.Deserialize<VehicleFeed>(await response.Content.ReadAsStringAsync().ConfigureAwait(false), Json)?.Vehicles ?? new List<VehicleRow>();
    }

    public async Task DeregisterAsync(CancellationToken ct)
    {
        using var response = await _http.DeleteAsync(Server, ct).ConfigureAwait(false);
    }

    public void Dispose() => _http.Dispose();
}

/// <summary>Reads when an island credential ("lvi1." + island|instance|expiry, signed by the API) ends. Null for anything else, such as the platform key.</summary>
public static class IslandCredential
{
    public static DateTimeOffset? ExpiresAt(string? token)
    {
        if (token is null || !token.StartsWith("lvi1.", StringComparison.Ordinal)) return null;
        var body = token.Substring(5).Split('.')[0].Replace('-', '+').Replace('_', '/');
        try
        {
            var fields = Encoding.UTF8.GetString(Convert.FromBase64String(body.PadRight(body.Length + (4 - body.Length % 4) % 4, '='))).Split('|');
            return fields.Length == 3 && long.TryParse(fields[2], out var ms) ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : null;
        }
        catch (FormatException) { return null; }
    }
}
