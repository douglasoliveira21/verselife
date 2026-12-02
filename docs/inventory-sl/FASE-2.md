# Inventário estilo Second Life — fase 2 (teclado e seleção)

Código: `UI/InventoryManagerWindow.Keys.cs`, ajustes em `.Tree.cs` e `GameApp.Menus.cs`.

## Atalhos (valem com o foco na árvore; um clique numa linha dá o foco)
| Tecla | Faz |
|---|---|
| Setas ↑ ↓ | move a seleção (com Shift, estende a faixa) |
| → / ← | abre / fecha a pasta |
| Enter | abre a pasta ou executa o item (nota/script abre, roupa veste, construção coloca, o resto pré-visualiza) |
| F2 | renomeia (pasta de sistema recusa) |
| Delete | manda a seleção para a lixeira |
| Ctrl+A | seleciona tudo o que está na tela |
| Ctrl+C / Ctrl+X / Ctrl+V | copia, recorta e cola (um item ou pasta por vez; pastas só recortam) |
| Ctrl+F | vai para a busca |
| Esc | limpa a seleção (na busca, limpa o texto) |

## Conflitos checados
Ctrl+I já abre o inventário (ficou como estava). Ctrl+F era "Buscar" do jogo: com o foco no inventário passa a ser a busca dele (`GameApp.InventoryHasFocus`). Ctrl+A/C/X/V, F2, Delete e Enter não eram usados pelo menu do jogo. Dentro de um campo de texto as teclas são do campo.

## Testes
EditMode: 363, 362 aprovados, 0 reprovados, 1 pulado; novo teste de `Step`. Os atalhos não foram apertados num jogo aberto, só compilados.

## Limite conhecido
Copiar/recortar com vários marcados usa só o primeiro (a área de cópia do inventário guarda um); Delete vale para todos os marcados.
