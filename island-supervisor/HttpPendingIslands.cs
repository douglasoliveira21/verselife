using System.Net.Http.Json;
using System.Text.Json;

namespace LifeVerse.IslandSupervisor;

/// <summary>Reads the islands waiting for a server from the API, authenticated with the platform service key: only the Unity islands (the API also knows the older "godot" engine, which nothing serves).</summary>
public sealed class HttpPendingIslands(HttpClient http, string apiBaseUrl) : IPendingIslands
{
    public async Task<IReadOnlyList<PendingIsland>> GetAsync(CancellationToken ct)
    {
        using var response = await http.GetAsync($"{apiBaseUrl.TrimEnd('/')}/api/v1/platform/supervisor/pending?engine=unity", ct);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return document.RootElement.GetProperty("islands").EnumerateArray()
            .Select(island => new PendingIsland(island.GetProperty("id").GetGuid(), island.GetProperty("name").GetString() ?? "island")).ToList();
    }
}

/// <summary>Asks the API for the credential of one island server (POST /api/v1/platform/supervisor/island-credentials, with the platform key). Null when the API is older and has no such route.</summary>
public sealed class HttpIslandCredentials(HttpClient http, string apiBaseUrl) : IIslandCredentials
{
    public async Task<string?> IssueAsync(Guid islandId, Guid instanceId, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync($"{apiBaseUrl.TrimEnd('/')}/api/v1/platform/supervisor/island-credentials", new { islandId, instanceId }, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound && response.Content.Headers.ContentLength is null or 0) return null;   // an API without the route (a missing island answers with a body)
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return document.RootElement.GetProperty("credential").GetString();
    }
}
