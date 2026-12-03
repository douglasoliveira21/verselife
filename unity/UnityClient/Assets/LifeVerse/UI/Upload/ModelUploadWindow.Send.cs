#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LifeVerse.Shared.Building;
using LifeVerse.Unity.Models;
using LifeVerse.Unity.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    public sealed partial class ModelUploadWindow
    {
        private UploadJob? _job, _done; private CancellationTokenSource? _cancel; private bool _asking, _sending; private string _status = "", _refusal = ""; private bool _statusBad;
        private UploadQuoteInfo? _quote; private Prices? _prices;
        private bool? _keepsLevels; private Task _capabilities = Task.CompletedTask;
        /// <summary>The latest question or sending (for the tests to wait for).</summary>
        public Task Working { get; private set; } = Task.CompletedTask;
        public bool Busy => _asking || _sending;
        /// <summary>The file is priced and "Enviar" shows.</summary>
        public bool Quoted => _job != null;
        public UploadQuoteInfo? Quote => _quote;
        public UploadJob? Sent => _done;
        public string StatusText => _status;
        public Guid PlacedAsset { get; private set; }
        /// <summary>The routes of the platform (replaced by the tests).</summary>
        public Func<IUploadPlatform>? Platform;

        private sealed class Prices { public long Base, PerThousand, PerTexture, PerHull; public bool CanPay = true; }

        private void WireSend()
        {
            Click("calculate_btn", () => Calculate());
            Click("ok_btn", Confirm);
            Click("cancel_btn", Cancel);
            Click("reset_btn", ResetForm);
        }

        private void LoadCapabilities() { if (_c.Api != null) _capabilities = ReadCapabilities(); }

        // what the platform takes and charges; _keepsLevels stays unknown when it does not answer
        private async Task ReadCapabilities()
        {
            var (status, body) = await _c.Api.ApiAsync("GET", "/api/v1/uploads/capabilities", null);
            if (_closed) return;
            if (status == 404) _keepsLevels = false;
            if (status >= 200 && status < 300)
                try
                {
                    using var document = JsonDocument.Parse(body); var root = document.RootElement;
                    if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("prices", out var p))
                    {
                        long Number(string name) => p.TryGetProperty(name, out var v) && v.TryGetInt64(out var n) ? n : 0;
                        _keepsLevels = root.TryGetProperty("levels", out var levels) && levels.ValueKind == JsonValueKind.Array && levels.GetArrayLength() > 0;
                        _prices = new Prices { Base = Number("modelBase"), PerThousand = Number("modelPerThousandTriangles"), PerTexture = Number("modelPerTexture"), PerHull = Number("modelPerHull"), CanPay = !root.TryGetProperty("canPay", out var can) || can.ValueKind != JsonValueKind.False };
                    }
                }
                catch (JsonException) { }
            Refresh();
        }

        /// <summary>The lighter levels that would go with the model: the ones with a file of their own, to a platform that keeps them.</summary>
        public IReadOnlyList<(string Level, byte[] Bytes)> LevelsToSend()
        {
            var found = new List<(string, byte[])>();
            if (Destination != "asset" || _keepsLevels != true || Levels[0].Scene == null) return found;
            for (var i = 1; i < 4; i++) if (!Levels[i].Above && Levels[i].Ready != null && LevelProblem(i).Length == 0) found.Add((ModelLevels.Names[i - 1], Levels[i].Ready!));
            return found;
        }

        private void Status(string text, bool bad) { _status = text; _statusBad = bad; if (_ready) DrawFooter(); }

        /// <summary>The way the file goes in: to the inventory, or to the avatar when the skin goes with it.</summary>
        public string Destination => !On("upload_skin") ? "asset" : IsGarment ? "avatar-wearable" : "avatar-model";

        /// <summary>What still stops the price from being asked, or empty.</summary>
        public string Blocker
        {
            get
            {
                var scene = Levels[0].Scene;
                if (scene == null) return Levels[0].Problem.Length > 0 ? Levels[0].Problem : "Escolha o arquivo do nível alto.";
                if (!scene.Usable) return scene.Errors.Select(i => i.Message).FirstOrDefault() ?? "O modelo não tem o que mostrar.";
                if ((_canvas.Text("description_form")?.value ?? "").Trim().Length == 0) return "Dê um nome ao modelo.";
                if (Destination == "asset" && _keepsLevels != false)
                    for (var i = 1; i < 4; i++)
                        if (!Levels[i].Above && LevelProblem(i) is { Length: > 0 } wrong) return "Nível " + LevelNames[i] + ": " + wrong + " Corrija ou volte a «Usar o de cima».";
                if (On("upload_skin")) { if (!RigOk) return "O esqueleto não passa na verificação: veja a aba Substituições."; }
                else
                {
                    var size = FinalSize; var longest = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
                    if (longest < .0999f || longest > 64.001f) return "A maior medida precisa ficar entre 0,1 e 64 m (está em " + Metres(longest) + " m).";
                }
                return "";
            }
        }

        /// <summary>"Calcular peso e preço": the platform is asked what this file costs. Nothing is sent yet.</summary>
        public bool Calculate()
        {
            if (Busy || _closed) return false; var blocker = Blocker; if (blocker.Length > 0) { Status(blocker, true); return false; }
            Working = Ask(); return true;
        }

        private async Task Ask()
        {
            var bytes = Levels[0].Ready!; var scene = Levels[0].Scene!; var name = (_canvas.Text("description_form")?.value ?? "").Trim(); var path = Destination;
            var job = new UploadJob(SafeName(name) + ".glb", path == "avatar-wearable" ? "clothing" : "models") { Path = path, Name = name, Triangles = scene.Triangles, Textures = scene.Images.Count };
            _cancel?.Dispose(); var cancel = _cancel = new CancellationTokenSource(); _asking = true; _quote = null; _refusal = ""; _done = null; Status("Conferindo o arquivo e pedindo o preço…", false); Refresh();
            bool ready;
            try
            {
                // whether the platform keeps levels decides what goes: asked again when it was not known
                if (_keepsLevels == null && _c.Api != null) { await _capabilities; if (_keepsLevels == null) await (_capabilities = ReadCapabilities()); }
                if (_closed || cancel != _cancel || cancel.IsCancellationRequested) { if (!_closed && cancel == _cancel) { _asking = false; Refresh(); } return; }
                job.Levels = LevelsToSend();
                ready = await job.PrepareAsync(() => new MemoryStream(bytes, false), Platform?.Invoke() ?? UploadJob.Through(_c.Api), cancel.Token);
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException)) { Debug.LogWarning("[LifeVerse] cotação: " + exception.Message); ready = false; }
            if (_closed || cancel != _cancel) return;
            _asking = false;
            if (cancel.IsCancellationRequested) { Refresh(); return; }
            _quote = job.Quote;
            if (!ready) { _refusal = job.Problem.Length > 0 ? job.Problem : "Não foi possível pedir o preço."; Note(_refusal); Status(_refusal, true); }
            else
            {
                _job = job;
                var left = Destination == "asset" && Levels.Skip(1).Any(l => !l.Above && l.Scene != null) && job.Levels.Count == 0 ? " Os níveis menores não serão enviados: esta plataforma não disse que os guarda." : "";
                var words = job.WithoutQuotes ? "Esta plataforma não dá cotação: o envio segue sem preço." : _quote!.AlreadyYours ? "Você já tem este arquivo: enviar de novo não custa nada." : _quote.ExpiresAt != default ? "Preço válido até " + _quote.ExpiresAt.ToLocalTime().ToString("HH:mm") + "." : "Preço recebido.";
                words += left; Note(words); Status(words, false);
            }
            Refresh();
        }

        private static string SafeName(string name) { var safe = new string(name.Where(c => char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_').ToArray()).Trim(); return safe.Length == 0 ? "modelo" : safe; }

        private void Confirm() { if (_done != null) Place(); else Upload(); }

        /// <summary>"Enviar": sends the priced file; the platform never charges more than the price on screen.</summary>
        public bool Upload()
        {
            if (Busy || _closed || _job == null) return false; Working = Send(_job); return true;
        }

        private static string StageWords(UploadJob job)
        {
            if (job[UploadStage.Sending] == UploadState.Running) return "Enviando… " + Mathf.RoundToInt((float)(job.Fraction ?? 0) * 100f) + " % (" + Bytes(job.Sent) + " de " + Bytes(job.Total) + ")";
            return job[UploadStage.ServerValidation] == UploadState.Running ? "A plataforma está conferindo e guardando o arquivo…" : "Preparando o envio…";
        }

        private async Task Send(UploadJob job)
        {
            var shown = job.Quote?.Price ?? 0; var cancel = _cancel!; var sceneSent = Levels[0].Scene; var shapeSent = CollisionShape; _sending = true; Lock(true); Status("Preparando o envio…", false); Refresh();
            var progress = schedule.Execute(() => { if (_sending) Status(StageWords(job), false); }).Every(100);
            bool done;
            try { done = await job.SendAsync(Platform?.Invoke() ?? UploadJob.Through(_c.Api), (quote, _) => Task.FromResult(quote.Price <= shown), cancel.Token); }
            catch (Exception exception) when (!(exception is OutOfMemoryException)) { Debug.LogWarning("[LifeVerse] envio: " + exception.Message); done = false; }
            progress.Pause();
            if (done && job.Path == "asset" && job.AssetId != Guid.Empty) Collision = StoreCollision(job.AssetId, sceneSent, shapeSent);
            if (_closed)
            {
                _c.Notices?.Show(done ? "«" + job.Name + "» foi enviado." : "O envio de «" + job.Name + "» não terminou. " + job.Problem, done ? NoticeKind.Good : NoticeKind.Bad, 8f); return;
            }
            _sending = false; _job = null; Lock(false);
            if (done)
            {
                _done = job; _quote = job.Quote; PlacedAsset = Guid.Empty;
                var where = job.Path == "asset" ? "está no inventário" : job.Path == "avatar-wearable" ? "está nas roupas do seu avatar" : "está nos corpos do seu avatar";
                var words = "«" + job.Name + "» foi enviado e " + where + "." + (job.Charged > 0 ? " Cobrado: VC$ " + Count(job.Charged) + "." : "") + (job.Reused ? " O arquivo já era seu: ganhou mais um item." : "");
                var lost = job.Levels.Count > 0 && (job.WithoutQuotes || job.KeptLevels != null && job.KeptLevels.Count < job.Levels.Count);
                if (lost) words += " Atenção: a plataforma não guardou os níveis menores.";
                else if (job.Levels.Count > 0) words += " Com " + (job.Levels.Count == 1 ? "1 nível menor." : job.Levels.Count + " níveis menores.");
                Note(words); Status(words, lost); _c.Notices?.Show(words, lost ? NoticeKind.Warn : NoticeKind.Info, 5f);
            }
            else
            {
                var raised = job.Quote != null && job.Quote.Price > shown;
                var words = raised ? "O preço mudou para VC$ " + Count(job.Quote!.Price) + ". Nada foi enviado nem cobrado: calcule de novo para confirmar." : job.Problem.Length > 0 ? job.Problem : "O envio não terminou.";
                _quote = null; Note(words); Status(words, true);
            }
            Refresh();
        }

        /// <summary>The collision shape sent after the model (the island server does not load models, so it needs the shape with the asset). Failing leaves the model with a box, as before.</summary>
        public Task Collision { get; private set; } = Task.CompletedTask;

        private async Task StoreCollision(Guid asset, ModelScene? scene, string shape)
        {
            try
            {
                var geometry = scene == null ? null : CollisionBuilder.Build(scene, shape); if (geometry == null || _c.Api == null) return;
                var body = "{\"geometry\":" + geometry.ToJson() + "}";
                var (status, _) = await _c.Api.ApiAsync("PUT", "/api/v1/assets/" + asset.ToString().ToLowerInvariant() + "/collision", body);
                if (status < 200 || status >= 300) Debug.LogWarning("[LifeVerse] forma de colisão não guardada (" + status + ")");
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException)) { Debug.LogWarning("[LifeVerse] forma de colisão: " + exception.Message); }
        }

        private void Lock(bool locked) { _page.SetEnabled(!locked); _canvas.Enable("description_form", !locked); _canvas.Enable("reset_btn", !locked); _tools.SetEnabled(!locked); }

        /// <summary>Places the model that was sent in front of the person, with the collision and the size chosen.</summary>
        public bool Place()
        {
            if (_done == null || _done.Path != "asset" || _done.AssetId == Guid.Empty || _editor == null || Levels[0].Scene == null) return false;
            var size = FinalSize; var longest = Mathf.Clamp(Mathf.Max(size.x, Mathf.Max(size.y, size.z)), .1f, 64f);
            var state = BuildCommands.NewState("mesh", _editor.PlacePoint(0f)); state.Name = _done.Name.Length == 0 ? "Modelo" : _done.Name; state.MaterialJson = "{}";
            state.PhysicsJson = PhysicsRules.ForImport(size.x, size.y, size.z, CollisionShape);
            state.GeometryJson = JsonSerializer.Serialize(new { assetId = _done.AssetId.ToString().ToLowerInvariant() }); state.ScaleX = state.ScaleY = state.ScaleZ = longest; state.PositionY += Mathf.Max(.05f, size.y) / 2f;
            var moves = Levels[0].Scene!.Animations > 0; var asset = _done.AssetId; Status("Pedindo à ilha para colocar o modelo…", false);
            var asked = _editor.CreateState(state, made => { if (_closed) return; PlacedAsset = asset; Status("«" + made.Name + "» colocado." + (moves ? " Para animar: aba Recursos, com o objeto selecionado." : ""), false); });
            if (!asked) Status("O modelo está no inventário, mas não deu para colocá-lo agora.", true);
            return asked;
        }

        private void Cancel() { if (Busy) { _cancel?.Cancel(); Status("Cancelando…", false); return; } Close(); }

        private void InvalidateQuote()
        {
            if (!_ready || _sending) return;
            if (_asking) { _cancel?.Cancel(); _cancel = null; _asking = false; _status = ""; _statusBad = false; }
            var had = _job != null || _done != null; _job = null; _done = null; _quote = null; _refusal = "";
            if (had) { _status = ""; _statusBad = false; }
        }

        /// <summary>"Limpar ajustes e formulário": as a window just opened.</summary>
        public void ResetForm()
        {
            if (_sending) return; InvalidateQuote();
            for (var i = 0; i < 4; i++) Levels[i] = new Level { Above = i > 0 };
            _replaced.Clear(); _removed.Clear(); _log.Clear(); Shown = 0; _avatarReport = null; _wearReport = null; _status = ""; _statusBad = false;
            foreach (var name in new[] { "gen_normals", "upload_skin", "show_edges", "show_physics", "show_skin_weight", "show_joint_positions", "show_joint_overrides", "upload_joints", "lock_scale_if_joint_position", "verbose_logging" }) Set(name, false);
            Set("upload_textures", true); Set("show_textures", true);
            _canvas.Text("description_form")?.SetValueWithoutNotify("");
            _canvas.Spinner("import_scale")?.Show(1f, true); _canvas.Spinner("crease_angle")?.Show(75f, true);
            _canvas.Slider("physics_explode")?.SetValueWithoutNotify(0f);
            _pose.SetValueWithoutNotify(Poses[0].Label);
            _stage.Edges = false; _stage.Physics = false; _stage.Textures = true; _stage.Weights = false; _stage.Skeleton = false; _stage.Joint = 0; _stage.ModelScale = 1f;
            _materials?.Show(null, null); _showing = _stage.ShowAsync(null, null); _stage.ResetCamera(); DrawLog(); Refresh();
        }

        // ---- the footer ----------------------------------------------------------------------------------------------------------------------

        private void DrawFooter()
        {
            if (!_ready || _closed) return;
            var scene = Levels[0].Scene; var blocker = Blocker;
            var priced = _job != null || _done != null;
            _canvas.Visible("calculate_btn", !priced); _canvas.Visible("ok_btn", priced);
            _canvas.Enable("calculate_btn", !Busy && blocker.Length == 0); Tip("calculate_btn", blocker);
            var placeable = _done != null && _done.Path == "asset" && _done.AssetId != Guid.Empty && _editor != null;
            if (_canvas.Button("ok_btn") is { } ok) ok.text = _done != null ? (placeable ? "Colocar na ilha" : "Enviado") : "Enviar";
            _canvas.Enable("ok_btn", !Busy && (_done == null || placeable && PlacedAsset != _done.AssetId));
            if (_canvas.Button("cancel_btn") is { } cancel) cancel.text = Busy ? "Interromper" : _done != null ? "Fechar" : "Cancelar";

            var direct = _job != null && _job.WithoutQuotes;
            Words("upload_fee", direct ? "Preço: sem cotação" : _quote == null ? "Preço: VC$ —" : _quote.Price == 0 ? "Preço: grátis" : "Preço: VC$ " + Count(_quote.Price));
            Words("prim_weight", "Impacto: —"); Words("download_weight", "Download: —"); Words("physics_weight", "Física: —"); Words("server_weight", "Servidor: —");

            // what the price is made of, by the platform's own table, when it adds up to the price it quoted
            var parts = "—\n—\n—\n—\n—";
            if (_quote != null && scene != null)
            {
                var triangles = scene.Triangles; var textures = scene.Images.Count; var price = _quote.Price.ToString();
                if (_prices != null && !_quote.AlreadyYours)
                {
                    long thousands = (triangles + 999) / 1000, b = _prices.Base, t = _prices.PerThousand * thousands, x = _prices.PerTexture * textures;
                    parts = b + t + x == _quote.Price ? b + "\n" + t + " (" + Count(triangles) + ")\n" + x + " (" + textures + ")\n0\n" + price : "—\n— (" + Count(triangles) + ")\n— (" + textures + ")\n—\n" + price;
                }
                else parts = "—\n— (" + Count(triangles) + ")\n— (" + textures + ")\n—\n" + price;
            }
            Words("price_breakdown", parts);
            var collider = scene != null ? Collider() : default;
            Words("physics_breakdown", scene != null ? Count(collider.Triangles) + "\n" + Count(scene.Triangles) + "\n—" : "—\n—\n—");
            Tip("physics_breakdown", "Triângulos do colisor escolhido e da malha. A análise em cascos ainda não existe.");

            var warning = _refusal.Length > 0 ? _refusal : scene != null && !scene.Usable ? string.Join(" ", scene.Errors.Select(i => i.Message).Take(2)) : _prices != null && !_prices.CanPay && _quote != null && _quote.Price > 0 ? "A sua carteira está bloqueada." : scene != null && _done == null ? blocker : "";
            _canvas.Visible("warning_title", warning.Length > 0); _canvas.Visible("warning_message", warning.Length > 0); Words("warning_message", warning);
            var status = _status == warning ? "" : _status;
            Words("status", status); _canvas.Part("status")?.EnableInClassList("up-bad", _statusBad); Tip("status", status); Tip("warning_message", warning);
        }

        // ---- what the tests read --------------------------------------------------------------------------------------------------------------

        public string TextOf(string name) => WordsOf(name);
    }
}
