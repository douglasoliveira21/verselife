namespace LifeVerse.Shared.Land;

/// <summary>
/// The weather of an island whose owner chose "random" (<see cref="Random"/>): it changes every <see cref="SlotMinutes"/> minutes, and the next one is drawn from the island and
/// the time alone, so everybody on the island sees the same weather at the same moment without the server sending anything. Clear skies are the most common; a storm only comes
/// after a grey sky (cloudy, rain or another storm), never straight out of a clear or foggy one.
/// </summary>
public static class WeatherCycle
{
    public const string Random = "random";
    public const int SlotMinutes = 20;

    /// <summary>How often each weather comes, out of 100.</summary>
    public static readonly (string Weather, int Weight)[] Odds = [("clear", 40), ("cloudy", 25), ("rain", 15), ("fog", 10), ("storm", 10)];

    /// <summary>The number of the period of <see cref="SlotMinutes"/> minutes a moment falls in (the same on every computer).</summary>
    public static long SlotOf(DateTimeOffset utc) => Math.DivRem(utc.ToUnixTimeSeconds(), SlotMinutes * 60L, out var rest) - (rest < 0 ? 1 : 0);

    /// <summary>The weather of an island at a moment.</summary>
    public static string At(Guid island, DateTimeOffset utc) => For(island, SlotOf(utc));

    /// <summary>How long the weather of now still lasts.</summary>
    public static TimeSpan Remaining(DateTimeOffset utc) => DateTimeOffset.FromUnixTimeSeconds((SlotOf(utc) + 1) * SlotMinutes * 60L) - utc;

    /// <summary>The weather of an island in one period.</summary>
    public static string For(Guid island, long slot)
    {
        var drawn = Draw(island, slot);
        return drawn == "storm" && Draw(island, slot - 1) is "clear" or "fog" ? "rain" : drawn;
    }

    private static string Draw(Guid island, long slot)
    {
        var roll = (int)(Hash(island, slot) % 100UL); var total = 0;
        foreach (var (weather, weight) in Odds) { total += weight; if (roll < total) return weather; }
        return "clear";
    }

    /// <summary>FNV-1a over the island's bytes and the period: the same everywhere, unlike string.GetHashCode.</summary>
    private static ulong Hash(Guid island, long slot)
    {
        var h = 14695981039346656037UL;
        foreach (var b in island.ToByteArray()) { h ^= b; h *= 1099511628211UL; }
        for (var i = 0; i < 8; i++) { h ^= (byte)(slot >> (8 * i)); h *= 1099511628211UL; }
        h ^= h >> 33; h *= 0xff51afd7ed558ccdUL; h ^= h >> 33;   // mixes the last bytes into the low digits the roll reads
        return h;
    }
}
