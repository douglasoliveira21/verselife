using System.Text.Json;
using LifeVerse.Api.Modules.Land;
using LifeVerse.Api.Modules.Worlds;
using LifeVerse.Shared.Audio;
using LifeVerse.Shared.Land;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>The random weather of an island (the same for everybody, from the island and the time), the owner choosing it, and the thunder of the soundscape.</summary>
public sealed class WeatherCycleTests
{
    private static readonly Guid Island = Guid.Parse("4f6a1b2c-3d4e-5f60-7182-93a4b5c6d7e8");
    private static readonly DateTimeOffset Noon = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void EverybodyOnTheIslandSeesTheSameWeatherAndItLastsTwentyMinutes()
    {
        var now = WeatherCycle.At(Island, Noon.AddMinutes(3));
        Assert.Equal(now, WeatherCycle.At(Island, Noon.AddMinutes(3)));   // another computer, the same moment
        Assert.Equal(now, WeatherCycle.At(Island, Noon.AddMinutes(19).AddSeconds(59)));   // the same period
        Assert.Contains(now, ParcelEnvironment.Weathers);
        Assert.Equal(TimeSpan.FromMinutes(17), WeatherCycle.Remaining(Noon.AddMinutes(3)));
        Assert.Equal(WeatherCycle.SlotOf(Noon) + 1, WeatherCycle.SlotOf(Noon.AddMinutes(20)));
    }

    [Fact]
    public void TheWeatherChangesOverADayAndDiffersBetweenIslands()
    {
        var day = Enumerable.Range(0, 72).Select(i => WeatherCycle.At(Island, Noon.AddMinutes(20 * i))).ToList();
        Assert.True(day.Distinct().Count() >= 3, string.Join(",", day));
        var other = Enumerable.Range(0, 72).Select(i => WeatherCycle.At(Guid.Parse("0a9b8c7d-6e5f-4a3b-2c1d-0e9f8a7b6c5d"), Noon.AddMinutes(20 * i))).ToList();
        Assert.NotEqual(day, other);
    }

    [Fact]
    public void ClearIsTheMostCommonAndEveryWeatherComes()
    {
        var counts = new Dictionary<string, int>();
        for (var slot = 0L; slot < 20000; slot++) { var w = WeatherCycle.For(Island, slot); counts[w] = counts.GetValueOrDefault(w) + 1; }
        Assert.Equal(5, counts.Count);
        Assert.True(counts["clear"] > counts["cloudy"] && counts["cloudy"] > counts["fog"], string.Join(",", counts));
        Assert.InRange(counts["clear"] / 20000.0, .35, .45);
        Assert.InRange((counts["rain"] + counts["storm"]) / 20000.0, .18, .32);
    }

    [Fact]
    public void AStormNeverComesStraightOutOfAClearOrFoggySky()
    {
        for (var slot = 1L; slot < 5000; slot++)
            if (WeatherCycle.For(Island, slot) == "storm") Assert.DoesNotContain(WeatherCycle.For(Island, slot - 1), new[] { "clear", "fog" });
    }

    [Fact]
    public void TheMomentsBefore1970StillFallInTheRightPeriod() =>
        Assert.Equal(-1L, WeatherCycle.SlotOf(DateTimeOffset.FromUnixTimeSeconds(-1)));

    [Fact]
    public void TheOwnerCanChooseRandomAndTheGameAndTheApiAgreeOnTheList()
    {
        Assert.Equal(ParcelEnvironment.Weathers, LandPresentation.Weathers);
        var (json, error) = IslandEnvironmentManagement.Check(JsonDocument.Parse("{\"weather\":\"random\",\"light\":1}").RootElement);
        Assert.Null(error); Assert.Contains("\"weather\":\"random\"", json);
        Assert.Equal("random", ParcelEnvironment.Parse(json).Weather);
        Assert.Contains(IslandEnvironmentManagement.BuiltIn, p => p.Look.Contains("\"random\""));
        Assert.NotNull(IslandEnvironmentManagement.Check(JsonDocument.Parse("{\"weather\":\"hail\"}").RootElement).Error);
    }

    [Fact]
    public void AThunderRumblesAndRollsAway()
    {
        static float Loudness(AmbientSynth synth, int frames) { var buffer = new float[frames]; synth.Fill(buffer, new AmbientMix(0f, 0f, 0f)); return buffer.Sum(v => v * v) / frames; }
        var quiet = new AmbientSynth(22050, 3); var before = Loudness(quiet, 22050);
        var loud = new AmbientSynth(22050, 3); loud.TriggerThunder(1f); Assert.True(loud.Thundering);
        var first = Loudness(loud, 22050);
        Assert.True(first > before * 20 + 1e-5f, $"{first} {before}");
        Loudness(loud, 22050 * 12); Assert.False(loud.Thundering);   // gone after some seconds
    }
}
