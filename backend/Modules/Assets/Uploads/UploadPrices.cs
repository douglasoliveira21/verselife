namespace LifeVerse.Api.Modules.Assets.Uploads;

/// <summary>One thing a file brings: what kind it is, the numbers its price comes from, and whether the person already has it (then it costs nothing).</summary>
public sealed record UploadPart(string Kind, int Width = 0, int Height = 0, int Triangles = 0, int Textures = 0, int Hulls = 0, bool Owned = false);

/// <summary>
/// What sending a file costs, in coins. The administrator sets it in the configuration (Economy:Uploads:Image, :ImageLarge, :Sound, :Animation, :ModelBase,
/// :ModelPerThousandTriangles, :ModelPerTexture, :ModelPerHull and :QuoteMinutes). Everything is zero until somebody sets it: no price is decided here.
/// </summary>
public sealed record UploadPrices(long Image = 0, long ImageLarge = 0, long Sound = 0, long Animation = 0, long ModelBase = 0, long ModelPerThousandTriangles = 0, long ModelPerTexture = 0, long ModelPerHull = 0, int QuoteMinutes = 30)
{
    /// <summary>No price can be larger than this, whatever the configuration or the file say.</summary>
    public const long Ceiling = 1_000_000_000;
    /// <summary>A picture with more pixels than this is a large one.</summary>
    public const long LargeImagePixels = 1024L * 1024L;

    public static UploadPrices From(IConfiguration? configuration)
    {
        long Read(string name) => long.TryParse(configuration?["Economy:Uploads:" + name], out var value) ? Math.Clamp(value, 0, Ceiling) : 0;
        var minutes = int.TryParse(configuration?["Economy:Uploads:QuoteMinutes"], out var m) ? Math.Clamp(m, 1, 24 * 60) : 30;
        return new UploadPrices(Read("Image"), Read("ImageLarge"), Read("Sound"), Read("Animation"), Read("ModelBase"), Read("ModelPerThousandTriangles"), Read("ModelPerTexture"), Read("ModelPerHull"), minutes);
    }

    /// <summary>Nothing costs anything.</summary>
    public bool Free => Image == 0 && ImageLarge == 0 && Sound == 0 && Animation == 0 && ModelBase == 0 && ModelPerThousandTriangles == 0 && ModelPerTexture == 0 && ModelPerHull == 0;

    public long Of(UploadPart part)
    {
        if (part.Owned) return 0;
        var price = part.Kind switch
        {
            "image" => (long)part.Width * part.Height > LargeImagePixels ? ImageLarge : Image,
            "sound" => Sound,
            "animation" => Animation,
            // per thousand triangles that was started: 1 to 1000 triangles are one thousand
            "model" => (decimal)ModelBase + (decimal)ModelPerThousandTriangles * ((Math.Max(0, (long)part.Triangles) + 999) / 1000) + (decimal)ModelPerTexture * Math.Max(0, part.Textures) + (decimal)ModelPerHull * Math.Max(0, part.Hulls),
            _ => 0m,
        };
        return (long)Math.Min(price, Ceiling);
    }

    public long Of(IEnumerable<UploadPart> parts) => (long)Math.Min(parts.Sum(p => (decimal)Of(p)), Ceiling);
}
