# Auditoria: o menu ⋮ e o que o LifeVerse já tem

Fase 1 (30/11/2026). **Nenhum código foi alterado nesta fase.** A referência do Second Life está em [second-life-menu-reference.md](second-life-menu-reference.md); o cruzamento item a item, em [lifeverse-secondlife-feature-mapping.md](lifeverse-secondlife-feature-mapping.md).

Método: leitura do código do cliente Unity (`unity/UnityClient/Assets/LifeVerse`) e busca das rotas da API (`backend`). **Nada foi testado em execução nesta fase.** "Existe" quer dizer que o código e a rota estão lá; o funcionamento de cada item será conferido na Fase 5.

## 1. Estado do Git no início

- Branch `main`, em dia com o GitHub (último commit `461e9da`).
- Alterações não commitadas, **preservadas e fora deste trabalho**: `ProjectSettings/GraphicsSettings.asset`, `ProjectSettings.asset` e `QualitySettings.asset` (efeitos colaterais do editor da Unity); `PackageManagerSettings.asset` e `.claude/`, não rastreados.
- Antes da Fase 3: criar uma branch própria a partir do `main` (ponto de recuperação).

## 2. O menu ⋮ hoje

| O quê | Onde |
|---|---|
| O botão | "Mais", id `more` (`Hud.FixedTool`), ícone `dots`. É o **último botão da barra**, não pode ser escondido nem arrastado (`Hud.cs:35`, `:205`, `:294`). |
| O que ele abre | A folha **"Tudo da ilha"** (`HudSheet.cs`): um véu sobre a tela com os menus **lado a lado em colunas** e, embaixo, "Sua varanda" (quais botões a barra mostra, onde ela fica, modo da interface). |
| De onde vêm os itens | `GameApp.RegisterWindows()` (`GameApp.cs:258-289`), por `Hud.AddMenu(título, itens)`. Cada item é `(texto, ícone, ação)`; `"-"` é separador. |
| Atalhos mostrados | Escritos no próprio texto, separados por três espaços (`"Construir   B"`); a folha mostra a parte final como tecla (`HudSheet.Item`). |
| Fechar | Clique num item (fecha e executa), Esc, clique fora ou o X. |
| Teclado | Tab passa pelos botões; **não há setas, nem submenus, nem itens com marca, nem itens desabilitados**. |
| Estilo | `Theme.uss:373-389` (`.lv-veil`, `.lv-sheet`, `.lv-column`, `.lv-sheet-item`, `.lv-sheet-key`, `.lv-sheet-rule`); fontes Fraunces nos títulos; cores `--lv-*` com tema claro e escuro. |

`Hud.AddMenu` também guarda um botão de título (`menu-<título>`) que abre a lista daquele menu como lista suspensa (`Hud.ToggleMenu`, classes `lv-menu`, `lv-menu-item`, `lv-menu-separator`, com estilo em `Theme.uss:399-401`: papel, borda e cantos de 12 px). Ela serve de base para os submenus. Esses títulos **não aparecem na tela hoje**: a folha os reaproveita como cabeçalhos das colunas. **Não existe barra de menus no topo**: o topo tem só a placa do lugar, a busca, o saldo e o estado (`Hud.cs:56-63`). Este trabalho não cria uma.

### Itens atuais

| Menu | Itens, na ordem (── = separador) |
|---|---|
| **Eu** | Meu perfil · Avatar: visuais, corpo, roupas e animações · Meu personagem · Anexos do corpo ── Inventário · Carteira · Minhas propriedades ── Controles de movimento · Controles da câmera · Configurações · Barra de ferramentas ── Sair da ilha |
| **Comunicar** | Conversa local · Pessoas · Mensagens e amigos · Grupos ── Avisos · Gestos |
| **Mundo** | Mapa do mundo · Ir para a Ilha de Boas-vindas · Hora e clima só para você · Mini-mapa · Buscar no LifeVerse · Eventos, marcos e fotos ── Sobre a ilha · Gerenciar esta ilha · Gerenciar terrenos · Sobre este terreno · Mercado imobiliário · Editar terreno (T) ── Tirar foto (F12) · Ilha anterior · Próxima ilha |
| **Conteúdo** | Construir (B) · Mercado · Ofertas de itens · Script de um objeto |
| **Ajuda** | Primeiros passos · Atalhos e controles · Manual dos scripts |
| **Desenvolver** | Desempenho (F3) · Exportar diagnóstico |

São 39 itens em 6 menus. O Second Life 26.4 tem 6 menus visíveis com cerca de 170 itens, mais o Advanced e o Develop ocultos.

## 3. Outros pontos de entrada (continuam existindo)

- **Barra de baixo** (`Hud.Register`, `GameApp.cs:232-247`): chat, voz, gestos, pessoas, mapa, construir, inventário, foto, mover, câmera, mini-mapa, buscar, carteira, avisos, e Mais. A pessoa escolhe quais aparecem.
- **Topo:** busca, saldo e "Comprar", estado (Disponível, Ausente, Ocupado, Invisível; `Hud.Presence`, salvo em `PUT /api/v1/social/presence`), placa do lugar (abre gestão da ilha, informações da ilha e do terreno).
- **Menu radial** (Q ou clique direito): gestos e ações do lugar (`RadialMenu.cs`).
- **Janela de construção**, com o próprio menu ⋯ (`BuildWindow.Actions.cs`): guardar, colocar do inventário, importar modelo, copiar (Ctrl+D), desfazer (Ctrl+Z), refazer (Ctrl+Y), alinhar, limites e histórico, objetos apagados, devolver ao dono, tutorial.
- **Configurações** com busca e ações (`SettingsCatalog`; por exemplo `account.quit` fecha o jogo e `account.leave_island` sai da ilha).

## 4. Sistemas que o menu deve chamar (não recriar)

| Área | Classe / arquivo | Observação |
|---|---|---|
| Perfil | `ProfileHubWindow` | próprio e de outros |
| Avatar | `AvatarStudioWindow` (visuais, corpo, roupas, animações; "Tirar"/"Vestir" por peça), `CharacterWindow` (forma), `AttachmentsWindow` + `AttachmentEditor` (anexos) | |
| Inventário | `InventoryManagerWindow` (pastas, arrastar, importar .zip) | |
| Carteira / VerseCoin | `WalletHubWindow` (resumo, extrato, comprar VerseCoin com Pix/cartão etc. **só se a API diz `paymentsEnabled`**) | |
| Mercado | `MarketWindow`, `OffersWindow`, `PurchaseWindow`, `ListingOfferWindow` | |
| Pessoas e social | `PeopleHubWindow` (perto e recentes), `SocialWindow` (mensagens e amigos), `PersonActionsWindow` (bloquear, denunciar, teleporte) | |
| Grupos | `GroupsHubWindow`, `GroupProfileWindow` | cargos e permissões do grupo (`GroupPermissions`) |
| Privacidade | `AccountPrivacyWindow` (escolhas, sessões, **lista de bloqueados**) | |
| Avisos | `NotificationCenterWindow` | |
| Mapa e lugares | `WorldMapWindow`, `Minimap`, `MapMarksWindow` (marcos e pastas), `DiscoveryWindow` (eventos, marcos, fotos), `GlobalSearchWindow` | |
| Teleporte | `TeleportTrip` (`/api/v1/worlds/teleports/...`), `TeleportInviteWindow`, `TravelIslands` | |
| Ilha e terreno | `IslandInfoWindow`, `IslandManagementWindow` (dono), `LandManagementWindow`, `ParcelInfoWindow`, `MyPropertiesWindow`, `RealEstateMarketWindow` | permissões decididas pela API |
| Ambiente | `LocalSkyWindow` (hora e clima só para você), ambiente da ilha em `IslandManagementWindow`, `IslandEnvironment` | |
| Construção | `BuildEditor` + `BuildWindow` (ferramentas, grade, grupo, luz, mídia, textura, cor), `TerrainEditorTool`, `LuaEditorWindow`, `ScriptHistoryWindow`, `LostObjectsWindow` | sincronizado pelo servidor de ilha |
| Envios | `FileChooser` (janela do Windows), `ModelUploadWindow`, `ModelMaterialsWindow`, `PictureChooser`, importação .zip | |
| Câmera e movimento | `FollowCamera`, `CameraWindow`, `MoveWindow`, `KeyBindings` | |
| Interface | `Hud` (modo completo, compacto, imersivo com F10), `ToolbarWindow`, `SettingsWindow` / `SettingsCatalogWindow` | |
| Diagnóstico | painel de desempenho (F3), `SettingsEffects.WriteDiagnostics` | |
| Ajuda | `Hud.HelpWindow` (atalhos e controles), `WelcomeWindow`, `ScriptDocsWindow` | |

## 5. Atalhos atuais

Teclas do jogo (`Avatar/KeyBindings.cs`, todas trocáveis em Configurações): W A S D e setas (andar), Espaço (pular), Shift esquerdo (correr), C e **Ctrl esquerdo** (descer/agachar), F (voar), X (sentar), E (veículo), V (primeira pessoa), Q (radial), Enter (chat), F3 (desempenho), B (construir), T (terreno), R (recentrar a câmera), Y (falar), G H J K L N (acenar, dançar, aplaudir, apontar, cumprimentar, rir). Fixas: F10 (mostrar interface no modo imersivo), F12 (foto). Dentro da construção e do terreno: Ctrl+D, Ctrl+Z, Ctrl+Y.

**Não há atalhos globais com Ctrl.** Os do Second Life (Ctrl+I, Ctrl+M, Ctrl+P…) estão livres, com três cuidados:

1. **Ctrl esquerdo sozinho faz o avatar descer.** Um Ctrl+letra hoje também agacharia por um instante. Os atalhos do menu precisam consumir a tecla, ou o "descer" precisa ignorar o Ctrl quando há outra tecla junto.
2. **G e H** são gestos no LifeVerse. No Second Life, `G` (snap) e `H` (focar na seleção) só valem dentro da construção. Ficam só no modo de construção ou com outra tecla.
3. **Ctrl+L** aparece duas vezes no próprio XML 26.4 (Places e Link). Usaremos só para Link, dentro da construção.

## 6. Papéis e permissões reais

- **Jogador:** qualquer conta.
- **Dono da ilha** e quem ele autoriza: a API decide quem gerencia a ilha, quem constrói (`owner`, `group`, `list`, `everyone`) e quem entra (`public`, `friends`, `private`).
- **Dono do terreno**, e o grupo com seus cargos e permissões (`GroupPermissions`, por exemplo `ReleaseLand`).
- **Administração global:** só no painel web `/admin`, com conta em `LIFEVERSE_ADMIN_USER_IDS` e código MFA. Não há "Admin" dentro do jogo.
- **Moderação:** denúncias (`/api/v1/social/reports`, `/search/report`) e decisão no painel (`/moderation/{id}/decide`).

O menu só esconde ou acinzenta itens. **Quem decide é sempre a API ou o servidor de ilha**; nenhum item novo pode confiar na interface.

## 7. Problemas encontrados (já existiam)

1. **Dois sistemas de marcos:** `DiscoveryWindow` usa `/api/v1/discovery/landmarks` e `MapMarksWindow`/`WorldMapWindow` usam `/api/v1/map/landmarks` (com pastas). A confirmar se são o mesmo dado; se não forem, "Marcar este lugar" precisa de um só destino.
2. **Ctrl esquerdo = descer** (item 5.1).
3. Os atalhos estão escritos dentro do texto (`"Construir   B"`). Se a pessoa troca a tecla em Configurações, o menu continua mostrando a antiga.
4. **Não há "casa"** (lugar de volta) na API. O mais perto é "Ir para a Ilha de Boas-vindas".
