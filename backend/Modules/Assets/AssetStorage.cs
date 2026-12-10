using System.Security.Cryptography;
using System.Buffers.Binary;

namespace LifeVerse.Api.Modules.Assets;

public sealed class AssetStorageOptions
{
    public string Endpoint { get; init; } = string.Empty;
    public string AccessKey { get; init; } = string.Empty;
    public string SecretKey { get; init; } = string.Empty;
    public string Region { get; init; } = "us-east-1";
    public string Bucket { get; init; } = "lifeverse-assets";
    public string LocalRoot { get; init; } = Path.Combine(AppContext.BaseDirectory, "asset-data");

    /// Files go to an S3-compatible server (MinIO) when an endpoint and keys are configured, otherwise to LocalRoot.
    public bool UsesS3 => !string.IsNullOrWhiteSpace(Endpoint) && !string.IsNullOrWhiteSpace(AccessKey) && !string.IsNullOrWhiteSpace(SecretKey);
}

public sealed class AssetStorageService(IObjectStore store, ILogger<AssetStorageService> logger)
{
    public async Task<string> PutAsync(Guid ownerId, string hash, byte[] bytes, CancellationToken ct)
    {
        var key = $"{ownerId:N}/{hash}";
        await store.PutAsync(key, bytes, ct);
        logger.LogInformation("Asset {Hash} stored", hash);
        return key;
    }

    public Task<Stream?> OpenReadAsync(string key, CancellationToken ct) => store.OpenReadAsync(key, ct);
}

public sealed record AssetInspection(bool Valid, string? Error, string MimeType, int? Width, int? Height, double? DurationSeconds, string MetadataJson = "{}", string? Category = null);

public static class AssetValidator
{
    public static async Task<AssetInspection> InspectAsync(string fileName, string contentType, byte[] bytes, CancellationToken ct, string? category = null)
    {
        await Task.Yield(); var extension = Path.GetExtension(fileName).ToLowerInvariant(); if (bytes.Length == 0) return new(false, "Empty files are not accepted.", contentType, null, null, null);
        if (category == "photos" && extension is not (".png" or ".jpg" or ".jpeg" or ".webp")) return new(false, "A photo must be a PNG, JPEG or WebP image.", contentType, null, null, null); // the album only keeps pictures
        if (extension is ".glb" or ".gltf")
        {
            if (bytes.Length > 100 * 1024 * 1024) return new(false, "Mesh exceeds the 100 MB limit.", contentType, null, null, null);
            if (extension == ".glb" && (bytes.Length < 12 || bytes[0] != (byte)'g' || bytes[1] != (byte)'l' || bytes[2] != (byte)'T' || bytes[3] != (byte)'F')) return new(false, "Invalid GLB header.", contentType, null, null, null);
            if (extension == ".gltf" && !LooksLikeJson(bytes)) return new(false, "Invalid glTF JSON.", contentType, null, null, null);
            // URLs in copyright/generator metadata are harmless. Inspect only real resource
            // URI fields instead of scanning every byte of a GLB (including texture bytes).
            if (GltfExternalReferenceProblem(bytes, extension == ".glb") is { } referenceProblem) return new(false, referenceProblem, contentType, null, null, null);
            var primitives = CountAscii(bytes, "primitives"); if (primitives > 10000) return new(false, "Mesh complexity exceeds the primitive limit.", contentType, null, null, null);
            var stats = GltfLimits.Inspect(bytes, extension == ".glb", out var statsError); if (stats is null) return new(false, statsError ?? "The model could not be read.", contentType, null, null, null);
            if (GltfStructure.Check(bytes, extension == ".glb") is { } structureProblem) return new(false, structureProblem, contentType, null, null, null);
            var animationOnly = stats.Meshes == 0 && stats.Animations > 0 && category is "models" or "animations"; /* a file with only movement in it is an animation, whichever way it was sent */
            if (GltfLimits.Check(stats, animationClip: animationOnly || category == "animations") is { } limitError) return new(false, limitError, contentType, null, null, null);
            return new(true, null, extension == ".glb" ? "model/gltf-binary" : "model/gltf+json", null, null, null, $"{{\"format\":\"{extension[1..]}\",\"primitiveTokens\":{primitives},\"previewAvailable\":false,\"thumbnailGenerated\":false,\"rigged\":{(stats.Rigged ? "true" : "false")},\"joints\":{stats.Joints},\"animations\":{stats.Animations},\"animationOnly\":{(animationOnly ? "true" : "false")}}}", animationOnly ? "animations" : null);
        }
        if (extension is ".png" or ".jpg" or ".jpeg" or ".webp")
        {
            if (bytes.Length > 20 * 1024 * 1024) return new(false, "Image exceeds the 20 MB limit.", contentType, null, null, null);
            var dimensions = AssetFormats.Image(extension, bytes, out var imageError); if (dimensions is null) return new(false, imageError, contentType, null, null, null);
            if (dimensions.Value.Width > AssetFormats.MaxImageSide || dimensions.Value.Height > AssetFormats.MaxImageSide) return new(false, "Image resolution exceeds 8192x8192.", contentType, dimensions.Value.Width, dimensions.Value.Height, null);
            return new(true, null, extension == ".jpg" || extension == ".jpeg" ? "image/jpeg" : extension == ".webp" ? "image/webp" : "image/png", dimensions.Value.Width, dimensions.Value.Height, null, $"{{\"format\":\"{extension[1..]}\",\"mipmapsGenerated\":false,\"thumbnailGenerated\":false}}");
        }
        if (extension is ".ogg" or ".wav" or ".mp3")
        {
            if (bytes.Length > 25 * 1024 * 1024) return new(false, "Audio exceeds the 25 MB limit (the game plays sounds up to that size). Shorten it or use OGG / MP3.", contentType, null, null, null);
            var sound = AssetFormats.Sound(extension, bytes, out var soundError); if (sound is null) return new(false, soundError, contentType, null, null, null);
            return new(true, null, sound.Mime, null, null, null, $"{{\"format\":\"{sound.Format}\",\"previewAvailable\":true,\"loop\":false,\"spatial\":false}}");
        }
        return new(false, "Only GLB/glTF, PNG/JPEG/WebP, OGG (Vorbis), WAV and MP3 are accepted.", contentType, null, null, null);
    }
    private static bool LooksLikeJson(byte[] bytes) { var text = System.Text.Encoding.UTF8.GetString(bytes.AsSpan(0, Math.Min(bytes.Length, 4096))); return text.TrimStart('\uFEFF', ' ', '\t', '\r', '\n').StartsWith('{') && text.Contains("\"asset\"", StringComparison.Ordinal); }
    private static string? GltfExternalReferenceProblem(byte[] bytes, bool binary)
    {
        try
        {
            string json;
            if (binary)
            {
                if (bytes.Length < 20) return "The GLB file is damaged (its JSON part is missing or cut off).";
                var length = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(12));
                var type = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(16));
                if (type != 0x4E4F534A || length == 0 || 20L + length > bytes.Length) return "The GLB file is damaged (its JSON part is missing or cut off).";
                json = System.Text.Encoding.UTF8.GetString(bytes, 20, (int)length);
            }
            else
            {
                var offset = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
                json = System.Text.Encoding.UTF8.GetString(bytes, offset, bytes.Length - offset);
            }
            using var document = System.Text.Json.JsonDocument.Parse(json);
            foreach (var collection in new[] { "buffers", "images" })
            {
                if (!document.RootElement.TryGetProperty(collection, out var entries) || entries.ValueKind != System.Text.Json.JsonValueKind.Array) continue;
                foreach (var entry in entries.EnumerateArray())
                    if (entry.TryGetProperty("uri", out var uri) && uri.ValueKind == System.Text.Json.JsonValueKind.String && !uri.GetString()!.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                        return "This model references external files. Upload a self-contained GLB or a glTF with embedded buffers and textures.";
            }
            return null;
        }
        catch (System.Text.Json.JsonException)
        {
            return "The model's JSON is not valid.";
        }
    }
    private static bool Has(byte[] bytes, string value) => bytes.Length >= value.Length && System.Text.Encoding.ASCII.GetString(bytes.AsSpan(0, Math.Min(bytes.Length, 64))).Contains(value, StringComparison.Ordinal);
    private static int CountAscii(byte[] bytes, string value) { var text = System.Text.Encoding.ASCII.GetString(bytes); var count = 0; for (var index = 0; (index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0; index += value.Length) count++; return count; }
    private static (int Width, int Height)? ImageDimensionsOld(string extension, byte[] bytes)
    {
        if (extension == ".png" && bytes.Length >= 24 && bytes[0] == 137 && bytes[1] == 80) return ((int)Read32(bytes, 16), (int)Read32(bytes, 20));
        if (extension is ".jpg" or ".jpeg" && bytes.Length > 4 && bytes[0] == 0xff && bytes[1] == 0xd8)
        {
            for (var offset = 2; offset + 9 < bytes.Length;)
            {
                if (bytes[offset] != 0xff) { offset++; continue; } var marker = bytes[offset + 1]; offset += 2; if (marker is 0xd8 or 0xd9) continue; if (offset + 2 > bytes.Length) break; var length = (bytes[offset] << 8) | bytes[offset + 1]; if (length < 2 || offset + length > bytes.Length) break; if (marker is >= 0xc0 and <= 0xc3) return ((bytes[offset + 5] << 8) | bytes[offset + 6], (bytes[offset + 3] << 8) | bytes[offset + 4]); offset += length;
            }
        }
        if (extension == ".webp" && bytes.Length >= 30 && Has(bytes, "RIFF") && System.Text.Encoding.ASCII.GetString(bytes, 8, 4) == "WEBP" && System.Text.Encoding.ASCII.GetString(bytes, 12, 4) == "VP8X") return (1 + bytes[24] + (bytes[25] << 8) + (bytes[26] << 16), 1 + bytes[27] + (bytes[28] << 8) + (bytes[29] << 16));
        return null;
    }
    private static uint Read32(byte[] bytes, int offset) => ((uint)bytes[offset] << 24) | ((uint)bytes[offset + 1] << 16) | ((uint)bytes[offset + 2] << 8) | bytes[offset + 3];
}
