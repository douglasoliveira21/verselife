using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using LifeVerse.Shared.Avatar;
using LifeVerse.Unity.Avatar;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// The objects worn on the screen (HUDs) in the game: a click on one reaches its scripts, the right button opens its menu, edit mode (Alt+Shift+J) makes a click open its editor
    /// instead, and the island's requests (a script moving its HUD, a script asking to go to the screen) are carried out here. What the mouse touches goes in this order: the windows
    /// and bars of the interface, then the HUDs, then the world.
    /// </summary>
    public sealed partial class GameApp
    {
        /// <summary>Edit mode of the HUDs: a click on a HUD opens its editor (the scripts are not touched); a frame marks every HUD.</summary>
        public bool HudEditMode { get; private set; }
        public HudEditor HudEditing { get; private set; }
        /// <summary>How many clicks went to HUD scripts (for the checks).</summary>
        public int HudClicksSent { get; private set; }
        private HudHost _hudHost;
        private readonly List<(Guid Object, string Point, float At)> _hudAfterTake = new List<(Guid, string, float)>();
        private readonly List<(string Point, float At)> _bodyAfterTake = new List<(string, float)>();
        private VisualElement _hudFrames;

        private HudHost HudHost => _hudHost ??= new HudHost { Huds = () => HudWorn, TellIsland = json => Client?.SendScriptResponse(json), Saved = OwnAttachmentsChanged };

        /// <summary>The HUD under a point of the screen (mouse pixels), if any; the editor and the menu reach even the ones that take no clicks.</summary>
        public HudAttachments.Hit HudAt(Vector2 screen, bool evenPassive = false) => HudWorn == null || Current != Phase.Playing || UiKit.IsOver(Ui.Root, screen) ? null : HudWorn.Pick(screen, evenPassive || HudEditMode);

        /// <summary>A left click on the screen: a HUD takes it before the world. False when no HUD is there (the world gets the click).</summary>
        public bool ClickHud(Vector2 screen, string button = "left")
        {
            var hit = HudAt(screen); if (hit == null) return false;
            if (HudEditMode) { EditHud(hit.Id); return true; }
            if (!hit.Interactive) return false;
            if (Client != null && Client.SendScriptResponse(JsonSerializer.Serialize(new { hud_object = true, attachmentId = hit.Id, @event = "clicked", part = hit.Part, partName = hit.PartName, x = Mathf.Round(hit.Local.x * 1000f) / 1000f, y = Mathf.Round(hit.Local.y * 1000f) / 1000f, button }))) HudClicksSent++;
            LifeVerse.Unity.Audio.UiSounds.Play(LifeVerse.Unity.Audio.UiSound.Click); return true;
        }

        /// <summary>Opens the editor of a HUD (one at a time).</summary>
        public HudEditor EditHud(Guid id)
        {
            var data = HudWorn?.DataOf(id); if (data == null) return null;
            if (!data.CanModify) { Notices.Show("Esta HUD não pode ser modificada (permissões do item): só mostrar, ocultar e tirar.", NoticeKind.Warn); }
            HudEditing?.Close(); HudEditing = new HudEditor(Context, data, HudHost); HudEditing.Open(); return HudEditing;
        }

        public void ToggleHudEditMode()
        {
            HudEditMode = !HudEditMode; if (!HudEditMode) HudEditing?.Close();
            Notices.Show(HudEditMode ? "Modo de edição das HUDs: clique numa HUD para editá-la (Alt+Shift+J sai)." : "Modo de edição das HUDs desligado.", NoticeKind.Info);
        }

        /// <summary>Frames around every HUD while editing them, so even an empty or faint one can be found.</summary>
        private void DrawHudFrames()
        {
            if (!HudEditMode && (_hudFrames == null || _hudFrames.childCount == 0)) return;
            if (_hudFrames == null) { _hudFrames = new VisualElement { pickingMode = PickingMode.Ignore, name = "hud-frames" }; _hudFrames.style.position = Position.Absolute; _hudFrames.style.left = _hudFrames.style.top = _hudFrames.style.right = _hudFrames.style.bottom = 0; Ui.HudLayer.Add(_hudFrames); }
            _hudFrames.Clear(); if (!HudEditMode || HudWorn == null || HudWorn.Hidden) return;
            foreach (var data in HudWorn.Items)
            {
                var box = HudWorn.BoxOf(data.Id); if (box.width <= 0f) continue;
                var frame = new VisualElement { pickingMode = PickingMode.Ignore }; frame.style.position = Position.Absolute; frame.style.left = box.x; frame.style.top = box.y; frame.style.width = box.width; frame.style.height = box.height;
                frame.style.borderTopWidth = frame.style.borderBottomWidth = frame.style.borderLeftWidth = frame.style.borderRightWidth = 1; var c = data.Hud.Locked ? new Color(.96f, .64f, .25f, .8f) : new Color(.07f, .95f, .88f, .55f);
                frame.style.borderTopColor = frame.style.borderBottomColor = frame.style.borderLeftColor = frame.style.borderRightColor = c;
                var name = UiKit.Text(data.Label + (data.Hud.Locked ? " · travada" : "") + (!data.Hud.Visible ? " · oculta" : ""), "lv-small"); name.style.position = Position.Absolute; name.style.top = -18; name.style.left = 0; name.style.color = c; frame.Add(name);
                _hudFrames.Add(frame);
            }
        }

        /// <summary>The menu of the right button on a HUD.</summary>
        public List<RadialItem> HudRadial(Guid id)
        {
            var data = HudWorn?.DataOf(id); var items = new List<RadialItem>(); if (data == null) return items; ContextTarget = "hud";
            items.Add(new RadialItem("Editar", () => EditHud(id), data.CanModify, data.CanModify ? "Mover, girar, escalar e as propriedades da HUD." : "O item não pode ser modificado."));
            items.Add(new RadialItem("Desanexar", () => DetachHud(id), true, "Tira da tela; o item fica no inventário."));
            items.Add(data.Hud.Visible ? new RadialItem("Ocultar", () => ChangeHudSettings(id, data.Hud with { Visible = false }), true, "Some da tela até você mostrar de novo (HUDs… ou Mostrar).") : new RadialItem("Mostrar", () => ChangeHudSettings(id, data.Hud with { Visible = true })));
            items.Add(new RadialItem("Inspecionar", () => InspectHud(id), true, "Nome, ponto, posição e permissões."));
            items.Add(new RadialItem("Propriedades", () => EditHud(id), true, "Nome, ponto, opacidade, camada, cliques, travar e minimizar."));
            items.Add(new RadialItem("Restaurar posição", () => RestoreHud(id), data.CanModify && !data.Hud.Locked, data.Hud.Locked ? "Destrave primeiro." : "Volta ao meio do seu ponto, reta e no tamanho dela."));
            items.Add(new RadialItem("Remover da HUD", () => MoveHudToBody(id), true, "Leva o objeto da tela para o corpo (mão direita)."));
            return items;
        }

        public void DetachHud(Guid id) => Ui.Root.Then(Api.ApiAsync("DELETE", AttachmentsWindow.Route + "/" + id), r =>
        {
            if (r.Status >= 200 && r.Status < 300) { Notices.Show("HUD tirada da tela.", NoticeKind.Good); OwnAttachmentsChanged(); } else Notices.Show(AttachmentsWindow.Explain(r.Body) ?? UiTasks.Explain(r.Status, r.Body), NoticeKind.Warn);
        });

        /// <summary>Shows or hides, locks, folds, fades or renames a HUD at once and keeps it; the HUD's scripts hear when it shows or hides.</summary>
        public void ChangeHudSettings(Guid id, HudSettings next)
        {
            var data = HudWorn?.DataOf(id); if (data == null) return; var before = data.Hud; var preview = data.Copy(); preview.Hud = next; HudWorn.Preview(preview);
            Ui.Root.Then(Api.ApiAsync("PATCH", AttachmentsWindow.Route + "/" + id + "/hud", JsonSerializer.Serialize(new { visible = next.Visible, locked = next.Locked, opacity = next.Opacity, layer = next.Layer, minimized = next.Minimized, label = next.Label ?? "", interactive = next.Interactive })), r =>
            {
                if (r.Status >= 200 && r.Status < 300)
                {
                    if (before.Visible != next.Visible) Client?.SendScriptResponse(JsonSerializer.Serialize(new { hud_object = true, attachmentId = id, @event = "visibility", visible = next.Visible }));
                    RefreshOwnAttachments(); return;
                }
                var back = data.Copy(); back.Hud = before; HudWorn?.Preview(back); Notices.Show(AttachmentsWindow.Explain(r.Body) ?? UiTasks.Explain(r.Status, r.Body), NoticeKind.Warn);
            });
        }

        public void RestoreHud(Guid id) => Ui.Root.Then(Api.ApiAsync("POST", AttachmentsWindow.Route + "/" + id + "/reset"), r =>
        {
            if (r.Status >= 200 && r.Status < 300) { Client?.SendScriptResponse(JsonSerializer.Serialize(new { hud_object = true, attachmentId = id, @event = "moved", position = new float[3], rotation = new float[3], scale = new[] { 1f, 1f, 1f } })); Notices.Show("HUD de volta ao seu ponto.", NoticeKind.Good); RefreshOwnAttachments(); }
            else Notices.Show(AttachmentsWindow.Explain(r.Body) ?? UiTasks.Explain(r.Status, r.Body), NoticeKind.Warn);
        });

        public void MoveHudToBody(Guid id) => Ui.Root.Then(Api.ApiAsync("POST", AttachmentsWindow.Route + "/" + id + "/move", JsonSerializer.Serialize(new { point = "hand_r", mode = "add" })), r =>
        {
            if (r.Status >= 200 && r.Status < 300) { Notices.Show("Saiu da tela e foi para a mão direita (mude o ponto em Anexos do corpo).", NoticeKind.Good); OwnAttachmentsChanged(); }
            else Notices.Show(AttachmentsWindow.Explain(r.Body) ?? UiTasks.Explain(r.Status, r.Body), NoticeKind.Warn);
        });

        private void InspectHud(Guid id)
        {
            var data = HudWorn?.DataOf(id); if (data == null) return; string N(float[] v) => string.Join("  ", v.Select(HudLayout.Describe));
            var window = new FloatingWindow(Ui, "hud-inspect", "Inspecionar HUD: " + data.Label, 360f, -1f, new Vector2(420, 140));
            window.Body.Add(UiKit.Text("Item: " + (string.IsNullOrWhiteSpace(data.Name) ? "—" : data.Name), "lv-body"));
            window.Body.Add(UiKit.Text("Ponto: " + (AttachmentPoints.Find(data.Point)?.Name ?? data.Point) + " (nos scripts: " + HudLayout.ScriptName(data.Point) + ")", "lv-body"));
            window.Body.Add(UiKit.Text("Posição: " + N(data.Position) + "\nRotação: " + N(data.Rotation) + "\nEscala: " + N(data.Scale), "lv-small"));
            window.Body.Add(UiKit.Text((data.Hud.Visible ? "Visível" : "Oculta") + " · opacidade " + Mathf.RoundToInt(data.Hud.Opacity * 100f) + "% · camada " + data.Hud.Layer + (data.Hud.Locked ? " · travada" : "") + (data.Hud.Minimized ? " · minimizada" : "") + (data.Hud.Interactive ? " · recebe cliques" : " · ignora cliques"), "lv-small"));
            window.Body.Add(UiKit.Text(data.CanModify ? "Você pode modificar este item." : "Este item não pode ser modificado.", "lv-small", "lv-muted"));
            window.Open();
        }

        /// <summary>"HUDs…": every HUD worn, with its own buttons (show, edit, fold, lock, take off), and the tools for all of them.</summary>
        public FloatingWindow OpenHudList()
        {
            var window = new FloatingWindow(Ui, "hud-list", "HUDs", 440f, -1f, new Vector2(420, 120)); window.SetIcon("monitor");
            void Fill()
            {
                window.Body.Clear(); var list = HudWorn?.Items.OrderBy(d => d.Point).ThenBy(d => d.Order).ToList() ?? new List<AttachmentData>();
                if (list.Count == 0) window.Body.Add(UiKit.Text("Nenhuma HUD na tela. Use \"Anexar à HUD\" num objeto seu no mundo ou num item do inventário.", "lv-small", "lv-muted"));
                foreach (var d in list)
                {
                    var id = d.Id; var hud = d.Hud;
                    var row = UiKit.Row(UiKit.Text(d.Label, "lv-body"), UiKit.Text(AttachmentPoints.Find(d.Point)?.Name.Replace("HUD · ", "") ?? d.Point, "lv-small", "lv-muted"), UiKit.Spacer());
                    row.Add(UiKit.Button(hud.Visible ? "Ocultar" : "Mostrar", () => { ChangeHudSettings(id, hud with { Visible = !hud.Visible }); window.schedule.Execute(Fill).ExecuteLater(600); }, "lv-btn-flat"));
                    row.Add(UiKit.Button(hud.Minimized ? "Abrir" : "Minimizar", () => { ChangeHudSettings(id, hud with { Minimized = !hud.Minimized }); window.schedule.Execute(Fill).ExecuteLater(600); }, "lv-btn-flat"));
                    row.Add(UiKit.Button(hud.Locked ? "Destravar" : "Travar", () => { ChangeHudSettings(id, hud with { Locked = !hud.Locked }); window.schedule.Execute(Fill).ExecuteLater(600); }, "lv-btn-flat"));
                    row.Add(UiKit.Button("Editar", () => EditHud(id), "lv-btn-flat")); row.Add(UiKit.Button("Tirar", () => { DetachHud(id); window.schedule.Execute(Fill).ExecuteLater(800); }, "lv-btn-flat"));
                    window.Body.Add(row);
                }
                window.Body.Add(UiKit.Row(UiKit.Button("Recuperar HUDs fora da tela", () => RecoverHuds()), UiKit.Button(HudEditMode ? "Sair do modo edição" : "Modo edição", () => { ToggleHudEditMode(); Fill(); }), UiKit.Spacer(), UiKit.Button(HudWorn != null && HudWorn.Hidden ? "Mostrar todas" : "Ocultar todas", () => { if (HudWorn != null) HudWorn.Hidden = !HudWorn.Hidden; Fill(); })));
            }
            Fill(); window.Open(); return window;
        }

        /// <summary>"Recuperar HUDs fora da tela": every HUD that cannot be reached on this screen (after a change of resolution, of interface size, or a script that pushed it away) comes back to the nearest reachable place, and is kept there.</summary>
        public int RecoverHuds()
        {
            if (HudWorn == null) return 0; var space = HudWorn.Space; var moved = 0;
            foreach (var d in HudWorn.Items.ToList())
            {
                var (x, y) = HudLayout.Recover(d.Point, d.Position[0], d.Position[1], d.Scale[0], d.Scale[1], space.x, space.y);
                var faint = !d.Hud.Visible || d.Hud.Opacity < .2f; if (Mathf.Approximately(x, d.Position[0]) && Mathf.Approximately(y, d.Position[1]) && !faint) continue;
                var id = d.Id; var position = new[] { x, y, d.Position[2] }; moved++;
                var preview = d.Copy(); preview.Position = position; HudWorn.Preview(preview);
                if (d.CanModify) Ui.Root.Then(Api.ApiAsync("PATCH", AttachmentsWindow.Route + "/" + id, JsonSerializer.Serialize(new { position, rotation = d.Rotation, scale = d.Scale })), r => { if (r.Status >= 200 && r.Status < 300) Client?.SendScriptResponse(JsonSerializer.Serialize(new { hud_object = true, attachmentId = id, @event = "moved", position, rotation = d.Rotation, scale = d.Scale })); });
                if (faint) ChangeHudSettings(id, d.Hud with { Visible = true, Opacity = Mathf.Max(d.Hud.Opacity, .2f) });
            }
            HudWorn.Hidden = false;
            Notices.Show(moved == 0 ? "Todas as HUDs já estão ao alcance na tela." : moved + " HUD(s) trazida(s) de volta para a tela.", NoticeKind.Good);
            if (moved > 0) Ui.Root.schedule.Execute(RefreshOwnAttachments).ExecuteLater(1500); return moved;
        }

        // ---- what the island asks ----

        /// <summary>The island's requests about HUDs: a script moved, turned, scaled, showed or took off its HUD, or asks to put its object on the screen.</summary>
        public bool OnHudOperation(string json)
        {
            if (json == null || (!json.Contains("\"hud_object\"") && !json.Contains("\"hud_attach_request\""))) return false;
            try
            {
                using var document = JsonDocument.Parse(json); var root = document.RootElement; var operation = root.TryGetProperty("operation", out var o) ? o.GetString() : null;
                if (operation == "hud_object" && root.TryGetProperty("attachmentId", out var a) && Guid.TryParse(a.GetString(), out var id)) { ScriptChangedHud(id, root); return true; }
                if (operation == "hud_attach_request" && root.TryGetProperty("objectId", out var ob) && Guid.TryParse(ob.GetString(), out var objectId))
                { AskAttachToHud(objectId, root.TryGetProperty("point", out var p) ? p.GetString() : "hud_center", root.TryGetProperty("objectName", out var n) ? n.GetString() : "", root.TryGetProperty("script", out var s) ? s.GetString() : ""); return true; }
            }
            catch (JsonException) { }
            return false;
        }

        /// <summary>What a script changed on its HUD shows at once and is kept (as if the person had moved it), so it is there on the next login.</summary>
        private void ScriptChangedHud(Guid id, JsonElement root)
        {
            var data = HudWorn?.DataOf(id); if (data == null) return; var change = root.TryGetProperty("change", out var c) ? c.GetString() : "";
            float[] values = root.TryGetProperty("values", out var v) && v.ValueKind == JsonValueKind.Array && v.GetArrayLength() == 3 ? v.EnumerateArray().Select(x => x.TryGetSingle(out var f) ? f : 0f).ToArray() : null;
            var flag = root.TryGetProperty("flag", out var fl) && fl.ValueKind == JsonValueKind.True; var next = data.Copy();
            switch (change)
            {
                case "position" when values != null: next.Position = values; break;
                case "rotation" when values != null: next.Rotation = values; break;
                case "scale" when values != null: next.Scale = values; break;
                case "visible": ChangeHudSettings(id, data.Hud with { Visible = flag }); return;
                case "interactive": ChangeHudSettings(id, data.Hud with { Interactive = flag }); return;
                case "detach": DetachHud(id); return;
                default: return;
            }
            HudWorn.Preview(next); if (data.CanModify) Ui.Root.Then(Api.ApiAsync("PATCH", AttachmentsWindow.Route + "/" + id, JsonSerializer.Serialize(new { position = next.Position, rotation = next.Rotation, scale = next.Scale })), _ => { });
        }

        /// <summary>A script of one's own object asks to put it on the screen: the person says yes or no (nothing happens without them).</summary>
        private void AskAttachToHud(Guid objectId, string point, string objectName, string script)
        {
            var key = HudLayout.PointOf(point) ?? "hud_center"; var name = string.IsNullOrWhiteSpace(objectName) ? "um objeto seu" : "\"" + objectName + "\"";
            var window = new FloatingWindow(Ui, "hud-attach-ask", "Anexar à HUD?", 380f, -1f, new Vector2(420, 160));
            var text = UiKit.Text("O script " + (string.IsNullOrWhiteSpace(script) ? "" : "\"" + script + "\" ") + "de " + name + " quer colocá-lo na sua tela (" + (AttachmentPoints.Find(key)?.Name ?? key) + "). Ele sai do mundo e vai para o seu inventário.", "lv-body"); text.style.whiteSpace = WhiteSpace.Normal; window.Body.Add(text);
            window.Body.Add(UiKit.Row(UiKit.Spacer(), UiKit.Button("Recusar", window.Close), UiKit.Button("Permitir", () => { window.Close(); TakeToHud(objectId, key); }, "lv-btn-primary")));
            window.Open();
        }

        // ---- from the world to the screen or the body ----

        /// <summary>"Anexar à HUD" on an object of the world: it is taken into the inventory and, when the item arrives, worn at the point.</summary>
        public bool TakeToHud(Guid objectId, string point)
        {
            if (Builder == null) { Notices.Show("Entre numa ilha para pegar objetos.", NoticeKind.Warn); return false; }
            if (!Builder.Take(new[] { objectId }, null, _ => { })) return false;
            _hudAfterTake.Add((objectId, HudLayout.PointOf(point) ?? "hud_center", Time.unscaledTime)); Notices.Show("Pegando o objeto para a sua tela…", NoticeKind.Info); return true;
        }

        /// <summary>"Anexar ao avatar" on an object of the world: taken into the inventory and worn at the right hand.</summary>
        public bool TakeToBody(Guid objectId)
        {
            if (Builder == null) { Notices.Show("Entre numa ilha para pegar objetos.", NoticeKind.Warn); return false; }
            if (!Builder.Take(new[] { objectId }, null, _ => { })) return false;
            _bodyAfterTake.Add(("hand_r", Time.unscaledTime)); Notices.Show("Pegando o objeto para o corpo…", NoticeKind.Info); return true;
        }

        /// <summary>The item of a "Pegar" arrived: if it was taken to be worn, it is worn now.</summary>
        private void WearTaken(Guid item, string name)
        {
            _hudAfterTake.RemoveAll(p => Time.unscaledTime - p.At > 30f); _bodyAfterTake.RemoveAll(p => Time.unscaledTime - p.At > 30f);
            if (item == Guid.Empty) return; string point = null;
            if (_hudAfterTake.Count > 0) { point = _hudAfterTake[0].Point; _hudAfterTake.RemoveAt(0); } else if (_bodyAfterTake.Count > 0) { point = _bodyAfterTake[0].Point; _bodyAfterTake.RemoveAt(0); }
            if (point != null) WearItem(item, name, point);
        }

        /// <summary>Wears an item of the inventory at a point (a HUD point puts it on the screen).</summary>
        public void WearItem(Guid item, string name, string point) => Ui.Root.Then(Api.ApiAsync("POST", AttachmentsWindow.Route, JsonSerializer.Serialize(new { inventoryItemId = item, point, mode = "add" })), r =>
        {
            var hud = HudLayout.IsPoint(point); var label = string.IsNullOrWhiteSpace(name) ? "O objeto" : "\"" + name + "\"";
            if (r.Status >= 200 && r.Status < 300) { Notices.Show(label + (hud ? " está na sua tela (" + (AttachmentPoints.Find(point)?.Name ?? point) + "). Botão direito nele para editar." : " está no corpo."), NoticeKind.Good); OwnAttachmentsChanged(); }
            else Notices.Show(label + " ficou no inventário: " + (AttachmentsWindow.Explain(r.Body) ?? UiTasks.Explain(r.Status, r.Body)), NoticeKind.Warn);
        });

        /// <summary>The eight points of the screen to choose from (the inventory and the world menu ask with it).</summary>
        public void AskHudPoint(string title, Action<string> chosen, Vector2? at = null)
        {
            var window = new FloatingWindow(Ui, "hud-point", title, 300f, -1f, at ?? new Vector2(420, 160)); if (at is { } p) window.MoveTo(p);
            window.Body.Add(UiKit.Text("Em que ponto da tela?", "lv-small", "lv-muted"));
            string[][] grid = { new[] { "hud_top_left", "hud_top", "hud_top_right" }, new[] { "", "hud_center", "" }, new[] { "", "hud_center2", "" }, new[] { "hud_bottom_left", "hud_bottom", "hud_bottom_right" } };
            foreach (var line in grid)
            {
                var row = UiKit.Row();
                foreach (var key in line)
                {
                    if (key.Length == 0) { var gap = new VisualElement(); gap.style.flexGrow = 1; gap.style.flexBasis = 0; row.Add(gap); continue; }
                    var k = key; var b = UiKit.Button((AttachmentPoints.Find(k)?.Name ?? k).Replace("HUD · ", ""), () => { window.Close(); chosen(k); }); b.style.flexGrow = 1; b.style.flexBasis = 0; row.Add(b);
                }
                window.Body.Add(row);
            }
            window.Open();
        }

        /// <summary>Every frame: the frames of edit mode, the editor's shortcut.</summary>
        private void HudTick()
        {
            if (HudEditing != null && HudEditing.parent == null) HudEditing = null;
            DrawHudFrames();
        }
    }
}
