# Inventário estilo Second Life — fase 1 (janela "Meu inventário")

Feito em 2/12/2026, no código já existente (`InventoryManagerWindow`), sem criar uma segunda janela de inventário.

## O que a janela passou a ter
- **Primeira seção "Meu inventário"** (a janela abre nela; as visões antigas Tudo, Pastas, Sem pasta, Favoritos, Recentes, Atualizados, Devolvidos, Lixeira, Espaço e Pacote continuam no menu da esquerda).
- **Cabeçalho:** campo de busca (itens e pastas de qualquer tipo, com atraso de 300 ms; Esc limpa), botão de atualizar e menu de opções (⋮).
- **Abas:** "Meu inventário" e "Recentes" (só o que o servidor devolve em `view=recent`).
- **Árvore:** pastas de sistema do servidor (ícone por tipo) junto de "Roupa atual", "Achados e perdidos" e "Lixeira", em ordem alfabética; depois as pastas da pessoa e os itens soltos. Seta, duplo clique e botão direito; cada pasta carrega 50 itens por vez ("Ver mais").
- **Roupa atual:** lista o que o corpo veste (anexos), com "Tirar". **Achados e perdidos:** itens devolvidos. **Lixeira:** pastas e itens com Restaurar e Apagar de vez.
- **Seleção:** clique, Ctrl (soma) e Shift (faixa).
- **Barra inferior:** Criar (pasta, nota, script, gesto, marco onde estou, partes do corpo), Nova pasta, Lixeira (manda a seleção para a lixeira; sem seleção abre a lixeira) e engrenagem (ordem, atualizar, recentes, esvaziar a lixeira com confirmação).
- **Pastas de sistema:** o menu do botão direito deixa Renomear, Mover, Recortar e Excluir desligados com o motivo; o servidor também recusa (`system_folder`).
- Tipos novos (gesto, marco, parte do corpo) com nome e ícone.

## Código
`UI/InventoryManagerWindow.Tree.cs` (novo), `InventoryManagerWindow.cs` e `.Context.cs`, `ApiContext.Here`, `shared/Items/InventoryContextActions.cs` (`SystemFolder`).

## Testes
EditMode: 362, 361 aprovados, 1 pulado (o de sempre), 4 novos (`InventoryTreeTests`). **Não foi vista na tela** nem testada com dois clientes.

## Falta (fases seguintes)
Atalhos (Ctrl+A/C/X/V, Delete, F2, Enter, Esc, setas), arrastar pastas e vários itens, soltar na lixeira com destaque, Roupa atual com looks e slots, ações por tipo (teleportar marco, tocar gesto, parar animação), janela de propriedades completa, reação ao `inventory_changed`, preferências de visão salvas, menu fechando ao clicar fora, testes com dois clientes e relatório final.
