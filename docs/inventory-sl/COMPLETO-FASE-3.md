# Inventário completo, fase 3: tipos de roupa e camadas da pele (9/12/2026)

Esta fase segue a [auditoria 2](AUDITORIA-2.md). O dono decidiu que tatuagem, alfa e camada universal são uma fase própria, no corpo do jogo e nos importados, com fotos de GPU. **Nada foi commitado nem implantado.**

## 1. O que já existia e foi reaproveitado
- **Os lugares do corpo** (`AvatarRules.Slots`), o catálogo e a validação das roupas próprias (`WearableValidator`). Os tipos novos de roupa são lugares novos nessa mesma lista, não um segundo guarda-roupa.
- **A pele com imagens** (`SkinRules`, `AvatarSkin`):
  - as três regiões do corpo (rosto e cabeça, tronco e braços, pernas e pés);
  - o molde de UV de cada corpo;
  - a verificação de que cada imagem é da pessoa;
  - a rota que entrega as imagens a quem vê o avatar.

  As camadas usam tudo isso.
- **No jogo:**
  - a pele por região em `SkeletalBody`;
  - o esconder da pele debaixo da roupa (`HideUnder`);
  - o download compartilhado das imagens (`SkinPictures`).
- **Os itens de texto do inventário** (`TextItems`): uma camada é um item desses, como já são o gesto e a parte do corpo.
- **As pastas de sistema** (fase 1) e as aparências (fase 2).

## 2. O que é novo

### Tipos de roupa
- **Lugares novos:** camiseta de baixo (`undershirt`), roupa íntima (`underpants`), meias (`socks`) e saia (`skirt`). São opcionais e começam vazios.
- **Roupas próprias:** uma roupa com esqueleto pode ser enviada para qualquer um desses lugares.
- **Vestido:** é uma parte de cima que cobre a parte de baixo, como o `dress_basic` do catálogo. Ele vai para a pasta "Vestidos".

### Subpastas de "Roupas"
- **As 13 subpastas:** Camisetas de baixo, Camisas, Jaquetas, Roupas íntimas, Calças, Saias, Vestidos, Meias, Sapatos, Luvas, Tatuagens, Máscaras alfa e Camadas universais.
- **São pastas de sistema:** não mudam de nome nem de lugar e não podem ser apagadas.
- **Para onde vai uma roupa nova:**
  - para a subpasta do seu tipo, pelo lugar da roupa própria (ou pela categoria, no caso de uma camada);
  - uma peça rígida (chapéu, óculos…) fica em "Roupas".
- **Só o tipo certo entra.** Uma subpasta recusa outro tipo (`wrong_clothing_type`) de qualquer forma:
  - ao mover;
  - ao fazer um link;
  - ao criar um item nela;
  - ao criar uma subpasta dentro dela.
- **Quem já tem pastas** ganha as subpastas na próxima vez que lista as pastas.

### Camadas da pele (tatuagem, máscara alfa, camada universal)
- **Uma camada é um item do inventário.** Ela guarda, por região:
  - uma imagem do inventário, com cor e opacidade;
  - numa máscara alfa, se a região inteira some.

  A imagem é feita para o molde de UV de um corpo, como a pele.
- **Vestir copia a camada para o avatar**, na ordem em que foi posta. Quem vê o avatar recebe as camadas junto com a aparência. Até 10 camadas ao mesmo tempo.
- **Editar uma camada vestida** muda o avatar na hora.
- **Uma camada some do avatar** quando o item é dado, apagado ou vai para a lixeira, na próxima vez que a ilha pede a aparência.
- **As imagens viajam com a camada.** Quem ganha uma tatuagem pode vesti-la com as imagens de quem a fez, como no Second Life. Para criar ou salvar uma camada, a imagem precisa ser de quem salva ou de quem fez o item.
- **A rota de imagens da pele** também entrega as imagens das camadas vestidas por alguém.
- **Aparências:**
  - salvar guarda as camadas vestidas e faz links para elas;
  - vestir uma aparência veste as camadas dela;
  - "Adicionar" põe as camadas da aparência por cima das vestidas, sem repetir nenhuma.

### No jogo
- **Pintura (corpo do jogo e importados):** a tatuagem e a camada universal são pintadas sobre a pele de cada região, numa imagem só deste corpo:
  1. a pele, já na cor dela;
  2. as tatuagens, na ordem em que foram vestidas;
  3. as camadas universais por cima.

  A cor da pele entra na imagem pintada, e o material fica branco. Mudar a cor da pele pinta de novo, sem tingir duas vezes.
- **Máscara alfa:**
  - esconde a região inteira em qualquer corpo;
  - ou esconde os triângulos cujos três cantos caem na parte transparente da imagem;
  - funciona junto com o que a roupa esconde.
- **Corpo diferente:** uma imagem feita para outro corpo não é pintada. Só o "esconder a região inteira" vale em qualquer corpo.
- **Inventário:**
  - o menu de uma camada tem Vestir ou Tirar, e Editar;
  - "Criar" tem Nova tatuagem, Nova máscara alfa e Nova camada universal;
  - "Roupa atual" lista as camadas vestidas, com Tirar;
  - as subpastas de Roupas têm ícone.
- **Editor da camada:** para cada região, a imagem (escolhida no inventário), a cor, a opacidade e, numa máscara alfa, "Esconder esta parte do corpo". A imagem é salva para o corpo que se veste agora.

## 3. Diferenças do viewer do Second Life (de propósito)
- **O Second Life tem 11 regiões por camada;** aqui são as 3 regiões que a pele do LifeVerse já tinha. Mais regiões pediriam um molde de UV novo para o corpo do jogo.
- **A máscara alfa esconde triângulos inteiros**, e não pixel a pixel. Esconder pixel a pixel pediria um shader de recorte que o projeto não tem para a pele. Com triângulos, a borda segue a malha.
- **As subpastas de "Roupas" são criadas para todo mundo e são de sistema.** No Second Life elas não existem: foi o pedido desta fase.
- **Camiseta de baixo, roupa íntima, meias e saia** só têm "nenhuma" no catálogo do jogo. As peças vêm das roupas próprias (GLB com esqueleto). Eles não aparecem no menu rápido de roupas do personagem, que mostra só o catálogo.

## 4. API
- `GET /api/v1/avatar/layers`: as camadas vestidas, em ordem.
- `POST /api/v1/avatar/layers/{itemId}`, com `position` opcional: veste a camada. Vestir de novo uma camada já vestida muda a posição dela.
- `DELETE /api/v1/avatar/layers/{itemId}`: tira a camada.
- `POST /api/v1/inventory/text-items` aceita `kind` igual a `tattoo`, `alpha` ou `universal`. O conteúdo é o JSON de `BodyLayerRules`.
- A resposta do avatar (`GET /users/me/avatar`) e a aparência mandada às ilhas trazem `bodyLayersJson`.
- Códigos de erro novos:
  - `wrong_clothing_type`;
  - `too_many_layers`;
  - `not_a_layer`;
  - `bad_layer_kind`, `bad_region:…`, `hide_only_alpha` e outros erros de conteúdo da camada.

## 5. Banco
A migração **Phase118** só acrescenta a coluna `body_layers_json` (jsonb, padrão `[]`) em `identity.avatar_appearances`. As subpastas de Roupas não precisam de migração: são linhas de pastas criadas quando cada pessoa lista as suas.

O SQL está em [migracao-Phase118.sql](migracao-Phase118.sql). Ela vem depois da Phase116 e da Phase117. **Nenhuma das três foi aplicada em produção.**

## 6. Arquivos
### Novos
- `shared/Avatar/BodyLayerRules.cs`: as regras da camada, iguais na API e no jogo.
- `backend/Modules/Users/BodyLayers.cs`: vestir, tirar, conferir e as rotas.
- `backend/Data/Migrations/…_Phase118BodyLayers.cs` (e `.Designer.cs`) e `docs/inventory-sl/migracao-Phase118.sql`.
- `unity/…/Avatar/SkeletalBody.Layers.cs`: a pintura e a máscara alfa.
- `unity/…/UI/BodyLayerWindow.cs`: o editor da camada.
- **Testes:** `tests/LifeVerse.Api.Tests/BodyLayerTests.cs` e `unity/…/Tests/EditMode/BodyLayerClientTests.cs`.
- As fotos `fase3-*.png` e este relatório.

### Alterados
- **Compartilhado:**
  - `AvatarRules.cs`: lugares novos, os "nenhum" deles e o tipo de roupa;
  - `WearableValidator.cs`: os lugares com esqueleto;
  - `InventoryContextActions.cs`: o menu da camada.
- **API:**
  - `Data/Entities.cs`, `LifeVerseDbContext.cs` e o snapshot;
  - `Inventory/SystemFolders.cs`, `InventoryOrganizer.cs`, `InventoryLinks.cs`, `InventoryOutfits.cs` e `TextItems.cs`;
  - `Users/AvatarSkin.cs`, `AvatarLooks.cs`, `AvatarContracts.cs`, `UserEndpoints.cs` e `AvatarAnimations.cs` (o JSON da aparência);
  - `Platform/PlatformEndpoints.cs`;
  - `Program.cs`.
- **Jogo:**
  - `Avatar/SkeletalBody.cs`, `.Skin.cs` e `.Cover.cs`;
  - `AvatarAppearance.cs`, `PlayerViews.cs` e `AvatarWardrobe.cs`;
  - `UI/InventoryManagerWindow.cs`, `.Tree.cs` e `.Context.cs`;
  - `AvatarStudioWindow.cs` e `CharacterWindow.cs` (os nomes dos lugares);
  - `Server/WorldSyncSelfCheck.cs`.
- **Testes existentes:** `SystemFoldersTests` e `InventoryReceivedTests` contam agora 17 pastas de sistema mais as 13 subpastas de Roupas.

## 7. Verificação
- **API, suíte inteira com PostgreSQL real:** 3.018 de 3.019.
  - O que falhou foi o teste de carga da busca (8.000 coisas, 30 pessoas), que depende do tempo da máquina. Ele passou quando rodado sozinho, como nas fases 1 e 2.
  - `BodyLayerTests`: 10 de 10, incluindo o do PostgreSQL com a migração Phase118.
  - Dois testes antigos que contavam as pastas de sistema foram ajustados para as 13 subpastas novas. Nenhum teste foi desligado.
- **EditMode:** 506 de 508 (os 2 pulados de sempre). Os 4 testes novos conferem:
  - a pintura pixel a pixel contra a regra compartilhada;
  - a máscara alfa por região e pela imagem;
  - a leitura das camadas na aparência;
  - o menu, as palavras e os ícones.
- **Autoteste com GPU (1280×720):** aprovado, com 493 verificações (eram 485). As verificações novas:
  - **Corpo importado:**
    - a tatuagem feita para ele é pintada;
    - a feita para o homem do LifeVerse fica de fora;
    - o alfa esconde a região inteira.
  - **Homem do LifeVerse:**
    - a tatuagem e a camada universal são pintadas no mesmo corpo, sem carregá-lo de novo;
    - a máscara alfa esconde as pernas e o terço transparente da imagem (3.745 de 17.940 triângulos);
    - mudar a cor da pele pinta de novo, com o material branco;
    - tirar as camadas devolve tudo.
  - **Inventário:**
    - o menu da camada vestida tem "Tirar" e "Editar";
    - vestir e tirar chegam à API;
    - o editor abre a máscara, esconde a cabeça e salva;
    - nenhuma palavra sai do lugar.
- **Fotos com GPU:**
  - [o homem do LifeVerse sem camadas](fase3-corpo-sem-camadas.png);
  - [tatuagem em listras azuis no corpo e camada universal em anéis vermelhos na cabeça](fase3-tatuagem-e-universal.png);
  - [máscara alfa: pernas escondidas e parte do braço onde a imagem é transparente](fase3-mascara-alfa.png);
  - [corpo importado pintado pela tatuagem feita para ele](fase3-corpo-importado.png) (o corpo de teste não tem UV, por isso a cor é lisa);
  - [o editor da máscara alfa](fase3-editor-da-camada.png).
- **Correções vistas nas fotos:**
  - o texto de explicação do editor era espremido;
  - "Carregando…" ficava parado quando o avatar não era lido;
  - "Tirar imagem" ficava ativo sem imagem.
- **Uma rodada só com fotos do mundo** (opção `-lifeverse-world-shots`, que tirou as fotos do corpo) parou depois, no botão direito sobre o próprio avatar: o alvo foi um objeto. Essa parte é longe das camadas, e a rodada normal passou nela. Não verifiquei se isso já acontecia antes nesse modo.

**Não verificado:**
- uma sessão real com mouse;
- dois jogadores vendo as camadas um do outro;
- uma imagem real feita no molde de UV do homem do LifeVerse. As fotos usam listras e anéis de teste.
- **Pedacinhos dos pés:** na foto do alfa, sobram pedacinhos dos pés. São prováveis partes do corpo com material de outro nome, que não contam como pele.
- **Produção:** as migrações Phase116, Phase117 e Phase118 não foram aplicadas e a API não foi implantada.
