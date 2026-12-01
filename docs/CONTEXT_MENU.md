# Menu do botão direito (referência Second Life) — auditoria e implementação

Data: 2026-11-30. Cliente Unity (UI Toolkit), servidor de ilha (`unity/UnityIslandServer`) e API (`backend`).

## Como funciona agora

O botão direito (clique curto, sem arrastar) chama `GameApp.ContextItems`, que descobre o que está sob o cursor (você, outra pessoa, um objeto ou o chão) e abre o **anel rápido** (`RadialMenu`). Para objetos, o anel mostra as primeiras sete ações que podem ser usadas agora e **«Mais…»**, que abre o **menu completo** (`GameApp.ClickWorld`) com todas as ações que cabem naquele objeto. As ações que cabem mas não podem ser usadas agora aparecem acinzentadas, com o motivo na dica.

Quais ações cabem é decidido em `shared/Building/ObjectContextActions.cs`, que é C# puro, compartilhado e testado. A decisão parte de quem a pessoa é para o objeto (dona, outra pessoa ou ninguém) e do que os direitos permitem (Copiar, Modificar e Transferir do conjunto inteiro, além de «qualquer um pode copiar», venda, bloqueio contra edição e edição em curso por outra pessoa). **O servidor confere tudo de novo**: o menu só serve para não oferecer o que não pode ser feito.

### Pegar, Pegar cópia, Criar cópia (servidor)

As três operações novas vivem em `backend/Modules/Worlds/BuildOperations.Take.cs` e passam pela ilha como as outras operações de construção. **O cliente só diz quais objetos; o servidor lê os objetos gravados.** Antes, o pacote era montado no cliente e a API recebia os dados prontos.

| Operação | Quem pode | O que acontece |
|---|---|---|
| `take` (Pegar) | só o dono; o objeto não pode estar bloqueado | O conjunto inteiro vira um item do inventário com o nome do objeto (origem `taken`) e sai do mundo. Tudo ou nada, na mesma transação. |
| `take_copy` (Pegar cópia) | o dono, se o objeto pode ser copiado; outra pessoa, só com «qualquer um pode copiar» **e** se o objeto pode ser copiado **e** transferido, e se não houver bloqueio entre as duas | Um item novo e independente no inventário (origem `take_copy` ou `copied`). **O original não muda: nem posição, nem revisão.** Quem copia o objeto de outra pessoa recebe os direitos de próximo dono. |
| `duplicate` (Criar cópia) | só o dono, se o objeto pode ser copiado e se ele pode construir no destino | Uma cópia ao lado (1 m, ou o deslocamento pedido, até 64 m), com o mesmo criador, direitos, materiais, conteúdo, árvore do linkset (num linkset novo) e os **scripts Lua** do objeto. Passa pelos limites da ilha e do lote. |

- Clicar numa peça age sobre o **linkset inteiro**. A árvore (pai e filhos) é mantida na cópia, e uma peça que não pode ser copiada torna o conjunto todo não copiável (são os direitos efetivos, `ObjectRights.EffectiveAsync`).
- As operações que mexem na árvore rodam com o bloqueio da ilha (`Exclusive`). Pegar duas vezes, ou copiar algo que acabou de ser pegado, dá «não encontrado»: nada se duplica nem se perde.
- Propagação na ilha: `take` aparece para todos como remoção, e só quem pegou recebe o item. `take_copy` só é enviado a quem copiou, porque o mundo não mudou. `duplicate` é enviado a todos.
- No cliente, «Salvar no inventário» da janela de construção (`BuildEditor.SavePackage`) e o Ctrl+D (`BuildEditor.Duplicate`) passaram a usar essas operações. Se a janela de inventário estiver aberta, ela recarrega quando o item chega.

## Matriz de auditoria

| Funcionalidade | Situação encontrada | Problema | Ação |
|---|---|---|---|
| Pegar objeto | Existia como «Devolver» feito pelo próprio dono (`return`), no servidor. Na construção, «Salvar e tirar do mundo» salvava pelo cliente e depois apagava. | Eram duas etapas separadas (podia salvar e não apagar). Não pegava o linkset inteiro. Não estava no botão direito. | **Corrigido:** operação `take` no servidor (linkset inteiro, tudo ou nada), no menu e na janela de construção. |
| Pegar cópia | Existia só como «Salvar no inventário» da construção, com o pacote montado **no cliente**. | **Ignorava o direito Copiar do objeto**: um objeto «sem cópia» podia ser guardado e continuar no mundo. Os dados vinham do cliente. Não estava no botão direito. A opção «qualquer um pode copiar» era gravada mas nunca usada. | **Corrigido:** operação `take_copy` no servidor, lendo o objeto gravado, com direitos efetivos, linkset e «qualquer um pode copiar». Agora está no anel e no menu. |
| Criar cópia | Ctrl+D criava objetos novos pelo cliente. | Ignorava o direito Copiar. Perdia o linkset (`GroupId`/pai zerados) e os scripts Lua. Os direitos da cópia eram recalculados como «criação». | **Corrigido:** operação `duplicate` no servidor, com linkset, scripts, criador e direitos. |
| Transferir para o inventário | Pacote de construção (`packages`) e `rez` do servidor existiam e funcionavam. | — | Reutilizado; nenhuma estrutura nova de inventário. |
| Permissões Copy/Modify/Transfer | Já existiam no servidor (`ItemRights`, `ObjectRights`, herança das partes e do linkset, Modificar para mudar, Transferir na venda). | Faltava aplicar ao copiar e duplicar (acima). O menu não mostrava as permissões. | Aplicadas nas três operações. O menu completo e «Inspecionar» mostram as permissões. |
| Menu radial | Já existia (UI Toolkit, páginas de 8, teclas 1–8, setas, Enter, Esc, mantém-se na tela, escala e animação configuráveis). | As opções de objeto eram fixas, iguais para todos os objetos. | O anel do objeto passou a ser contextual (`ObjectContextActions.Quick`), com «Mais…» para o menu completo. |
| Menu completo | Janela «Mais…» com Tocar, Sentar, Zoom, Scripts, Comprar, Pagar e Abrir. | Não dependia do dono nem das permissões. | Passou a listar todas as ações do contexto, acinzentando com motivo, e mostra o dono e as permissões. |
| Menu contextual de avatar | Anel com «Perfil e ações», «Dar zoom» e «Pagar». A janela tem perfil, mensagem, trazer/ir até (teleporte), pedir amizade, bloquear, desbloquear e denunciar. | Mostra «Bloquear» e «Desbloquear» ao mesmo tempo, sem olhar o estado. Faltam remover amizade, seguir, silenciar a pessoa e convidar para grupo no menu. | **Não alterado nesta etapa.** Ver «Pendências». |
| Menu contextual de terreno | Ir até aqui, teleportar, editar terreno, sobre o terreno, gerenciar, construir aqui, olhar, copiar local. | Faltavam voar e marcar localização (o suporte já existia). | **Adicionados** «Voar» e «Marcar localização» (a mesma API de marcos). |
| Menu contextual de inventário | A janela de inventário tem detalhes por item: renomear, mover, copiar, favoritar, vestir, direitos, histórico, lixeira, pastas e arrastar para o mundo. | Não há menu de botão direito nos itens; as ações ficam nos detalhes. | **Não alterado nesta etapa.** Ver «Pendências». |
| Linksets | Já existiam no servidor (vincular/desvincular, árvore validada, reparo ao apagar, histórico do conjunto, venda do conjunto). | Pegar, copiar e duplicar não tratavam o conjunto. | As três operações agem sobre o conjunto inteiro. O menu oferece «Editar conjunto» e «Editar peça», e «Inspecionar» lista as peças. |

## Testes

- `tests/LifeVerse.Api.Tests/TakeAndCopyTests.cs` (20): pegar um objeto próprio, pegar cópia mantendo o original intacto, recolocar a cópia (`rez`), duplicar com criador e direitos, objeto de outra pessoa (não pega, não duplica, copia só com permissão e transferência), bloqueio entre pessoas, No Copy, No Modify, linkset (copiar, duplicar e pegar o conjunto pela peça), scripts duplicados, conteúdo preservado, apagar sem autorização, objeto bloqueado, pegar duas vezes, duas pessoas copiando ao mesmo tempo e nome escolhido.
- `tests/LifeVerse.Api.Tests/ObjectContextActionsTests.cs` (12): cada contexto do item 2 do pedido (próprio, de outra pessoa, público, sem dono, linkset, copiável ou não, transferível ou não, bloqueado, em edição por outra pessoa, gestor do terreno e à venda).
- `tests/LifeVerse.IslandServer.Tests/IslandServerTests.cs` (+3): propagação para os outros jogadores (`take` some para todos e o item vai só para quem pegou; `take_copy` só para quem copiou; `duplicate` para todos).

## Fase 2 (2026-11-30)

### Menu do inventário (novo)

O botão direito num item ou pasta do inventário abre um menu junto ao cursor, com as ações separadas em **Usar**, **Organizar** e **Item**. O teclado começa na primeira ação (Tab navega, Enter executa, Esc fecha). As regras de cada tipo ficam em `shared/Items/InventoryContextActions.cs`. Ele substitui a linha fixa antiga (Vestir, Detalhes, Lixeira), cujo «Vestir» usava o `/equip` legado com o espaço fixo «acessório».

| Tipo | Ações (só as que o item realmente faz) |
|---|---|
| Construções (`packages`) | Colocar no mundo (pelo `rez` do servidor; um item sem cópia sai do inventário), Abrir (ver as peças) |
| Objetos, modelos, roupas, acessórios | Vestir, Substituir, Anexar, Tirar (o sistema de anexos que já existia), Colocar no mundo, Pré-visualizar, Editar (posição no corpo, se pode modificar) |
| Texturas | Visualizar, Aplicar no objeto escolhido no modo Construir |
| Animações, sons | Reproduzir (na pré-visualização) |
| Scripts, notas | Editar, Abrir |
| Todos | Copiar, Recortar, Duplicar, Mover para pasta, Renomear, Favoritos, Propriedades (direitos e histórico), Excluir (vai para a lixeira) |
| Pastas | Abrir, Nova subpasta, Recortar, Colar, Renomear, Mover, Excluir |

- Copiar e Duplicar ficam acinzentados, com o motivo, quando o item não pode ser copiado. Não dá para excluir um item vestido; é preciso tirá-lo antes.
- «Colar» numa pasta faz uma cópia (`/items/{id}/copy` e depois a pasta) ou, se o item foi recortado, move (`/move`).
- **Não aparecem** porque não existem para itens do inventário: tocar uma animação do inventário no próprio avatar, definir animação padrão (as sobreposições valem para as animações do estúdio do avatar, não para itens), volume por som e «Executar» um script fora de um objeto.

### Scripts Lua nos pacotes (corrigido)

- O pacote ganhou o campo opcional `scripts` em cada objeto: nome, código, estado e limites. Pacotes antigos continuam válidos e são gravados exatamente como antes.
- **Pegar**, **Pegar cópia**, **Devolver** e a **compra de cópia** levam os scripts de cada peça. O **Colocar** (`rez`) recria cada script na peça certa do linkset, em nome de quem colocou.
- Segurança: o código de cada script é recompilado. Um script inválido recusa a construção inteira, sem colocar nada. O lote precisa aceitar scripts. Os limites nunca passam dos de um script escrito na hora (10.000 instruções, 256 KB). **Um script em quarentena continua em quarentena.**
- Corrigido no cliente: «Colocar do inventário» de um item copiável recriava os objetos pelo cliente e perdia scripts e direitos. Agora sempre usa o `rez` do servidor.
- A ilha começa a rodar os scripts no ciclo seguinte de sincronização (`ScriptSyncLoopAsync`, alguns segundos).

### Menu de avatar (corrigido e completado)

- Novo endpoint `GET /api/v1/social/relation/{id}`: amizade (nenhuma, amigo, pedido enviado ou recebido), **quem bloqueou quem**, silenciado e seguindo. As regras do menu ficam em `shared/Gameplay/PersonContextActions.cs`.
- Anel: Ver perfil, Enviar mensagem, Dar zoom, Pagar e «Mais…». O menu completo segue a relação real: Adicionar amigo, Aceitar, Cancelar pedido ou Remover amizade; Desbloquear **em vez de** Bloquear (só para quem bloqueou); Remover silêncio em vez de Silenciar; Parar de seguir em vez de Seguir; Oferecer teletransporte; Pedir para ir até; Convidar para grupo (amigos; escolhe entre os seus grupos); Denunciar. Quem bloqueou você não recebe mensagem nem pedido de amizade.
- **Silenciar (novo, todas as camadas):** tabela `social.mutes` e `POST/DELETE/GET /social/mutes`. No cliente, a voz da pessoa é descartada antes de decodificar e as falas dela no chat local não aparecem. A lista é relida ao entrar, então vale em qualquer aparelho e depois de reconectar.
- **Seguir (novo, todas as camadas):** tabela `social.follows` e `POST/DELETE/GET /social/follows`. Ninguém segue a si mesmo, nem alguém dos dois lados de um bloqueio; um bloqueio encerra o seguir. No mundo, enquanto os dois estão na ilha, o avatar anda até cerca de 2 m da pessoa, verificando duas vezes por segundo (o movimento é o normal, sincronizado pela ilha).
- Menu ⋮ › Comunicar › **«Silenciados e seguidos…»**, para ver e desfazer.
- Migração `Phase107SocialMuteFollow`, que só cria as duas tabelas.

### Anexos (já existiam; integrados)

O sistema estava completo antes desta fase: pontos de anexo do esqueleto, limites, posição, giro e escala, trocar de ponto, voltar ao padrão, guardado no servidor, recuperado ao reconectar e sincronizado com os outros jogadores pela ilha (`TellIslandOfAppearance`/`AttachmentLive`). Agora também está no botão direito do inventário (Vestir, Anexar, Substituir, Tirar). O ponto inicial é a mão direita (objetos) ou o peito (roupas e acessórios), e o ajuste fino continua em «Anexos do corpo». Só itens com modelo 3D (`.glb`) podem ser anexados.

### Objetos de outras pessoas

- Comprar: a venda por VC$ 0 aparece como «Pegar grátis (o dono pôs à venda por VC$ 0)». Continua sendo uma venda decidida pelo dono, com registro no razão financeiro, e não uma transferência genérica.
- Receber transferência: é a oferta de item entre pessoas (`/inventory/items/{id}/offers`), que já existia.
- Copiar: só com «qualquer um pode copiar» e se o objeto pode ser copiado e transferido (fase 1).
- Devolver ao dono e excluir: aparecem para quem administra a ilha (lido de `build-limits` ao entrar na ilha). O servidor confere cada caso.

### Terreno

- Anel (página 1): Ir até aqui, **Sentar aqui** (novo: anda e senta no chão), Voar, Teleportar, Editar terreno, Sobre este terreno, Gerenciar terrenos, Copiar local.
- Página 2: Marcar localização, **Informações da região** (novo: a janela da ilha), **Criar objeto aqui** (abre o modo Construir em Criar).
- As ações administrativas continuam sendo conferidas pelo servidor. A dica muda quando a pessoa não administra a ilha.

### Testes da fase 2

- `TakeAndCopyTests` (+6): scripts voltam nas peças certas depois de pegar e colocar; a cópia leva os scripts e o original mantém os seus; devolver e comprar uma cópia levam os scripts; quarentena mantida; pacote com Lua inválido recusado sem colocar nada; pacote sem scripts gravado como antes e mais de 16 scripts por objeto recusado.
- `RelationTests` (6, duas pessoas): amizade e quem bloqueou quem; silenciar e desfazer; não silenciar nem seguir a si mesmo ou quem saiu; seguir visto pelos dois lados e relido como depois de uma reconexão; bloqueio de qualquer lado encerra o seguir; as duas pessoas silenciando e seguindo uma à outra ao mesmo tempo.
- `InventoryAndPersonMenuTests` (8): cada tipo de item mostra só o que faz; sem cópia; pastas; vestido ou não; cada estado da relação.
- `ObjectContextActionsTests` (+1 verificação): venda por VC$ 0.

**Resultados:** API 2.716 aprovados, 0 falhas (49 ignorados, que precisam de PostgreSQL). Unity EditMode 326 aprovados, 0 falhas. Ilha 70 de 70, mais `LatencyTests.SixtyFourPlayersPlayThroughABadNetwork`, que **falha de vez em quando também no commit original sem nenhuma mudança** (1 em 4 rodadas, conferido numa cópia limpa): é instabilidade do teste de rede com perda, não regressão.

## Pendências e limitações técnicas

- **Testes de integração com dois clientes Unity conectados** (anexos vistos pelo outro, seguir andando no mundo, voz silenciada): a autoverificação `WorldSyncSelfCheck` existe, mas precisa da build do cliente e da pilha (API e ilha) rodando; não foi executada nesta sessão. O que foi testado com duas pessoas está no servidor (API e ilha).
- **Inspecionar avatar:** não há dado público sobre o que outra pessoa veste além do perfil, por isso a opção não foi criada (para não ser um botão de fachada).
- **Silenciar no chat** age sobre o chat local da ilha (por nome) e a voz. Mensagens privadas de alguém silenciado continuam chegando; para cortar tudo, existe o bloqueio.
- **Seguir** é um andar automático simples: não desvia de obstáculos além do que `WalkTo` já faz e pausa no modo Construir.
- **Construções de prims não podem ser anexadas** ao corpo (o avatar só mostra modelos 3D).
- **Pastas não são copiadas** (a plataforma não tem cópia de pasta); podem ser recortadas e coladas.
- O protocolo da ilha identifica pessoas só pelo nome. O cliente descobre o id pela busca de pessoas e pelo perfil público; nomes repetidos poderiam confundir. Uma versão nova do protocolo, com o id do usuário em `SpawnPlayerMessage`, resolveria isso.
- **Textos dos menus:** ficam em tabelas (`Labels`) prontas para tradução; o jogo ainda não tem sistema de idiomas.

## Arquivos (fase 2)

- Servidor: `backend/Modules/Inventory/BuildPackageDocument.cs`, `backend/Modules/Worlds/BuildOperations.cs`, `BuildOperations.Take.cs`, `BuildOperations.Sales.cs`, `backend/Modules/Social/RelationEndpoints.cs` (novo), `SocialEndpoints.cs`, `backend/Data/SocialEntities.cs`, `LifeVerseDbContext.cs`, `backend/Data/Migrations/*Phase107SocialMuteFollow*` (novo).
- Compartilhado: `shared/Items/InventoryContextActions.cs` (novo), `shared/Gameplay/PersonContextActions.cs` (novo), `shared/Building/ObjectContextActions.cs`.
- Cliente: `UI/InventoryManagerWindow.cs`, `UI/InventoryManagerWindow.Context.cs` (novo), `UI/GameApp.People.cs` (novo), `UI/GameApp.cs`, `UI/GameApp.ObjectMenu.cs`, `UI/GameApp.Menus.cs`, `UI/BuildEditor.cs`, `UI/ApiUi.cs`, `Audio/VoiceChat.cs`.
- Testes: `tests/LifeVerse.Api.Tests/RelationTests.cs`, `InventoryAndPersonMenuTests.cs` (novos), `TakeAndCopyTests.cs`, `ObjectContextActionsTests.cs`.
