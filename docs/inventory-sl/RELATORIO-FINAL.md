# Inventário do LifeVerse, referência Second Life: relatório final (2/12/2026)

Decisões do dono: **pastas de sistema reais por jogador** e **partes do corpo, gestos e marcos como tipos reais de item**. Fases: [auditoria](AUDITORIA.md), [1](FASE-1.md), [2](FASE-2.md), [3](FASE-3.md), [4](FASE-4.md), [5](FASE-5.md). Nada foi commitado.

## 1. O que foi reaproveitado
A API `/api/v1/inventory` inteira (itens, pastas, mover em lote, lixeira de 30 dias, restaurar/apagar, favoritos, cópia, direitos, histórico, `inventory_changed`), `InventoryOrganizer`, `TextItems` (notas e scripts), o menu do botão direito (`InventoryContextActions`), `ItemWindow`, `ItemPreviewWindow`, os anexos e os **visuais salvos** do avatar, o `TravelTo` e os gestos do jogo, `FloatingWindow`/`SectionWindow` e o tema Varanda. Nenhum sistema paralelo (nem segunda janela de inventário, nem segundo guarda-roupa).

## 2. O que era novo
Pastas de sistema; os tipos gesto, marco e parte do corpo; a janela "Meu inventário" (busca, abas, árvore, barra inferior); teclado; arrastar de pastas e de vários itens com destaque e lixeira; Roupa atual com peças, anexos e visuais; teleportar, reproduzir gesto, parar animações; propriedades; atualização ao vivo; preferências de visão.

## 3. O que foi corrigido
Nada quebrado foi encontrado no que já existia. Ajuste de compatibilidade: a seção "Árvore" virou "Meu inventário", mantendo `ToggleNode/Expanded/Under` usados pelo autoteste.

## 4. Arquivos criados
**API:** `Modules/Inventory/SystemFolders.cs`, migração `Phase113SystemFolders`. **Jogo:** `UI/InventoryManagerWindow.Tree.cs`, `.Keys.cs`, `.Drag.cs`, `.Live.cs`, `UI/GestureScript.cs`. **Testes:** `SystemFoldersTests` (API), `InventoryTreeTests` (EditMode). **Docs:** esta pasta e `migracao-Phase113.sql`.

## 5. Arquivos modificados
`Data/Entities.cs`, `Data/LifeVerseDbContext.cs` (roteamento opt-in), `Modules/Inventory/InventoryOrganizer.cs`, `InventoryEndpoints.cs`, `TextItems.cs`, `Program.cs`, `shared/Items/InventoryContextActions.cs`, `UI/InventoryManagerWindow.cs` e `.Context.cs`, `UI/ApiUi.cs`, `UI/GameApp.cs`, `UI/GameApp.Menus.cs`.

## 6. Serviços
Nenhum serviço novo.

## 7. Banco
**Phase113:** uma coluna (`inventory.folders.system_type`) e um índice único filtrado; só soma. SQL em `migracao-Phase113.sql`. **Não aplicada em produção; o dono autoriza e aplica.** Os dados (criar as pastas e mover itens soltos) **não** estão na migração: acontecem por pessoa, na primeira vez que ela abre as pastas, **só quando o interruptor `Inventory:SystemFolders` for ligado** (padrão desligado).

## 8. Testes executados
- **API, suíte inteira com PostgreSQL real:** 2.840 testes, 2.839 aprovados, 1 falha: `SearchPostgresTests.EightThousandRealThings…` (p95 de 4,3 s sob a carga da suíte toda); **passa sozinho (4 de 4)**, é o mesmo teste sensível à carga já visto antes e não toca no inventário.
- `SystemFoldersTests`: 28 em memória e 1 no PostgreSQL (migração em banco vazio, backfill, índice único).
- **EditMode da Unity:** 367, 366 aprovados, 1 pulado (o de sempre).

## 9. Testes com vários clientes
**Não foram feitos.** Não houve duas instâncias do jogo nem duas sessões reais. O que existe: o servidor emite `inventory_changed` a todas as conexões da pessoa (já testado antes) e a janela o ouve; a reação da janela só foi compilada, não vista.

## 10. Pendências e limites
- **Nada foi visto numa tela** (janela, arrastar, atalhos, menus, resoluções); falta passar o olho e o mouse.
- Autoteste do mundo não rodado nesta rodada (para antes, num ponto do menu radial de outra frente).
- ~~Vestir parte do corpo e gatilho `/palavra`~~: feitos depois (ver FASE-4, atualização). **Tirar peça de slot** pela Roupa atual: feito depois (FASE-4, segunda atualização), ainda sem ser visto num jogo aberto.
- Copiar/recortar vários de uma vez usa só o primeiro; pastas só recortam.
- Preferências de visão ficam no computador, não na conta; sem submenus.
- Auto-expandir pasta ao passar arrastando, e a ordem das pastas do jogador junto às de sistema, são simples.
- Dono: aplicar a Phase113, depois ligar `Inventory:SystemFolders`; lembrar de `build-plugins.ps1` antes de montar o jogo (a shared mudou).
