# Inventário completo, fase 7: biblioteca e testes finais (10/12/2026)

Esta fase segue a [auditoria 2](AUDITORIA-2.md), linha 7 do plano: a biblioteca pública (decisão 3 do dono), os 20 testes do pedido e o relatório final ([RELATORIO-FINAL-COMPLETO.md](RELATORIO-FINAL-COMPLETO.md)).

**Nada foi commitado nem implantado. A migração Phase120 está pronta e não foi aplicada.**

## 1. Biblioteca pública

O dono decidiu que a biblioteca é pública e só de leitura, e que ela começa vazia. Um administrador a enche. Quem quiser um item copia para o próprio inventário, como na biblioteca do Second Life.

### Como funciona
- **Dados:** duas tabelas novas.
  - `inventory.library_folders`: pastas, que podem ter subpastas.
  - `inventory.library_entries`: cada item aponta para um asset e guarda o nome mostrado e os direitos da cópia (o que o dono da cópia pode fazer e o que o próximo dono pode).
  - Ninguém é dono de uma entrada. Tirar um item põe a data em `deleted_at` e não apaga a linha.
- **Sem conta "sistema":** a auditoria falava de um dono "sistema", mas não foi preciso criar essa conta. A biblioteca não é o inventário de ninguém: são tabelas à parte, lidas por todos.
- **Quem pode pôr itens:** só administradores (a mesma checagem do painel, com o código MFA). Cada um põe **só os próprios assets**: a biblioteca nunca distribui o trabalho de outra pessoa.
  - O direito de copiar é obrigatório.
  - O direito do próximo dono nunca passa do direito de quem copia.
- **Copiar:** cria um item comum da pessoa, que aponta para o **mesmo asset** (o arquivo nunca é duplicado), com `origin = "library"`.
  - O item vai para a pasta marcada, se for da pessoa e aceitar aquele tipo (subpastas de Roupas só aceitam o próprio tipo de roupa, como no resto do inventário).
  - Sem pasta marcada, vai para a pasta de sistema do tipo dele (quando o interruptor `Inventory:SystemFolders` estiver ligado).
  - Copiar de novo cria outra cópia. A cópia não entra em "Itens recebidos", porque ninguém a deu.
  - Cada cópia fica no histórico de donos (`reason = "library"`) e na auditoria (`library_copy`).
- **Baixar o arquivo:** o download de asset passou a aceitar quem lê pela biblioteca:
  - qualquer pessoa, enquanto o item está na biblioteca;
  - quem tem uma cópia, mesmo depois que o item sai da biblioteca.
- **Tirar da biblioteca:** um item ou uma pasta inteira saem para todos, mas as cópias já feitas continuam com as pessoas.

### Rotas
- **Jogadores (precisam de login):**
  - `GET /api/v1/inventory/library`: as pastas, com quantos itens tem cada uma, e quantos itens estão no topo.
  - `GET /api/v1/inventory/library/items?folderId=&page=&pageSize=`: até 100 itens por página, por nome, com o tipo, o tipo de arquivo, o tamanho e os direitos.
  - `POST /api/v1/inventory/library/{entryId}/copy` com `{ folderId? }`: devolve o item novo e avisa as outras janelas da pessoa (`inventory_changed`).
- **Administração (login, conta na lista de administradores e o código MFA):**
  - `GET /api/v1/admin/library`: tudo da biblioteca, mais os assets do próprio administrador.
  - `POST|PATCH|DELETE /api/v1/admin/library/folders[/{id}]`: criar, renomear, mover (sem ciclo) e tirar pastas.
  - `POST|PATCH|DELETE /api/v1/admin/library/entries[/{id}]`: pôr, editar e tirar itens.

### No painel (web)
- Nova página **Administração → Biblioteca** (`web/panel/public/js/admin/library.js`):
  - criar, renomear, mover e tirar pastas;
  - pôr um arquivo seu numa pasta, com nome e direitos;
  - editar e tirar itens.
- Os arquivos são enviados pelo jogo, como qualquer upload, e aparecem na lista do administrador.

### No jogo
- **«Biblioteca» fica no pé da árvore de "Meu inventário"**, depois de tudo da pessoa, como no Second Life (`UI/InventoryManagerWindow.Library.cs`).
  - Abre as pastas e os itens. Os itens vêm em páginas de 100, e a próxima chega sozinha.
  - Cada item diz "biblioteca", o tipo e os direitos que faltam.
  - Cada item tem o botão **«Copiar»** (ou duplo clique), que copia para a pasta marcada ou para a pasta do tipo dele.
- **Só leitura:** as linhas da biblioteca não se renomeiam, não se apagam, não se arrastam e não entram no Ctrl+A. São de outro tipo de linha, que nenhuma dessas ações aceita.
- Com a biblioteca vazia, ela diz "A biblioteca está vazia por enquanto.". Num servidor sem a rota, não aparece nada embaixo dela.
- Foto: [fase7-biblioteca.png](fase7-biblioteca.png).

### Migração Phase120
- **O que faz:** cria as duas tabelas e três índices. Só acrescenta, não muda nada que já existe.
- **SQL:** [migracao-Phase120.sql](migracao-Phase120.sql), idempotente.
- **Não aplicada.** O dono autoriza e aplica, depois das Phase116 a 119.

## 2. Os 20 testes do pedido

Os testes vêm das fases 1 a 7 e foram rodados de novo nesta fase, na suíte inteira.

| # | Pedido | Onde está testado |
|---|---|---|
| 1 | Criação automática das pastas | `SystemFoldersTests` (memória e PostgreSQL); `InventoryFullPostgresTests` (dois clientes ao mesmo tempo não criam a pasta de sistema duas vezes) |
| 2 | Criação de subpastas | `InventoryOrganizerTests`, `InventoryPostgresTests`; `InventoryFullPostgresTests` (20 subpastas criadas enquanto outro cliente trabalha) |
| 3 | Renomeação | `InventoryOrganizerTests`; `InventoryFullPostgresTests`; autoteste (F2) |
| 4 | Movimentação | `InventoryOrganizerTests`, `InventoryFinalPostgresTests` (caos com 8 trabalhadores); autoteste (arrastar entre janelas) |
| 5 | Copiar e colar | `InventoryMenuPhase4Tests` (copiar pasta), `InventoryFullPostgresTests`; EditMode `InventoryTreeTests`; autoteste |
| 6 | Menu de botão direito por categoria | `InventoryAndPersonMenuTests`, `InventoryMenuPhase4Tests`; EditMode `InventoryMenuClientTests`; autoteste com fotos |
| 7 | Vestir e retirar roupas | `AvatarInventoryTests`, `BodyLayerTests`; autoteste (Roupa atual, «Tirar») |
| 8 | Anexar e desanexar objetos | `AvatarAttachmentsTests`, `HudAttachmentsApiTests`; autoteste (soltar no avatar) |
| 9 | Trocar outfits | `InventoryOutfitTests` (inclui PostgreSQL) |
| 10 | Salvar e restaurar aparência | `AvatarLooksTests`, `AvatarLooksFullTests`, EditMode `AppearanceSessionTests` |
| 11 | Links para itens originais | `InventoryOutfitTests`, `InventoryFullPostgresTests` (links criados durante movimentos de outro cliente; nenhum quebrado por engano) |
| 12 | Permissões | `ItemRightsTests`, `ItemRightsExploitTests`, `ItemRightsChaosTests`, `ItemRightsPostgresTests`; `InventoryLibraryTests` (só assets próprios, cópia obrigatória, próximo dono) |
| 13 | Recebimento de itens | `InventoryReceivedTests` (inclui PostgreSQL); `InventoryFullPostgresTests` (presente aceito durante o trabalho dos dois clientes) |
| 14 | Restauração da lixeira | `InventoryPostgresTests`, `InventoryFinalPostgresTests`; `InventoryFullPostgresTests` |
| 15 | Pesquisa | `SearchPostgresTests`, `InventoryScalePostgresTests` (busca em 5.000 itens) |
| 16 | Filtros | `InventoryOrganizerTests`, `InventoryScalePostgresTests` (sem pasta, recentes, por nome); EditMode `InventoryTreeTests` |
| 17 | Sincronização após relogar | `InventoryFinalPostgresTests` (reinício); **novo** `InventoryFullPostgresTests`: o que os dois clientes veem é igual entre si e igual depois de relogar (conexões zeradas) |
| 18 | Inventários com milhares de itens | `InventoryScalePostgresTests` (5.000 itens); autoteste (pasta de 2.500 itens com 12 elementos de linha) |
| 19 | Compatibilidade com corpos importados | `BodyLayerTests`, EditMode `BodyLayerClientTests`; autoteste (corpo importado) |
| 20 | Operações simultâneas | `InventoryFinalPostgresTests` (caos), **novo** `InventoryFullPostgresTests` (dois clientes da mesma pessoa; quatro clientes copiando da biblioteca ao mesmo tempo: 40 cópias, nenhuma perdida, verificação de integridade limpa) |

### Novos nesta fase
- **`InventoryLibraryTests` (9, em memória):**
  - começa vazia;
  - só assets do próprio administrador, com o direito de cópia obrigatório;
  - a cópia vai para a pasta de sistema do tipo, com os direitos certos e a origem "library", sem duplicar o arquivo;
  - copiar numa pasta confere o dono e o tipo;
  - pastas: criar, nome repetido, ciclo, mover, tirar com o conteúdo, e as cópias ficam;
  - editar e tirar itens;
  - quem pode ler o arquivo;
  - páginas de 100;
  - a cópia avisa as outras janelas.
- **`InventoryFullPostgresTests` (2, PostgreSQL real):**
  - a biblioteca no PostgreSQL, com quatro clientes copiando ao mesmo tempo;
  - dois clientes da mesma pessoa trabalhando juntos (subpastas, mover, renomear, lixeira e restaurar, de um lado; links, copiar pasta e receber um presente, do outro). Depois, os dois veem o mesmo inventário e o relogar não muda nada.
- **Autoteste do jogo:**
  - a Biblioteca no pé da árvore;
  - abrir as pastas;
  - «Copiar» em cada item;
  - Delete sobre um item da biblioteca não manda nada ao servidor;
  - copiar chega à API e é confirmado;
  - foto.

## 3. Verificado
- **API, suíte inteira com PostgreSQL real:** 3.045 testes, 3.044 aprovados.
  - A única falha é o teste de carga da busca (`SearchPostgresTests.EightThousand…`), sensível à carga da suíte, como nas fases anteriores. **Passou sozinho.**
  - Os 11 testes novos passaram.
- **Ilha:** 103/104 em duas rodadas seguidas.
  - A falha é a de sempre: o teste de 64 jogadores numa rede ruim às vezes perde uma mensagem de chat. Ele falhou também sozinho, e já está anotado em FALTA_FAZER.
  - Na primeira rodada, junto com a Unity, também falhou "pegar e jogar um objeto". Ele passou sozinho 3 de 3 e passou nas rodadas seguintes.
  - Nada da ilha mudou nesta fase.
- **EditMode da Unity:** 524 testes, 522 aprovados, 2 pulados, nenhuma falha.
- **Autoteste com GPU:** passou com 508 verificações e fotos, num executável gerado só para o teste. O pacote 0.9.15 não foi refeito.
- Nenhum banco de teste ficou para trás; o papel temporário do PostgreSQL foi apagado.

## 4. Falta
- **Com autorização do dono:**
  - aplicar as migrações Phase116 a Phase120;
  - implantar a API e o painel;
  - implantar a ilha e publicar o cliente juntos (protocolo 14).
- **Depois de implantar:** encher a biblioteca pelo painel. Ela começa vazia, de propósito.
- **Ver numa tela, com mouse:** a biblioteca numa sessão real.
- **Não feito:** arrastar um item da biblioteca para uma pasta. Hoje copia-se com «Copiar» ou duplo clique, para a pasta marcada.
