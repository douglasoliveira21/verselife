# Referência: menus do Second Life Viewer

Fase 1 do trabalho no menu ⋮ do LifeVerse (30/11/2026). Este documento registra **como o Second Life organiza seus menus**, tirado do código oficial. O que existe no LifeVerse para cada item está em [lifeverse-secondlife-feature-mapping.md](lifeverse-secondlife-feature-mapping.md); a auditoria do lado do LifeVerse, em [lifeverse-menu-audit.md](lifeverse-menu-audit.md).

## Versão usada

| Campo | Valor |
|---|---|
| Versão | **Second Life Release 26.4** (último lançamento estável do GitHub em 30/11/2026, não pré-lançamento, publicado em 06/10/2026) |
| Tag | `Second_Life_Release#e960123-26.4` |
| Commit | `e960123230d521e8557a9582100bebcac36a7ca2` |
| Repositório | https://github.com/secondlife/viewer |
| Arquivo do menu | `indra/newview/skins/default/xui/en/menu_viewer.xml` (4.846 linhas) |
| Onde os comandos são ligados | `indra/newview/llviewermenu.cpp` (registro dos `function=` do XML) ; os `Floater.Toggle(nome)` vão para o registro de janelas `LLFloaterReg` (`indra/llui`) |
| Licença | LGPL 2.1. **Nenhum código foi copiado**: usamos só a organização (nomes, ordem, atalhos, comportamento descrito). |

Todos os itens abaixo vêm desse único arquivo e desse único commit. Não misturamos versões.

## Como ler o XML

- `<menu>` é uma categoria ou submenu; `<menu_item_call>` executa um comando; `<menu_item_check>` é um item com marca (liga e desliga); `<menu_item_separator>` é um separador.
- `shortcut` é o atalho; `on_click function=` é o comando registrado em `llviewermenu.cpp`; `on_enable` decide se fica cinza; `on_visible` decide se aparece.
- `Floater.Toggle(x)` abre ou fecha a janela `x`; `Floater.ToggleOrBringToFront(x)` abre ou traz para a frente se já estiver aberta. **Uma janela só tem uma instância**, e o comando funciona com ela já aberta.
- `visible="false"` no menu inteiro: **Advanced**, **Develop** e **Admin** ficam ocultos. O Advanced aparece por *World ▸ Show ▸ Advanced Menu* (configuração `UseDebugMenus`); o Develop por *Advanced ▸ Show Develop Menu* (`Ctrl+Alt+Q`, configuração `QAMode`); o Admin só para contas de moderação (`IsGodCustomerService`, decidido no servidor).

## O que a estrutura ensina (para o LifeVerse)

1. **Seis categorias visíveis, nesta ordem:** Me, Avatar, Communicate, World, Build, Help. **Não existem** categorias de topo "View", "Inventory/Content" ou "Tools": a câmera fica em *Me ▸ Camera Controls* e *World ▸ Zoom level*; o inventário em *Me ▸ Inventory*; os envios em *Build ▸ Upload*; as ferramentas de diagnóstico no Advanced/Develop.
2. **Itens com marca** mostram estado (Ausente, Não perturbe, Mini-mapa aberto, Sempre correr, Snap to grid). O menu reflete o estado real, não só dispara ações.
3. **Itens indisponíveis ficam cinza** (`on_enable`) em vez de sumir; itens que não se aplicam somem (`on_visible`), como "Buy" e "Take" do objeto.
4. **Reticências ("…")** marcam itens que abrem janela; sem reticências, o item age na hora (Sit/stand, Teleport home).
5. **O mesmo comando aparece em mais de um lugar** chamando a mesma função (Gestures em Avatar e Communicate; Do Not Disturb em Me e Communicate; Region Objects em Build e Pathfinding).
6. **Atalhos usam Ctrl/Alt/Shift + letra** para não roubar teclas de movimento; letras sozinhas só dentro do modo de construção (`G` snap, `H` foco).
7. **Observado no XML 26.4:** "Places…" (`Ctrl+L`) e "Visited places…" (`Ctrl+Shift+L`) estão ligados a `Tools.Link`/`Tools.Unlink` e repetem os atalhos de Link/Unlink do Build. Parece resto de uma mudança; **não vamos reproduzir esse conflito**.

## Estrutura completa (menu_viewer.xml, 26.4)

Legenda: ☐ = item com marca; ▸ = submenu; `função` = comando do viewer; "habilita se" = `on_enable`; "visível se" = `on_visible`. O Develop e o Admin estão resumidos aos submenus e itens de primeiro nível; os submenus técnicos deles estão no XML.

### Me

- Profile... — `ShowAgentProfile(agent)`
- ☐ Inventory... — `Ctrl+I` — `Floater.Toggle(inventory)`
- New Inventory Window — `Ctrl+Shift+I` — `Inventory.NewWindow` *(oculto)*
- Places... — `Ctrl+L` — `Tools.Link`
- Visited places... — `Ctrl+Shift+L` — `Tools.Unlink`
- Picks... — `ShowAgentProfilePicks`
- Experiences... — `Floater.ToggleOrBringToFront(experiences)`
- Camera Controls... — `Ctrl+K` — `Floater.ToggleOrBringToFront(camera)`
- Notifications... — `Alt+Shift+N` — `Floater.ToggleOrBringToFront(notification_well_window)`
- ───
- ☐ Away — `World.SetAway`
- ☐ Do Not Disturb — `World.SetDoNotDisturb`
- ───
- Buy L$... — `BuyCurrency`
- Marketplace listings... — `Floater.ToggleOrBringToFront(marketplace_listings)`
- Account dashboard... — `PromptShowURL(WebLaunchJoinNow,http://secondlife.com/account/)`
- [Membership] — `Advanced.ShowURL(https://secondlife.com/my/account/membership.php)` · visível se `Membership.UpdateLabel`
- ───
- Preferences... — `Ctrl+P` — `Floater.Toggle(preferences)`
- Toolbar buttons... — `Floater.Toggle(toybox)`
- Hide all controls — `Ctrl+Shift+U` — `View.ToggleUI`
- ☐ Show HUD Attachments — `Alt+Shift+H` — `View.ShowHUDAttachments`
- ───
- Exit [APP_NAME] — `Ctrl+Q` — `File.Quit`

### Avatar

- Now wearing... — `Ctrl+O` — `NowWearing` · habilita se `Edit.EnableCustomizeAvatar`
- My outfits... — `CustomizeAvatar` · habilita se `Edit.EnableCustomizeAvatar`
- Hover height... — `Alt+Ctrl+H` — `HoverHeight` · habilita se `Edit.EnableHoverHeight`
- Edit shape... — `EditShape` · habilita se `Edit.EnableEditShape`
- Edit outfit parts... — `EditOutfit` · habilita se `Edit.EnableCustomizeAvatar`
- **Take off** ▸
  - **Clothes** ▸
    - Shirt — `Edit.TakeOff(shirt)` · habilita se `Edit.EnableTakeOff(shirt)`
    - Pants — `Edit.TakeOff(pants)` · habilita se `Edit.EnableTakeOff(pants)`
    - Skirt — `Edit.TakeOff(skirt)` · habilita se `Edit.EnableTakeOff(skirt)`
    - Shoes — `Edit.TakeOff(shoes)` · habilita se `Edit.EnableTakeOff(shoes)`
    - Socks — `Edit.TakeOff(socks)` · habilita se `Edit.EnableTakeOff(socks)`
    - Jacket — `Edit.TakeOff(jacket)` · habilita se `Edit.EnableTakeOff(jacket)`
    - Gloves — `Edit.TakeOff(gloves)` · habilita se `Edit.EnableTakeOff(gloves)`
    - Undershirt — `Edit.TakeOff(undershirt)` · habilita se `Edit.EnableTakeOff(undershirt)`
    - Underpants — `Edit.TakeOff(underpants)` · habilita se `Edit.EnableTakeOff(underpants)`
    - Tattoo — `Edit.TakeOff(tattoo)` · habilita se `Edit.EnableTakeOff(tattoo)`
    - Physics — `Edit.TakeOff(physics)` · habilita se `Edit.EnableTakeOff(physics)`
    - Alpha — `Edit.TakeOff(alpha)` · habilita se `Edit.EnableTakeOff(alpha)`
    - ───
    - All Clothes — `Edit.TakeOff(all)`
  - **HUD** ▸
  - **Detach** ▸
  - Detach All — `Self.RemoveAllAttachments` · habilita se `Self.EnableRemoveAllAttachments`
- Remove selected attachments — `Alt+Shift+R` — `Attachment.Detach` · habilita se `Attachment.EnableDetach`
- ───
- Avatar Welcome Pack... — `Floater.ToggleOrBringToFront(avatar_welcome_pack)`
- ───
- Sit / stand — `Alt+Shift+S` — `Self.ToggleSitStand` · habilita se `Self.EnableSitStand`
- Fly / land — `Home` — `Agent.toggleFlying` · habilita se `Agent.enableFlyLand`
- Stop animations — `Alt+Shift+A` — `Tools.StopAllAnimations`
- ☐ Walk / run / fly... — `Floater.ToggleOrBringToFront(moveview)`
- ☐ Always run — `Ctrl+R` — `World.AlwaysRun`
- ───
- ☐ Gestures... — `Ctrl+G` — `Floater.Toggle(gestures)`
- ───
- Reset skeleton — `Avatar.ResetSelfSkeleton`
- Reset skeleton and animations — `Avatar.ResetSelfSkeletonAndAnimations`
- Attachment scripts... — `Floater.ToggleOrBringToFront(my_scripts)`
- ───
- Help with avatars... — `Advanced.ShowURL(https://community.secondlife.com/knowledgebase/english/controlling-your-avatars-appearance-r216/)`

### Communicate

- ☐ Conversations... — `Ctrl+T` — `Floater.ToggleOrBringToFront(im_container)`
- ☐ Nearby Chat... — `Ctrl+H` — `Communicate.NearbyChat`
- ☐ Speak — `Agent.ToggleMicrophone(speak)` · habilita se `Agent.IsActionAllowed(speak)`
- ☐ Conversation Log... — `Floater.Toggle(conversation)` · habilita se `Conversation.IsConversationLoggingAllowed`
- ───
- ☐ Gestures... — `Ctrl+G` — `Floater.Toggle(gestures)`
- ───
- ☐ Friends — `Ctrl+Shift+F` — `SideTray.PanelPeopleTab(friends_panel)`
- ☐ Groups — `Ctrl+Shift+G` — `SideTray.PanelPeopleTab(groups_panel)`
- ☐ Nearby people — `Ctrl+Shift+A` — `SideTray.PanelPeopleTab(nearby_panel)`
- ☐ Block List — `SideTray.PanelPeopleTab(blocked_panel)`
- ───
- ☐ Do Not Disturb — `World.SetDoNotDisturb`

### World

- Landmark This Place — `World.CreateLandmark` · habilita se `World.EnableCreateLandmark`
- Destinations... — `Floater.ToggleOrBringToFront(destinations)`
- ☐ World map — `Ctrl+M` — `Floater.Toggle(world_map)`
- ☐ Mini-map — `Ctrl+Shift+M` — `Floater.Toggle(mini_map)`
- Events — `Ctrl+E` — `Advanced.ShowURL(https://secondlife.com/my/community/events)`
- ☐ Search... — `Ctrl+F` — `Avatar.ToggleSearch`
- Legacy Search... — `Floater.Toggle(legacy_search)`
- ───
- Teleport home — `Ctrl+Shift+H` — `World.TeleportHome` · habilita se `World.EnableTeleportHome`
- Set home to here — `World.SetHomeLocation` · habilita se `World.EnableSetHomeLocation`
- ───
- Snapshot — `Ctrl+Shift+S` — `Floater.Show(snapshot)`
- 360 snapshot — `Floater.Show(360capture)`
- **Zoom level** ▸
  - Zoom out — `Ctrl+8` — `View.ZoomOut`
  - Default — `Ctrl+9` — `View.ZoomDefault`
  - Zoom in — `Ctrl+0` — `View.ZoomIn`
- ───
- Place profile — `World.PlaceProfile`
- About land — `Floater.Show(about_land)`
- Region / Estate — `Floater.Show(region_info)`
- My Linden Home... — `World.LindenHome`
- My land holdings... — `Floater.ShowOrBringToFront(land_holdings)`
- Buy this land — `Land.Buy` · habilita se `World.EnableBuyLand`
- ───
- **Show** ▸
  - ☐ Hide Ban Lines — `World.ShowBanLines(0)`
  - ☐ Show Ban Lines On Collision — `World.ShowBanLines(1)`
  - ☐ Show Ban Lines On Proximity — `World.ShowBanLines(2)`
  - ───
  - ☐ Beacons — `Ctrl+Alt+Shift+N` — `Floater.Toggle(beacons)`
  - ☐ Property Lines — `Ctrl+Alt+Shift+P` — `ToggleControl(ShowPropertyLines)`
  - ☐ Land Owners — `ToggleControl(ShowParcelOwners)`
  - ☐ Coordinates — `ToggleControl(NavBarShowCoordinates)`
  - ☐ Parcel Properties — `ToggleControl(NavBarShowParcelProperties)`
  - ───
  - ☐ Advanced Menu — `ToggleControl(UseDebugMenus)`
- ☐ Improve graphics speed... — `Floater.Toggle(performance)`
- ───
- **Environment** ▸
  - ☐ Sunrise — `Ctrl+Shift+O` — `World.EnvSettings(sunrise)`
  - ☐ Midday — `Ctrl+Shift+Y` — `World.EnvSettings(noon)`
  - ☐ Midday (Legacy) — `Ctrl+Shift+T` — `World.EnvSettings(legacy noon)`
  - ☐ Sunset — `Ctrl+Shift+N` — `World.EnvSettings(sunset)`
  - ☐ Midnight — `Ctrl+Shift+Z` — `World.EnvSettings(midnight)`
  - ☐ Use Shared Environment — `Ctrl+Shift+X` — `World.EnvSettings(region)`
  - ───
  - ☐ Switch to Shared after teleport — `ToggleControl(SwitchToSharedEnvAfterTeleport)`
  - ───
  - My Environments... — `World.EnvSettings(my_environs)`
  - Personal Lighting... — `World.EnvSettings(adjust_tool)`
  - ───
  - ☐ Pause Clouds — `World.EnvSettings(pause_clouds)`
- ☐ Mute/unmute sound — `Ctrl+Alt+Shift+M` — `World.ToggleMasterAudio`

### Build

- ☐ Build — `Ctrl+B` — `Build.Toggle` · habilita se `Build.EnabledOrActive`
- **Select Build Tool** ▸
  - Focus Tool — `Ctrl+1` — `Tools.SelectTool(focus)`
  - Move Tool — `Ctrl+2` — `Tools.SelectTool(move)`
  - Edit Tool — `Ctrl+3` — `Tools.SelectTool(edit)`
  - Create Tool — `Ctrl+4` — `Tools.SelectTool(create)`
  - Land Tool — `Ctrl+5` — `Tools.SelectTool(land)`
- Link — `Ctrl+L` — `Tools.Link` · habilita se `Tools.EnableLink`
- Unlink — `Ctrl+Shift+L` — `Tools.Unlink` · habilita se `Tools.EnableUnlink`
- ☐ Edit Linked Parts — `Tools.EditLinkedParts(EditLinkedParts)` · habilita se `Tools.EnableToolNotPie`
- **Select Elements** ▸
  - Select Next Part or Face — `Ctrl+.` — `Tools.SelectNextPart(next)` · habilita se `Tools.EnableSelectNextPart`
  - Select Previous Part or Face — `Ctrl+,` — `Tools.SelectNextPart(previous)` · habilita se `Tools.EnableSelectNextPart`
  - Include Next Part or Face — `Ctrl+Shift+.` — `Tools.SelectNextPart(includenext)` · habilita se `Tools.EnableSelectNextPart`
  - Include Previous Part or Face — `Ctrl+Shift+,` — `Tools.SelectNextPart(includeprevious)` · habilita se `Tools.EnableSelectNextPart`
- Region Objects — `Floater.ToggleOrBringToFront(pathfinding_linksets)` · habilita se `Tools.EnablePathfinding`
- ───
- Focus on Selection — `H` — `Tools.LookAtSelection(focus)` · habilita se `Tools.SomethingSelectedNoHUD`
- Zoom to Selection — `Shift+H` — `Tools.LookAtSelection(zoom)` · habilita se `Tools.SomethingSelectedNoHUD`
- ───
- **Object** ▸
  - Buy — `Tools.BuyOrTake` · habilita se `Tools.EnableBuyOrTake` · visível se `Tools.VisibleBuyObject`
  - Take — `Tools.BuyOrTake` · habilita se `Tools.EnableBuyOrTake` · visível se `Tools.VisibleTakeObject`
  - Take Copy — `Tools.TakeCopy` · habilita se `Tools.EnableTakeCopy`
  - Save Back to Object Contents — `Tools.SaveToObjectInventory` · habilita se `Tools.EnableSaveToObjectInventory`
  - Return Object — `Object.Return` · habilita se `Object.EnableReturn`
  - Duplicate — `Ctrl+D` — `Object.Duplicate`
- **Scripts** ▸
  - ☐ Script warnings/errors... — `Floater.ToggleOrBringToFront(script_debug)`
  - Recompile LSL Scripts (Mono) — `Tools.SelectedScriptAction(compile mono)` · habilita se `EditableSelectedMono`
  - Recompile LSL Scripts (Legacy LSL) — `Tools.SelectedScriptAction(compile lsl)` · habilita se `EditableSelected`
  - Recompile LSL Scripts (LSL on Lua) — `Tools.SelectedScriptAction(compile lsl-luau)` · habilita se `EditableSelectedLua`
  - Recompile Lua Scripts — `Tools.SelectedScriptAction(compile lua)` · habilita se `EditableSelectedLua`
  - Reset Scripts — `Tools.SelectedScriptAction(reset)` · habilita se `EditableSelected`
  - Set Scripts to Running — `Tools.SelectedScriptAction(start)` · habilita se `EditableSelected`
  - Set Scripts to Not Running — `Tools.SelectedScriptAction(stop)` · habilita se `EditableSelected`
  - ───
  - ☐ Script Editor Server — `Tools.ToggleScriptEditorServer` · habilita se `Tools.EnableScriptEditorServer`
- **Pathfinding** ▸
  - Region Objects — `Floater.ToggleOrBringToFront(pathfinding_linksets)` · habilita se `Tools.EnablePathfinding`
  - Characters... — `Floater.ToggleOrBringToFront(pathfinding_characters)` · habilita se `Tools.EnablePathfinding`
  - View / test... — `Floater.ToggleOrBringToFront(pathfinding_console)` · habilita se `Tools.EnablePathfindingView`
  - Rebake region — `Tools.DoPathfindingRebakeRegion` · habilita se `Tools.EnablePathfindingRebakeRegion`
- ───
- **Options** ▸
  - ☐ Show Advanced Permissions — `ToggleControl(DebugPermissions)`
  - ───
  - ☐ Select Only My Objects — `Tools.SelectOnlyMyObjects(agents)`
  - ☐ Select Only Movable Objects — `Tools.SelectOnlyMovableObjects(movable)`
  - ☐ Select Invisible Objects — `Tools.SelectInvisibleObjects(invisible)`
  - ☐ Select Reflection Probes — `Tools.SelectReflectionProbes(reflection_probes)`
  - ☐ Select By Surrounding — `Tools.SelectBySurrounding`
  - ───
  - ☐ Show Selection Outlines — `ToggleControl(RenderHighlightSelections)`
  - ☐ Show Hidden Selection — `Tools.ShowHiddenSelection`
  - ☐ Show Light Radius for Selection — `Tools.ShowSelectionLightRadius`
  - ☐ Show Reflection Probe Volumes — `ToggleControl(RenderReflectionProbeVolumes)`
  - ☐ Show Selection Beam — `ToggleControl(ShowSelectionBeam)`
  - ☐ Highlight Transparent — `Ctrl+Alt+T` — `View.HighlightTransparent`
  - ☐ Highlight Transparent Probes — `Alt+Shift+T` — `View.HighlightTransparentProbe` · habilita se `View.CheckHighlightTransparent`
  - ───
  - ☐ No Post-processing — `ToggleControl(RenderDisablePostProcessing)`
  - **Selection level of detail** ▸
    - ☐ Default — `Tools.SelectionLODMode(default)`
    - ☐ High — `Tools.SelectionLODMode(high)`
    - ☐ Medium — `Tools.SelectionLODMode(medium)`
    - ☐ Low — `Tools.SelectionLODMode(low)`
    - ☐ Lowest — `Tools.SelectionLODMode(lowest)`
  - ───
  - ☐ Snap to Grid — `G` — `ToggleControl(SnapEnabled)` · habilita se `Tools.EnableToolNotPie`
  - Snap Object XY to Grid — `Shift+X` — `Tools.SnapObjectXY` · habilita se `Tools.EnableToolNotPie`
  - Use Selection for Grid — `Shift+G` — `Tools.UseSelectionForGrid` · habilita se `SomethingSelected`
  - ───
  - Grid Options... — `Ctrl+Shift+B` — `Floater.Toggle(build_options)` · habilita se `Tools.EnableToolNotPie`
  - Set Default Permissions... — `Floater.ToggleOrBringToFront(perms_default)`
- **Upload** ▸
  - Image... — `Ctrl+U` — `File.UploadImage` · habilita se `File.EnableUpload` · visível se `Upload.CalculateCosts(Upload Image,texture)`
  - Sound (L$[COST])... — `File.UploadSound` · habilita se `File.EnableUpload` · visível se `Upload.CalculateCosts(Upload Sound,sound)`
  - Animation (L$[COST])... — `File.UploadAnim` · habilita se `File.EnableUpload` · visível se `Upload.CalculateCosts(Upload Animation,animation)`
  - Model... — `Alt+Ctrl+U` — `File.UploadModel` · habilita se `File.EnableUploadModel` · visível se `File.VisibleUploadModel`
  - Material... — `File.UploadMaterial` · habilita se `File.EnableUploadMaterial`
  - Bulk... — `File.UploadBulk` · visível se `Upload.CalculateCosts(Bulk Upload,texture)`
- ───
- Undo — `Ctrl+Z` — `Edit.Undo` · habilita se `Edit.EnableUndo`
- Redo — `Ctrl+Y` — `Edit.Redo` · habilita se `Edit.EnableRedo`

### Help

- Knowledge Base — `Advanced.ShowURL(http://community.secondlife.com/t5/English-Knowledge-Base/Second-Life-User-s-Guide/ta-p/1244857)`
- Wiki — `Advanced.ShowURL(http://wiki.secondlife.com)`
- Community Forums — `Advanced.ShowURL(http://community.secondlife.com/t5/Forums/ct-p/Forums)`
- Support portal — `Advanced.ShowURL(https://support.secondlife.com/)`
- ───
- [SECOND_LIFE] Blogs — `Advanced.ShowURL(https://community.secondlife.com/news/)`
- ───
- Report Abuse — `ReportAbuse`
- Report Bug — `Advanced.ReportBug`
- ───
- Bumps, Pushes & Hits — `Floater.Show(bumps)`
- ───
- About [APP_NAME] — `Floater.Show(sl_about)`

### Advanced *(oculto por padrão)*

- Rebake Textures — `Ctrl+Alt+R` — `Advanced.RebakeTextures`
- Set UI Size to Default — `Ctrl+Alt+Shift+R` — `View.DefaultUISize`
- Set Window Size... — `Floater.Show(window_size)`
- ───
- ☐ Limit Select Distance — `ToggleControl(LimitSelectDistance)`
- ☐ Disable Camera Constraints — `ToggleControl(DisableCameraConstraints)`
- ───
- ☐ High-res Snapshot — `ToggleControl(HighResSnapshot)`
- ☐ Quiet Snapshots to Disk — `ToggleControl(QuietSnapshotsToDisk)`
- ───
- **Performance Tools** ▸
  - Lag Meter — `Floater.Show(lagmeter)`
  - ☐ Statistics Bar — `Ctrl+Shift+1` — `Floater.Toggle(stats)`
  - Scene Load Statistics — `Ctrl+Shift+2` — `Floater.Show(scene_load_stats)`
  - ☐ Show avatar complexity information — `Advanced.ToggleInfoDisplay(avatardrawinfo)`
- **Highlighting and Visibility** ▸
  - ☐ Cheesy Beacon — `ToggleControl(CheesyBeacon)`
  - ☐ Hide Particles — `Ctrl+Alt+Shift+=` — `View.ToggleRenderType(hideparticles)`
  - ☐ Hide Selected — `ToggleControl(HideSelectedObjects)`
  - ☐ Show Mouselook Crosshairs — `ToggleControl(ShowCrosshairs)`
- **Rendering Types** ▸
  - ☐ Simple — `Ctrl+Alt+Shift+1` — `Advanced.ToggleRenderType(simple)`
  - ☐ Materials — `Advanced.ToggleRenderType(materials)`
  - ☐ Alpha Mask — `Advanced.ToggleRenderType(alpha_mask)`
  - ☐ Fullbright Alpha Mask — `Advanced.ToggleRenderType(fullbright_alpha_mask)`
  - ☐ Glow — `Advanced.ToggleRenderType(glow)`
  - ☐ Fullbright — `Advanced.ToggleRenderType(fullbright)`
  - ☐ Alpha — `Ctrl+Alt+Shift+2` — `Advanced.ToggleRenderType(alpha)`
  - ☐ Tree — `Ctrl+Alt+Shift+3` — `Advanced.ToggleRenderType(tree)`
  - ☐ Avatars — `Ctrl+Alt+Shift+4` — `Advanced.ToggleRenderType(character)`
  - ☐ Animeshes — `Advanced.ToggleRenderType(controlAV)`
  - ☐ Surface Patch — `Ctrl+Alt+Shift+5` — `Advanced.ToggleRenderType(surfacePatch)`
  - ☐ Sky — `Ctrl+Alt+Shift+6` — `Advanced.ToggleRenderType(sky)`
  - ☐ Water — `Ctrl+Alt+Shift+7` — `Advanced.ToggleRenderType(water)`
  - ☐ Volume — `Ctrl+Alt+Shift+9` — `Advanced.ToggleRenderType(volume)`
  - ☐ Grass — `Ctrl+Alt+Shift+0` — `Advanced.ToggleRenderType(grass)`
  - ☐ Clouds — `Ctrl+Alt+Shift+-` — `Advanced.ToggleRenderType(clouds)`
  - ☐ Particles — `Ctrl+Alt+Shift+=` — `Advanced.ToggleRenderType(particles)`
  - ☐ Bump — `Ctrl+Alt+Shift+\` — `Advanced.ToggleRenderType(bump)`
  - ☐ PBR — `Advanced.ToggleRenderType(pbr)`
- **Rendering Features** ▸
  - ☐ UI — `Ctrl+Alt+F1` — `Advanced.ToggleFeature(ui)`
  - ☐ Selected — `Ctrl+Alt+F2` — `Advanced.ToggleFeature(selected)`
  - ☐ Highlighted — `Ctrl+Alt+F3` — `Advanced.ToggleFeature(highlighted)`
  - ☐ Dynamic Textures — `Ctrl+Alt+F4` — `Advanced.ToggleFeature(dynamic textures)`
  - ☐ Foot Shadows — `Ctrl+Alt+F5` — `Advanced.ToggleFeature(foot shadows)`
  - ☐ Fog — `Ctrl+Alt+F6` — `Advanced.ToggleFeature(fog)`
  - ☐ Test FRInfo — `Ctrl+Alt+F8` — `Advanced.ToggleFeature(fr info)`
  - ☐ Flexible Objects — `Ctrl+Alt+F9` — `Advanced.ToggleFeature(flexible)`
- ☐ Use Plugin Read Thread — `ToggleControl(PluginUseReadThread)`
- Clear Group Cache — `Advanced.ClearGroupCache(ClearGroupCache)`
- ☐ Mouse Smoothing — `ToggleControl(MouseSmooth)`
- Release Keys — `Tools.ReleaseKeys` · habilita se `Tools.EnableReleaseKeys`
- ───
- **Shortcuts** ▸ *(oculto)*
  - Close Window — `Ctrl+W` — `File.CloseWindow` · habilita se `File.EnableCloseWindow`
  - Close All Windows — `Ctrl+Shift+W` — `File.CloseAllWindows` · habilita se `File.EnableCloseAllWindows`
  - ───
  - Snapshot to Disk — `Ctrl+`` — `File.TakeSnapshotToDisk`
  - ───
  - Mouselook — `M` — `View.Mouselook` · habilita se `View.EnableMouselook`
  - ☐ Joystick Flycam — `Alt+Shift+F` — `View.JoystickFlycam` · habilita se `View.EnableJoystickFlycam`
  - Reset View — `Esc` — `View.ResetView`
  - Look at Last Chatter — `Ctrl+\` — `View.LookAtLastChatter` · habilita se `View.EnableLastChatter`
- ───
- Show Debug Settings — `Advanced.ShowDebugSettings(all)`
- ☐ Show Develop Menu — `Ctrl+Alt+Q` — `ToggleControl(QAMode)`

### Develop *(oculto por padrão)*

- **Consoles** ▸
  - ☐ Texture Console — `Ctrl+Shift+3` — `Advanced.ToggleConsole(texture)`
  - ☐ Debug Console — `Ctrl+Shift+4` — `Advanced.ToggleConsole(debug)`
  - Notifications Console — `Ctrl+Shift+5` — `Floater.Toggle(notifications_console)`
  - ☐ Region Debug Console — `Ctrl+Shift+`` — `Floater.Toggle(region_debug_console)`
  - ☐ Fast Timers — `Ctrl+Shift+9` — `Advanced.ToggleConsole(fast timers)`
  - ☐ Scene Statistics — `Advanced.ToggleConsole(scene view)`
  - ☐ Scene Loading Monitor — `Advanced.ToggleConsole(scene monitor)`
  - ───
  - Region Info to Debug Console — `Advanced.DumpInfoToConsole(region)`
  - Group Info to Debug Console — `Advanced.DumpInfoToConsole(group)`
  - Capabilities Info to Debug Console — `Advanced.DumpInfoToConsole(capabilities)`
  - ───
  - ☐ Camera — `Advanced.ToggleHUDInfo(camera)`
  - ☐ Wind — `Advanced.ToggleHUDInfo(wind)`
  - ☐ FOV — `Advanced.ToggleHUDInfo(fov)`
  - ☐ Badge — `Alt+Ctrl+Shift+H` — `Advanced.ToggleHUDInfo(badge)`
- **Show Info** ▸
  - ☐ Show Time — `ToggleControl(DebugShowTime)`
  - ☐ Show Upload Cost — `ToggleControl(DebugShowUploadCost)`
  - ☐ Show Render Info — `ToggleControl(DebugShowRenderInfo)`
  - ☐ Show Avatar Render Info — `ToggleControl(DebugShowAvatarRenderInfo)`
  - ☐ Show Texture Info — `ToggleControl(DebugShowTextureInfo)`
  - ☐ Show Matrices — `ToggleControl(DebugShowRenderMatrices)`
  - ☐ Show Color Under Cursor — `ToggleControl(DebugShowColor)`
  - ☐ Show Memory — `ToggleControl(DebugShowMemory)`
  - ───
  - ☐ Show Updates to Objects — `Ctrl+Alt+Shift+U` — `Advanced.ToggleShowObjectUpdates`
- ───
- **Force an Error** ▸
  - Force Breakpoint — `Ctrl+Alt+Shift+B` — `Advanced.ForceErrorBreakpoint`
  - Force LLError And Crash — `Advanced.ForceErrorLlerror`
  - Force LLError, Message And Crash — `Advanced.ForceErrorLlerrorMsg`
  - Force Bad Memory Access — `Advanced.ForceErrorBadMemoryAccess`
  - Force Bad Memory Access in Coroutine — `Advanced.ForceErrorBadMemoryAccessCoro`
  - Force Infinite Loop — `Advanced.ForceErrorInfiniteLoop`
  - Force Driver Crash — `Advanced.ForceErrorDriverCrash`
  - Force Software Exception — `Advanced.ForceErrorSoftwareException`
  - Force OS Exception — `Advanced.ForceErrorOSException` · visível se `Advanced.EnableErrorOSException`
  - Force a Crash in a Coroutine — `Advanced.ForceErrorCoroutineCrash`
  - Force a Crash in a Coroprocedure — `Advanced.ForceErrorCoroprocedureCrash`
  - Force a Crash in a Work Queue — `Advanced.ForceErrorWorkQueueCrash`
  - Force an LLError Crash in a Thread — `Advanced.ForceErrorThreadCrash`
  - Force an Exception Crash in a Thread — `Advanced.ForceExceptionThreadCrash`
  - Force Disconnect Viewer — `Advanced.ForceErrorDisconnectViewer`
  - Simulate a Memory Leak — `Floater.Show(mem_leaking)`
- **GLTF** ▸
  - Open... — `Advanced.ClickGLTFOpen`
  - Save As... — `Advanced.ClickGLTFSaveAs` · habilita se `EnableGLTFSaveAs`
  - Upload... — `Advanced.ClickGLTFUpload` · habilita se `EnableGLTFUpload`
  - Edit... — `Advanced.ClickGLTFEdit` · habilita se `EnableGLTFUpload`
- **Video** ▸
  - 1080x1920 — `Advanced.ClickResizeWindow(1080x1920)`
  - 1920x1080 — `Advanced.ClickResizeWindow(1920x1080)`
  - 1280x720 — `Advanced.ClickResizeWindow(1280x720)`
  - 720x1280 — `Advanced.ClickResizeWindow(720x1280)`
- **Render Tests** ▸
  - ☐ Camera Offset — `ToggleControl(CameraOffset)`
  - ☐ Randomize Framerate — `Advanced.ToggleRandomizeFramerate`
  - ☐ Periodic Slow Frame — `Advanced.TogglePeriodicSlowFrame(points)`
  - Frame Profile — `Advanced.ClickRenderProfile`
  - Benchmark — `Advanced.ClickRenderBenchmark`
  - HDRI Preview — `Advanced.ClickHDRIPreview`
- **Render Metadata** ▸
  - ☐ Bounding Boxes — `Advanced.ToggleInfoDisplay(bboxes)`
  - ☐ Normals — `Advanced.ToggleInfoDisplay(normals)`
  - ☐ Octree — `Advanced.ToggleInfoDisplay(octree)`
  - ☐ GLTF Nodes — `Advanced.ToggleInfoDisplay(nodes)`
  - ☐ Shadow Frusta — `Advanced.ToggleInfoDisplay(shadow frusta)`
  - ☐ Physics Shapes — `Advanced.ToggleInfoDisplay(physics shapes)`
  - ☐ Occlusion — `Advanced.ToggleInfoDisplay(occlusion)`
  - ☐ Render Batches — `Advanced.ToggleInfoDisplay(render batches)`
  - ☐ Update Type — `Advanced.ToggleInfoDisplay(update type)`
  - ☐ Texture Anim — `Advanced.ToggleInfoDisplay(texture anim)`
  - ☐ Texture Priority — `Advanced.ToggleInfoDisplay(texture priority)`
  - ☐ Texture Area — `Advanced.ToggleInfoDisplay(texture area)`
  - ☐ Face Area — `Advanced.ToggleInfoDisplay(face area)`
  - ☐ LOD Info — `Advanced.ToggleInfoDisplay(lod info)`
  - ☐ Triangle Count — `Advanced.ToggleInfoDisplay(triangle count)`
  - ☐ Lights — `Advanced.ToggleInfoDisplay(lights)`
  - ☐ Reflection Probes — `Advanced.ToggleInfoDisplay(reflection probes)`
  - ☐ Probe Updates — `Advanced.ToggleInfoDisplay(probe updates)`
  - ☐ Particles — `Advanced.ToggleInfoDisplay(particles)`
  - ☐ Collision Skeleton — `Advanced.ToggleInfoDisplay(collision skeleton)`
  - ☐ Joints — `Advanced.ToggleInfoDisplay(joints)`
  - ☐ Raycast — `Advanced.ToggleInfoDisplay(raycast)`
  - ☐ Wind Vectors — `Advanced.ToggleInfoDisplay(wind vectors)`
  - ☐ Sculpt — `Advanced.ToggleInfoDisplay(sculpt)`
  - **Texture Density** ▸
- **Rendering** ▸
  - ☐ Axes — `ToggleControl(ShowAxes)`
  - ☐ Tangent Basis — `ToggleControl(ShowTangentBasis)`
  - Selected Texture Info Basis — `Ctrl+Alt+Shift+T` — `Advanced.SelectedTextureInfo`
  - Selected Material Info — `Ctrl+Alt+Shift+M` — `Advanced.SelectedMaterialInfo`
  - ☐ Wireframe — `Ctrl+Shift+R` — `Advanced.ToggleWireframe`
  - ☐ Object-Object Occlusion — `ToggleControl(UseOcclusion)`
  - ───
  - ☐    Shadows from Sun/Moon/Projectors — `Advanced.ClickRenderShadowOption(RenderShadowDetail)` · habilita se `Advanced.EnableRenderDeferredOptions`
  - ☐    SSAO and Shadow Smoothing — `ToggleControl(RenderDeferredSSAO)` · habilita se `Advanced.EnableRenderDeferredOptions`
  - ───
  - ☐ Start Debug GL on next run — `ToggleControl(RenderDebugGLSession)`
  - ☐ Debug Pipeline — `ToggleControl(RenderDebugPipeline)`
  - ☐ Automatic Alpha Masks (deferred) — `ToggleControl(RenderAutoMaskAlphaDeferred)`
  - ☐ Automatic Alpha Masks (non-deferred) — `ToggleControl(RenderAutoMaskAlphaNonDeferred)`
  - ☐ Animation Textures — `ToggleControl(AnimateTextures)`
  - ☐ Disable Textures — `ToggleControl(TextureDisable)`
  - ☐ Full Res Textures — `ToggleControl(TextureLoadFullRes)`
  - ☐ Render Attached Lights — `Advanced.HandleAttachedLightParticles(RenderAttachedLights)`
  - ☐ Render Attached Particles — `Advanced.HandleAttachedLightParticles(RenderAttachedParticles)`
  - ☐ Render Avatar Cloth — `ToggleControl(RenderAvatarCloth)`
  - ☐ Collect Font Vertex Buffers — `ToggleControl(CollectFontVertexBuffers)`
  - ☐ Collect UI Image Vertex Buffers — `ToggleControl(CollectUIImageVertexBuffers)`
  - ───
  - ☐ Enable Shader Cache — `ToggleShaderControl(RenderShaderCacheEnabled)`
  - Clear Shader Cache — `Advanced.ClearShaderCache`
  - ───
  - Clear Cache Immediately — `Develop.ClearCache`
- **Network** ▸
  - ☐ Pause Agent — `ToggleControl(AgentPause)`
  - ───
  - Enable Message Log — `Advanced.EnableMessageLog`
  - Disable Message Log — `Advanced.DisableMessageLog`
  - ───
  - ☐ Velocity Interpolate Objects — `ToggleControl(VelocityInterpolate)`
  - ☐ Ping Interpolate Object Positions — `ToggleControl(PingInterpolate)`
  - ───
  - Drop a Packet — `Ctrl+Alt+L` — `Advanced.DropPacket`
- **Cache** ▸
  - Purge Disk Cache — `Advanced.PurgeDiskCache`
- Dump Scripted Camera — `Advanced.DumpScriptedCamera`
- **Recorder** ▸
  - Start event recording — `Advanced.EventRecorder(start recording)` · visível se `displayViewerEventRecorderMenuItems` *(oculto)*
  - Stop event recording — `Advanced.EventRecorder(stop recording)` · visível se `displayViewerEventRecorderMenuItems` *(oculto)*
  - Playback event recording — `Advanced.EventRecorder(start playback)` · visível se `displayViewerEventRecorderMenuItems` *(oculto)*
  - Start Playback — `Advanced.AgentPilot(start playback)`
  - Stop Playback — `Advanced.AgentPilot(stop playback)`
  - ☐ Loop Playback — `Advanced.ToggleAgentPilotLoop`
  - Start Record — `Advanced.AgentPilot(start record)`
  - Stop Record — `Advanced.AgentPilot(stop record)`
- **World** ▸
  - ☐ Sim Sun Override — `ToggleControl(SkyOverrideSimSunPosition)`
  - ☐ Fixed Weather — `ToggleControl(FixedWeather)`
  - Dump Region Object Cache — `Advanced.DumpRegionObjectCache`
  - ☐ Record Stats to File — `Advanced.ToggleStatsRecorder`
  - ☐ Interest Lists 360 Mode — `Alt+Shift+I` — `Advanced.ToggleInterestList360Mode`
  - Reset Interest Lists — `Advanced.ResetInterestLists`
- **Terrain** ▸
  - Rebuild Terrain — `Advanced.RebuildTerrain`
  - ───
  - Create Local Paintmap — `Advanced.TerrainCreateLocalPaintMap` · habilita se `EnableTerrainLocalPaintMap`
  - Delete Local Paintmap — `Advanced.TerrainDeleteLocalPaintMap`
- **UI** ▸
  - Media Browser — `Ctrl+Alt+Shift+Z` — `Advanced.WebContentTest(http://duckduckgo.com)`
  - Inventory Thumbnails Helper — `Ctrl+Alt+Shift+X` — `Floater.Show(inventory_thumbnails_helper)`
  - FB Connect Test — `Advanced.WebContentTest(https://cryptic-ridge-1632.herokuapp.com/)`
  - Dump Fonts — `Develop.Fonts.Dump`
  - Dump Font Textures — `Develop.Fonts.DumpTextures`
  - Dump SelectMgr — `Advanced.DumpSelectMgr`
  - Dump Inventory — `Advanced.DumpInventory`
  - Dump Timers — `Advanced.DumpTimers`
  - Dump Focus Holder — `Advanced.DumpFocusHolder`
  - Print Selected Object Info — `Ctrl+Shift+P` — `Advanced.PrintSelectedObjectInfo`
  - Print Agent Info — `Shift+P` — `Advanced.PrintAgentInfo`
  - ───
  - ☐ Debug SelectMgr — `ToggleControl(DebugSelectMgr)`
  - ☐ Debug Clicks — `Advanced.ToggleDebugClicks(DebugClicks)`
  - ☐ Debug Views — `Advanced.ToggleDebugViews`
  - ☐ Debug Unicode — `Advanced.ToggleDebugUnicode`
  - ☐ Debug Camera Controls — `Advanced.ToggleDebugCamera`
  - ☐ Debug Name Tooltips — `Advanced.ToggleXUINameTooltips`
  - ☐ Debug Mouse Events — `Advanced.ToggleDebugMouseEvents`
  - ☐ Debug Keys — `Advanced.ToggleDebugKeys`
  - ☐ Debug WindowProc — `Advanced.ToggleDebugWindowProc(DebugWindowProc)`
- **XUI** ▸
  - Show Color settings — `Floater.Toggle(settings_color)`
  - Reload Color Settings — `Advanced.ReloadColorSettings`
  - Show Font Test — `Floater.Show(font_test)`
  - Show SLapps Test — `Floater.Show(slapp_test)`
  - ☐ Show XUI Names — `Advanced.ToggleXUINames`
  - Send Test IMs — `Advanced.SendTestIMs`
  - Flush Names Caches — `Advanced.FlushNameCaches`
- **Avatar** ▸
  - **Grab Baked Texture** ▸
  - **Character Tests** ▸
  - **Animation Speed** ▸
  - Force Params to Default — `Advanced.ForceParamsToDefault`
  - ☐ Animation Info — `Advanced.ToggleAnimationInfo`
  - ☐ Show Look At — `Advanced.ToggleShowLookAt`
  - ☐ Show Point At — `Advanced.ToggleShowPointAt`
  - ☐ Debug Joint Updates — `Advanced.ToggleDebugJointUpdates`
  - ☐ Disable LOD — `Advanced.ToggleDisableLOD`
  - ☐ Debug Character Vis — `Advanced.ToggleDebugCharacterVis`
  - ☐ Debug Character Rez State — `ToggleControl(NameTagDebugAVRezState)`
  - ☐ Show Collision Skeleton — `Advanced.ToggleInfoDisplay(collision skeleton)`
  - ☐ Show Bones — `Advanced.ToggleInfoDisplay(joints)`
  - ☐ Display Agent Target — `Advanced.ToggleInfoDisplay(agent target)`
  - ☐ Show Impostor Extents — `Advanced.ToggleInfoDisplay(impostors)`
  - Dump Attachments — `Advanced.DumpAttachments`
  - Debug Avatar Textures — `Ctrl+Alt+Shift+K` — `Advanced.DebugAvatarTextures`
  - Dump Local Textures — `Alt+Shift+M` — `Advanced.DumpAvatarLocalTextures`
- ───
- Compress Images — `Advanced.CompressImage`
- Compress File Test — `Advanced.CompressFileTest`
- Enable Visual Leak Detector — `Advanced.ToggleVisualLeakDetector`
- ☐ Output Debug Minidump — `ToggleControl(SaveMinidump)`
- ☐ Console Window on next Run — `ToggleControl(ShowConsoleWindow)`
- **Set Logging Level** ▸
  - ☐ Debug — `Develop.SetLoggingLevel(0)`
  - ☐ Info — `Develop.SetLoggingLevel(1)`
  - ☐ Warning — `Develop.SetLoggingLevel(2)`
  - ☐ Error — `Develop.SetLoggingLevel(3)`
  - ☐ None — `Develop.SetLoggingLevel(4)`
- ───
- Request Admin Status — `Ctrl+Alt+G` — `Advanced.RequestAdminStatus`
- Leave Admin Status — `Ctrl+Alt+Shift+G` — `Advanced.LeaveAdminStatus`
- ☐ Show Admin Menu — `Advanced.ToggleViewAdminOptions` · habilita se `Advanced.EnableViewAdminOptions`

### Admin *(oculto por padrão)*

- **Object** ▸
  - Take Copy — `Ctrl+Alt+Shift+O` — `Admin.ForceTakeCopy` · habilita se `IsGodCustomerService`
  - Force Owner To Me — `Admin.HandleObjectOwnerSelf` · habilita se `IsGodCustomerService`
  - Force Owner Permissive — `Admin.HandleObjectOwnerPermissive` · habilita se `IsGodCustomerService`
  - Delete — `Ctrl+Alt+Shift+Del` — `Admin.HandleForceDelete` · habilita se `IsGodCustomerService`
  - Lock — `Ctrl+Alt+Shift+L` — `Admin.HandleObjectLock` · habilita se `IsGodCustomerService`
  - Get Assets IDs — `Ctrl+Alt+Shift+I` — `Admin.HandleObjectAssetIDs` · habilita se `IsGodCustomerService`
- **Parcel** ▸
  - Force Owner To Me — `Admin.HandleForceParcelOwnerToMe` · habilita se `IsGodCustomerService`
  - Set to Linden Content — `Ctrl+Alt+Shift+C` — `Admin.HandleForceParcelToContent` · habilita se `IsGodCustomerService`
  - Claim Public Land — `Admin.HandleClaimPublicLand` · habilita se `IsGodCustomerService`
- **Region** ▸
  - Dump Temp Asset Data — `Admin.HandleRegionDumpTempAssetData` · habilita se `IsGodCustomerService`
  - Save Region State — `Admin.OnSaveState` · habilita se `IsGodCustomerService`
- God Tools — `Floater.Show(god_tools)` · habilita se `IsGodCustomerService`

### Admin *(oculto por padrão)*

- **Attach Object** ▸
- **Detach Object** ▸
- **Take Off Clothing** ▸
  - Shirt — `Edit.TakeOff(shirt)` · habilita se `Edit.EnableTakeOff(shirt)`
  - Pants — `Edit.TakeOff(pants)` · habilita se `Edit.EnableTakeOff(pants)`
  - Shoes — `Edit.TakeOff(shoes)` · habilita se `Edit.EnableTakeOff(shoes)`
  - Socks — `Edit.TakeOff(socks)` · habilita se `Edit.EnableTakeOff(socks)`
  - Jacket — `Edit.TakeOff(jacket)` · habilita se `Edit.EnableTakeOff(jacket)`
  - Gloves — `Edit.TakeOff(gloves)` · habilita se `Edit.EnableTakeOff(gloves)`
  - Undershirt — `Edit.TakeOff(undershirt)` · habilita se `Edit.EnableTakeOff(undershirt)`
  - Underpants — `Edit.TakeOff(underpants)` · habilita se `Edit.EnableTakeOff(underpants)`
  - Skirt — `Edit.TakeOff(skirt)` · habilita se `Edit.EnableTakeOff(skirt)`
  - Alpha — `Edit.TakeOff(alpha)` · habilita se `Edit.EnableTakeOff(alpha)`
  - Tattoo — `Edit.TakeOff(tattoo)` · habilita se `Edit.EnableTakeOff(tattoo)`
  - Universal — `Edit.TakeOff(tattoo)` · habilita se `Edit.EnableTakeOff(universal)`
  - Physics — `Edit.TakeOff(physics)` · habilita se `Edit.EnableTakeOff(physics)`
  - All Clothes — `Edit.TakeOff(all)`
- **Help** ▸
  - Official Linden Blog — `PromptShowURL(WebLaunchSupportWiki,http://blog.secondlife.com/)`
  - Scripting Portal — `PromptShowURL(WebLaunchLSLWiki,http://wiki.secondlife.com/wiki/LSL_Portal)`
  - **Bug Reporting** ▸

## Documentação consultada

- Código: `menu_viewer.xml` e `llviewermenu.cpp` no commit acima (baixados em 30/11/2026).
- Lançamentos: https://github.com/secondlife/viewer/releases (26.4 marcado como mais recente estável).
- Wiki (https://wiki.secondlife.com/): **não consultada nesta fase**. O XML do commit é a fonte; a wiki pode descrever versões antigas.
