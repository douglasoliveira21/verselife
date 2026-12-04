#nullable enable
using System;
using System.Collections.Generic;
using System.IO;

namespace LifeVerse.Unity.Models;

/// <summary>
/// Makes a single GLB from a Wavefront OBJ file of the person's computer, its .mtl and the pictures they use, as <see cref="DaeUploadPackager"/> does for COLLADA:
/// the files are looked for only inside the folder of the .obj (where the file says, else by name in that folder and the ones inside it), never anywhere else and never on the internet.
/// TGA and BMP pictures become PNG on the way.
/// </summary>
public static class ObjUploadPackager
{
    private const long MaxMaterialBytes = 4L * 1024 * 1024;

    public static bool TryPack(string objPath, byte[] source, out byte[] glb, out string? error, out IReadOnlyList<string> warnings)
    {
        string folder;
        try { folder = Path.GetFullPath(Path.GetDirectoryName(objPath) is { Length: > 0 } directory ? directory : "."); }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException) { glb = Array.Empty<byte>(); warnings = Array.Empty<string>(); error = "O caminho do arquivo .obj não é válido."; return false; }
        return ObjConverter.TryConvert(source, name => ReadMaterials(folder, name), reference => DaeUploadPackager.ReadTexture(folder, reference), out glb, out error, out warnings);
    }

    /// <summary>The bytes of a .mtl the model names, or null when there is none inside the folder (or it is too big to be a material list).</summary>
    public static byte[]? ReadMaterials(string folder, string name)
    {
        try
        {
            var found = DaeUploadPackager.FindTexture(folder, name);
            return found is null || new FileInfo(found).Length > MaxMaterialBytes ? null : File.ReadAllBytes(found);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException) { return null; }
    }
}
