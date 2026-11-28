using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace LifeVerse.Unity.World
{
    /// <summary>The sixteen steps of sending a file, in order (docs/design/asset-upload-infrastructure.md).</summary>
    public enum UploadStage { Selection, Inspection, Validation, Preview, Configuration, Processing, Quote, Confirmation, Sending, ServerValidation, ServerProcessing, Storage, Registration, Charge, Item, Available }

    public enum UploadState { Waiting, Running, Done, Skipped, Failed, Cancelled }

    /// <summary>What the game can tell about a file before sending it. These repeat the platform's own limits, which decides in the end.</summary>
    public static class UploadRules
    {
        public static readonly string[] Categories = { "objects", "textures", "sounds", "animations", "clothing", "accessories", "models" };
        public const long MaxModel = 100L * 1024 * 1024, MaxImage = 20L * 1024 * 1024, MaxSound = 25L * 1024 * 1024;

        /// <summary>The largest file of this extension, or 0 when the platform does not take it.</summary>
        public static long Limit(string fileName) => Path.GetExtension(fileName ?? "").ToLowerInvariant() switch
        {
            ".glb" or ".gltf" => MaxModel, ".png" or ".jpg" or ".jpeg" or ".webp" => MaxImage, ".ogg" or ".wav" or ".mp3" => MaxSound, _ => 0,
        };

        /// <summary>Why the file would be refused, in words for the person; null when nothing is wrong with it as far as can be told here.</summary>
        public static string Problem(string fileName, string category, byte[] bytes)
        {
            if (!Categories.Contains(category)) return "Este tipo de envio não existe.";
            var limit = Limit(fileName); if (limit == 0) return "A plataforma aceita modelos GLB e glTF, imagens PNG, JPEG e WebP e sons OGG, WAV e MP3.";
            if (bytes == null || bytes.Length == 0) return "O arquivo está vazio.";
            if (bytes.Length > limit) return "O arquivo passa de " + (limit / (1024 * 1024)) + " MB, o limite para este tipo.";
            return Matches(Path.GetExtension(fileName).ToLowerInvariant(), bytes) ? null : "O conteúdo do arquivo não é o que a extensão diz.";
        }

        /// <summary>The size in pixels written in the header of a PNG or JPEG, or nothing (the platform measures every file anyway).</summary>
        public static (int Width, int Height) PictureSize(byte[] b)
        {
            int Big(int at, int count) { var value = 0; for (var i = 0; i < count; i++) value = value << 8 | b[at + i]; return value; }
            if (b == null) return (0, 0);
            if (b.Length >= 24 && b[0] == 0x89 && b[1] == (byte)'P') return (Math.Max(0, Big(16, 4)), Math.Max(0, Big(20, 4)));
            if (b.Length > 4 && b[0] == 0xFF && b[1] == 0xD8)
                for (var at = 2; at + 9 < b.Length && b[at] == 0xFF;)
                {
                    var marker = b[at + 1]; if (marker == 0xFF) { at++; continue; }
                    if (marker >= 0xC0 && marker <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC) return (Big(at + 7, 2), Big(at + 5, 2));
                    var length = Big(at + 2, 2); if (length < 2) break; at += 2 + length;
                }
            return (0, 0);
        }

        private static bool Matches(string extension, byte[] b)
        {
            bool At(int offset, string words) { if (b.Length < offset + words.Length) return false; for (var i = 0; i < words.Length; i++) if (b[offset + i] != (byte)words[i]) return false; return true; }
            switch (extension)
            {
                case ".glb": return At(0, "glTF");
                case ".gltf": { var i = b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF ? 3 : 0; while (i < b.Length && (b[i] == ' ' || b[i] == '\t' || b[i] == '\r' || b[i] == '\n')) i++; return i < b.Length && b[i] == '{'; }
                case ".png": return b.Length > 8 && b[0] == 0x89 && At(1, "PNG");
                case ".jpg": case ".jpeg": return b.Length > 2 && b[0] == 0xFF && b[1] == 0xD8;
                case ".webp": return At(0, "RIFF") && At(8, "WEBP");
                case ".ogg": return At(0, "OggS");
                case ".wav": return At(0, "RIFF") && At(8, "WAVE");
                case ".mp3": return At(0, "ID3") || b.Length > 1 && b[0] == 0xFF && (b[1] & 0xE0) == 0xE0;
                default: return false;
            }
        }
    }

    /// <summary>What the platform asks for one file.</summary>
    public sealed class UploadQuoteInfo
    {
        public long Price, Balance;
        public string Token = "";
        public DateTimeOffset ExpiresAt;
        /// <summary>The person already has this file: it costs nothing.</summary>
        public bool AlreadyYours;
    }

    /// <summary>A file of a form besides the one being sent: the name of its field, the name of the file and its bytes.</summary>
    public sealed class UploadFile
    {
        public readonly string Field, FileName; public readonly byte[] Bytes;
        public UploadFile(string field, string fileName, byte[] bytes) { Field = field; FileName = fileName; Bytes = bytes; }
    }

    /// <summary>The routes of the platform an upload goes by.</summary>
    public interface IUploadPlatform
    {
        /// <summary>Asks the price. Status 404 means a platform that has no quotes yet.</summary>
        Task<(int Status, string Body)> QuoteAsync(string json, CancellationToken ct);
        /// <summary>Sends the file by the route that takes a quote, with the extra fields of the form and the files that go with it.</summary>
        Task<(int Status, string Body)> SendAsync(string fileName, byte[] bytes, string category, IReadOnlyDictionary<string, string> fields, IReadOnlyList<UploadFile> others, Action<long> sent, CancellationToken ct);
        /// <summary>Sends the file by the route there was before quotes.</summary>
        Task<(int Status, string Body)> SendDirectAsync(string fileName, byte[] bytes, string category, Action<long> sent, CancellationToken ct);
    }

    /// <summary>
    /// One file on its way to the platform, step by step. A step has a fraction only when it is measured (reading the file, the bytes sent); the others say just that they are
    /// running. What the platform does between receiving the file and answering arrives all at once with the answer. The price is asked before anything is sent, and the
    /// person confirms it when it is more than nothing; the platform never charges more than was confirmed.
    /// The job is changed from the thread that runs it: the interface reads it when it draws, and does not draw from <see cref="Changed"/>.
    /// </summary>
    public sealed class UploadJob
    {
        private static readonly UploadStage[] OfTheServer = { UploadStage.ServerValidation, UploadStage.ServerProcessing, UploadStage.Storage, UploadStage.Registration, UploadStage.Charge, UploadStage.Item, UploadStage.Available };
        private readonly UploadState[] _states = new UploadState[Enum.GetValues(typeof(UploadStage)).Length];

        public string FileName { get; }
        public string Category { get; }
        /// <summary>The same for every try of this upload: the platform answers a repeated request with the first result and charges once.</summary>
        public string ClientKey { get; }
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";
        public Guid? FolderId { get; set; }
        /// <summary>Which way into the platform the file goes: "asset" (the inventory), "avatar-model" or "avatar-wearable".</summary>
        public string Path { get; set; } = "asset";
        /// <summary>The lighter levels of detail of a model that go with it: the word of each ("medium", "low", "lowest") and its bytes.</summary>
        public IReadOnlyList<(string Level, byte[] Bytes)> Levels { get; set; } = Array.Empty<(string, byte[])>();
        /// <summary>The levels the platform said it kept (their roles), or null when its answer did not say.</summary>
        public IReadOnlyList<string> KeptLevels { get; private set; }
        /// <summary>What the window of a model measured, for the quote.</summary>
        public int Triangles { get; set; }
        public int Textures { get; set; }
        public long Total { get; private set; }
        public long Sent { get; private set; }
        /// <summary>The fraction of the step that is running, or null when it is not measured.</summary>
        public double? Fraction { get; private set; }
        public string Hash { get; private set; } = "";
        public UploadQuoteInfo Quote { get; private set; }
        public long Charged { get; private set; }
        public Guid AssetId { get; private set; }
        /// <summary>The platform already had this file of the same person and gave another item of it.</summary>
        public bool Reused { get; private set; }
        /// <summary>Why it did not finish, in words for the person.</summary>
        public string Problem { get; private set; } = "";
        public int Status { get; private set; }
        public UploadStage? StoppedAt { get; private set; }
        public bool Succeeded { get; private set; }
        public event Action Changed;

        public UploadJob(string fileName, string category, string clientKey = null)
        {
            FileName = fileName ?? ""; Category = category ?? ""; ClientKey = clientKey ?? Guid.NewGuid().ToString("N"); _states[(int)UploadStage.Selection] = UploadState.Done;
        }

        public UploadState this[UploadStage stage] => _states[(int)stage];

        private void Set(UploadStage stage, UploadState state) { _states[(int)stage] = state; Changed?.Invoke(); }
        private void Skip(params UploadStage[] stages) { foreach (var stage in stages) _states[(int)stage] = UploadState.Skipped; Changed?.Invoke(); }
        private bool Stop(UploadStage stage, UploadState state, string why) { StoppedAt = stage; Problem = why; Fraction = null; foreach (var other in OfTheServer) if (_states[(int)other] == UploadState.Running) _states[(int)other] = UploadState.Waiting; Set(stage, state); return false; }

        private byte[] _ready; private bool _direct, _sending;
        /// <summary>The file was read, found right and its price asked: it can be sent.</summary>
        public bool Prepared => _ready != null;
        /// <summary>The platform has no quotes: there is no price to show before sending.</summary>
        public bool WithoutQuotes => Prepared && _direct;

        /// <param name="open">Opens the file to be read.</param>
        /// <param name="confirm">Asks the person to accept a price; without it nothing that costs money is sent.</param>
        /// <returns>Whether the file is in the inventory.</returns>
        public async Task<bool> RunAsync(Func<Stream> open, IUploadPlatform platform, Func<UploadQuoteInfo, CancellationToken, Task<bool>> confirm = null, CancellationToken ct = default)
            => await PrepareAsync(open, platform, ct).ConfigureAwait(false) && await SendAsync(platform, confirm, ct).ConfigureAwait(false);

        /// <summary>The first half: reads the file, checks it and asks its price. Nothing is sent.</summary>
        public async Task<bool> PrepareAsync(Func<Stream> open, IUploadPlatform platform, CancellationToken ct = default)
        {
            if (this[UploadStage.Inspection] != UploadState.Waiting) throw new InvalidOperationException("A job runs once: make another to try again.");
            var stage = UploadStage.Inspection;
            try
            {
                Set(stage, UploadState.Running);
                byte[] bytes;
                using (var file = open())
                {
                    var limit = UploadRules.Limit(FileName); if (limit > 0 && file.Length > limit) { Set(stage, UploadState.Done); return Stop(UploadStage.Validation, UploadState.Failed, "O arquivo passa de " + (limit / (1024 * 1024)) + " MB, o limite para este tipo."); }
                    if (file.Length > UploadRules.MaxModel) return Stop(stage, UploadState.Failed, "O arquivo passa de 100 MB, o limite da plataforma.");
                    bytes = new byte[file.Length]; Total = file.Length;
                    using var sha = SHA256.Create(); var at = 0;
                    while (at < bytes.Length)
                    {
                        var read = await file.ReadAsync(bytes, at, Math.Min(ProgressContent.Piece, bytes.Length - at), ct).ConfigureAwait(false);
                        if (read <= 0) return Stop(stage, UploadState.Failed, "O arquivo mudou enquanto era lido.");
                        sha.TransformBlock(bytes, at, read, null, 0); at += read; Fraction = at / (double)bytes.Length; Changed?.Invoke();
                    }
                    sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0); Hash = string.Concat(sha.Hash.Select(x => x.ToString("x2")));
                }
                Fraction = null; Set(stage, UploadState.Done);

                stage = UploadStage.Validation; Set(stage, UploadState.Running);
                if (UploadRules.Problem(FileName, Category, bytes) is { } why) return Stop(stage, UploadState.Failed, why);
                foreach (var (level, data) in Levels)
                {
                    if (Path != "asset" || LifeVerse.Shared.Building.ModelLevels.IndexOf(level) < 0) return Stop(stage, UploadState.Failed, "Este envio não leva níveis de detalhe.");
                    if (UploadRules.Problem(level + ".glb", Category, data) is { } wrong) return Stop(stage, UploadState.Failed, "Nível de detalhe: " + wrong);
                    Total += data.Length;
                }
                if (Total > UploadRules.MaxModel && Levels.Count > 0) return Stop(stage, UploadState.Failed, "O modelo e os níveis somam mais de 100 MB, o limite da plataforma.");
                Set(stage, UploadState.Done);
                // looking at it, choosing and converting belong to the window of each kind
                Skip(UploadStage.Preview, UploadStage.Configuration, UploadStage.Processing);
                ct.ThrowIfCancellationRequested();

                stage = UploadStage.Quote; Set(stage, UploadState.Running);
                var (asked, answer) = await platform.QuoteAsync(QuoteRequest(bytes), ct).ConfigureAwait(false); ct.ThrowIfCancellationRequested();
                var direct = asked == 404 && Path == "asset";   // a platform from before quotes: there is no price there
                if (!direct)
                {
                    Status = asked;
                    if (asked < 200 || asked >= 300) return Stop(stage, UploadState.Failed, asked == 0 ? "A conexão caiu ou a plataforma não respondeu. Nada foi enviado." : Words(asked, answer));
                    if (!ReadQuote(answer, out var refused)) return Stop(stage, UploadState.Failed, "A plataforma respondeu uma cotação que o jogo não entendeu.");
                    if (refused.Length > 0) return Stop(stage, UploadState.Failed, refused);
                    Set(stage, UploadState.Done);
                }
                else Skip(UploadStage.Quote);
                _ready = bytes; _direct = direct; return true;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return Stop(stage, UploadState.Cancelled, "Envio cancelado."); }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException) { return Stop(stage, UploadState.Failed, "Não foi possível ler o arquivo."); }
        }

        /// <summary>The second half: has the price confirmed (when there is one), sends the file and reads what the platform made of it.</summary>
        public async Task<bool> SendAsync(IUploadPlatform platform, Func<UploadQuoteInfo, CancellationToken, Task<bool>> confirm = null, CancellationToken ct = default)
        {
            if (_ready == null || _sending) throw new InvalidOperationException("Prepare the job first, and send it once.");
            _sending = true; var bytes = _ready; var direct = _direct; var stage = UploadStage.Confirmation;
            try
            {
                // the price may be one the platform only knows with the file in hand: it then answers with a new quote, which is confirmed again, once
                for (var round = 0; ; round++)
                {
                    stage = UploadStage.Confirmation;
                    if (!direct && Quote.Price > 0)
                    {
                        Set(stage, UploadState.Running);
                        if (confirm == null || !await confirm(Quote, ct).ConfigureAwait(false)) return Stop(stage, UploadState.Cancelled, "Envio não confirmado: nada foi enviado nem cobrado.");
                        ct.ThrowIfCancellationRequested(); Set(stage, UploadState.Done);
                    }
                    else Skip(stage);

                    stage = UploadStage.Sending; Fraction = 0; Sent = 0; _states[(int)UploadStage.ServerValidation] = UploadState.Waiting; Set(stage, UploadState.Running);
                    Action<long> told = count =>
                    {
                        Sent = count; Fraction = Total == 0 ? 1 : count / (double)Total;
                        if (count >= Total && _states[(int)UploadStage.Sending] == UploadState.Running) { Fraction = null; _states[(int)UploadStage.Sending] = UploadState.Done; _states[(int)UploadStage.ServerValidation] = UploadState.Running; }
                        Changed?.Invoke();
                    };
                    var (status, body) = direct
                        ? await platform.SendDirectAsync(FileName, bytes, Category, told, ct).ConfigureAwait(false)
                        : await platform.SendAsync(FileName, bytes, Category, Fields(), LevelFiles(), told, ct).ConfigureAwait(false);
                    Status = status; ct.ThrowIfCancellationRequested();

                    if (status == 402 && !direct && round == 0 && ReadNewPrice(body)) continue;
                    if (status < 200 || status >= 300)
                    {
                        // no answer while the file was still going: the sending failed; any answer of the platform is about the file it received
                        var where = status == 0 && Sent < Total || status == 401 ? UploadStage.Sending : UploadStage.ServerValidation;
                        if (where == UploadStage.ServerValidation) _states[(int)UploadStage.Sending] = UploadState.Done;
                        return Stop(where, UploadState.Failed, Words(status, body));
                    }
                    if (!Read(body)) { _states[(int)UploadStage.Sending] = UploadState.Done; return Stop(UploadStage.ServerValidation, UploadState.Failed, "A plataforma respondeu sem dizer qual item criou. Confira o inventário antes de enviar de novo."); }
                    _states[(int)UploadStage.Sending] = UploadState.Done; Sent = Total; Fraction = null;
                    foreach (var done in OfTheServer) _states[(int)done] = UploadState.Done;
                    if (Charged == 0) _states[(int)UploadStage.Charge] = UploadState.Skipped;
                    Succeeded = true; Changed?.Invoke(); return true;
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                var at = _states[(int)UploadStage.Sending] == UploadState.Done ? UploadStage.ServerValidation : stage;
                // once the whole file has gone the platform may still keep it: say so instead of promising that nothing happened
                return Stop(at, UploadState.Cancelled, at == UploadStage.ServerValidation ? "Cancelado depois do envio: confira o inventário, o item pode ter sido criado." : "Envio cancelado.");
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                return Stop(stage, UploadState.Failed, "Não foi possível ler o arquivo.");
            }
        }

        private IReadOnlyList<UploadFile> LevelFiles() => Levels.Select(l => new UploadFile(LifeVerse.Shared.Building.ModelLevels.Field(LifeVerse.Shared.Building.ModelLevels.IndexOf(l.Level)), System.IO.Path.GetFileNameWithoutExtension(FileName) + "-" + l.Level + ".glb", l.Bytes)).ToList();

        private static string Sha(byte[] bytes) { using var sha = SHA256.Create(); return string.Concat(sha.ComputeHash(bytes).Select(x => x.ToString("x2"))); }

        private string QuoteRequest(byte[] bytes)
        {
            var (width, height) = UploadRules.PictureSize(bytes);
            var request = new Dictionary<string, object>
            {
                ["path"] = Path, ["category"] = Category, ["fileName"] = System.IO.Path.GetFileName(FileName), ["size"] = (long)bytes.Length, ["sha256"] = Hash,
                ["metrics"] = new Dictionary<string, object> { ["width"] = width, ["height"] = height, ["triangles"] = Triangles, ["textures"] = Textures },
            };
            if (Levels.Count > 0) request["levels"] = Levels.Select(l => new Dictionary<string, object> { ["level"] = l.Level, ["sha256"] = Sha(l.Bytes), ["size"] = (long)l.Bytes.Length }).ToList();
            return JsonSerializer.Serialize(request);
        }

        private IReadOnlyDictionary<string, string> Fields()
        {
            var fields = new Dictionary<string, string> { ["path"] = Path, ["clientKey"] = ClientKey };
            if (Quote != null && Quote.Token.Length > 0) fields["quoteId"] = Quote.Token;
            if (Name.Length > 0) fields["name"] = Name; if (Description.Length > 0) fields["description"] = Description; if (FolderId is { } folder) fields["folderId"] = folder.ToString();
            return fields;
        }

        private static long Number(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) ? n : 0;
        private static string Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

        private bool ReadQuote(string body, out string refused)
        {
            refused = "";
            try
            {
                using var document = JsonDocument.Parse(body); var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object || Text(root, "quoteId").Length == 0 || !root.TryGetProperty("price", out _)) return false;
                Quote = new UploadQuoteInfo { Price = Number(root, "price"), Balance = Number(root, "balance"), Token = Text(root, "quoteId"), ExpiresAt = DateTimeOffset.TryParse(Text(root, "expiresAt"), out var until) ? until : default, AlreadyYours = root.TryGetProperty("warnings", out var warnings) && warnings.ValueKind == JsonValueKind.Array && warnings.EnumerateArray().Any(w => w.GetString() == "already_yours") };
                if (root.TryGetProperty("authorized", out var authorized) && authorized.ValueKind == JsonValueKind.False) refused = Words(409, "{\"error\":\"" + Text(root, "reason") + "\"}");
                return true;
            }
            catch (Exception exception) when (exception is JsonException || exception is InvalidOperationException) { return false; }
        }

        private bool ReadNewPrice(string body)
        {
            try
            {
                using var document = JsonDocument.Parse(body); var root = document.RootElement; if (root.ValueKind != JsonValueKind.Object || Text(root, "quoteId").Length == 0) return false;
                Quote = new UploadQuoteInfo { Price = Number(root, "price"), Balance = Quote?.Balance ?? 0, Token = Text(root, "quoteId"), ExpiresAt = DateTimeOffset.TryParse(Text(root, "expiresAt"), out var until) ? until : default };
                return true;
            }
            catch (Exception exception) when (exception is JsonException || exception is InvalidOperationException) { return false; }
        }

        private bool Read(string body)
        {
            try
            {
                using var document = JsonDocument.Parse(body); var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object) return false;
                var named = root.TryGetProperty("assetId", out var id) && id.ValueKind == JsonValueKind.String && Guid.TryParse(id.GetString(), out _);
                // an avatar model or garment is filed on the avatar: the platform says it is done, and names an asset only for some
                if (named) AssetId = Guid.Parse(id.GetString()); else if (Path == "asset" || Text(root, "status") != "done") return false;
                Charged = Number(root, "charged");
                bool Marked(JsonElement e) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty("reused", out var reused) && reused.ValueKind == JsonValueKind.True;
                Reused = Marked(root) || root.TryGetProperty("result", out var result) && Marked(result);
                if (root.TryGetProperty("result", out var made) && made.ValueKind == JsonValueKind.Object && made.TryGetProperty("levels", out var kept) && kept.ValueKind == JsonValueKind.Array) KeptLevels = kept.EnumerateArray().Select(x => x.ToString()).ToList();
                return true;
            }
            catch (Exception exception) when (exception is JsonException || exception is InvalidOperationException) { return false; }
        }

        private static string Words(int status, string body)
        {
            if (status == 0) return "A conexão caiu ou a plataforma não respondeu. Confira o inventário antes de enviar de novo.";
            if (status == 401) return "A sua sessão terminou. Entre de novo.";
            if (status == 413) return "O arquivo é maior do que o servidor aceita.";
            if (status == 429) return "Muitos envios em pouco tempo. Espere um minuto.";
            var error = ""; var detail = "";
            try
            {
                using var document = JsonDocument.Parse(body); var root = document.RootElement;
                if (root.ValueKind == JsonValueKind.Object)
                {
                    error = Text(root, "error"); detail = Text(root, "detail");
                    if (root.TryGetProperty("errors", out var errors)) foreach (var field in errors.EnumerateObject()) foreach (var message in field.Value.EnumerateArray()) detail = message.GetString();
                }
            }
            catch (Exception exception) when (exception is JsonException || exception is InvalidOperationException) { }
            switch (error)
            {
                case "insufficient_balance": return "Saldo insuficiente para este envio.";
                case "wallet_blocked": return "A sua carteira está bloqueada.";
                case "storage_full": return "O seu espaço no inventário está cheio.";
                case "in_progress": return "Este envio ainda está em andamento. Espere um pouco e confira o inventário.";
                case "quote_changed": case "quote_expired": case "quote_invalid": case "quote_required": return "O preço mudou ou a cotação venceu. Envie de novo para ver o valor atual.";
            }
            if (!string.IsNullOrEmpty(detail)) return "A plataforma não aceitou o arquivo: " + detail;
            return status == 409 ? "A plataforma não aceitou o envio agora. Tente de novo." : "A plataforma não aceitou o envio (" + status + ").";
        }

        /// <summary>The routes of the game's platform, as the signed-in person.</summary>
        public static IUploadPlatform Through(IslandEntryClient api) => new Platform(api);

        private sealed class Platform : IUploadPlatform
        {
            private readonly IslandEntryClient _api;
            public Platform(IslandEntryClient api) => _api = api;
            public Task<(int Status, string Body)> QuoteAsync(string json, CancellationToken ct) => _api.ApiAsync("POST", "/api/v1/uploads/quotes", json, ct);
            public Task<(int Status, string Body)> SendAsync(string fileName, byte[] bytes, string category, IReadOnlyDictionary<string, string> fields, IReadOnlyList<UploadFile> others, Action<long> sent, CancellationToken ct) => _api.FileCallAsync(HttpMethod.Post, "/api/v1/uploads", fileName, bytes, category, ct, sent, fields, others);
            public Task<(int Status, string Body)> SendDirectAsync(string fileName, byte[] bytes, string category, Action<long> sent, CancellationToken ct) => _api.FileCallAsync(HttpMethod.Post, "/api/v1/assets/upload", fileName, bytes, category, ct, sent);
        }
    }
}
