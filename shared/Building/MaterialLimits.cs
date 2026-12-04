using System.Text.Json;

namespace LifeVerse.Shared.Building;

/// <summary>
/// How big an object's material may be: the API (<c>MaterialAssets</c>, <c>BuildEndpoints</c>), the island (<c>ValidBuildCommand</c>) and the game (before it sends) use these same numbers.
/// The size stays at 32 KB because a build operation travels whole inside one message of at most 64 KB (<c>WireLimits.OperationJson</c>), escaped; raising it would change the protocol.
/// The number of faces with a look of their own was 32 (enough for primitives) and is 128 now, for the parts and islands of imported models.
/// </summary>
public static class MaterialLimits
{
    public const int MaxChars = 32_768;
    public const int MaxFaces = 128;
    public const int MaxTextures = 8;

    /// <summary>Null when a material fits, otherwise what to do (in Portuguese, for the build window). Only the size and the number of faces: the API checks every value.</summary>
    public static string? Problem(string? materialJson)
    {
        if (string.IsNullOrEmpty(materialJson)) return null;
        if (materialJson.Length > MaxChars) return $"A aparência deste objeto ficaria grande demais ({materialJson.Length:N0} de {MaxChars:N0} caracteres). Use \"Restaurar original\" em faces que não precisam de aparência própria.";
        try
        {
            using var document = JsonDocument.Parse(materialJson);
            if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("faces", out var faces) && faces.ValueKind == JsonValueKind.Array && faces.GetArrayLength() > MaxFaces)
                return $"Um objeto pode ter no máximo {MaxFaces} faces com aparência própria (este ficaria com {faces.GetArrayLength()}). Pinte a peça inteira em vez de cada parte, ou restaure faces que não precisam.";
        }
        catch (JsonException) { return "A aparência deste objeto não é um JSON válido."; }
        return null;
    }
}
