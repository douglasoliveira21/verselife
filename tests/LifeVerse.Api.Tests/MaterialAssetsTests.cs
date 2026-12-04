using LifeVerse.Api.Modules.Assets;
using Xunit;

namespace LifeVerse.Api.Tests;

public sealed class MaterialAssetsTests
{
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid(), C = Guid.NewGuid();

    [Fact]
    public void TextureIds_ReadsObjectAndFaceLevelImages()
    {
        var json = $"{{\"texture\":\"{A}\",\"faces\":[{{\"index\":0,\"texture\":\"{B}\",\"normalMap\":\"{C}\"}},{{\"index\":1,\"color\":\"#fff\"}}]}}";
        Assert.Equal(new[] { A, B, C }.OrderBy(x => x), MaterialAssets.TextureIds(json).OrderBy(x => x));
        Assert.Empty(MaterialAssets.TextureIds("{}")); Assert.Empty(MaterialAssets.TextureIds("not json")); Assert.Empty(MaterialAssets.TextureIds(null));
    }

    [Fact]
    public void Settings_AcceptsAFullyStyledMaterial()
    {
        var json = $"{{\"color\":\"#ffffff\",\"texture\":\"{A}\",\"uvRepeatX\":4,\"uvRepeatY\":2,\"uvOffsetX\":0.5,\"uvRotation\":90,\"emission\":\"#ff0000\",\"emissionStrength\":2,\"roughness\":0.3,\"light\":{{\"color\":\"#ffcc88\",\"energy\":2,\"range\":8}},\"builtin\":\"bricks\"}}";
        Assert.Null(MaterialAssets.ValidateSettings(json));
        Assert.Null(MaterialAssets.ValidateSettings("{}")); Assert.Null(MaterialAssets.ValidateSettings(null));
    }

    [Theory]
    [InlineData("{\"uvRepeatX\":0}")] [InlineData("{\"uvRepeatY\":1000}")] [InlineData("{\"uvRotation\":720}")] [InlineData("{\"emissionStrength\":99}")]
    [InlineData("{\"roughness\":2}")] [InlineData("{\"uvOffsetX\":\"a\"}")] [InlineData("{\"builtin\":\"../etc/passwd\"}")] [InlineData("{\"texture\":\"not-a-guid\"}")]
    [InlineData("{\"light\":{\"energy\":100,\"range\":5}}")] [InlineData("{\"light\":{\"energy\":1,\"range\":900}}")]
    [InlineData("{\"faces\":[{\"index\":0,\"uvRepeatX\":-3}]}")] [InlineData("[1,2]x")]
    public void Settings_RejectsOutOfRangeOrMalformedValues(string json) => Assert.NotNull(MaterialAssets.ValidateSettings(json));

    [Fact]
    public void Settings_LimitsTexturesAndFaces()
    {
        var many = string.Join(",", Enumerable.Range(0, MaterialAssets.MaxTexturesPerObject + 1).Select(i => $"{{\"index\":{i},\"texture\":\"{Guid.NewGuid()}\"}}"));
        Assert.NotNull(MaterialAssets.ValidateSettings($"{{\"faces\":[{many}]}}"));
        string Faces(int n) => string.Join(",", Enumerable.Range(0, n).Select(i => $"{{\"index\":{1000 * (i / 8 + 1) + i % 8},\"color\":\"#FF0000\",\"uvRotation\":90,\"flipV\":true}}"));
        Assert.Null(MaterialAssets.ValidateSettings($"{{\"faces\":[{Faces(MaterialAssets.MaxFaces)}]}}"));   // a model with many parts can style every one
        Assert.NotNull(MaterialAssets.ValidateSettings($"{{\"faces\":[{Faces(MaterialAssets.MaxFaces + 1)}]}}"));
    }

    [Fact]
    public void Limits_AreTheSameOnTheClientTheIslandAndTheApi()
    {
        Assert.Equal(LifeVerse.Shared.Building.MaterialLimits.MaxFaces, MaterialAssets.MaxFaces);
        Assert.Equal(LifeVerse.Shared.Building.MaterialLimits.MaxTextures, MaterialAssets.MaxTexturesPerObject);
        Assert.Null(LifeVerse.Shared.Building.MaterialLimits.Problem("{\"color\":\"#FFFFFF\",\"faces\":[{\"index\":1000}]}"));
        Assert.NotNull(LifeVerse.Shared.Building.MaterialLimits.Problem("{\"faces\":[" + string.Join(",", Enumerable.Range(0, MaterialAssets.MaxFaces + 1).Select(i => $"{{\"index\":{i}}}")) + "]}"));
        Assert.NotNull(LifeVerse.Shared.Building.MaterialLimits.Problem("{\"n\":\"" + new string('x', LifeVerse.Shared.Building.MaterialLimits.MaxChars) + "\"}"));
        Assert.NotNull(LifeVerse.Shared.Building.MaterialLimits.Problem("{faces"));
    }

    [Fact]
    public void Settings_AcceptsFacesOfImportedModelsAndRefusesBadFaceNumbers()
    {
        // a part of a model (1000 × (part + 1)) and an island of another part (… + island)
        Assert.Null(MaterialAssets.ValidateSettings("{\"faces\":[{\"index\":1000,\"color\":\"#ff0000\"},{\"index\":4003,\"color\":\"#00ff00\",\"roughness\":0.2},{\"index\":2}]}"));
        Assert.Null(MaterialAssets.ValidateSettings("{\"faces\":[{\"index\":511999}]}"));
        foreach (var bad in new[] { "{\"faces\":[{\"index\":-1}]}", "{\"faces\":[{\"index\":512000}]}", "{\"faces\":[{\"index\":\"3\"}]}", "{\"faces\":[{\"color\":\"#fff\"}]}", "{\"faces\":[{\"index\":1.5}]}",
                                    "{\"faces\":[{\"index\":1000},{\"index\":1000,\"color\":\"#fff\"}]}", "{\"faces\":[7]}" })
            Assert.NotNull(MaterialAssets.ValidateSettings(bad));
    }

    [Theory]
    [InlineData("image/png", true)] [InlineData("image/jpeg", true)] [InlineData("image/webp", true)] [InlineData("image/svg+xml", false)] [InlineData("model/gltf-binary", false)] [InlineData(null, false)]
    public void OnlyRasterImagesCanBeTextures(string? mime, bool expected) => Assert.Equal(expected, MaterialAssets.IsImage(mime));

    [Theory]
    [InlineData("{\"light\":{\"energy\":2,\"range\":8,\"face\":0}}")] [InlineData("{\"light\":{\"energy\":2,\"range\":8,\"face\":5}}")] [InlineData("{\"light\":{\"energy\":2,\"range\":8}}")]
    public void ALightMayComeOutOfOneFace(string json) => Assert.Null(MaterialAssets.ValidateSettings(json));

    [Theory]
    [InlineData("{\"light\":{\"energy\":2,\"range\":8,\"face\":-1}}")] [InlineData("{\"light\":{\"energy\":2,\"range\":8,\"face\":\"top\"}}")] [InlineData("{\"light\":{\"energy\":2,\"range\":8,\"face\":1.5}}")] [InlineData("{\"light\":{\"energy\":2,\"range\":8,\"face\":99999}}")]
    public void TheFaceOfALightMustBeAFaceNumber(string json) => Assert.NotNull(MaterialAssets.ValidateSettings(json));
}
