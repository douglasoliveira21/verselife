using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using LifeVerse.Api.Modules.Assets;
using LifeVerse.Shared.Updates;

namespace LifeVerse.Api.Modules.Platform;

/// The version of the game published from the administration panel: the installer kept with the other files and a small manifest beside it.
public sealed record PublishedRelease(string Version, string Minimum, string Notes, string FileName, string Sha256, long Size, DateTimeOffset PublishedAt, Guid PublishedBy);

public sealed record ReleaseOutcome(PublishedRelease? Release, string? Error = null, string? Message = null)
{
    public static ReleaseOutcome Refused(string error, string message) => new(null, error, message);
}

/// <summary>
/// Publishing a new version without touching the server's configuration: the administrator sends the installer (in parts, so no proxy cuts a large upload), says its version and whether it is mandatory, and from then
/// on <c>/api/v1/client/release</c> answers it. Nothing goes to the database; the manifest and the installer live in the object storage. One API instance is assumed while an upload is being received.
/// </summary>
public sealed partial class ClientReleaseStore(IObjectStore store, TimeProvider clock, ClientReleaseOptions configured, string? staging = null)
{
    public const long MaxBytes = 500L * 1024 * 1024;   // the game refuses to download more than this
    public const int MaxPartBytes = 16 * 1024 * 1024;
    public const int MaxNotes = 1000;
    public const string ManifestKey = "client-releases/current.json";
    private static readonly TimeSpan Remembered = TimeSpan.FromSeconds(15), Abandoned = TimeSpan.FromDays(1);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly string _staging = staging ?? Path.Combine(Path.GetTempPath(), "lifeverse-releases");
    private readonly SemaphoreSlim _gate = new(1, 1);
    private (DateTimeOffset At, PublishedRelease? Release)? _kept;

    [GeneratedRegex(@"^(0|[1-9]\d{0,3})\.(0|[1-9]\d{0,3})\.(0|[1-9]\d{0,5})$")] private static partial Regex VersionShape();

    public static string FileNameOf(string version) => $"LifeVerse-Setup-{version}.exe";
    private static string KeyOf(string version) => $"client-releases/{version}/{FileNameOf(version)}";

    /// What was published last, or null when nothing is (the configuration answers then).
    public async Task<PublishedRelease?> CurrentAsync(CancellationToken ct)
    {
        if (_kept is { } kept && clock.GetUtcNow() - kept.At < Remembered) return kept.Release;
        PublishedRelease? release = null;
        await using (var stream = await store.OpenReadAsync(ManifestKey, ct))
        {
            if (stream is not null)
            {
                try { release = await JsonSerializer.DeserializeAsync<PublishedRelease>(stream, Json, ct); }
                catch (JsonException) { release = null; }   // a damaged manifest publishes nothing
            }
        }
        if (release is not null && (string.IsNullOrEmpty(release.Version) || string.IsNullOrEmpty(release.FileName))) release = null;
        _kept = (clock.GetUtcNow(), release);
        return release;
    }

    public Task<Stream?> OpenInstallerAsync(PublishedRelease release, CancellationToken ct) => store.OpenReadAsync(KeyOf(release.Version), ct);

    // ---- receiving the installer ------------------------------------------------------------------------------------------------------------

    private string PartOf(Guid upload) => Path.Combine(_staging, upload.ToString("N") + ".part");

    /// A new, empty upload. Uploads abandoned a day ago are thrown away on the way.
    public Guid Begin()
    {
        Directory.CreateDirectory(_staging);
        foreach (var old in Directory.EnumerateFiles(_staging, "*.part"))
            if (clock.GetUtcNow().UtcDateTime - File.GetLastWriteTimeUtc(old) > Abandoned) TryDelete(old);
        var id = Guid.NewGuid(); File.Create(PartOf(id)).Dispose(); return id;
    }

    /// How much of an upload has arrived (null: there is no such upload).
    public long? Received(Guid upload) => File.Exists(PartOf(upload)) ? new FileInfo(PartOf(upload)).Length : null;

    /// Adds a part at <paramref name="offset"/>, which must be where the file ends (a part sent twice or out of order is refused and the answer says where to go on from).
    public async Task<(long? Received, string? Error)> AppendAsync(Guid upload, long offset, Stream part, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (Received(upload) is not { } have) return (null, "unknown_upload");
            if (offset != have) return (have, "wrong_offset");
            long added = 0; var tooMuch = false;
            await using (var file = new FileStream(PartOf(upload), FileMode.Append, FileAccess.Write))
            {
                var buffer = new byte[81920]; int read;
                try
                {
                    while ((read = await part.ReadAsync(buffer, ct)) > 0)
                    {
                        added += read;
                        if (added > MaxPartBytes || have + added > MaxBytes) { tooMuch = true; break; }
                        await file.WriteAsync(buffer.AsMemory(0, read), ct);
                    }
                }
                catch { file.SetLength(have); throw; }   // a part cut in the middle leaves nothing behind
                if (tooMuch) file.SetLength(have);
            }
            return tooMuch ? (have, "too_large") : (have + added, null);
        }
        finally { _gate.Release(); }
    }

    // ---- publishing -------------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Makes a received installer the current version. The version must be newer than the one answered today; <paramref name="mandatory"/> makes it the minimum too, so older games may not sign in; otherwise
    /// the minimum stays as it was.
    /// </summary>
    public async Task<ReleaseOutcome> PublishAsync(Guid upload, string version, bool mandatory, string notes, Guid admin, CancellationToken ct)
    {
        version = (version ?? "").Trim(); notes = (notes ?? "").Trim();
        if (!VersionShape().IsMatch(version) || !ReleaseVersion.TryParse(version, out var wanted)) return ReleaseOutcome.Refused("bad_version", "A versão tem três números, como 0.7.1.");
        if (notes.Length > MaxNotes) return ReleaseOutcome.Refused("notes_too_long", $"As notas têm até {MaxNotes} letras.");
        await _gate.WaitAsync(ct);
        try
        {
            var path = PartOf(upload);
            if (!File.Exists(path)) return ReleaseOutcome.Refused("unknown_upload", "O envio não existe mais. Envie o arquivo de novo.");
            _kept = null; var current = await CurrentAsync(ct);
            var latest = current?.Version ?? configured.Latest.Trim(); var minimum = current?.Minimum ?? configured.Minimum.Trim();
            if (ReleaseVersion.TryParse(latest, out var newest) && wanted.CompareTo(newest) <= 0) return ReleaseOutcome.Refused("version_not_newer", $"A versão precisa ser maior que a atual ({latest}).");
            long size; string hash;
            await using (var file = File.OpenRead(path))
            {
                size = file.Length; var start = new byte[2];
                if (size < 2 || await file.ReadAsync(start, ct) < 2 || start[0] != (byte)'M' || start[1] != (byte)'Z') return ReleaseOutcome.Refused("not_an_installer", "O arquivo não é um programa do Windows (.exe).");
                // a wrong number would make every game update again and again, so the installer has to agree with it
                file.Position = 0; var said = await FileVersionAsync(file, ct);
                if (said is not { } inside) return ReleaseOutcome.Refused("no_version", "O instalador não informa a sua versão. Gere-o com scripts/build-unity-client.ps1.");
                if (inside.CompareTo(wanted) != 0) return ReleaseOutcome.Refused("version_mismatch", $"O instalador é da versão {inside}, e não {version}.");
                file.Position = 0; hash = Convert.ToHexString(await SHA256.HashDataAsync(file, ct)).ToLowerInvariant();
            }
            await store.PutFileAsync(KeyOf(version), path, hash, ct);
            var release = new PublishedRelease(version, mandatory ? version : minimum, notes, FileNameOf(version), hash, size, clock.GetUtcNow(), admin);
            await store.PutAsync(ManifestKey, JsonSerializer.SerializeToUtf8Bytes(release, Json), ct);   // only now do the games hear of it
            _kept = (clock.GetUtcNow(), release); TryDelete(path);
            return new ReleaseOutcome(release);
        }
        finally { _gate.Release(); }
    }

    /// Takes the published version back: the configuration answers again. The installer stays in the storage.
    public async Task WithdrawAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try { await store.PutAsync(ManifestKey, "{}"u8.ToArray(), ct); _kept = null; }
        finally { _gate.Release(); }
    }

    private const int VersionSearch = 16 * 1024 * 1024;
    /// <summary>
    /// The file version a Windows program carries (the fixed part of its version resource: the mark 0xFEEF04BD, then the format and the number), or null when there is none or it is all zeros.
    /// Only the beginning of the file is read: the resources of an installer come before what it packs.
    /// </summary>
    public static async Task<ReleaseVersion?> FileVersionAsync(Stream file, CancellationToken ct)
    {
        var buffer = new byte[(int)Math.Min(VersionSearch, Math.Max(0, file.Length - file.Position))]; await file.ReadExactlyAsync(buffer, ct);
        return FileVersionIn(buffer);
    }

    private static ReleaseVersion? FileVersionIn(ReadOnlySpan<byte> bytes)
    {
        ReadOnlySpan<byte> mark = [0xBD, 0x04, 0xEF, 0xFE, 0x00, 0x00, 0x01, 0x00];   // the mark and the format 1.0
        var at = bytes.IndexOf(mark); if (at < 0 || at + 16 > bytes.Length) return null;
        var high = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(bytes[(at + 8)..]); var low = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(bytes[(at + 12)..]);
        return high == 0 && low == 0 ? null : new ReleaseVersion((int)(high >> 16), (int)(high & 0xFFFF), (int)(low >> 16));
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
