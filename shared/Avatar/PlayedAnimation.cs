namespace LifeVerse.Shared.Avatar;

/// <summary>
/// An animation of the inventory played on the person's avatar for everyone nearby to see (inventory phase 4, "Tocar no mundo").
/// The game sends the item and the clip; the island checks the words and the pace and passes them on; whoever sees the avatar fetches the file
/// from the platform, which gives it only when the item belongs to the person whose avatar plays it. An empty item stops what is playing.
/// </summary>
public static class PlayedAnimation
{
    public const int MaxClipName = 64;

    /// <summary>At most a few a second: a played animation is a moment, not a stream.</summary>
    public static readonly TimeSpan MinInterval = TimeSpan.FromMilliseconds(400);

    public static bool MayRelay(DateTimeOffset? last, DateTimeOffset now) => last is null || now - last.Value >= MinInterval;

    /// <summary>Stop (no item and no clip), or an item id with a clip name of printable characters.</summary>
    public static bool IsValid(string? itemId, string? clip)
    {
        if (string.IsNullOrEmpty(itemId)) return string.IsNullOrEmpty(clip);
        if (!Guid.TryParse(itemId, out var id) || id == Guid.Empty) return false;
        return clip is not null && clip.Length <= MaxClipName && !clip.Any(char.IsControl);
    }

    public static bool IsStop(string? itemId) => string.IsNullOrEmpty(itemId);
}
