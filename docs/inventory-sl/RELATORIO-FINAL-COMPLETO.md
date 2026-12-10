# Inventário completo do LifeVerse (referência Second Life): relatório final (10/12/2026)

Este relatório responde à parte 17 ("Entrega") do pedido de 9/12/2026, depois das sete fases. Cada fase tem o seu relatório:
- [1, pastas novas e itens recebidos](COMPLETO-FASE-1.md)
- [2, links e aparências](COMPLETO-FASE-2.md)
- [3, roupas e camadas da pele](COMPLETO-FASE-3.md)
- [4, menus](COMPLETO-FASE-4.md)
- [5, arrastar e janelas](COMPLETO-FASE-5.md)
- [6, desempenho](COMPLETO-FASE-6.md)
- [7, biblioteca e testes finais](COMPLETO-FASE-7.md)

O [relatório final anterior](RELATORIO-FINAL.md), de 2/12, é o da primeira rodada (as pastas de sistema).

**Nada foi commitado nem implantado.** As migrações Phase116 a Phase120 estão prontas e **não foram aplicadas**.

## 1. Auditoria inicial
A auditoria está em [AUDITORIA-2.md](AUDITORIA-2.md): o que existia, o que faltava e o plano em 7 fases. Ela registra também as decisões do dono:
- links de verdade;
- uma fase só para as camadas da pele;
- tipos de item reais;
- biblioteca pública que começa vazia;
- a identidade Varanda.

## 2. Arquivos criados e modificados

### API (`backend/`)
- **Criados:**
  - `Modules/Inventory/`: `InventoryLinks.cs`, `InventoryOutfits.cs`, `InventoryFolderTools.cs`, `PlayedAnimations.cs`, `InventoryLibrary.cs`;
  - `Modules/Users/BodyLayers.cs`;
  - as migrações `Phase116InventoryReceived`, `Phase117InventoryLinks`, `Phase118BodyLayers`, `Phase119FolderToolsGestures` e `Phase120Library`.
- **Modificados:**
  - `Data/Entities.cs`, `Data/ItemEntities.cs`, `Data/LifeVerseDbContext.cs` e o snapshot;
  - `Modules/Assets/AssetEndpoints.cs` (o download aceita a biblioteca), `AssetStorage.cs`, `AssetVersioning.cs`, `Uploads/UploadStores.cs`;
  - `Modules/Inventory/`: `InventoryEndpoints.cs`, `InventoryOrganizer.cs`, `ItemRightsEndpoints.cs`, `ItemRightsService.cs`, `ItemTransfers.cs`, `SystemFolders.cs`, `TextItems.cs`;
  - `Modules/Users/`: `AvatarAnimations.cs`, `AvatarContracts.cs`, `AvatarLooks.cs`, `AvatarSkin.cs`, `UserEndpoints.cs`;
  - `Modules/Platform/PlatformEndpoints.cs`, `Program.cs`.

### Compartilhado (`shared/`)
- **Criados:** `Avatar/BodyLayerRules.cs`, `Avatar/PlayedAnimation.cs`.
- **Modificados:** `Avatar/AvatarRules.cs`, `Avatar/WearableValidator.cs`, `Items/InventoryContextActions.cs`.

### Ilha e protocolo (`unity/UnityIslandServer`, `unity/UnityWire`)
- **Modificados:** `IslandServer.cs`, `IslandServer.Avatar.cs`, `WireCodec.cs`, `WireMessages.cs`, `WireProtocol.cs`. Isso é o protocolo 14: animação tocada no mundo.

### Jogo (`unity/UnityClient/Assets/LifeVerse/`)
- **Criados:**
  - `UI/`: `InventoryManagerWindow.Panes.cs`, `InventoryManagerWindow.Library.cs`, `InventoryMenuWindows.cs`, `InventoryTreeModel.cs`, `ThumbnailCache.cs`, `BodyLayerWindow.cs`;
  - `Avatar/SkeletalBody.Layers.cs`.
- **Modificados:**
  - `UI/`: `InventoryManagerWindow.cs`, `.Context.cs`, `.Drag.cs`, `.Keys.cs`, `.Live.cs`, `.Tree.cs`;
  - `UI/`: `ItemWindows.cs`, `SectionWindow.cs`, `UiParts.cs`, `ApiUi.cs`, `AvatarStudioWindow.cs`, `CharacterWindow.cs`, `BuildEditor.Drop.cs`, `InventoryDrop.cs`, `GestureTriggers.cs`, `GameApp.cs`, `WorldMapWindow.cs`, `Theme.uss`;
  - `Avatar/`: `AvatarAppearance.cs`, `AvatarView.cs`, `AvatarWardrobe.cs`, `LocalPlayer.cs`, `PlayerViews.cs`, `SkeletalBody*.cs`;
  - `World/WorldClient.cs`, `Server/WorldSyncSelfCheck.cs`.

### Painel web
- **Criado:** `web/panel/public/js/admin/library.js`.
- **Modificado:** `app.js` (entrada "Biblioteca" no menu da administração).

### Testes
- **API, criados:** `InventoryReceivedTests`, `InventoryOutfitTests`, `BodyLayerTests`, `InventoryMenuPhase4Tests`, `InventoryScalePostgresTests`, `InventoryLibraryTests`, `InventoryFullPostgresTests`.
- **API, modificados:** `SystemFoldersTests`, `InventoryAndPersonMenuTests`, `SearchPostgresTests` (que entrou na coleção de carga).
- **Ilha e protocolo, modificados:** `IslandServerTests`, `AbuseTests`, `SeatAndPostureTests`, `WireCodecTests`.
- **EditMode, criados:** `InventoryMenuClientTests`, `InventoryWindowsClientTests`, `BodyLayerClientTests`, `InventoryTreePerformanceTests`.
- **EditMode, modificados:** `InventoryTreeTests`, `WireTests`.

### Documentos
- Esta pasta: a auditoria, os relatórios de cada fase, os SQL das migrações e as fotos.
- `docs/INVENTORY.md` (fases 8 a 14), `docs/unity-migration/FALTA_FAZER.md`, `WIRE_PROTOCOL.md`, `GODOT_PARITY_AUDIT.md`.

## 3. Arquitetura
- **O servidor manda.** Toda operação passa por `/api/v1/inventory` e é gravada no PostgreSQL:
  - cada operação de uma pessoa trava o inventário dela (`pg_advisory_xact_lock`);
  - os itens têm revisão;
  - o filtro `StaleToConflict` responde 409 numa corrida, e o jogo tenta de novo;
  - quando algo muda, sai um `inventory_changed` para as outras sessões e janelas da pessoa.
- **Um item é uma posse de um asset.** Copiar, dar, linkar e tirar da biblioteca nunca duplicam o arquivo.
  - Os direitos (copiar, modificar, transferir, revender) ficam no item.
  - O histórico de donos e a auditoria ficam em tabelas à parte.
- **Pastas de sistema** têm chave permanente (`system_type`); a finalidade nunca depende do nome. Itens novos vão para a pasta do tipo deles, se o interruptor `Inventory:SystemFolders` estiver ligado.
- **Nada paralelo:**
  - vestir, anexar e as aparências usam o avatar, os anexos e os visuais salvos que já existiam;
  - as camadas da pele são parte do avatar;
  - os menus vêm de `InventoryContextActions`, a mesma regra no servidor e no jogo.
- **Jogo:**
  - a janela "Meu inventário" é uma árvore virtualizada (`TreeModel` mais um `ListView`), com até três janelas;
  - uma mudança relê o inventário num modelo novo, ao lado, e troca de uma vez;
  - as miniaturas ficam num cache;
  - o visual é o tema Varanda, com UI Toolkit.
- **Biblioteca:** tabelas próprias, lidas por todos. Só administradores escrevem, e só com assets deles. A cópia é um item comum da pessoa.

## 4. Rotas e estruturas de dados criadas
- **Fase 1:**
  - colunas `received_at` e `received_from_user_id` nos itens;
  - a visão "Itens recebidos";
  - dar uma pasta inteira (oferta em lote, com `batch_id` e `folder_path`).
- **Fase 2:**
  - tabela `inventory.links` com `/api/v1/inventory/links` (GET, POST, PATCH, DELETE) e `/items/{id}/links`;
  - aparências como pastas de links ligadas a um visual salvo: `/outfits` para salvar, atualizar e vestir.
- **Fase 3:**
  - tipo de roupa nos itens e subpastas de Roupas por tipo;
  - camadas da pele com `/api/v1/users/me/layers` (tatuagens, alfas, universais).
- **Fase 4:**
  - ferramentas de pasta: copiar uma pasta, propriedades;
  - gestos ativos e inativos (coluna `deactivated`);
  - animação tocada no mundo (protocolo 14).
- **Fase 5:** nenhuma rota nova.
- **Fase 6:** nenhuma rota nova; páginas de 100.
- **Fase 7:** tabelas `inventory.library_folders` e `inventory.library_entries`, mais `/api/v1/inventory/library` e `/api/v1/admin/library` (lista completa no relatório da fase 7).

## 5. Testes executados (última rodada, 10/12/2026)
| Suíte | Resultado |
|---|---|
| API com PostgreSQL real | 3.044 de 3.045. A falha é a carga da busca, sensível à suíte inteira; passou sozinha. |
| Ilha | 103 de 104. Falha o teste de rede ruim com 64 jogadores; é anterior a este trabalho e está anotado. |
| EditMode da Unity | 522 de 524, 2 pulados, nenhuma falha. |
| Autoteste com GPU | Passou, com 508 verificações e fotos. |

O mapa dos 20 testes do pedido está na [fase 7, parte 2](COMPLETO-FASE-7.md#2-os-20-testes-do-pedido). Todos têm teste automático; dois clientes e o relogar estão em `InventoryFullPostgresTests`.

## 6. Concluído
**Árvore e organização:**
- as pastas especiais do pedido, com chave permanente;
- subpastas, renomear, mover, copiar e colar (itens e pastas);
- links;
- lixeira com restauração;
- itens recebidos;
- achados e perdidos.

**Roupas, avatar e aparências:**
- categorias de roupa;
- vestir, tirar, substituir, anexar e desanexar;
- roupa atual;
- aparências salvas e restauradas;
- camadas da pele em corpos importados.

**Uso dos itens:**
- menu do botão direito por categoria;
- propriedades;
- permissões;
- dar itens e pastas;
- gestos e animações.

**Janela e desempenho:**
- arrastar para pasta, mundo, objeto, avatar e outra janela;
- três janelas sincronizadas;
- busca e filtros;
- milhares de itens;
- miniaturas;
- sincronização ao vivo e depois de relogar;
- operações simultâneas.

**Biblioteca pública.**

## 7. Pendente
- **Com autorização do dono:**
  - aplicar Phase116, 117, 118, 119 e 120, nessa ordem;
  - implantar a API e o painel;
  - implantar a ilha e publicar um cliente obrigatório juntos (protocolo 14);
  - ligar `Inventory:SystemFolders` depois de aplicar a Phase113.
- **Depois de implantar:** encher a biblioteca pelo painel. Ela começa vazia, por decisão do dono.
- **Ver numa tela, com mouse e com duas pessoas:**
  - soltar sobre o avatar;
  - arrastar entre janelas;
  - links e aparências;
  - menus;
  - dar e aceitar uma pasta;
  - rolar milhares de itens;
  - a biblioteca;
  - camadas vistas por outra pessoa.
- **Não há como fazer agora:** editar textura (o jogo não tem editor de imagens).
- **Não feito:** arrastar da biblioteca para uma pasta. Copia-se com «Copiar» ou duplo clique.
- **A investigar (não é do inventário):**
  - o teste da ilha de 64 jogadores numa rede ruim às vezes perde um chat;
  - no modo com fotos do mundo, o autoteste parou uma vez no botão direito sobre o próprio avatar.

## 8. Integração
- **Avatar e roupas:** vestir, tirar, aparências e camadas gravam no avatar da pessoa (`/api/v1/users/me/avatar`, visuais salvos, camadas). Não há um segundo guarda-roupa.
- **Objetos:** anexar usa os anexos do avatar. Pôr no mundo e soltar num objeto usam o editor de construção e o conteúdo dos objetos que já existiam.
- **Servidor:** cada operação vem da API e é gravada no PostgreSQL, com direitos e propriedade conferidos no servidor. A ilha só recebe o que é do mundo: anexos e animação tocada.
