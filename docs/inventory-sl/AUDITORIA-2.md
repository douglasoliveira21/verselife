# Inventário completo como o do Second Life: auditoria 2 (9/12/2026)

Pedido do dono (9/12/2026): um sistema de inventário completo, com referência no Second Life Viewer, ligado de verdade ao servidor, ao banco, ao avatar, às roupas, aos objetos e às animações. Esta é a etapa 1 pedida: auditoria e plano.

**Nada foi mudado no código nesta etapa.** Tudo abaixo foi lido no `main` (`484fc90`).

A [primeira auditoria (2/12/2026)](AUDITORIA.md) e as fases 1 a 5 já fizeram boa parte do pedido. Elas estão em produção desde a 0.8.4, com o interruptor `Inventory:SystemFolders` ligado. Este documento compara o pedido novo com o que existe agora.

Legenda: **Existe** = funciona e está no servidor; **Parcial** = existe em parte; **Falta** = não existe.

## 1. O que já existe (e será reaproveitado, sem sistema duplicado)

### Servidor (`backend/Modules/Inventory`)
- **Itens** (`inventory.items`):
  - dono, ativo (referência; o arquivo não é copiado) e pasta;
  - nome, favorito e origem;
  - direitos de copiar, modificar, transferir e revender, para o dono, para o grupo e para o próximo dono;
  - revisão para concorrência, data de uso e lixeira (`DeletedAt`, `DeletedWithFolderId`).
- **Ativos:** guardam o criador (`CreatorUserId`), a categoria e a data de criação.
- **Pastas** (`inventory.folders`):
  - subpastas até 8 níveis, com nome único por pasta;
  - lixeira de 30 dias;
  - `system_type` (Phase113) para as pastas de sistema.
- **Dez pastas de sistema reais por jogador** (`SystemFolders.cs`): Animações, Partes do corpo, Roupas, Gestos, Marcos, Notas, Objetos, Scripts, Sons e Texturas.
  - Não mudam de nome nem de lugar e não podem ser excluídas.
  - Um item novo vai para a pasta do seu tipo.
- **Operações:**
  - listar com busca, filtros, ordem e páginas de 100, e um resumo com contadores;
  - mover vários itens e pastas de uma vez, tudo ou nada;
  - copiar, favoritar, marcar como usado e vestir;
  - colocar no mundo e abrir pacote;
  - versões e devolvidos;
  - integridade e espaço usado.
- **Lixeira:** listar, restaurar, apagar de vez e esvaziar, para itens e pastas.
- **Ofertas e transferências** com histórico de donos (`ItemTransfers`, `ItemTransferHistory`).
- **Tipos de item:** `objects`, `models`, `textures`, `sounds`, `animations`, `clothing`, `accessories`, `scripts`, `notecards`, `packages`, `packs`, `gestures`, `landmarks` e `bodyparts`. Os três últimos são guardados como JSON (`TextItems`).
- **Concorrência:** uma trava por dono e a revisão. Um conflito devolve `stale`, e o aviso ao vivo `inventory_changed` vai para as outras sessões da pessoa.

### Jogo (só UI Toolkit, tema "Varanda")
- **A janela** (`InventoryManagerWindow` e as partes Tree, Keys, Drag, Live e Context):
  - a árvore "Meu inventário" com as pastas de sistema, "Roupa atual", "Achados e perdidos" e "Lixeira";
  - as abas Meu inventário e Recentes, a busca de itens e pastas e a barra de baixo (Criar, Nova pasta, Lixeira, Opções);
  - as visões Tudo, Pastas, Sem pasta, Favoritos, Atualizados, Devolvidos, Espaço e verificação e Abrir um pacote.
  - Desde hoje, a janela é compacta.
- **Seleção e teclado:** Ctrl, Shift, Ctrl+A, Delete, F2, Enter, Esc, Ctrl+F e Ctrl+C/X/V.
- **Arrastar:**
  - um ou vários itens para uma pasta;
  - pastas para dentro de pastas;
  - para a lixeira, para o mundo, para um objeto e para a aba Conteúdo;
  - o destino fica destacado.
- **Menu do botão direito por tipo e por direitos** (`shared/Items/InventoryContextActions.cs`, testado).
- **Avatar:**
  - 13 pontos de roupa: parte de cima, jaqueta, parte de baixo, calçados, chapéu, óculos, pescoço, orelhas, luvas, costas, acessório, cabelo e olhos;
  - 60 pontos de anexo, mais as 8 HUDs;
  - forma e pele como itens (`bodyparts`), com a pele por região;
  - corpos importados com adaptadores e relatório de compatibilidade;
  - **visuais salvos** (`AvatarLooks`), que são uma fotografia do conjunto, não links.
- **Roupa atual:** mostra o que o avatar veste e deixa tirar uma peça.

## 2. O pedido, seção por seção

### 2. Estrutura: pastas especiais

| Pasta pedida | Estado |
|---|---|
| Animações, Gestos, Marcos (Landmarks), Notas, Objetos, Roupas, Sons, Texturas, Partes do corpo | **Existe** (pastas de sistema reais) |
| Meus scripts | **Existe** (a pasta "Scripts"; só muda o nome) |
| Lixeira, Look atual | **Existe**, como visões ("Lixeira", "Roupa atual"), não como pastas do banco |
| Itens recebidos | **Falta**. Um item aceito numa oferta fica sem pasta (`FolderId = null`) |
| Materiais | **Falta**. Não existe item do tipo material; o material vive dentro do objeto (`MaterialAssets`) |
| Outfits / Aparências | **Falta** como pasta. Os visuais salvos estão em outro lugar (`AvatarLooks`) |
| Cartões de contato | **Falta** (não existe o tipo) |
| Álbum de fotos | **Falta**. As fotos do F12 ficam no computador; uma foto enviada vira "textura" |
| Favoritos | **Parcial**: existe a marca de favorito e a visão, mas não a pasta |
| Configurações | **Falta** (no SL guarda céu e água; aqui as predefinições de ambiente são da ilha) |
| Biblioteca pública, só de leitura | **Falta** |
| Identificador permanente (não depender do nome) | **Existe** (`system_type` com índice único) |

### 3. Categorias de roupas

| Pedido | Estado |
|---|---|
| Camisas, Calças, Sapatos, Jaquetas, Luvas | **Existe** como pontos de roupa: top, bottom, shoes, jacket, gloves |
| Vestidos | **Parcial**: uma peça de cima pode "cobrir" a de baixo (`CoveredSlots`); não há tipo "vestido" |
| Meias, Saias, Camisetas de baixo, Roupa íntima inferior | **Falta** |
| Tatuagens | **Falta**. A pele por região já pinta imagens no corpo e serve de base |
| Máscaras alfa | **Falta**: esconder partes do corpo |
| Camada universal (do LifeVerse, por regiões) | **Falta** |
| Subpastas por categoria dentro de Roupas, aceitando só o tipo certo | **Falta** |

### 4. Menu do botão direito

| Tipo | Existe | Falta |
|---|---|---|
| Pastas | Abrir, Nova subpasta, Colar, Recortar, Renomear, Mover, Excluir | **Copiar pasta**, **Expandir/Recolher**, **Propriedades**, **Organizar por nome/data** |
| Roupas | Vestir (trocar), Adicionar (junto), Tirar, Editar no corpo, Copiar, Duplicar, Renomear, Mover, Excluir, Propriedades | Nada essencial |
| Objetos | Colocar no mundo, Anexar, Substituir, Anexar à HUD, Tirar, Visualizar, Copiar, Renomear, Excluir | **Anexar num ponto escolhido** (hoje vai para a mão direita), **Editar o objeto**, **Abrir conteúdo** de um objeto que não é construção, **Usar** |
| Animações | Tocar só para você, Parar, Copiar, Renomear, Excluir, Propriedades | **Tocar no mundo** (todos veem) |
| Gestos | Executar, Parar, Editar, Duplicar, Renomear, Excluir | **Ativar/Desativar** (gestos ativos, com atalho de chat) |
| Marcos | Teleportar, Favoritar, Renomear, Excluir, Propriedades | **Mostrar no mapa** |
| Texturas | Visualizar, Aplicar no objeto escolhido, Copiar, Renomear, Excluir | **Aplicar no avatar**, **Exportar** (com direito de cópia), **Editar** |
| Materiais | — | **Falta o tipo inteiro** |
| Scripts e notas | Abrir, Editar, Duplicar, Renomear, Excluir | **Compartilhar** direto no menu; hoje é pela janela de detalhes, com ofertas |

### 5. Organização e movimentação

| Pedido | Estado |
|---|---|
| Item ou vários para outra pasta; pastas para pastas; subpastas | **Existe** |
| Impedir pasta dentro de si mesma | **Existe** no servidor (`InventoryOrganizer`) |
| Recortar, copiar e colar | **Parcial**: copiar e recortar vários usa só o primeiro, e pastas só recortam |
| Arrastar para o mundo e para dentro de objetos | **Existe** |
| Arrastar roupa ou objeto **para o avatar** (vestir ou anexar) | **Falta** |
| Arrastar textura para uma superfície | **A conferir** no jogo (a soltura em objetos existe; aplicar na face exata, não sei) |
| **Duas janelas de inventário** e mover entre elas | **Falta**: só há uma janela (`inventory-manager`) |
| Conferir direitos antes | **Existe** no servidor |

### 6. Outfits

| Pedido | Estado |
|---|---|
| Ver o que está vestido (Look atual) | **Existe** |
| Salvar o visual com nome e restaurar | **Existe** como visual salvo, mas fora do inventário e como fotografia, não como links |
| Pasta em Outfits/Aparências com **links** aos itens originais | **Falta**: não há links de inventário |
| Editar ou atualizar um outfit; excluir sem excluir os itens | **Parcial** (visuais salvos podem ser regravados e apagados) |
| Respeitar itens que não podem ser copiados | **Existe** nos direitos; com links isso fica natural |
| **Troca atômica** (não ficar meio vestido) | **A conferir**: hoje o visual é aplicado pela API; preciso ver se é uma transação só |

### 7. Avatar
- Forma, pele, olhos, cabelo, roupas em malha, corpos importados, acessórios, anexos e HUDs: **existem**.
- Compatibilidade por região para corpos importados: **existe** (adaptadores e relatório).
- Salvar forma e pele no inventário e reutilizar: **existe**.
- Tatuagens, máscaras alfa, camada universal e roupas "tradicionais" (pintadas na pele, como no SL): **faltam** (seção 3).

### 8. Permissões
**Existe quase tudo:**
- identificador;
- criador (no ativo) e dono;
- data de criação, tipo e pasta;
- copiar, modificar e transferir, e também revender.

O menu já respeita esses direitos.

**Falta:** uma **data de recebimento** separada da de criação do item.

### 9. Itens recebidos
**Falta.** O histórico de quem deu existe (`ItemTransferHistory`), mas:
- não há a pasta;
- a pessoa não vê o remetente e a data na lista;
- entregas em lote não guardam a estrutura de pastas (as ofertas são de um item por vez).

### 10. Lixeira
- **Existe:** enviar, ver, restaurar, apagar de vez e esvaziar, para itens e pastas, guardando os dados.
- **A conferir:** o que acontece ao restaurar quando a pasta de origem não existe mais.
- **Falta:** avisar sobre links que ficariam quebrados, o que só faz sentido depois que os links existirem.

### 11. Pesquisa e filtros
- **Existe:**
  - busca por nome, descrição e tipo;
  - filtros por tipo, direitos, tamanho, datas, favoritos, sem pasta e uma pasta;
  - ordem por nome, data, atualizado, tamanho, tipo e recentes;
  - páginas.
- **Falta:**
  - busca por **criador**;
  - filtros "recebidos", "usados" e "modificáveis" como botões;
  - os filtros rápidos ("só roupas", "só objetos"…) na janela;
  - manter a **árvore visível** durante a busca.

### 12. Interface
- **Existe:** árvore, busca, menu de contexto, propriedades, contador, mover e redimensionar a janela.
- **Falta:**
  - **indicador de vestido** e **indicador de direitos** em cada linha;
  - **estado de sincronização** visível;
  - painel de propriedades ao lado, sem abrir outra janela;
  - **várias janelas**.
- **Atenção:** o pedido fala em "Glass UI" e no teal #12F2E0, mas a identidade atual do jogo é o tema "Varanda" (areia, mar, argila). Vou **manter a identidade atual**, como o próprio pedido manda, a não ser que você diga o contrário.

### 13. Servidor e banco
- **Existe:**
  - inventário por jogador e sincronização entre sessões;
  - transações, concorrência e identificadores;
  - integridade referencial, páginas e carregamento por pasta;
  - referência ao ativo, sem copiar o arquivo.
- **A conferir:** quanto do inventário passa pelo registro de auditoria. Há chamadas de auditoria no organizador, nos pacotes e na integridade; falta confirmar se cobrem todas as operações.

### 14. Desempenho
- **Existe:** páginas no servidor, pastas carregadas ao abrir e atualização por `inventory_changed`.
- **Falta:**
  - **lista virtualizada**: a árvore cria um elemento por linha, e com milhares de itens isso pesa;
  - cache de miniaturas;
  - atualização incremental: hoje a árvore se redesenha inteira.

## 3. Decisões que dependem de você

1. **Outfits com links.** O pedido manda usar links de inventário.
   - **(A) Recomendado:** criar **links de verdade**.
     - Um item-link aponta para o item original, sem copiar nem o ativo nem o item.
     - A pasta "Aparências" guarda uma subpasta de links por outfit, e "Look atual" vira uma pasta de links, como no SL.
     - Os visuais salvos que já existem são convertidos ou continuam lado a lado.
     - Precisa de **migração de banco**: uma coluna de destino em `inventory.items` e o tipo "link".
   - **(B)** Manter os visuais salvos (fotografias) e só mostrá-los numa pasta "Aparências". Não precisa de banco, mas não segue o pedido.
2. **Tipos de roupa novos.**
   - Meias, saia, camiseta de baixo, roupa íntima e vestido entram como pontos de roupa (dados e servidor).
   - **Tatuagem, máscara alfa e camada universal** mexem no desenho do corpo: camadas por região sobre a pele e regiões escondidas.
   - Proponho uma fase própria, com fotos com GPU, no corpo do jogo e nos corpos importados com adaptador.
3. **Biblioteca pública.** Proponho pastas de uma conta do sistema, só de leitura, de onde se copia para o próprio inventário. Precisa de banco (dono "sistema") e de conteúdo inicial: qual conteúdo você quer nela?
4. **Pastas novas sem tipo equivalente** (Cartões de contato, Álbum de fotos, Configurações):
   - criar os tipos (cartão = perfil de alguém; foto = imagem com data e lugar; configuração = céu e ambiente pessoal);
   - **ou** deixar só as pastas, por enquanto.
5. **Identidade visual:** manter o tema "Varanda" (recomendado) ou mudar o inventário para o teal #12F2E0?
6. **Implantação:** cada fase com banco precisa da sua autorização para a migração e para a implantação da API e da ilha. Nada vai para produção sem você.

## 4. Plano por fases

Cada fase compila, roda todos os testes e documenta (o que existia, o que mudou, arquivos, banco, testes e o que **não** foi verificado). A ordem segue a dependência.

| Fase | Conteúdo | Banco |
|---|---|---|
| **1. Servidor: estrutura** | Pastas novas (Itens recebidos, Materiais, Aparências, Favoritos, Cartões, Álbum, Configurações conforme a decisão 4); itens aceitos vão para Itens recebidos com remetente e data de recebimento; entregas em lote com a estrutura de pastas; restaurar da lixeira com pasta de reserva; busca por criador e filtros recebidos/usados/modificáveis; auditoria em toda operação | Sim (colunas e tipos) |
| **2. Links e outfits** | Item-link; pasta de links "Look atual"; salvar, vestir, substituir, adicionar, atualizar e excluir outfit; troca atômica numa transação só; aviso de links quebrados ao excluir o original; conversão dos visuais salvos | Sim |
| **3. Roupas novas e camadas** | Subpastas de Roupas por categoria; meias, saia, camiseta de baixo, roupa íntima, vestido; tatuagem, máscara alfa e camada universal por região, no corpo do jogo e nos importados | Sim (tipos) |
| **4. Menus completos** | O que falta na tabela da seção 4: copiar pasta, expandir/recolher, propriedades, organizar; anexar num ponto (submenu); tocar animação no mundo; ativar gestos; marco no mapa; textura no avatar e exportar; materiais; compartilhar; copiar e recortar vários | Pouco |
| **5. Arrastar e janelas** | Arrastar para o avatar (vestir ou anexar); textura para a face; duas janelas e mover entre elas; indicadores de vestido, de direitos e de sincronização; painel de propriedades ao lado | Não |
| **6. Desempenho** | Árvore virtualizada; cache de miniaturas; atualização incremental; teste com milhares de itens no PostgreSQL real | Não |
| **7. Biblioteca e testes finais** | Biblioteca pública (decisão 3); os 20 testes do pedido, incluindo dois clientes e o relogar; relatório final | Sim |

**Tamanho:** é um trabalho grande. As fases 2 e 3 são as mais pesadas, porque mexem no avatar e no desenho do corpo. Cada fase leva de uma a várias rodadas como as de hoje, cada uma com autoteste com GPU.

## 5. Nesta etapa
Só leitura e este documento.
- **Arquivo criado:** `docs/inventory-sl/AUDITORIA-2.md`.
- Nenhuma compilação, teste ou mudança de comportamento.
- Os pontos marcados **"A conferir"** serão confirmados no começo da fase que os usa.

## Decisões do dono (9/12/2026)
1. **Outfits com links de verdade.** Cada outfit é uma pasta de links para os itens originais. Precisa de migração de banco; o dono autoriza antes de implantar.
2. **Tatuagem, máscara alfa e camada universal numa fase própria**, com fotos com GPU, depois das pastas, dos links e dos outfits.
3. **Cartões de contato, Álbum de fotos e Configurações como tipos de verdade**, com ações próprias no menu.
4. **Manter o tema "Varanda".**
5. **Ainda em aberto:**
   - o conteúdo da Biblioteca pública: ela nasce vazia, e um administrador a preenche;
   - a autorização para cada migração e cada implantação.
