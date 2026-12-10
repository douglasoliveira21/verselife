# Inventário completo, fase 2: links e aparências (9/12/2026)

Esta fase segue a [auditoria 2](AUDITORIA-2.md) e a decisão do dono de fazer as aparências (outfits) com links de verdade. **Nada foi commitado nem implantado.**

## 1. O que já existia e foi reaproveitado
- Os visuais salvos do avatar (`AvatarLooks`): eles guardam a aparência inteira e já vestem tudo numa gravação só. Cada aparência nova é um visual salvo, então não existe um segundo guarda-roupa.
- O que o corpo veste (`EquippedItem`, `AvatarWearable`, `AvatarAttachment`) e a volta dos objetos (`AvatarAttachments.RestoreAsync`), que pula o que a pessoa não tem mais.
- As pastas, a lixeira e o mover do inventário (`InventoryOrganizer`), com a trava por pessoa.
- A pasta de sistema "Aparências", criada na fase 1.
- A árvore "Meu inventário", o menu do botão direito, o arrastar e os atalhos do teclado.

## 2. O que é novo

### Links
- Um link é um nome numa pasta que aponta para um item da mesma pessoa, como no viewer do Second Life. Ele não copia nada.
- **Os links ficam numa tabela própria (`inventory.links`), não na tabela de itens.** Cerca de 20 verificações do servidor perguntam "esta pessoa tem um item deste arquivo?". Se o link fosse um item, ele daria direitos sobre algo que a pessoa deu ou vendeu. Separado, um link nunca conta como ter o item.
- Um link só aponta para um item próprio, ativo e fora da lixeira; nunca para outro link.
- **Link quebrado:** quando o original é dado, vendido, usado ou vai para a lixeira. Se o original volta da lixeira, o link volta a funcionar.
- Apagar um link nunca mexe no original.
- Os links vão para a lixeira com a pasta deles, voltam com ela e somem quando ela é apagada de vez.
- **Antes de excluir um item com links**, o jogo pergunta quantos links ficariam quebrados e em quais aparências, como o viewer faz.

### Aparências
- Uma aparência é uma pasta dentro de "Aparências" com links para as peças e os objetos vestidos, ligada a um visual salvo que guarda o resto (corpo, pele, forma, cabelo, olhos, animações).
- **Salvar:** cria o visual salvo e a pasta de links numa vez só.
- **Vestir (substituir):** veste a aparência inteira.
- **Adicionar:** põe as peças e os objetos da aparência por cima do que se veste. Uma peça troca a do mesmo lugar; o corpo, a pele, o cabelo e os olhos ficam como estão.
- As duas passam pelas mesmas verificações de qualquer aparência e gravam tudo de uma vez: o avatar nunca fica meio vestido. O que não volta (peças que a pessoa não tem mais) é dito na tela.
- **Atualizar:** a aparência passa a ser o que se veste agora; os links são refeitos.
- **Nomes e exclusão andam juntos:** renomear a pasta renomeia o visual, e o contrário também. Apagar o visual no estúdio manda a pasta para a lixeira como pasta comum de links. Apagar a pasta de vez apaga o visual. As peças nunca são apagadas.
- **Os visuais salvos antes desta fase** ganham a pasta e os links na primeira vez que as aparências são listadas.

### No jogo
- A árvore mostra os links de cada pasta, com o ícone de link (ou de link quebrado, dizendo "link quebrado").
- Clique duplo num link faz com o original o que um clique duplo faria.
- **Menu do link:** usar o original, mostrar o original na árvore, recortar, mover, renomear e apagar.
- **Menu da aparência:** vestir, adicionar e atualizar. O menu de "Aparências" tem "Salvar a roupa atual como aparência…".
- Uma pasta oferece "Colar como link" quando há um item copiado ou recortado.
- Os links podem ser arrastados para outra pasta ou para a lixeira (o que os apaga).
- A linha da pasta diz quantos itens e links tem, e "aparência" quando é uma.
- "Roupa atual" lista as aparências salvas com Vestir, Adicionar e Apagar.

## 3. Diferenças do viewer do Second Life (de propósito)
- **"Roupa atual" continua calculada pelo avatar**, e não é uma pasta de links. O que o corpo veste já está gravado no avatar; uma segunda cópia em links poderia discordar dele.
- **Um link não pode ser dado a outra pessoa**, como no Second Life.
- **Um link não pode ser copiado**: para ter dois, cola-se o original como link duas vezes.

## 4. API
- `GET /api/v1/inventory/links?folderId=` (ou `all=true`), `POST /links`, `PATCH /links/{id}`, `DELETE /links/{id}`.
- `GET /api/v1/inventory/items/{id}/links`: quantos links apontam para o item e em que aparências.
- `POST /api/v1/inventory/move` aceita `linkIds`.
- `GET /api/v1/inventory/folders` devolve `lookId` e `linkCount`.
- `GET /api/v1/inventory/outfits`, `GET /outfits/current`, `POST /outfits`, `PUT /outfits/{folderId}`, `POST /outfits/{folderId}/wear` com `mode` igual a `replace` ou `add`.

## 5. Banco
A migração **Phase117** só acrescenta:
- a coluna `look_id` em `inventory.folders` e um índice;
- a tabela `inventory.links`, com dois índices.

Nada existente muda. O SQL está em [migracao-Phase117.sql](migracao-Phase117.sql). Ela vem depois da Phase116, que também ainda não foi aplicada. **Nenhuma das duas foi aplicada em produção.**

## 6. Arquivos
### Novos
- `backend/Modules/Inventory/InventoryLinks.cs` e `InventoryOutfits.cs`.
- `backend/Data/Migrations/20261209182103_Phase117InventoryLinks.cs` (e `.Designer.cs`).
- `docs/inventory-sl/migracao-Phase117.sql`.
- `tests/LifeVerse.Api.Tests/InventoryOutfitTests.cs`.
- Este relatório.

### Alterados
- **API:** `Data/Entities.cs`, `Data/ItemEntities.cs`, `Data/LifeVerseDbContext.cs` e o snapshot; `Modules/Inventory/InventoryOrganizer.cs` e `InventoryEndpoints.cs`; `Modules/Users/AvatarLooks.cs`; `Program.cs`.
- **Compartilhado:** `shared/Items/InventoryContextActions.cs` (ações de link e de aparência).
- **Jogo:** `UI/InventoryManagerWindow.cs`, `.Tree.cs`, `.Context.cs`, `.Drag.cs` e `.Keys.cs`; `Server/WorldSyncSelfCheck.cs`.
- **Testes:** `Tests/EditMode/InventoryTreeTests.cs`.
- **Correções fora do inventário de links:** `Modules/Assets/AssetEndpoints.cs` (restaurar e mudar de pasta sob a trava por pessoa) e `UI/SectionWindow.cs` (as linhas de resumo e de aviso não encolhem mais quando a lista é longa).

## 7. Verificação
- **API, suíte inteira com PostgreSQL real:** 3.008 de 3.009. O que falhou foi o teste de carga da busca (8.000 coisas, 30 pessoas), que depende do tempo da máquina; ele passou quando rodado sozinho, como na fase 1.
  - Na primeira rodada, o teste de estresse do inventário (8 pessoas ao mesmo tempo) achou uma corrida antiga: restaurar um item podia devolvê-lo para dentro de uma pasta que acabara de ir para a lixeira. Corrigido (ver Fase 9 em `docs/INVENTORY.md`); na rodada seguinte ele passou, e passou 3 vezes sozinho.
  - `InventoryOutfitTests`: 12 de 12, incluindo o do PostgreSQL com a migração Phase117.
- **EditMode:** 502 de 504 (os 2 pulados de sempre).
- **Autoteste com GPU (1280×720):** 485 verificações aprovadas. Fotos:
  - [links numa pasta e o menu de um link quebrado](fase2-ui-inventory-links.png);
  - [menu de uma aparência](fase2-ui-inventory-outfit-menu.png);
  - [aviso antes de excluir um item com links](fase2-ui-inventory-delete-links.png);
  - [a árvore com links e a aparência](fase2-ui-inventory-tree.png).
- **Correções vistas nas fotos:** no link quebrado, a ação principal desligada aparecia com a cor de destaque; agora fica cinza. "Vestir (substituir a roupa atual)" quebrava em duas linhas; agora é "Vestir", com a explicação na dica.

**Não verificado:**
- uma sessão real com mouse;
- dois jogadores (um link que quebra quando o item é dado a outra pessoa foi conferido só nos testes da API);
- produção: as migrações Phase116 e Phase117 não foram aplicadas e a API não foi implantada.
