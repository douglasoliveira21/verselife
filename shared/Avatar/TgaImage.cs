namespace LifeVerse.Shared.Avatar;

/// <summary>
/// Reads a TGA (Truevision) picture, the format skins are often painted in: true colour (24 or 32 bits) and grey (8 bits), plain or run-length packed, with the origin at the bottom or the top.
/// The game turns it into a PNG before sending it, since the platform keeps PNG, JPEG and WebP. Pixels come out as RGBA, the first row at the bottom (as a texture reads them).
/// </summary>
public static class TgaImage
{
    public const int MaxSide = 8192;

    /// <summary>The picture, or null with the reason (<c>not_tga</c>, <c>unsupported</c>, <c>too_big</c>, <c>truncated</c>).</summary>
    public static (int Width, int Height, byte[] Rgba)? Decode(byte[] bytes, out string error)
    {
        error = "";
        if (bytes == null || bytes.Length < 18) { error = "not_tga"; return null; }
        int idLength = bytes[0], colourMapType = bytes[1], type = bytes[2];
        var width = bytes[12] | (bytes[13] << 8); var height = bytes[14] | (bytes[15] << 8); int depth = bytes[16], descriptor = bytes[17];
        if (colourMapType != 0 || type is not (2 or 3 or 10 or 11)) { error = "unsupported"; return null; }
        var grey = type is 3 or 11; if (grey ? depth != 8 : depth is not (24 or 32)) { error = "unsupported"; return null; }
        if (width <= 0 || height <= 0) { error = "not_tga"; return null; }
        if (width > MaxSide || height > MaxSide) { error = "too_big"; return null; }
        var bpp = depth / 8; var at = 18 + idLength; var count = width * height; var pixels = new byte[count * 4];
        void Put(int index, int source)
        {
            var o = index * 4;
            if (grey) { var g = bytes[source]; pixels[o] = g; pixels[o + 1] = g; pixels[o + 2] = g; pixels[o + 3] = 255; }
            else { pixels[o] = bytes[source + 2]; pixels[o + 1] = bytes[source + 1]; pixels[o + 2] = bytes[source]; pixels[o + 3] = bpp == 4 ? bytes[source + 3] : (byte)255; }
        }
        if (type is 2 or 3)
        {
            if (at + (long)count * bpp > bytes.Length) { error = "truncated"; return null; }
            for (var i = 0; i < count; i++) Put(i, at + i * bpp);
        }
        else
        {
            var i = 0;
            while (i < count)
            {
                if (at >= bytes.Length) { error = "truncated"; return null; }
                var header = bytes[at++]; var run = (header & 0x7F) + 1; if (i + run > count) { error = "truncated"; return null; }
                if ((header & 0x80) != 0) { if (at + bpp > bytes.Length) { error = "truncated"; return null; } for (var k = 0; k < run; k++) Put(i++, at); at += bpp; }
                else { if (at + run * bpp > bytes.Length) { error = "truncated"; return null; } for (var k = 0; k < run; k++) { Put(i++, at); at += bpp; } }
            }
        }
        // bit 5 of the descriptor: the first row stored is the top one; textures want the bottom one first
        if ((descriptor & 0x20) != 0)
        {
            var row = width * 4; var swap = new byte[row];
            for (var y = 0; y < height / 2; y++)
            {
                var a = y * row; var b = (height - 1 - y) * row;
                Buffer.BlockCopy(pixels, a, swap, 0, row); Buffer.BlockCopy(pixels, b, pixels, a, row); Buffer.BlockCopy(swap, 0, pixels, b, row);
            }
        }
        // bit 4: right to left
        if ((descriptor & 0x10) != 0)
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width / 2; x++)
                    for (var c = 0; c < 4; c++) { var a = (y * width + x) * 4 + c; var b = (y * width + width - 1 - x) * 4 + c; (pixels[a], pixels[b]) = (pixels[b], pixels[a]); }
        return (width, height, pixels);
    }
}
