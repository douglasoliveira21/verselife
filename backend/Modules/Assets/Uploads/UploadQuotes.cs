using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace LifeVerse.Api.Modules.Assets.Uploads;

/// <summary>A price the platform gave one person for one file, good until it expires.</summary>
public sealed record UploadQuote(Guid Id, Guid User, string Path, string Category, string Hash, long Size, long Price, DateTimeOffset Expires, string Levels = "");

/// <summary>
/// Quotes travel with the game and are not kept: the platform signs them, so nobody can write or change one. The key is derived from the key that signs the sessions,
/// for this use only.
/// </summary>
public static class UploadQuotes
{
    private static readonly byte[] Unconfigured = RandomNumberGenerator.GetBytes(32);   // without a configured key (tests) quotes last as long as the process

    public static byte[] Key(IConfiguration? configuration) => configuration?["Jwt:SigningKey"] is { Length: > 0 } secret ? HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), "lifeverse-upload-quote-v1"u8.ToArray()) : Unconfigured;

    public static string Sign(UploadQuote quote, byte[] key)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(quote); return Text(body) + "." + Text(HMACSHA256.HashData(key, body));
    }

    /// <summary>The quote a token carries, or why it cannot be used: quote_invalid or quote_expired.</summary>
    public static (UploadQuote? Quote, string? Error) Read(string? token, byte[] key, DateTimeOffset now)
    {
        var parts = (token ?? string.Empty).Split('.'); if (parts.Length != 2 || token!.Length > 4096) return (null, "quote_invalid");
        try
        {
            var body = Bytes(parts[0]); if (!CryptographicOperations.FixedTimeEquals(HMACSHA256.HashData(key, body), Bytes(parts[1]))) return (null, "quote_invalid");
            var quote = JsonSerializer.Deserialize<UploadQuote>(body); if (quote is null) return (null, "quote_invalid");
            return quote.Expires <= now ? (null, "quote_expired") : (quote, null);
        }
        catch (Exception exception) when (exception is FormatException or JsonException) { return (null, "quote_invalid"); }
    }

    private static string Text(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    private static byte[] Bytes(string text) => Convert.FromBase64String(text.Replace('-', '+').Replace('_', '/') + new string('=', (4 - text.Length % 4) % 4));
}
