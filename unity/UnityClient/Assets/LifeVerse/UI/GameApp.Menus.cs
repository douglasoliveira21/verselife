using System;
using System.Collections.Generic;
using System.Linq;
using LifeVerse.Unity.Avatar;
using LifeVerse.Unity.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// The menu ⋮ ("Mais"), organised as the menus of the Second Life viewer 26.4 (docs/design/second-life-menu-reference.md): Eu, Avatar, Comunicar, Mundo, Construir, Ajuda and, when
    /// turned on, Desenvolver. Every entry calls what the game already has (the same window, the same key action, the same request); the menu keeps no copy of any feature. What the
    /// platform cannot do yet is left out of the menu, not shown as a dead button (docs/design/lifeverse-secondlife-feature-mapping.md).
    /// </summary>
    public sealed partial class GameApp
    {
        /// <summary>The attachments the person wears, as the platform last said (for Avatar › Tirar).</summary>
        public IReadOnlyList<AttachmentData> WornAttachments { get; private set; } = new List<AttachmentData>();
        private float _volumeBeforeMute = 1f;

        private static MenuEntry Do(string id, string label, string icon, Action run) => MenuEntry.Do(id, label, icon, run);
        private static MenuEntry Sub(string id, string label, string icon, Func<IReadOnlyList<MenuEntry>> children) => MenuEntry.Sub(id, label, icon, children);
        private static MenuEntry Line() => MenuEntry.Line();

        private string NoIsland() => Current != Phase.Playing || _island == Guid.Empty ? "Entre numa ilha primeiro." : null;
        private string NoBuilding() => BuildPanel == null ? "Abra a construção primeiro (Ctrl+B)." : null;
        private string Selected(int least) => NoBuilding() ?? (Builder == null || Builder.Selection.Count < least ? (least > 1 ? "Escolha pelo menos " + least + " objetos." : "Escolha um objeto primeiro.") : null);

        /// <summary>A window opened from the menu: brought to the front when it is open already, so there is never a second one.</summary>
        private FloatingWindow ShowWindow(string id, Func<FloatingWindow> create) => Hud.Show(id, create);

        private void ShowSection(string id, Func<FloatingWindow> create, string section) { if (ShowWindow(id, create) is SectionWindow window) window.Show(section); }

        private FloatingWindow Discovery() => new DiscoveryWindow(Context, this, () => Player != null ? Player.GamePosition : Vector3.zero, () => Player != null ? Player.HeadingDegrees * Mathf.Deg2Rad : 0f);

        private void ShowDiscovery(string tab) { if (ShowWindow("discovery", Discovery) is DiscoveryWindow window) window.Show(tab); }

        private void RegisterMenus()
        {
            Hud.AddMenu("Eu", new List<MenuEntry>
            {
                Do("me.profile", "Perfil…", "user", () => ShowWindow("profile", () => new ProfileHubWindow(Context, _api.UserId))),
                Do("me.appearance", "Aparência…", "avatar", () => OpenAppearance("corpo")).GreyWhen(NoIsland),
                Do("me.inventory", "Inventário", "bag", () => Hud.Toggle("inventory", () => new InventoryManagerWindow(Context, Store))).Keys(Key.I).Mark(() => Hud.IsOpen("inventory")),
                Do("me.places", "Marcos…", "pin", () => ShowDiscovery("Marcos")),
                Sub("me.visited", "Lugares visitados", "history", VisitedEntries),
                Do("me.favorites", "Favoritos do perfil…", "star", () => ShowSection("profile", () => new ProfileHubWindow(Context, _api.UserId), "favoritos")),
                Do("me.camera", "Controles da câmera", "camera", () => Hud.Toggle("camera", CameraPanel)).Keys(Key.K).Mark(() => Hud.IsOpen("camera")),
                Do("me.notifications", "Avisos…", "bell", () => ShowWindow("notifications", () => new NotificationCenterWindow(Context, SetBell))).Keys(Key.N, ctrl: false, shift: true, alt: true),
                Line(),
                Do("me.away", "Ausente", "history", () => SetPresence("away")).Mark(() => Hud.Presence.value == "away"),
                Do("me.busy", "Não perturbe", "ban", () => SetPresence("busy")).Mark(() => Hud.Presence.value == "busy"),
                Line(),
                Do("me.buy", "Comprar VerseCoin…", "coin", () => ShowSection("wallet", () => new WalletHubWindow(Context), "comprar")),
                Do("me.wallet", "Carteira…", "coin", () => ShowWindow("wallet", () => new WalletHubWindow(Context))),
                Do("me.market", "Mercado e anúncios…", "bag", () => ShowWindow("market", () => new MarketWindow(Context))),
                Do("me.offers", "Ofertas de itens…", "download", () => ShowWindow("offers", () => new OffersWindow(Context))),
                Do("me.account", "Conta e privacidade…", "shield", () => ShowWindow("privacy", () => new AccountPrivacyWindow(Context))),
                Line(),
                Do("me.settings", "Configurações…", "settings", () => ShowWindow("settings", SettingsPanel)).Keys(Key.P),
                Do("me.toolbar", "Barra de ferramentas…", "layers", () => ShowWindow("toolbar", ToolbarWindow)),
                Do("me.hide", "Esconder a interface", "eye", () => Hud.ModeAsked?.Invoke(Hud.Mode == "immersive" ? "full" : "immersive")).Keys(Key.U, shift: true).Mark(() => Hud.Mode == "immersive"),
                Do("me.hud", "Mostrar anexos de tela", "monitor", () => { if (HudWorn != null) HudWorn.Hidden = !HudWorn.Hidden; }).Keys(Key.H, ctrl: false, shift: true, alt: true).Mark(() => HudWorn != null && !HudWorn.Hidden),
                Do("me.hudlist", "HUDs…", "monitor", () => OpenHudList()).GreyWhen(NoIsland),
                Do("me.hudedit", "Editar HUDs", "move-all", ToggleHudEditMode).Keys(Key.J, ctrl: false, shift: true, alt: true).Mark(() => HudEditMode).GreyWhen(NoIsland),
                Do("me.hudrecover", "Recuperar HUDs fora da tela", "reset", () => RecoverHuds()).GreyWhen(NoIsland),
                Do("me.close", "Fechar a janela da frente", "close", CloseFrontWindow).Keys(Key.W).ShowWhen(() => false),
                Line(),
                Do("me.leave", "Sair da ilha", "power", BackToLogin),
                Do("me.quit", "Fechar o LifeVerse", "power", () => QuitGame()).Keys(Key.Q),
            });
            Hud.AddMenu("Avatar", new List<MenuEntry>
            {
                Do("av.wearing", "O que estou vestindo…", "avatar", () => ShowSection("avatar-studio", OpenAvatarStudio, "roupas")).Keys(Key.O),
                Do("av.outfits", "Meus visuais…", "avatar", () => ShowSection("avatar-studio", OpenAvatarStudio, "visuais")),
                Do("av.appearance", "Editar aparência…", "avatar", () => OpenAppearance("corpo")).GreyWhen(NoIsland),
                Do("av.shape", "Editar forma…", "user", () => OpenAppearance("cabeca")).GreyWhen(NoIsland),
                Do("av.skin", "Editar pele…", "image", () => OpenAppearance("pele")).GreyWhen(NoIsland),
                Do("av.character", "Personagem (nome, corpo, roupas do jogo)…", "user", () => OpenCharacter()?.Open()),
                Do("av.parts", "Corpo, roupas e animações…", "avatar", () => ShowSection("avatar-studio", OpenAvatarStudio, "corpo")),
                Do("av.attachments", "Anexos do corpo…", "pin", () => ShowWindow("attachments", () => new AttachmentsWindow(Context, OwnAttachmentsChanged, EditAttachment, () => OwnAttachments))),
                Sub("av.takeoff", "Tirar", "minus", TakeOffEntries).GreyWhen(NoIsland),
                Do("av.detachall", "Tirar todos os anexos", "minus", DetachAll).GreyWhen(() => NoIsland() ?? (WornAttachments.Any(a => a.Equipped) ? null : "Nenhum anexo vestido.")),
                Line(),
                Do("av.sit", "Sentar / levantar", "user", () => Player?.RequestSit()).Keys(Key.S, ctrl: false, shift: true, alt: true).GreyWhen(NoIsland),
                Do("av.fly", "Voar / pousar", "wing", () => Player?.RequestFlight()).Keys(Key.Home, ctrl: false).GreyWhen(NoIsland),
                Do("av.stop", "Parar animações", "hand", () => Player?.StopGestures()).Keys(Key.A, ctrl: false, shift: true, alt: true).GreyWhen(NoIsland),
                Do("av.move", "Movimento…", "run", () => Hud.Toggle("move", MovePanel)).Mark(() => Hud.IsOpen("move")),
                Do("av.run", "Sempre correr", "run-fast", () => SetSetting("controls.always_run", Settings.AlwaysRun ? "false" : "true")).Keys(Key.R).Mark(() => Settings.AlwaysRun),
                Line(),
                Gestures(),
                Line(),
                Do("av.reset", "Refazer o corpo", "reset", () => { RefreshOwnAvatar(); RefreshOwnAttachments(); Notices.Show("O corpo foi lido de novo.", NoticeKind.Info); }).GreyWhen(NoIsland),
                Line(),
                Do("av.help", "Ajuda com o avatar", "help", () => ShowWindow("help", () => Hud.HelpWindow(Ui))),
            });
            Hud.AddMenu("Comunicar", new List<MenuEntry>
            {
                Do("co.conversations", "Conversas", "chat-dots", () => Hud.Toggle("conversations", () => new ConversationsWindow(Context))).Keys(Key.T).Mark(() => Hud.IsOpen("conversations")),
                Do("co.local", "Conversa local", "chat", () => Hud.Chat.Focus()).Keys(Key.H),
                Do("co.speak", "Falar", "mic", ToggleVoice).Mark(() => Voice != null && Voice.Locked).GreyWhen(VoiceProblem),
                Do("co.microphone", "Microfone…", "mic", () => ShowWindow("microphone", MicrophoneWindow)),
                Line(),
                Gestures(),
                Line(),
                Do("co.friends", "Amigos", "user", () => ToggleSocial("Amigos")).Keys(Key.F, shift: true),
                Do("co.groups", "Grupos", "people", () => Hud.Toggle("groups", () => new GroupsHubWindow(Context))).Keys(Key.G, shift: true).Mark(() => Hud.IsOpen("groups")),
                Do("co.people", "Pessoas perto", "people", () => Hud.Toggle("people", PeopleWindow)).Keys(Key.A, shift: true).Mark(() => Hud.IsOpen("people")),
                Do("co.blocked", "Bloqueados…", "ban", () => ShowSection("privacy", () => new AccountPrivacyWindow(Context, "bloqueados"), "bloqueados")),
                Do("co.muted", "Silenciados e seguidos…", "volume", () => ShowWindow("muted-followed", MutedAndFollowedWindow)),
                Line(),
                Do("me.busy", "Não perturbe", "ban", () => SetPresence("busy")).Mark(() => Hud.Presence.value == "busy"),
            });
            Hud.AddMenu("Mundo", new List<MenuEntry>
            {
                Do("wo.landmark", "Marcar este lugar…", "pin", () => ShowDiscovery("Marcos")).GreyWhen(NoIsland),
                Do("wo.destinations", "Destinos…", "globe", () => ShowWindow("discovery", Discovery)),
                Do("wo.map", "Mapa do mundo", "globe", () => Hud.Toggle("map", MapWindow)).Keys(Key.M).Mark(() => Hud.IsOpen("map")),
                Do("wo.minimap", "Mini-mapa", "map", () => SetMinimap(!MinimapShown)).Keys(Key.M, shift: true).Mark(() => MinimapShown),
                Do("wo.events", "Eventos…", "calendar", () => ShowDiscovery("Eventos")).Keys(Key.E),
                Do("wo.search", "Buscar", "search", () => Hud.Toggle("search", SearchWindow)).Keys(Key.F).Mark(() => Hud.IsOpen("search")),
                Line(),
                Do("wo.welcome", "Ilha de Boas-vindas", "home", GoToWelcome),
                Do("wo.previous", "Ilha anterior", "chevron-left", () => TravelIslands(-1)),
                Do("wo.next", "Próxima ilha", "chevron-right", () => TravelIslands(1)),
                Line(),
                Do("wo.photo", "Tirar foto", "photo", TakePhoto).Keys(Key.S, shift: true).GreyWhen(NoIsland),
                Sub("wo.zoom", "Zoom", "zoom-in", () => new List<MenuEntry>
                {
                    Do("wo.zoom.out", "Afastar", "zoom-out", () => Zoom(1.2f)).Keys(Key.Digit8),
                    Do("wo.zoom.default", "Padrão", "focus", ResetCamera).Keys(Key.Digit9),
                    Do("wo.zoom.in", "Aproximar", "zoom-in", () => Zoom(-1.2f)).Keys(Key.Digit0),
                }).GreyWhen(NoIsland),
                Line(),
                Do("wo.island", "Sobre a ilha…", "info", () => ShowWindow("island-info", () => new IslandInfoWindow(Context, _island))).GreyWhen(NoIsland),
                Do("wo.parcel", "Sobre este terreno…", "pin", () => OpenParcelHere()).GreyWhen(NoIsland),
                Do("wo.manage", "Gerenciar esta ilha…", "settings", () => OpenIslandManagement()).GreyWhen(NoIsland),
                Do("wo.lands", "Gerenciar terrenos…", "grid", () => ShowWindow("land-management", () => new LandManagementWindow(Context, _island, Here))).GreyWhen(NoIsland),
                Do("wo.properties", "Minhas propriedades…", "home", () => ShowWindow("my-properties", () => new MyPropertiesWindow(Context))),
                Do("wo.realestate", "Mercado imobiliário…", "home", () => ShowWindow("real-estate", () => new RealEstateMarketWindow(Context))),
                Line(),
                Sub("wo.show", "Mostrar", "eye", () => new List<MenuEntry>
                {
                    Do("wo.show.develop", "Menu Desenvolver", "code", ToggleDevelopMenu).Keys(Key.Q, alt: true).Mark(() => Settings.DevelopMenu),
                }),
                Do("wo.performance", "Desempenho", "chart", () => Hud.TogglePerformance()).GameKey(() => KeyBindings.KeyName(KeyBindings.Of(GameAction.Performance))).Mark(() => Hud.Perf.style.display == DisplayStyle.Flex),
                Line(),
                Sub("wo.env", "Ambiente", "sun", EnvironmentEntries).GreyWhen(NoIsland),
                Do("wo.mute", "Silenciar o som", "volume", ToggleMute).Keys(Key.M, shift: true, alt: true).Mark(() => Settings.MasterVolume <= 0f),
            });
            Hud.AddMenu("Construir", new List<MenuEntry>
            {
                Do("bu.build", "Construir", "hammer", ToggleBuild).Keys(Key.B).Mark(() => BuildPanel != null).GreyWhen(() => NoIsland() ?? (Builder == null ? "A construção ainda não está pronta nesta ilha." : null)),
                Sub("bu.tool", "Ferramenta", "hammer", () => new List<MenuEntry>
                {
                    Tool("bu.tool.focus", "Focar", "focus", BuildMode.Focus, Key.Digit1),
                    Tool("bu.tool.move", "Mover", "move", BuildMode.Move, Key.Digit2),
                    Tool("bu.tool.edit", "Editar", "pointer", BuildMode.Edit, Key.Digit3),
                    Tool("bu.tool.create", "Criar", "cube", BuildMode.Create, Key.Digit4),
                    Tool("bu.tool.land", "Terreno", "mountain", BuildMode.Land, Key.Digit5),
                }).GreyWhen(() => NoIsland() ?? (Builder == null ? "A construção ainda não está pronta nesta ilha." : null)),
                Do("bu.link", "Agrupar", "link", () => Builder.Link(true)).Keys(Key.L).GreyWhen(() => Selected(2)),
                Do("bu.unlink", "Desagrupar", "unlink", () => Builder.Link(false)).Keys(Key.L, shift: true).GreyWhen(() => Selected(1)),
                Line(),
                Sub("bu.object", "Objeto", "cube", () => new List<MenuEntry>
                {
                    Do("bu.object.save", "Guardar no inventário…", "bag", () => BuildPanel?.OpenSave()).GreyWhen(() => Selected(1)),
                    Do("bu.object.place", "Colocar do inventário…", "download", () => BuildPanel?.PickPackage()).GreyWhen(NoBuilding),
                    Do("bu.object.duplicate", "Duplicar", "copy-plus", () => Builder.Duplicate()).KeysShown(Key.D).GreyWhen(() => Selected(1)),
                    Do("bu.object.more", "Apagar, devolver e mais…", "dots", () => BuildPanel?.OpenMenu()).GreyWhen(NoBuilding),
                }).GreyWhen(NoIsland),
                Sub("bu.scripts", "Scripts", "code", () => new List<MenuEntry>
                {
                    Do("bu.scripts.open", "Script de um objeto…", "code", () => ScriptOpener()?.Open()),
                    Do("bu.scripts.manual", "Manual dos scripts…", "doc", () => ShowWindow("script-docs", () => new ScriptDocsWindow(Context, _ => { }))),
                }),
                Sub("bu.options", "Opções", "settings", () => new List<MenuEntry>
                {
                    Do("bu.options.snap", "Encaixar na grade", "grid", () => Builder.SnapToGrid = !Builder.SnapToGrid).Mark(() => Builder != null && Builder.SnapToGrid).GreyWhen(NoBuilding),
                    Do("bu.options.grid", "Opções da grade…", "grid-dots", () => BuildPanel?.OpenGrid()).Keys(Key.B, shift: true).GreyWhen(NoBuilding),
                }),
                Sub("bu.upload", "Enviar", "download", () => new List<MenuEntry>
                {
                    Do("bu.upload.model", "Modelo…", "cube", () => new ModelUploadWindow(Context, Builder).Open()).Keys(Key.U, alt: true).GreyWhen(() => Builder == null ? "Entre numa ilha primeiro." : null),
                    Do("bu.upload.inventory", "Imagem, pacote .zip e outros (no inventário)…", "bag", () => ShowWindow("inventory", () => new InventoryManagerWindow(Context, Store))).Keys(Key.U),
                    Do("bu.upload.animation", "Animação (no avatar)…", "avatar", () => ShowSection("avatar-studio", OpenAvatarStudio, "animacoes")),
                }),
                Do("bu.terrain", "Editar terreno", "mountain", ToggleTerrain).GameKey(() => KeyBindings.KeyName(KeyBindings.Of(GameAction.Terrain))).GreyWhen(() => NoIsland() ?? (TerrainTools == null ? "O terreno ainda não está pronto nesta ilha." : null)),
                Line(),
                Do("bu.undo", "Desfazer", "undo", () => { if (!Builder.Undo()) Notices.Show("Nada para desfazer.", NoticeKind.Info); }).KeysShown(Key.Z).GreyWhen(NoBuilding),
                Do("bu.redo", "Refazer", "redo", () => { if (!Builder.Redo()) Notices.Show("Nada para refazer.", NoticeKind.Info); }).KeysShown(Key.Y).GreyWhen(NoBuilding),
            });
            Hud.AddMenu("Ajuda", new List<MenuEntry>
            {
                Do("he.welcome", "Primeiros passos", "help", () => OpenWelcome()),
                Do("he.keys", "Atalhos e controles", "help", () => ShowWindow("help", () => Hud.HelpWindow(Ui))),
                Do("he.scripts", "Manual dos scripts", "doc", () => ShowWindow("script-docs", () => new ScriptDocsWindow(Context, _ => { }))),
                Line(),
                Do("he.report", "Denunciar esta ilha…", "alert", ReportIsland).GreyWhen(NoIsland),
                Do("he.problem", "Relatar um problema…", "doc", ReportProblem),
                Line(),
                Do("he.about", "Sobre o LifeVerse", "info", () => ShowWindow("about", AboutWindow)),
            });
            Hud.AddMenu("Desenvolver", new List<MenuEntry>
            {
                Do("de.performance", "Desempenho", "chart", () => Hud.TogglePerformance()).GameKey(() => KeyBindings.KeyName(KeyBindings.Of(GameAction.Performance))).Mark(() => Hud.Perf.style.display == DisplayStyle.Flex),
                Do("de.rendering", "Renderização", "chart", () => new RenderStatsWindow(Ui, () => Client != null ? Client.Objects : null, () => Follow != null ? Follow.Camera : null, () => PeopleViews).Open()),
                Do("de.diagnostics", "Exportar diagnóstico", "download", () => { var path = SettingsEffects.WriteDiagnostics(Store, this); Notices.Show("Diagnóstico salvo em " + path, NoticeKind.Good); }),
                Do("de.settings", "Todas as configurações…", "settings", () => ShowWindow("settings", SettingsPanel)),
                Line(),
                Do("de.hide", "Esconder este menu", "eye", ToggleDevelopMenu).Keys(Key.Q, alt: true),
            }, () => Settings.DevelopMenu);
        }

        private MenuEntry Gestures() => Do("av.gestures", "Gestos", "hand", () => OpenRadial(new Vector2(Screen.width / 2f, Screen.height / 2f) / Mathf.Max(.01f, Ui.Panel.scale))).Keys(Key.G).GreyWhen(NoIsland);

        private MenuEntry Tool(string id, string label, string icon, BuildMode mode, Key key) => Do(id, label, icon, () => ChooseBuildTool(mode)).Keys(key).Mark(() => _buildTool != null && _buildTool.Mode == mode)
            .GreyWhen(() => mode == BuildMode.Land && TerrainTools == null ? "O terreno ainda não está pronto nesta ilha." : null);

        /// <summary>Build › Ferramenta: opens the build tool on that tool, or changes the tool of the open one (as the buttons of the build window do).</summary>
        private void ChooseBuildTool(BuildMode mode)
        {
            if (Current != Phase.Playing || Builder == null) return;
            if (_buildTool == null) OpenBuildTool(mode); else _buildTool.SetMode(mode);
        }

        // ---- Eu ----

        /// <summary>Ausente or Não perturbe: chosen again, it goes back to Disponível. The same choice as the one at the top (the others see it).</summary>
        private void SetPresence(string status) => Hud.Presence.value = Hud.Presence.value == status ? "online" : status;

        private void RememberVisit(Guid island, string name)
        {
            if (island == Guid.Empty || Settings == null) return;
            var list = Settings.VisitedIslands ?? (Settings.VisitedIslands = new List<string>()); var key = island.ToString();
            list.RemoveAll(v => v.StartsWith(key, StringComparison.OrdinalIgnoreCase)); list.Insert(0, key + "|" + (name ?? "").Replace('|', ' ').Trim());
            if (list.Count > 12) list.RemoveRange(12, list.Count - 12); Settings.Save(SettingsPath);
        }

        /// <summary>The islands visited last; the one the person is on shows with a mark and does nothing.</summary>
        private IReadOnlyList<MenuEntry> VisitedEntries()
        {
            var entries = new List<MenuEntry>();
            foreach (var v in Settings?.VisitedIslands ?? new List<string>())
            {
                var parts = v.Split(new[] { '|' }, 2); if (!Guid.TryParse(parts[0], out var id)) continue; var name = parts.Length > 1 && parts[1].Length > 0 ? parts[1] : "Ilha " + parts[0].Substring(0, 8);
                var here = id == _island; entries.Add(Do("me.visited." + id.ToString("N").Substring(0, 8), name, "globe", () => Teleport(id)).Mark(() => here).GreyWhen(() => here ? "Você está nesta ilha." : null));
            }
            return entries;
        }

        private void CloseFrontWindow()
        {
            var front = Ui.WindowLayer.Children().OfType<FloatingWindow>().LastOrDefault(w => w.IsOpen);
            if (front != null) front.Close();
        }

        // ---- Avatar ----

        /// <summary>Avatar › Tirar: the clothes and the attachments worn now, one by one, and all of them.</summary>
        private IReadOnlyList<MenuEntry> TakeOffEntries()
        {
            var view = PeopleViews?.ViewOf(Client != null ? Client.SelfPeerId : 0); var slots = view?.Appearance?.Worn?.Keys.ToList() ?? new List<string>();
            var clothes = slots.Select(slot => Do("av.takeoff." + slot, CharacterWindow.SlotLabel(slot), "minus", () => TakeOffClothes(slot))).ToList();
            if (clothes.Count > 0) { clothes.Add(Line()); clothes.Add(Do("av.takeoff.clothes", "Todas as roupas", "minus", () => TakeOffClothes(null))); }
            var worn = WornAttachments.Where(a => a.Equipped).ToList();
            var attached = worn.Select(a => Do("av.takeoff." + a.Id.ToString("N").Substring(0, 8), a.Describe(), "minus", () => Detach(new[] { a.Id }))).ToList();
            if (attached.Count > 0) { attached.Add(Line()); attached.Add(Do("av.takeoff.attachments", "Todos os anexos", "minus", DetachAll)); }
            return new List<MenuEntry>
            {
                Sub("av.takeoff.clothes-menu", "Roupas", "user", () => clothes).GreyWhen(() => clothes.Count == 0 ? "Nenhuma roupa vestida." : null),
                Sub("av.takeoff.attachments-menu", "Anexos", "pin", () => attached).GreyWhen(() => attached.Count == 0 ? "Nenhum anexo vestido." : null),
            };
        }

        /// <summary>Takes off one piece of clothing (or all of them, <paramref name="slot"/> null) as the Avatar window does: the platform keeps the outfit and the island is told.</summary>
        private void TakeOffClothes(string slot)
        {
            const string avatar = "/api/v1/users/me/avatar";
            Ui.Root.Then(Api.ApiAsync("GET", avatar), r =>
            {
                if (r.Status != 200) { Notices.Show("Não foi possível ler o que você veste agora.", NoticeKind.Warn); return; }
                var draft = CharacterDraft.FromResponse(r.Body); if (slot == null) draft.Worn.Clear(); else draft.Worn.Remove(slot);
                Ui.Root.Then(Api.ApiAsync("PUT", avatar, draft.ToRequest()), done =>
                {
                    if (done.Status / 100 != 2) { Notices.Show("A plataforma não aceitou tirar a roupa agora.", NoticeKind.Warn); return; }
                    Notices.Show(slot == null ? "Roupas tiradas." : CharacterWindow.SlotLabel(slot) + " tirado.", NoticeKind.Good); RefreshOwnAvatar();
                });
            });
        }

        private void DetachAll() => Detach(WornAttachments.Where(a => a.Equipped).Select(a => a.Id).ToList());

        /// <summary>Takes off attachments one request each, as the "Tirar" of the attachments window; the platform decides each one.</summary>
        private void Detach(IReadOnlyList<Guid> ids)
        {
            if (ids.Count == 0) return; var left = ids.Count; var failed = 0;
            foreach (var id in ids)
                Ui.Root.Then(Api.ApiAsync("DELETE", AttachmentsWindow.Route + "/" + id), r =>
                {
                    if (r.Status / 100 != 2) failed++;
                    if (--left > 0) return;
                    OwnAttachmentsChanged(); Notices.Show(failed == 0 ? (ids.Count == 1 ? "Anexo tirado." : "Anexos tirados.") : failed + " anexo(s) não puderam ser tirados.", failed == 0 ? NoticeKind.Good : NoticeKind.Warn);
                });
        }

        // ---- Comunicar ----

        /// <summary>Opens the private conversations on the one with a person.</summary>
        public ConversationsWindow OpenPrivateConversation(Guid id, string name)
        {
            var window = Hud.Show("conversations", () => new ConversationsWindow(Context)) as ConversationsWindow; window?.Talk(id, name); return window;
        }

        private void ToggleSocial(string tab)
        {
            if (Hud.WindowOf("social") is SocialWindow open) { open.Raise(); open.Show(tab); return; }
            if (Hud.Toggle("social", () => new SocialWindow(Context)) is SocialWindow made) made.Show(tab);
        }

        private string VoiceProblem()
        {
            if (Voice == null) return "A voz não está disponível agora.";
            if (Voice.Off) return "A voz está desligada em Configurações › Voz.";
            return Voice.BlockedIn != null ? LifeVerse.Unity.Audio.VoiceChat.BlockedWords(Voice.BlockedIn) : null;
        }

        /// <summary>Opens or closes the microphone (the "Voz" button of the bar and Comunicar › Falar).</summary>
        public void ToggleVoice()
        {
            var problem = VoiceProblem(); if (problem != null) { Notices.Show(problem, Voice != null && Voice.BlockedIn != null ? NoticeKind.Warn : NoticeKind.Info); return; }
            Voice.Locked = !Voice.Locked;
            Notices.Show(Voice.Locked ? "Microfone aberto: quem está perto ouve você." : "Microfone fechado. Segure " + KeyBindings.KeyName(KeyBindings.Of(GameAction.Talk)) + " para falar.", NoticeKind.Info);
        }

        // ---- Mundo ----

        private void Zoom(float by) { if (Follow == null) return; Follow.Distance = Mathf.Clamp(Follow.Distance + by, FollowCamera.MinDistance, FollowCamera.MaxDistance); }

        /// <summary>Mundo › Ambiente: the hours of the sky only for this person (as "Hora e clima só para você"), and back to the island's.</summary>
        private IReadOnlyList<MenuEntry> EnvironmentEntries()
        {
            IslandEnvironment Sky() => Client != null ? Client.Environment : null;
            MenuEntry Hour(string id, string label, float hour, Key key) => Do(id, label, "sun", () => { if (Sky() is { } e) e.LocalHour = hour; }).Keys(key, shift: true).Mark(() => Sky() is { } e && Nullable.Equals(e.LocalHour, hour));
            var hours = LocalSkyWindow.Hours;
            return new List<MenuEntry>
            {
                Hour("wo.env.sunrise", "Nascer do sol", hours[1].Hour.Value, Key.O), Hour("wo.env.noon", "Meio-dia", hours[2].Hour.Value, Key.Y),
                Hour("wo.env.sunset", "Pôr do sol", hours[3].Hour.Value, Key.N), Hour("wo.env.midnight", "Meia-noite", hours[4].Hour.Value, Key.Z),
                Line(),
                Do("wo.env.island", "Céu da ilha", "globe", () => { if (Sky() is { } e) { e.LocalHour = null; e.LocalWeather = null; } }).Keys(Key.X, shift: true).Mark(() => Sky() is { } e && e.LocalHour == null && e.LocalWeather == null),
                Line(),
                Do("wo.env.local", "Hora e clima só para você…", "sun", () => ShowWindow("local-sky", () => new LocalSkyWindow(Ui, Sky))),
            };
        }

        private void ToggleMute()
        {
            if (Settings.MasterVolume > 0f) { _volumeBeforeMute = Settings.MasterVolume; SetSetting("audio.master", "0"); }
            else SetSetting("audio.master", (_volumeBeforeMute > 0f ? _volumeBeforeMute : 1f).ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        private void ToggleDevelopMenu()
        {
            Settings.DevelopMenu = !Settings.DevelopMenu; Settings.Save(SettingsPath);
            Notices.Show(Settings.DevelopMenu ? "Menu Desenvolver ligado (no ⋮)." : "Menu Desenvolver escondido.", NoticeKind.Info);
            if (Hud.Sheet.IsOpen) Hud.Sheet.Fill();
        }

        /// <summary>Changes a setting as the settings window does (saved, and put to work at once).</summary>
        private void SetSetting(string id, string value) { Store.Set(id, value); SettingsApplied(); }

        // ---- Ajuda ----

        /// <summary>Ajuda › Denunciar esta ilha: the same report as the one of the search (the platform only takes what the person can see, once each).</summary>
        private void ReportIsland()
        {
            var island = _island; if (island == Guid.Empty) return;
            var window = new FloatingWindow(Ui, "report-island", "Denunciar esta ilha", 380f, -1f, new Vector2(320, 140)); var reason = UiKit.Field("Motivo", false, 500); var note = UiKit.Text("", "lv-small"); note.style.whiteSpace = WhiteSpace.Normal;
            window.Body.Add(UiKit.Text("A equipe de moderação lê cada denúncia.", "lv-muted")); window.Body.Add(reason); window.Body.Add(note);
            window.Body.Add(UiKit.Button("Enviar denúncia", () =>
            {
                var text = reason.value.Trim(); if (text.Length < 3) { note.text = "Diga o motivo da denúncia."; return; }
                window.Then(Api.ApiAsync("POST", "/api/v1/search/report/island/" + island, System.Text.Json.JsonSerializer.Serialize(new { reason = text })), r =>
                {
                    if (r.Status / 100 == 2) { window.Close(); Notices.Show("Denúncia enviada. Obrigado.", NoticeKind.Good); return; }
                    note.text = r.Status == 404 ? "Esta ilha não aparece na busca, então não pode ser denunciada por aqui." : r.Status == 429 ? "Você já fez muitas denúncias hoje." : r.Body.Contains("own_item") ? "Esta ilha é sua." : "A denúncia não foi aceita agora.";
                });
            }, "lv-btn-primary"));
            Hud.Show("report-island", () => window);
        }

        /// <summary>Ajuda › Relatar um problema: writes the diagnostics file (the same as Desenvolver › Exportar diagnóstico) and says where it is, to be sent to the support.</summary>
        private void ReportProblem()
        {
            var path = SettingsEffects.WriteDiagnostics(Store, this);
            Notices.Show("Diagnóstico salvo em " + path + ". Envie esse arquivo junto com o que aconteceu.", NoticeKind.Good, 10f);
        }

        private FloatingWindow AboutWindow()
        {
            var window = new FloatingWindow(Ui, "about", "Sobre o LifeVerse", 380f, -1f, new Vector2(340, 140));
            foreach (var line in AboutLines()) { var label = UiKit.Text(line, "lv-small"); label.style.whiteSpace = WhiteSpace.Normal; window.Body.Add(label); }
            return window;
        }

        /// <summary>What "Sobre o LifeVerse" says: the version and where the game runs.</summary>
        public IReadOnlyList<string> AboutLines() => new List<string>
        {
            "Versão " + Application.version + " (Unity " + Application.unityVersion + ")",
            "Servidor: " + (ApiBase ?? "—"),
            "Ilha: " + (_island == Guid.Empty ? "nenhuma" : _island.ToString()),
            "Sistema: " + SystemInfo.operatingSystem,
            "Placa de vídeo: " + SystemInfo.graphicsDeviceName + " (" + SystemInfo.graphicsDeviceType + ")",
            "Memória: " + SystemInfo.systemMemorySize + " MB",
        };

        // ---- the keys with Ctrl, Shift or Alt ----

        /// <summary>The person is writing (the chat, a field of a window): the keys are the text's.</summary>
        private bool TypingNow() => Hud != null && Hud.Chat != null && Hud.Chat.Typing || Ui != null && Ui.Root != null && Ui.Root.panel != null && Ui.Root.panel.focusController != null && Ui.Root.panel.focusController.focusedElement is TextField;

        private bool InventoryHasFocus() => Ui != null && Ui.Root != null && Ui.Root.panel != null && Ui.Root.panel.focusController?.focusedElement is VisualElement focused && focused.GetFirstAncestorOfType<FloatingWindow>() is { } window && window.Id == "inventory-manager";

        /// <summary>Runs the entry of the menu whose key went down this frame (each frame while playing, unless the person types). True when one ran.</summary>
        private bool MenuKeys()
        {
            var board = Keyboard.current; if (board == null || Hud == null || Current != Phase.Playing || TypingNow()) return false;
            if (board.fKey.isPressed && InventoryHasFocus()) return false;   // Ctrl+F is the inventory's own search while it has the focus
            var entry = MenuShortcuts.Find(Hud.AllEntries, board); if (entry == null) return false;
            if (entry.Shortcut.Ctrl && !entry.Shortcut.Shift && !entry.Shortcut.Alt && KeyBindings.IsWalkingKey(entry.Shortcut.Key) && KeyBindings.CtrlGoingDown()) return false;   // Ctrl held to come down, then W: that is walking
            KeyBindings.ChordUsed(); if (Hud.Sheet.IsOpen) Hud.CloseSheet();
            if (!entry.TryRun() && !string.IsNullOrEmpty(entry.WhyGrey)) Notices.Show(entry.WhyGrey, NoticeKind.Info);
            return true;
        }
    }
}
