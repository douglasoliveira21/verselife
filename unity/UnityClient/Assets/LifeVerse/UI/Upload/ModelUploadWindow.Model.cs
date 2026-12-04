#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using LifeVerse.Shared.Avatar;
using LifeVerse.Unity.Models;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    public sealed partial class ModelUploadWindow
    {
        /// <summary>One of the four levels of detail: the file chosen for it, or "use the one above".</summary>
        public sealed class Level
        {
            public string File = ""; public bool Above; public byte[]? Packed, Ready; public ModelScene? Original, Scene; public string Problem = ""; public IReadOnlyList<string> Warnings = new List<string>();
        }

        private static readonly string[] LevelKeys = { "high", "medium", "low", "lowest" };
        private static readonly string[] LevelNames = { "Alto", "Médio", "Baixo", "Mínimo" };
        private const string Pending = "a biblioteca de simplificação (meshoptimizer) ainda não pôde ser instalada";
        private const string NoLevelCollision = "a ilha e o jogo ainda não colidem com a malha de um nível";
        private const string NoSplit = "a biblioteca que divide a malha em cascos ainda não foi escolhida";
        private const string NoJointMove = "o LifeVerse não aplica posições de juntas de um modelo no avatar";

        public readonly Level[] Levels = { new Level(), new Level { Above = true }, new Level { Above = true }, new Level { Above = true } };
        /// <summary>The level the preview shows.</summary>
        public int Shown { get; private set; }
        private readonly Dictionary<int, byte[]> _replaced = new Dictionary<int, byte[]>(); private readonly HashSet<int> _removed = new HashSet<int>();
        private readonly List<string> _log = new List<string>();
        private AvatarModelReport? _avatarReport; private WearableReport? _wearReport;
        private ModelMaterialsWindow? _materials;
        private Task _showing = Task.CompletedTask;

        public ModelScene? Scene => Levels[0].Scene;
        public byte[]? Glb => Levels[0].Ready;
        public string FileName => Levels[0].File;
        public IReadOnlyList<string> Log => _log;
        /// <summary>The latest drawing of the preview (for the tests to wait for).</summary>
        public Task Showing => _showing;
        public ModelMaterialsWindow? Materials => _materials;

        /// <summary>The level whose mesh a level really shows.</summary>
        public Level Effective(int level) { while (level > 0 && Levels[level].Above) level--; return Levels[level]; }

        private void Note(string line) { _log.Add(DateTime.Now.ToString("HH:mm:ss") + "  " + line); if (_log.Count > 400) _log.RemoveAt(0); DrawLog(); }

        private void Wire()
        {
            for (var i = 0; i < 4; i++)
            {
                var level = i; var key = LevelKeys[i];
                Click("lod_browse_" + key, () => FileChooser.Open(_c.Ui, "Escolha o modelo do nível " + LevelNames[level].ToLowerInvariant(), Uploads.ModelFilter, path => LoadLevel(level, path)));
                if (_canvas.Text("lod_file_" + key) is { } file) file.isReadOnly = true;
                Picked("lod_source_" + key, choice => ChooseSource(level, choice));
                if (_canvas.Part("status_icon_" + key) is { } icon) icon.pickingMode = PickingMode.Position;
            }
            Toggled("gen_normals", _ => Reprocess());
            if (_canvas.Spinner("crease_angle") is { } crease) { crease.Min = 0f; crease.Max = 180f; crease.Step = 5f; crease.Format = "0"; crease.Committed += _ => { if (On("gen_normals")) Reprocess(); }; }
            Picked("physics_lod_combo", ChooseCollision);
            Toggled("upload_textures", on => { Reprocess(); Note(on ? "As imagens vão com o modelo." : "O modelo será enviado sem as imagens."); });
            if (_canvas.Spinner("import_scale") is { } scale) { scale.Min = .001f; scale.Max = 1000f; scale.Step = .1f; scale.Format = "0.000"; scale.Committed += _ => { _stage.ModelScale = Scale; Refresh(); }; scale.Refused += why => Status(why, true); }
            Toggled("upload_skin", _ => { InvalidateQuote(); Refresh(); });
            Tip("upload_skin", "Marcado, o modelo vai para o seu avatar (como roupa, quando o arquivo diz que é uma, ou como corpo) em vez de para o inventário.");
            Toggled("verbose_logging", _ => DrawLog());
            Picked("preview_lod_combo", ShowLevel);
            Toggled("show_edges", on => _stage.Edges = on);
            Toggled("show_physics", on => { _stage.Physics = on; Refresh(); });
            Toggled("show_textures", on => _stage.Textures = on);
            Toggled("show_skin_weight", on => { _stage.Weights = on; Refresh(); });
            Toggled("show_joint_positions", on => _stage.Skeleton = on);
            if (_canvas.Text("description_form") is { } title) { title.maxLength = 63; title.RegisterValueChangedCallback(_ => { InvalidateQuote(); Refresh(); }); }
            WireSend();

            // what there is nothing behind yet
            foreach (var name in new[] { "physics_file", "physics_browse" }) _canvas.Unavailable(name, "o formato para guardar uma malha física própria ainda não foi aprovado");
            foreach (var name in new[] { "analysis_method_label", "quality_label", "smooth_method_label", "Method", "Decompose Quality", "Cosine%", "Decompose", "method_label" }) _canvas.Unavailable(name, NoSplit);
            foreach (var name in new[] { "second_step_label", "simp_method_header", "pass_method_header", "Detail Scale label", "Simplify Method", "Combine Quality", "Detail Scale", "Simplify" }) _canvas.Unavailable(name, Pending);
            foreach (var name in new[] { "upload_joints", "lock_scale_if_joint_position", "pelvis_offset_label", "pelvis_offset" }) _canvas.Unavailable(name, NoJointMove);
            _canvas.Unavailable("show_joint_overrides", NoJointMove);
            _canvas.Spinner("pelvis_offset")?.Show(0f, true);
            foreach (var weight in new[] { "prim_weight", "download_weight", "physics_weight", "server_weight" }) Tip(weight, "A fórmula dos pesos ainda depende da sua aprovação.");
        }

        // ---- loading -----------------------------------------------------------------------------------------------------------------------

        /// <summary>Reads a file of the person's computer: GLB as it is, glTF gathered with what it points to, DAE and OBJ converted. False (with the reason on screen) when it cannot be.</summary>
        private static byte[]? Pack(string path, out string problem, out IReadOnlyList<string> warnings)
        {
            problem = ""; warnings = new List<string>();
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists) { problem = "O arquivo não existe mais."; return null; }
                if (info.Length > LifeVerse.Shared.Building.ModelLimits.MaxBytes) { problem = "O arquivo tem mais de 100 MB."; return null; }
                var extension = info.Extension.ToLowerInvariant(); var bytes = File.ReadAllBytes(path);
                if (extension == ".glb") return bytes;
                if (extension == ".gltf") return GltfUploadPackager.TryPack(path, bytes, out var glb, out var error) ? glb : Say(error, out problem);
                if (extension == ".dae") { if (!DaeUploadPackager.TryPack(path, bytes, out var glb, out var error, out var found)) return Say(error, out problem); warnings = found; return glb; }   // only pictures inside the model's folder
                if (extension == ".obj") { if (!ObjUploadPackager.TryPack(path, bytes, out var glb, out var error, out var found)) return Say(error, out problem); warnings = found; return glb; }   // the .mtl and pictures only from the model's folder
                if (extension == ".fbx") { problem = "FBX ainda não é aceito: exporte o modelo como .glb (ou .obj) no Blender, Maya ou 3ds Max."; return null; }
                problem = "Use um arquivo .glb, .gltf, .dae ou .obj."; return null;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException) { problem = "Não foi possível ler o arquivo: " + exception.Message; return null; }
            static byte[]? Say(string? error, out string problem) { problem = error ?? "Não foi possível ler o arquivo."; return null; }
        }

        /// <summary>Loads the model of the high level (the one that is sent).</summary>
        public bool Load(string path) => LoadLevel(0, path);

        public bool LoadLevel(int index, string path)
        {
            if (_closed || index < 0 || index > 3) return false;
            var name = Path.GetFileName(path); var packed = Pack(path, out var problem, out var warnings); var level = Levels[index];
            if (packed == null) { level.Problem = problem; Note(name + ": " + problem); Status(problem, true); Refresh(); return false; }
            var scene = ModelScene.Read(packed);
            if (scene.Parts.Count == 0) { var why = scene.Errors.Select(i => i.Message).FirstOrDefault() ?? "O arquivo não tem nada para mostrar."; level.Problem = why; Note(name + ": " + why); Status(why, true); Refresh(); return false; }
            if (index == 0)
            {
                _replaced.Clear(); _removed.Clear(); _pose.index = 0; _stage.Joint = 0;
                // a new model: lower levels chosen for the other one do not belong to it
                for (var i = 1; i < 4; i++) { Levels[i] = new Level { Above = true }; }
                Shown = 0;
            }
            level = Levels[index]; level.File = name; level.Above = false; level.Packed = packed; level.Original = scene; level.Problem = ""; level.Warnings = warnings;
            Note(name + ": " + Count(scene.Triangles) + " triângulos, " + Count(scene.Vertices) + " vértices, " + scene.Submeshes + " superfícies, " + scene.Materials.Count + " materiais, " + scene.Images.Count + " imagens" + (scene.Joints.Count > 0 ? ", " + scene.Joints.Count + " juntas" : "") + (scene.Animations > 0 ? ", " + scene.Animations + " animações" : "") + ".");
            foreach (var warning in warnings) Note("Aviso da conversão: " + warning);
            foreach (var issue in scene.Issues) Note((issue.IsError ? "Erro: " : "Aviso: ") + issue.Message);
            if (index == 0)
            {
                if (_canvas.Text("description_form") is { } field) field.SetValueWithoutNotify(Cut(Path.GetFileNameWithoutExtension(name), 63));
                var longest = Mathf.Max(scene.Size.x, Mathf.Max(scene.Size.y, scene.Size.z)); var factor = longest > 64f ? 64f / longest : longest > 0f && longest < .1f ? .1f / longest : 1f;
                factor = longest > 64f ? Mathf.Floor(factor * 1000f) / 1000f : Mathf.Ceil(factor * 1000f - .001f) / 1000f;
                _canvas.Spinner("import_scale")?.Show(Mathf.Max(.001f, factor), true); _stage.ModelScale = Scale;
                if (Mathf.Abs(factor - 1f) > .0005f) Note("A maior medida tem " + Metres(longest) + " m; a escala foi para " + factor.ToString("0.###", Portuguese) + " para caber entre 0,1 e 64 m.");
                _stage.ResetCamera();
            }
            Status("", false); Process(index); AfterProcessing(index != 0);
            if (index == 0 && scene.Usable) { _stage.ResetCamera(); }
            return true;
        }

        private static string Cut(string text, int length) => text.Length > length ? text.Substring(0, length) : text;

        // the bytes of a level as they will be sent: with the choices of the window applied to a copy
        private void Process(int index)
        {
            var level = Levels[index]; level.Ready = null; level.Scene = null; if (level.Packed == null) return;
            var images = !On("upload_textures"); var normals = On("gen_normals"); var swaps = index == 0 && (_replaced.Count > 0 || _removed.Count > 0);
            if (!images && !normals && !swaps) { level.Ready = level.Packed; level.Scene = level.Original; return; }
            var file = GlbFile.Open(level.Packed);
            if (file == null) { level.Ready = level.Packed; level.Scene = level.Original; Note("Este arquivo não pode ser ajustado aqui; ele será enviado como veio."); return; }
            if (swaps) { foreach (var pair in _replaced) file.ReplaceImage(pair.Key, pair.Value); foreach (var image in _removed) file.RemoveImage(image); }
            if (images) file.RemoveAllImages();
            if (normals)
            {
                var before = file.Write(); var angle = _canvas.Spinner("crease_angle")?.Value ?? 75f;
                if (!file.RecomputeNormals(angle, out var why)) { Note("Normais não recalculadas: " + why); file = GlbFile.Open(before)!; }
                else Note("Normais calculadas de novo no nível " + LevelNames[index].ToLowerInvariant() + " (ângulo " + angle.ToString("0", Portuguese) + "°).");
            }
            level.Ready = file.Write(); level.Scene = ModelScene.Read(level.Ready);
        }

        private void Reprocess()
        {
            if (!_ready) return; InvalidateQuote(); for (var i = 0; i < 4; i++) Process(i); AfterProcessing(true);
        }

        private void AfterProcessing(bool keepCamera)
        {
            InvalidateQuote(); Rig(); _materials?.Show(Levels[0].Original, Levels[0].Scene);
            ShowPreview(keepCamera); Refresh();
        }

        private void ShowPreview(bool keepCamera)
        {
            var level = Effective(Shown); var state = Poses[Math.Max(0, _pose.index)].State;
            _showing = ShowThenPose(level, state, keepCamera);
        }

        private async Task ShowThenPose(Level level, string state, bool keepCamera)
        {
            await _stage.ShowAsync(level.Ready, level.Scene, keepCamera);
            if (_closed) return;
            if (state.Length > 0 && level.Scene != null && level.Scene.Rigged) await Pose(state);
            if (!_closed) Refresh();
        }

        /// <summary>Shows one of the four levels in the preview.</summary>
        public void ShowLevel(int level) { Shown = Mathf.Clamp(level, 0, 3); _canvas.Combo("preview_lod_combo")?.SetValueWithoutNotify(LevelNames[Shown]); ShowPreview(true); Refresh(); }

        public void ChooseSource(int level, int choice)
        {
            var key = LevelKeys[level]; var generate = level == 0 ? 1 : 2;
            if (choice >= generate) { Status("Gerar níveis automaticamente ainda não é possível: " + Pending + ".", true); Refresh(); return; }
            var above = level > 0 && choice == 1; Levels[level].Above = above; Status("", false); InvalidateQuote(); ShowPreview(true); Refresh();
        }

        // ---- physics ------------------------------------------------------------------------------------------------------------------------

        private static readonly (string Shape, string Label)[] Collisions = { ("triangle", "Malha do nível alto"), ("box", "Caixa dos limites"), ("convex", "Casco convexo"), ("none", "Sem colisão"), ("", "Nível menor — ainda não"), ("", "Carregar arquivo — ainda não") };

        public void ChooseCollision(int choice)
        {
            if (choice < 0 || choice >= Collisions.Length) return; var (shape, _) = Collisions[choice];
            if (shape.Length == 0) { Status("Ainda não: " + NoLevelCollision + ".", true); Refresh(); return; }
            CollisionShape = shape; CollisionChosen?.Invoke(shape); Status("", false); Refresh();
        }

        private static ColliderShape ShapeOf(string shape) => shape switch { "box" => ColliderShape.Box, "convex" => ColliderShape.Convex, "triangle" => ColliderShape.Triangle, "sphere" => ColliderShape.Sphere, "cylinder" => ColliderShape.Cylinder, _ => ColliderShape.None };

        // what happens in the world with each choice, as the platform and the game are today
        private static string CollisionNote(string shape) => shape switch
        {
            "triangle" => "Hoje as pessoas atravessam a malha exata: o jogo ainda não colide com ela.",
            "convex" => "Hoje a ilha usa a caixa dos limites no lugar do casco convexo.",
            "box" => "A mesma caixa na ilha e no jogo.",
            "sphere" or "cylinder" => "A forma é dada pela caixa dos limites.",
            _ => "Nada colide com o objeto.",
        };

        private ModelScene? _hullOf; private ConvexHull.Result? _hull;
        private (int Triangles, int Points, int Hulls) Collider()
        {
            var scene = Levels[0].Scene; if (scene == null) return (0, 0, 0);
            switch (CollisionShape)
            {
                case "box": return (12, 8, 1);
                case "convex":
                {
                    if (_hullOf != scene) { _hullOf = scene; _hull = ConvexHull.Of(scene.Parts.SelectMany(p => p.Positions).ToList()); }
                    return _hull == null ? (0, 0, 0) : (_hull.Triangles, _hull.Points.Count, 1);
                }
                case "triangle": return (scene.Triangles, scene.Vertices, 0);
                default: return (0, 0, 0);
            }
        }

        // ---- the avatar's skeleton ------------------------------------------------------------------------------------------------------------

        private void Rig()
        {
            _avatarReport = null; _wearReport = null; var level = Levels[0];
            if (level.Scene == null || !level.Scene.Rigged || level.Ready == null) { Set("upload_skin", false); return; }
            _avatarReport = AvatarModelValidator.Validate(level.Ready, true); _wearReport = WearableValidator.Validate(level.Ready);
        }

        /// <summary>A rigged file that says in itself what garment it is goes as a garment; any other, as a whole avatar.</summary>
        private bool IsGarment => _wearReport != null && _wearReport.Slot.Length > 0 && _wearReport.Kind == WearableKind.Clothing;
        /// <summary>The checks the platform will make of the skeleton, when the model has one (the same code on both sides).</summary>
        public IReadOnlyList<ModelIssue> RigIssues => IsGarment ? _wearReport!.Issues : (IReadOnlyList<ModelIssue>?)_avatarReport?.Issues ?? new List<ModelIssue>();
        public bool RigOk => IsGarment ? _wearReport!.Ok : _avatarReport?.Ok == true;

        private void DrawRig()
        {
            var scene = Levels[0].Scene; var rigged = scene?.Rigged == true;
            if (_canvas.Part("joints_list") is ScrollView joints)
            {
                joints.Clear();
                if (rigged)
                    for (var j = 0; j < scene!.Joints.Count; j++)
                    {
                        var index = j; var joint = scene.Joints[j];
                        var row = new Button(() => ChooseJoint(index)) { text = joint.Name + (joint.Standard != null ? (joint.Standard == joint.Name ? "" : "  →  " + joint.Standard) : "  (desconhecida)") };
                        row.AddToClassList("up-row"); if (j == _stage.Joint) row.AddToClassList("up-row-on"); if (joint.Standard == null) row.AddToClassList("up-row-soft"); joints.Add(row);
                    }
                else joints.Add(Soft(scene == null ? "Escolha um modelo." : "O modelo não tem esqueleto."));
            }
            var known = rigged ? scene!.Joints.Count(j => j.Standard != null) : 0;
            Words("conflicts_description", rigged ? scene!.Joints.Count + " juntas: " + known + " do corpo do jogo, " + (scene.Joints.Count - known) + " outras." : "");
            Words("pos_overrides_descr", !rigged ? "Verificação do esqueleto:" : IsGarment ? "Como roupa (" + _wearReport!.Slot + "): " + (RigOk ? "pode ser enviada." : "não pode ser enviada.") : "Como corpo de avatar: " + (RigOk ? "pode ser enviado." : "não pode ser enviado."));
            if (_canvas.Part("pos_overrides_list") is ScrollView problems)
            {
                problems.Clear();
                if (!rigged) problems.Add(Soft("Só modelos com esqueleto são conferidos."));
                else
                {
                    foreach (var issue in RigIssues.OrderByDescending(i => i.IsError)) { var line = new Label((issue.IsError ? "Erro: " : "Aviso: ") + issue.Message); line.AddToClassList("up-issue"); if (issue.IsError) line.AddToClassList("up-bad"); problems.Add(line); }
                    if (RigIssues.Count == 0) problems.Add(Soft("Nenhum problema."));
                }
            }
        }

        private static Label Soft(string text) { var label = new Label(text); label.AddToClassList("up-issue"); label.AddToClassList("bt-soft"); return label; }

        public void ChooseJoint(int joint) { _stage.Joint = joint; DrawRig(); }

        /// <summary>Plays one of the game's animations on the model ("" for the pose of the file).</summary>
        public void ChoosePose(string state)
        {
            var index = Math.Max(0, Array.FindIndex(Poses, p => p.State == state)); _pose.SetValueWithoutNotify(Poses[index].Label); _showing = PoseThenRefresh(Poses[index].State);
        }

        private async Task PoseThenRefresh(string state) { await Pose(state); if (!_closed) Refresh(); }

        private async Task Pose(string state)
        {
            var level = Effective(Shown); var problem = await _stage.PoseAsync(level.Ready, state, IsGarment);
            if (_closed || problem.Length == 0) return;
            _pose.SetValueWithoutNotify(Poses[0].Label); Note(problem); Status(problem, true); await _stage.PoseAsync(null, "", false);
        }

        // ---- materials ------------------------------------------------------------------------------------------------------------------------

        public void ToggleMaterials()
        {
            if (_materials != null && _materials.IsOpen) { _materials.Close(); return; }
            var screen = Ui.WindowLayer.layout.width; var x = resolvedStyle.left + _width * Shrink + 6f; if (screen > 100f && x + ModelMaterialsWindow.Width > screen) x = Mathf.Max(0f, screen - ModelMaterialsWindow.Width);
            _materials = new ModelMaterialsWindow(_c.Ui, new Vector2(x, resolvedStyle.top), Replace, RemovePicture); _materials.Closed += MarkTools; _materials.Open(); _materials.Show(Levels[0].Original, Levels[0].Scene); MarkTools();
        }

        /// <summary>Puts a picture of the computer in the place of one of the model's (a copy: the file is not changed).</summary>
        public bool Replace(int image, string path)
        {
            byte[] bytes; try { if (new FileInfo(path).Length > LifeVerse.Unity.World.UploadRules.MaxImage) { Status("A imagem passa de 20 MB.", true); return false; } bytes = File.ReadAllBytes(path); }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException) { Status("Não foi possível ler a imagem: " + exception.Message, true); return false; }
            var (format, _, _) = PictureHeader.Read(bytes); if (format != "PNG" && format != "JPEG") { Status("Dentro de um modelo só entram imagens PNG ou JPEG.", true); return false; }
            _replaced[image] = bytes; _removed.Remove(image); Note("Imagem " + (image + 1) + " trocada por " + Path.GetFileName(path) + "."); Status("", false); Process(0); AfterProcessing(true); return true;
        }

        public void RemovePicture(int image) { _removed.Add(image); _replaced.Remove(image); Note("Imagem " + (image + 1) + " tirada do modelo."); Process(0); AfterProcessing(true); }

        // ---- drawing the state ------------------------------------------------------------------------------------------------------------------

        public float Scale => _canvas.Spinner("import_scale")?.Value ?? 1f;
        /// <summary>The size in metres the object will have in the world.</summary>
        public Vector3 FinalSize => Levels[0].Scene != null ? Levels[0].Scene!.Size * Scale : Vector3.zero;

        private string LevelProblem(int index)
        {
            var high = Levels[0].Scene; if (high == null) return "";
            var level = Levels[index]; if (index > 0 && level.Above) return "";
            if (level.Scene == null) return level.Problem.Length > 0 ? level.Problem : "Falta escolher o arquivo.";
            return LevelCheck.Problem(level.Scene, high, index > 0 ? Effective(index - 1).Scene : null);
        }

        private void DrawLevels()
        {
            var summary = "";
            for (var i = 0; i < 4; i++)
            {
                var key = LevelKeys[i]; var level = Levels[i]; var shown = Effective(i).Scene;
                var choices = new List<string> { "Carregar arquivo" }; if (i > 0) choices.Add("Usar o de cima"); choices.Add("Gerar automático — ainda não");
                Choices("lod_source_" + key, choices, i > 0 && level.Above ? 1 : 0);
                var files = !(i > 0 && level.Above);
                _canvas.Visible("lod_file_" + key, files); _canvas.Visible("lod_browse_" + key, files);
                _canvas.Text("lod_file_" + key)?.SetValueWithoutNotify(level.File);
                _canvas.Enable("lod_source_" + key, i == 0 || Levels[0].Scene != null); _canvas.Enable("lod_browse_" + key, i == 0 || Levels[0].Scene != null);
                Words(key + "_triangles", shown != null ? Count(shown.Triangles) : "—"); Words(key + "_vertices", shown != null ? Count(shown.Vertices) : "—");
                var problem = LevelProblem(i);
                var state = Levels[0].Scene == null ? (i == 0 && level.Problem.Length > 0 ? "Erro" : "—") : problem.Length > 0 ? (level.Scene == null ? "Falta" : "Erro") : "OK";
                Words(key + "_status", state);
                var tip = shown != null ? shown.Submeshes + " superfícies, " + shown.Materials.Count + " materiais" + (problem.Length > 0 ? ". " + problem : "") : problem;
                Tip(key + "_status", tip); Tip(key + "_triangles", tip); Tip(key + "_vertices", tip);
                if (_canvas.Part("status_icon_" + key) is { } holder)
                {
                    holder.Clear(); holder.tooltip = tip; var good = state == "OK"; holder.EnableInClassList("up-good", good); holder.EnableInClassList("up-bad", state != "OK" && state != "—");
                    if (state != "—") holder.Add(new Icon(good ? "ok" : "close", 15));
                }
                if (problem.Length > 0 && summary.Length == 0) summary = LevelNames[i] + ": " + problem;
            }
            if (summary.Length == 0 && Levels[0].Scene == null && Levels[0].Problem.Length > 0) summary = Levels[0].Problem;
            var extra = Levels.Skip(1).Any(l => !l.Above && l.Scene != null);
            if (summary.Length == 0 && extra) summary = Destination != "asset" ? "Itens do avatar levam só o nível Alto." : _keepsLevels == false ? "Esta plataforma ainda não guarda os níveis menores: só o Alto será enviado." : "Os níveis escolhidos vão junto com o modelo.";
            Words("lod_status_message_text", summary); _canvas.Visible("lod_status_message_text", summary.Length > 0); _canvas.Visible("lod_status_message_icon", summary.Length > 0);
            if (_canvas.Part("lod_status_message_icon") is { } mark) { mark.Clear(); mark.Add(new Icon("help", 15)); }
        }

        private void DrawPhysics()
        {
            Choices("physics_lod_combo", Collisions.Select(c => c.Label), Math.Max(0, Array.FindIndex(Collisions, c => c.Shape == CollisionShape)));
            if (CollisionShape is "sphere" or "cylinder") _canvas.Combo("physics_lod_combo")?.SetValueWithoutNotify(CollisionShape == "sphere" ? "Esfera" : "Cilindro");
            var has = Levels[0].Scene != null; var (triangles, points, hulls) = Tab == "Physics" || _stage.Physics ? Collider() : (0, 0, 0);
            Words("physics_triangles", has ? "Triângulos: " + Count(triangles) : "Triângulos: —"); Words("physics_points", has ? "Vértices: " + Count(points) : "Vértices: —"); Words("physics_hulls", has ? "Cascos: " + hulls : "Cascos: —");
            var note = CollisionNote(CollisionShape); Words("physics_status_message_text", note); _canvas.Visible("physics_status_message_text", true); _canvas.Visible("physics_status_message_icon", true);
            Tip("physics_status_message_text", note);
            if (_canvas.Part("physics_status_message_icon") is { } mark) { mark.Clear(); mark.Add(new Icon(CollisionShape is "box" or "none" ? "ok" : "help", 15)); }
        }

        private void DrawOptions()
        {
            var size = FinalSize; Words("import_dimensions", Levels[0].Scene != null ? Metres(size.x) + " × " + Metres(size.y) + " × " + Metres(size.z) + " m" : "—");
            Tip("import_scale", "A medida vale quando o objeto é colocado na ilha; o arquivo não muda."); Tip("import_dimensions", "Largura × altura × profundidade, em metros.");
        }

        private void DrawLog()
        {
            if (_canvas.Part("log_text") is not ScrollView box) return; box.Clear();
            foreach (var line in _log) { var label = new Label(line); label.AddToClassList("up-issue"); box.Add(label); }
            if (On("verbose_logging") && Levels[0].Scene is { } scene)
            {
                box.Add(Soft("— Peças —"));
                foreach (var part in scene.Parts.Take(200)) box.Add(Soft(part.Name + ": " + Count(part.Triangles) + " triângulos, " + Count(part.Positions.Length) + " vértices, " + (part.Material >= 0 && part.Material < scene.Materials.Count ? scene.Materials[part.Material].Name : "sem material") + (part.Skinned ? ", com pele" : "") + (part.Uv.Length == 0 ? ", sem coordenadas de textura" : "") + (part.Normals.Length == 0 ? ", sem normais" : "")));
                if (scene.Parts.Count > 200) box.Add(Soft("… e mais " + (scene.Parts.Count - 200) + "."));
            }
            box.schedule.Execute(() => box.scrollOffset = new Vector2(0f, float.MaxValue));
        }

        private void Refresh()
        {
            if (!_ready || _closed) return;
            var tab = Tab;
            foreach (var pair in _canvas.Parts) if (_slots.TryGetValue(pair.Key, out var slot) && slot.Tab != null) _canvas.Visible(pair.Key, slot.Tab == tab && !slot.Hidden);
            // the limits of an automatic level wait for the library that makes one
            foreach (var key in LevelKeys) { _canvas.Visible("lod_mode_" + key, false); _canvas.Visible("lod_triangle_limit_" + key, false); _canvas.Visible("lod_error_threshold_" + key, false); }
            if (tab == "Level of Detail") { foreach (var key in LevelKeys) _canvas.Visible("status_icon_" + key, true); DrawLevels(); }
            var scene = Levels[0].Scene; var rigged = scene?.Rigged == true;
            if (tab == "Physics") DrawPhysics(); else _stage.Collider = ShapeOf(CollisionShape);
            if (tab == "Upload options") DrawOptions();
            if (tab == "Overrides") DrawRig();
            _stage.Collider = ShapeOf(CollisionShape);
            var posed = _stage.PoseName.Length > 0;
            _canvas.Enable("show_physics", scene != null && !posed && CollisionShape != "none"); _canvas.Enable("show_edges", scene != null && !posed);
            _canvas.Enable("show_skin_weight", rigged && !posed); _canvas.Enable("show_joint_positions", rigged && !posed); _canvas.Enable("show_textures", scene != null);
            _canvas.Enable("preview_lod_combo", scene != null); Choices("preview_lod_combo", LevelNames, Shown);
            _canvas.Enable("upload_skin", rigged); _canvas.Enable("upload_textures", scene != null);
            _canvas.Visible("physics_explode", _stage.Physics); _canvas.Visible("physics_explode_label", _stage.Physics); _canvas.Enable("physics_explode", false); Tip("physics_explode", "Há um casco só: não há o que afastar.");
            _pose.SetEnabled(rigged);
            DrawFooter();
        }
    }
}
