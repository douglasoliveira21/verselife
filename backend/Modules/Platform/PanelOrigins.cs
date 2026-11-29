using Microsoft.AspNetCore.Cors.Infrastructure;

namespace LifeVerse.Api.Modules.Platform;

/// <summary>
/// Which web addresses may call the API from a browser: the ones of the panel, written in <c>Panel:Origins</c> (separated by commas). The panel sends its tokens in headers, never in cookies,
/// so no credentials are allowed; a wildcard or anything that is not a plain http(s) origin is ignored.
/// </summary>
public static class PanelOrigins
{
    public const string Policy = "panel";

    public static string[] Parse(string? configured) =>
        [.. (configured ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(text => Uri.TryCreate(text, UriKind.Absolute, out var url) && url.Scheme is "http" or "https" && url.Host.Length > 0 && !url.Host.Contains('*') ? url.GetLeftPart(UriPartial.Authority) : null)
            .OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)];

    public static void Apply(CorsPolicyBuilder policy, string? configured)
    {
        var origins = Parse(configured);
        if (origins.Length == 0) return;   // an empty policy allows nobody
        policy.WithOrigins(origins).WithMethods("GET", "POST", "PUT", "PATCH", "DELETE").WithHeaders("Authorization", "Content-Type", "X-Admin-MFA").SetPreflightMaxAge(TimeSpan.FromHours(1));
    }
}
