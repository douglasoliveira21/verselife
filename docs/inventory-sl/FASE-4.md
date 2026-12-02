# Inventário estilo Second Life — fase 4 (Roupa atual e ações por tipo)

## Roupa atual
Lê o avatar de verdade (`GET /users/me/avatar`): as peças de cada slot (nome do catálogo ou "Peça própria"), os anexos do corpo (com "Tirar") e os **visuais salvos** do avatar (`/avatar/looks`) com "Vestir" e "Apagar"; "Salvar como visual…" grava o que o avatar veste agora. É o mesmo sistema de visuais da janela Avatar (nenhum guarda-roupa paralelo); o servidor já sincroniza o avatar com os outros jogadores.

## Ações por tipo (menu do botão direito e duplo clique)
- **Marco:** Teleportar (lê o JSON do item e usa o `TravelTo` do jogo).
- **Gesto:** Reproduzir (animações do jogo, falas no chat da ilha e esperas, em ordem; o servidor validou o JSON) e Parar animações.
- **Animação:** Parar animações (além do Reproduzir/pré-visualizar de antes).
- Código: `UI/GestureScript.cs`, ganchos novos em `ApiContext` (`PlayGesture`, `StopGestures`, `SayInChat`), `shared/Items/InventoryContextActions.cs` (`Teleport`, `StopAnimations`).

## Não feito (dito com franqueza)
- **Vestir uma parte do corpo** (forma, cabelo, pele, olhos): o item existe e é validado, mas aplicá-lo ao avatar pede o contrato de edição do avatar; fica para a próxima rodada.
- **Gatilho `/palavra` do gesto** no chat: guardado no item, ainda sem efeito.
- ~~Tirar uma peça de roupa de um slot pela Roupa atual~~: feito depois (ver atualização abaixo).

Testes EditMode: 367, 366 aprovados, 1 pulado; testes de API de inventário passaram (102, 5 pulados sem PostgreSQL). Nada disso foi visto num jogo aberto.

## Atualização (2/12/2026, depois do relatório): parte do corpo e gatilho do gesto
- **Vestir parte do corpo:** o menu "Vestir" de uma parte lê o avatar, aplica só aquela parte (forma = sliders de corpo e rosto por cima dos atuais; cabelo = estilo e cor; pele; olhos) e salva por `PUT /users/me/avatar`; o servidor valida os limites de novo (`UI/BodyPartWear.cs`). Nada mais do avatar muda.
- **Gatilho do gesto:** "Editar" num gesto define a palavra (`/oi`, barra e 2 a 16 letras minúsculas ou números; vazio tira). Digitar a palavra no chat faz o gesto em vez de falar; as palavras são lidas do inventário na primeira linha com barra e de novo depois de `inventory_changed`; uma linha com barra que não é gatilho vai ao chat como antes (`UI/GestureTriggers.cs`, `GestureRunner.cs`, `GameApp.SendChatOrGesture`).
- Testes: EditMode 369, 368 aprovados, 1 pulado (novos: gatilho e aplicar parte). Não vistos num jogo aberto; o PUT do avatar com o corpo montado não foi exercitado contra o servidor real.

## Atualização (2/12/2026): tirar peça de um slot
- Cada slot da "Roupa atual" com uma peça que dá para tirar ganha o botão **Tirar** (`UI/BodyPartWear.TakeOff` e `CanTakeOff`, `InventoryManagerWindow.TakeOffSlot`). Slot opcional (chapéu, óculos, casaco…) fica vazio ("none"); slot que nunca pode ficar vazio (blusa, calça, sapato) volta à peça básica do corpo. Peça já básica ou slot vazio não mostram o botão.
- Salva por `PUT /users/me/avatar` com o resto do avatar intacto; o servidor valida de novo. Depois avisa os anexos e atualiza a lista.
- Testes: EditMode 370, 369 aprovados, 1 pulado (novo: tirar de slot opcional e obrigatório). Não visto num jogo aberto; o PUT não foi exercitado contra o servidor real. Chega ao jogo só numa versão nova (0.8.5).
