# Inventário como o do Second Life — auditoria (2/12/2026)

Pedido do dono: um inventário com a organização, o posicionamento, os menus e o comportamento do inventário do Second Life, **com a identidade visual do LifeVerse** e **sem recriar o que já funciona**. Esta é a etapa 1 (auditoria obrigatória). **Nada foi mudado no código.** Tudo abaixo foi lido no código do `main` (da7d3a4).

## 1. O que já existe

### API (`backend/Modules/Inventory`, `Assets`; [INVENTORY.md](../INVENTORY.md), 7 fases)
- Itens (`InventoryItems`: dono, asset, pasta, nome, favorito, direitos de copiar, modificar, transferir e revender, status, revisão para concorrência, `DeletedAt`, `LastUsedAt`, origem) e pastas (`InventoryFolders`: subpastas até 8 níveis, nome único por pasta, lixeira de 30 dias).
- Rotas: listar com **busca** (nome, descrição, tipo), **filtros** (tipo, direitos, tamanho, datas, favoritos, sem pasta, só uma pasta com ou sem subpastas), **ordem** (nome, data, atualizado, tamanho, tipo, recentes) e **páginas** de 100; resumo com contadores; pastas (criar, renomear, mover, apagar, restaurar, apagar de vez); **mover vários itens e pastas de uma vez** (`POST /move`, tudo ou nada); lixeira de itens e de pastas (listar, restaurar, apagar de vez, esvaziar); favoritos; "usado" (alimenta Recentes); copiar; vestir (`equip`); colocar no mundo (`place`); ofertas e transferências com histórico; direitos (`rights`); versões de um item; "devolvidos" (`lost`, com recuperar); armazenamento e integridade; abrir pacote (.zip); conteúdo de uma construção.
- **O servidor valida tudo**: dono, direitos, revisão (conflito devolve "tente de novo"), limites. O aviso ao vivo `inventory_changed` já é enviado às **outras sessões** da mesma pessoa a cada mudança.
- Tipos de item que existem: `objects`, `models`, `textures`, `sounds`, `animations`, `clothing`, `accessories`, `scripts`, `notecards`, `packages` (construções) e `packs`.

### Jogo (`UI/InventoryManagerWindow*.cs`, `ItemWindows.cs`, `ItemPreviewWindow`, `Hud`, `shared/Items/InventoryContextActions.cs`)
- Janela do inventário (820×560) com **menu lateral de visões**: Tudo, Árvore, Pastas, Sem pasta, Favoritos, Recentes, Atualizados, Devolvidos, Lixeira, Espaço e verificação, Abrir um pacote.
- **Árvore** com setas para abrir pastas no lugar, itens carregados por pasta (até 100), arrastar um item sobre uma pasta (move) ou sobre o mundo, um objeto ou a aba Conteúdo (rodada anterior).
- **Menu do botão direito** (feito pela frente dos menus de contexto, commit f9bdba6, [CONTEXT_MENU.md](../CONTEXT_MENU.md)): por tipo e por direitos, abrindo no cursor, com Esc; vestir, trocar, anexar, tirar, colocar, aplicar textura, reproduzir, abrir, copiar, **recortar, colar**, duplicar, renomear, mover, favoritar, excluir, propriedades, nova subpasta. É compartilhado e testado.
- Detalhes do item (renomear, pasta, favorito, copiar, vestir, **direitos e histórico**, pré-visualizar), pré-visualização (modelo, textura, som, animação, construção), versões, ofertas, lixeira com Restaurar e Apagar de vez com confirmação, espaço e verificação, notas e scripts novos (rodada anterior), busca, ordem e marcar vários com caixas.
- Atalhos: **Ctrl+I** abre o inventário e **Ctrl+U** envia (menu ⋮). Dentro da janela só Enter na busca, Esc no menu e Enter no nome.
- Avatar: roupas e acessórios por **slots** (`equip`), **anexos do corpo** (60 pontos) e **looks salvos** (`AvatarLooks`: aparência inteira, roupas, corpo, animações, anexos; duplicar, compartilhar por código). A janela do personagem aplica, e os outros jogadores veem na hora.

## 2. Matriz: o pedido contra o que existe

| Item do pedido | Estado | Ação |
|---|---|---|
| Cabeçalho com título, busca, opções, atualizar, fechar | Parcial: busca e ordem estão dentro de cada visão; não há um cabeçalho fixo nem botão de opções | **Reorganizar a janela** (mesmos serviços) |
| Busca: itens e pastas, limpar, atualiza sem fechar | Itens sim (nome, descrição, tipo); **pastas não**; sem "limpar" no cabeçalho | Ampliar: buscar pastas, filtro ao digitar, "limpar" |
| Abas **Meu inventário** e **Recentes** | Existem como visões do menu lateral (Tudo/Árvore e Recentes), não como abas | Reorganizar como abas |
| Árvore de pastas com expandir e recolher, ícones, contagem, criar, renomear, excluir, mover | **Existe** (aba Árvore), com contagem de itens por pasta | Reaproveitar; virar a visão principal |
| Arrastar pasta para outra pasta | **Não** (só itens são arrastáveis; mover pasta existe pela API e por "Mover para…") | Implementar |
| **Pastas de sistema** (Animations, Body Parts, Clothing, Current Outfit, Gestures, Landmarks, Lost and Found, Notecards, Objects, Scripts, Sounds, Textures, Trash) | **Não existem como pastas.** Itens ficam soltos ou em pastas do usuário; por tipo só por filtro. Lixeira e Devolvidos existem como visões | Ver decisão 1 |
| Body Parts, Gestures, Landmarks **como itens do inventário** | **Não existem como tipo de item.** O corpo é do personagem, os gestos são do anel de gestos e os marcos estão na janela de descoberta | Ver decisão 2 |
| Comportamento por tipo (abrir, usar, vestir, rezar, editar, copiar, propriedades…) | **Existe em boa parte** pelo menu de contexto e pelos detalhes; faltam: tocar e parar animação com "Parar", usar animação em gesto, scripts no editor, teleportar por marco | Completar o que for real |
| Menu de contexto no cursor, por tipo e por direitos, sem ação incompatível, Esc | **Existe** (compartilhado, testado). Faltam: fechar ao clicar fora, navegação por teclado (setas) e **submenus** ("Anexar a ▸ ponto") | Completar |
| Barra inferior: Criar, Nova pasta, Lixeira, Opções | **Não existe** (os botões ficam no corpo de cada visão) | Implementar |
| Current Outfit, vestir e remover, salvar e aplicar conjuntos | **Peças existem** (slots, anexos, looks salvos) mas **não aparecem no inventário**; não há pasta "Current Outfit" | Ver decisão 3 |
| Sincronizar com o avatar e com outros jogadores | **Existe** (aparência replicada na ilha) | Reaproveitar |
| Arrastar para pasta, para lixeira, para o mundo, vários itens, destino destacado | Item → pasta, mundo, objeto, aba Conteúdo **existe**; **vários itens e arrastar para a lixeira não**; o destino não é destacado | Implementar |
| Seleção múltipla com Ctrl, Shift, Ctrl+A, Delete, Esc | **Não** (só caixas de marcar na lista e nos itens da árvore, sem Ctrl/Shift) | Implementar |
| Lixeira: enviar, ver, restaurar, apagar de vez com confirmação, esvaziar | **Existe completa** (itens e pastas, 30 dias) | Reaproveitar; ligar à barra inferior e ao arrastar |
| Propriedades detalhadas (nome, tipo, criador, dono, datas, direitos, descrição, id) | **Parcial**: a janela de detalhes e "Direitos e histórico" mostram quase tudo; faltam o id do item, criador e dono por nome, e as datas de criação e modificação em um só lugar | Montar a janela de propriedades com o que o servidor já manda |
| Opções do inventário: ordenar, atualizar, recentes, visualização, gerenciar pastas | **Existe**: ordem (6), recentes, atualizar ao recarregar; falta o menu e guardar a preferência de visualização | Menu "engrenagem" |
| Persistência e sincronização, concorrência, validação no servidor | **Existe** (revisão, `stale`, `inventory_changed`). **O jogo não reage ao `inventory_changed`**: só atualiza ao abrir ou ao agir | Ligar o aviso à janela |
| Atalhos: Ctrl+I, Ctrl+F, Ctrl+A, Ctrl+C, Ctrl+X, Ctrl+V, Delete, F2, Enter, Esc | Ctrl+I já existe; o resto **não**. Checar conflito com Ctrl+C e V do jogo e F2 | Implementar com checagem (há `MenuShortcuts`) |
| Carregamento sob demanda, milhares de itens | Parcial: páginas de 30 a 100 e pastas carregadas ao abrir; sem virtualização da lista | Manter e medir |
| Testes: 20 itens, dois clientes, resoluções | API tem 300+ testes de inventário; **dois clientes e telas não** | Ver o relatório final |

## 3. Decisões que dependem de você

**Decisão 1: as "pastas de sistema".** No Second Life elas são pastas reais. Aqui os itens não têm pasta obrigatória e o tipo já é um filtro.
- **(A) Pastas de sistema virtuais (recomendado):** a árvore mostra, no alto de "Meu inventário", Animações, Roupas, Notas, Objetos, Scripts, Sons, Texturas (cada uma lista **todos** os itens daquele tipo, em qualquer pasta), "Roupa atual", "Achados e perdidos" (os devolvidos) e "Lixeira", e depois as pastas do próprio jogador. **Sem migração de banco e sem mexer nos itens que existem.** Difere do Second Life em que um item de um tipo continua podendo estar em uma pasta sua.
- **(B) Pastas reais por jogador:** cada jogador ganha as pastas de sistema de verdade, os itens novos vão para a do seu tipo e os antigos são movidos. É mais fiel, mas exige **migração de banco** (a autorizar) e mexe em todos os itens existentes.

**Decisão 2: Body Parts, Gestures e Landmarks.** Não são itens do inventário. Pelo pedido ("respeitar os tipos que realmente existem"), proponho **deixá-los de fora** por enquanto: o corpo continua no editor do personagem, os gestos no anel e os marcos na janela de descoberta. Criá-los como itens exige tipo novo no servidor (banco) e pode ser uma fase própria depois.

**Decisão 3: a "Roupa atual" (Current Outfit).** Proponho uma pasta virtual **só de leitura** que lista o que o avatar veste agora (slots + anexos, vindo do sistema existente), com "Tirar" em cada peça e "Salvar como conjunto" e "Vestir um conjunto" ligados aos **looks salvos** que já existem. **Sem sistema de roupa novo.**

## 4. Fases propostas (cada uma compila, testa e documenta)
1. **Janela:** cabeçalho com busca (itens e pastas), abas Meu inventário e Recentes, árvore como visão principal, pastas de sistema virtuais, barra inferior (Criar, Nova pasta, Lixeira, Opções) e menu de opções (ordem, atualizar, expandir e recolher tudo). Visões antigas (favoritos, atualizados, espaço, pacote…) passam para o menu de opções.
2. **Seleção e teclado:** Ctrl, Shift, Ctrl+A, Delete, Esc, F2, Enter, Ctrl+F, Ctrl+C, X, V (checando conflitos), setas na árvore, menu de contexto com setas, submenus e fechar ao clicar fora; ações em lote.
3. **Arrastar e soltar:** pastas, vários itens, lixeira, destino destacado e recusa com motivo.
4. **Roupa atual** e conjuntos (decisão 3), "Parar" de animação, propriedades completas.
5. **Sincronização:** reagir ao `inventory_changed`, preferências de visualização guardadas, medir com milhares de itens, dois clientes.
6. Testes finais e relatório.

Cada fase termina com o relatório pedido (o que existia, o que é novo, arquivos, banco, testes e o que **não** foi verificado).

## 5. Nesta etapa
Só leitura e este documento. Arquivos tocados: `docs/inventory-sl/AUDITORIA.md` (novo). Nenhuma compilação, teste ou mudança de comportamento.

## Decisões do dono (2/12/2026) e fase do servidor

1. **Pastas de sistema reais por jogador** (Animações, Partes do corpo, Roupas, Gestos, Marcos, Notas, Objetos, Scripts, Sons, Texturas). "Roupa atual", "Achados e perdidos" e "Lixeira" continuam sendo o que já existe (o que o avatar veste, o que foi devolvido, a lixeira de 30 dias).
2. **Partes do corpo, gestos e marcos viram tipos reais de item agora**, guardados como JSON pelo mesmo mecanismo das notas e scripts (`TextItems`), validados no servidor.

### Servidor (feito)
- `inventory.folders.system_type` + índice único (dono, tipo): migração **Phase113** (só soma uma coluna e um índice; SQL em `migracao-Phase113.sql`). **Não aplicada em produção; o dono autoriza e aplica.**
- `Modules/Inventory/SystemFolders.cs`: lista de tipos, `KeyOf(categoria)`, `EnsureAsync`, `BackfillAsync` (cria as 10 pastas e move os itens soltos, fora da lixeira, para a pasta do seu tipo; pode rodar de novo sem mudar nada).
- **Interruptor `Inventory:SystemFolders` (padrão desligado)**: com ele ligado, todo item novo vai para a pasta do seu tipo (roteamento no `SaveChangesAsync`) e a lista de pastas de cada jogador faz o backfill dele na primeira abertura. Nenhum dado muda antes de o dono ligar.
- `InventoryOrganizer`: renomear, mover, excluir ou esvaziar uma pasta de sistema devolve `system_folder` (criar subpastas e mover itens para dentro continua permitido). A lista de pastas traz `systemType`.
- Tipos novos em `TextItems` (`kind`: `gesture`, `landmark`, `bodypart`; categorias `gestures`, `landmarks`, `bodyparts`): gesto (gatilho `/palavra`, 1 a 10 passos de animação do jogo, fala ≤200 ou espera 0,1–10 s), marco (ilha existente, posição finita até ±5000, nota ≤200), parte do corpo (forma com os limites do avatar, cabelo, pele, olhos); JSON até 4 KB.
- Testes: `SystemFoldersTests` (28 em memória + 1 no PostgreSQL real, que aplica as migrações num banco vazio, faz o backfill e confere o índice único). Com o PostgreSQL ligado, 155 testes de inventário/pastas/notas passaram.

### Falta (cliente e demais fases)
Janela no estilo Second Life, seleção e atalhos, arrastar e soltar, Roupa atual e looks, propriedades, sincronização `inventory_changed`, preferências de visão, inventários grandes, testes com dois clientes e relatório final.
