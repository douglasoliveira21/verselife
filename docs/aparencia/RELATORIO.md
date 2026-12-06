# Aparência no estilo Second Life: relatório final

Pedido do dono em 5/12/2026: "Sistema completo de aparência, shape, skin e inventário". A auditoria e a arquitetura estão em `AUDITORIA-E-ARQUITETURA.md`. Este documento diz o que foi feito, como foi testado, os resultados e o que ainda falta.

**Situação:** o código está pronto e testado nesta máquina, **sem commit**.
- **API:** a produção ainda não tem a API nova nem a migração `Phase115AvatarSkin`. Até a implantação, ela recusa:
  - as chaves novas da forma (com `unknown_setting`; o editor diz "a API precisa ser atualizada");
  - o campo `skinSettingsJson`.
- **Ilha:** não muda. O servidor da ilha repassa a aparência sem ler os campos novos.

## 1. O que funciona

### Forma (Shape)
- **Controles:** 65, nos 10 grupos do Edit Shape do Second Life (`shared/Avatar/ShapeCatalog.cs`):
  - Corpo, Cabeça, Olhos, Orelhas, Nariz, Boca;
  - Queixo e mandíbula;
  - Tronco, Braços, Pernas.
- **Todos mudam o corpo**, de três modos:
  - **pelos ossos:** altura, pescoço, tronco, ombros, braços, mãos, pernas, pés, cabeça;
  - **pela superfície:** gordura, barriga, seios, nádegas, nariz, lábios, orelhas, mandíbula…;
  - **pela posição:** distância do chão.
  - Nenhum controle só muda um número.
- **Superfície:**
  - Cada controle vira um campo de deslocamentos por vértice (`shared/Avatar/ShapeFields.cs`).
  - Os campos são calculados uma vez por malha, a partir de marcas achadas no próprio corpo (nariz, olhos, orelhas, queixo, mandíbula…).
  - O cache é compartilhado por quem usa a mesma malha.
  - Quem está na forma padrão usa a malha compartilhada; só quem muda algo ganha uma cópia própria.
- **Roupas:** acompanham a forma. Cada roupa presa ao corpo recebe os mesmos campos, calculados na posição dela.
- **Desempenho:** o primeiro cálculo de todos os campos leva 110 ms. Depois disso, uma mudança custa 1,3 ms (mediana, 5 malhas, todos os 65 controles).

### Pele (Skin)
- **Conteúdo:**
  - cor;
  - brilho, de fosca a brilhante;
  - por região (rosto e cabeça, tronco e braços, pernas e pés), uma imagem e um relevo (normal map) opcional;
  - o perfil de UV para o qual as imagens foram feitas (`shared/Avatar/SkinRules.cs`).
- **Arquivos aceitos:** PNG, JPG e TGA. O TGA é convertido para PNG antes do envio (`shared/Avatar/TgaImage.cs`).
- **Imagens feitas para outro corpo** não aparecem: valem só a cor e o brilho, e o editor avisa.
- **Download:** as imagens descem por uma rota própria (`/api/v1/avatars/skin-pictures/{id}/file`), que só entrega imagens usadas na pele de alguém.

### Itens do inventário
- **Formas e peles** são itens independentes (partes do corpo em texto). Ações:
  - Aplicar, Editar, Copiar, Renomear, Apagar e Propriedades;
  - "Salvar como…" no editor cria um item novo.
- **Forma salva pelo editor:** é **completa** e substitui a forma toda ao ser vestida.
- **Partes antigas:** continuam somando por cima da forma atual, como antes.
- **Pele com imagens:** leva as imagens no item. Vestir uma pele sem imagens tira as imagens; vestir outras partes conserva a pele.

### Editor "Aparência" (`UI/AppearanceEditorWindow.cs`, só UI Toolkit)
- **Páginas:** os 10 grupos, mais Pele, Olhos e cabelo, e **Compatibilidade do corpo**.
- **Cada controle tem:** nome, número de 0 a 100, "padrão", barra e as palavras de cada ponta. Quando o corpo não consegue mostrar o controle, ele fica apagado com "sem efeito neste corpo".
- **Botões:** Desfazer e Refazer (um arraste conta como um passo), Restaurar o grupo, Restaurar tudo, Cancelar, Salvar como… e Salvar.
- **Espelho:** a câmera vai ao rosto, ao tronco, às pernas etc., conforme a página.
- **Edição local:** tudo é visto só na tela da pessoa até salvar.
- **Ao salvar:**
  - primeiro o item, se a pessoa editava um item que pode modificar;
  - depois o avatar;
  - por fim a ilha é avisada e os outros redesenham.
  - Quando o corpo é o mesmo, os outros clientes aplicam a aparência nova **no lugar**, sem recarregar o corpo.
- **Entradas:**
  - botão direito em si mesmo: Editar aparência, Editar forma, Editar pele, Editar roupa, Editar corpo e Compatibilidade do corpo;
  - ⋮ › Eu › Aparência…;
  - ⋮ › Avatar › Editar forma… e Editar pele…;
  - no inventário, Editar numa forma ou numa pele.

### Corpos importados (adaptadores, `shared/Avatar/ShapeAdapters.cs`)

| Adaptador | Quando | O que faz |
|---|---|---|
| Corpo do LifeVerse | o homem padrão | Os 65 controles agem (verificado: 65 de 65). |
| Esqueleto humano (importado) | Corpo próprio com ossos reconhecidos (`BoneMapper`) | Ossos e campos calculados na malha a partir das marcas achadas. O que não é achado fica "sem efeito". |
| Esqueleto humano com blend shapes | O corpo traz blend shapes com nomes conhecidos (Fat, Belly, Breast_Size, Muscular…; 26 controles têm sinônimos) | Para **aumentar**, usa a escultura do artista. Para **diminuir**, usa o campo calculado. |
| Corpo simples | As primitivas `human_a`/`human_b` | Só os controles antigos de proporção. |
| Malha sem esqueleto | Modelo estático | Nada. A página diz isso. |

- **Página "Compatibilidade do corpo"** (o perfil de compatibilidade do corpo em uso), com:
  - o adaptador;
  - quantos controles agem;
  - por controle, se age pelo esqueleto, pela superfície, pelo blend shape ou pela posição;
  - os ossos não encontrados;
  - as partes do rosto e do corpo não localizadas na malha;
  - os blend shapes do corpo.
- **Item reaproveitado:** o mesmo item de forma serve a qualquer corpo; o adaptador decide o que cada corpo mostra.

## 2. Calibração com fotos na GPU (RTX 2060 SUPER)
- **Como fotografar:** o roteiro `Avatar/ShapeShots.cs` fotografa o homem em 10 formas, de frente, de perfil e o rosto:

  `Unity.exe -batchmode -projectPath unity/UnityClient -executeMethod LifeVerse.Unity.EditorTools.EditorChecks.Play -lifeverse-editor-run OUT.log -lifeverse-shape-shots C:\saida\shape`

- **Primeira rodada:** mostrou defeitos reais, corrigidos assim:
  1. **Uma borda em volta do quadril**, como um calção (`forma-cheio-antes.png`).
     - **Causa:** o "inflar" das faixas empurrava a pele também ao longo do eixo, abaixo do osso do quadril. O crescimento proporcional à distância também aprofundava os vincos que o modelo já tem.
     - **Correção:** as faixas agora são uma camada de espessura igual em volta, só perpendicular ao eixo, e as pontas somem ao longo de pelo menos 10 cm.
  2. **Corte na virilha.**
     - **Causa:** barriga, gordura e "pneuzinhos" só alcançavam o tronco.
     - **Correção:** agora chegam ao alto das coxas e somem suavemente.
  3. **Barriga, gordura e pescoço longos demais.** Foram reduzidos: a barriga a 100 avança 5,9 cm, e o pescoço a 100 fica 30% mais longo, não 45%.
- **Fotos de depois:**
  - `forma-cheio-depois.png` e `forma-cheio-frente.png`;
  - `forma-folha.png`, com as 10 formas.
- **Fotos do editor** (1920×1080, sem texto transbordando): `editor-body.png`, `editor-nose.png`, `editor-torso.png`, `editor-skin.png`, `editor-compat.png`.
  - A primeira rodada mostrou botões quebrando palavras ("Salv ar") e o resumo da pele cortado.
  - A janela ficou mais larga, os botões não encolhem mais e os da pele foram para uma linha própria.

## 3. Testes e resultados

| Conjunto | Resultado |
|---|---|
| Unity EditMode, suíte inteira | **463 testes: 461 passaram, 0 falharam, 2 ignorados** (os mesmos `Explicit` de antes) |
| .NET (API e compartilhado), suíte inteira | **2951 testes: 2897 passaram, 0 falharam, 54 ignorados** (os que exigem PostgreSQL) |
| Fotos da forma na GPU | 10 formas, 30 fotos. Compatibilidade do homem: 65/65, nenhum osso nem marca faltando |
| PostgreSQL 18 real (`AvatarSkinPostgresTests`, com `LIFEVERSE_TEST_PG`) | **passou**: a migração Phase115 aplica, a pele volta inteira do jsonb e a busca das imagens acha só a imagem usada |
| Autoteste do mundo no jogo compilado | **passou, 443 verificações** |
| Fotos da interface (`-lifeverse-ui-shots`, 1920×1080) | `event=ui_check result=passed checks=24`. As 5 páginas do editor, sem texto transbordando |

**Testes novos:**
- `ShapeDeformerTests` (7):
  - o homem tem todas as marcas e todo controle o move;
  - a malha compartilhada nunca é tocada;
  - a forma padrão não custa nada;
  - a roupa acompanha;
  - desempenho;
  - **um corpo com blend shape próprio cresce por ele e diminui pelo campo**, e o relatório de compatibilidade o mostra.
- `AppearanceSessionTests` (7): desfazer e refazer, arraste num passo, restaurar, forma completa, abrir uma parte, cancelar.
- `SkinTests` (4):
  - imagem por região e volta à pele original;
  - pele feita para outro corpo;
  - TGA para PNG;
  - pele como parte do corpo.
- `ShapeSystemTests` (14, .NET): regiões, marcas, **sinônimos de blend shapes** e o **relatório de compatibilidade** de um corpo sem mãos e pés, com uma escultura de gordura própria.
- `AvatarSkinTests` (14, .NET):
  - validação;
  - imagens que a pessoa possui ou tem no inventário;
  - download só de imagens em uso;
  - looks com e sem a pele;
  - compartilhamento por código sem a pele.

### Testes A–I do pedido

| Teste | Situação |
|---|---|
| A — Shape padrão | Coberto por testes: mudar todos os grupos, salvar como item completo, vestir de novo (`AppearanceSessionTests`, `ShapeDeformerTests`). **Não feito ao vivo contra a API**, que ainda não tem as chaves novas. |
| B — Skin padrão | Coberto por testes (`SkinTests`, `AvatarSkinTests`): imagens por região, salvar como item, vestir de novo. Não feito ao vivo. |
| C — Inventário e persistência | O servidor guarda os itens e a aparência (testes da API). **Não verificado reiniciando o jogo contra um servidor real.** |
| D — Mesh importado | Testado com o homem recebendo um blend shape de "corpo importado" e com o relatório de um corpo sem mãos e pés. **Nenhum GLB humanoide de terceiros foi testado**: não declaro compatibilidade com corpos que não vi. |
| E — Skin em mesh | A regra de perfil de UV (`model:{id}`) está testada. **Não testado num corpo importado real.** |
| F — Compatibilidade | A página e o relatório estão testados (homem 65/65; corpo sem mãos e pés; corpo sem esqueleto). |
| G — Roupas | Testado: a roupa presa ao corpo recebe a forma (`ShapeDeformerTests`). |
| H — Multiplayer | Código pronto (os outros redesenham no lugar ao saber da mudança). **Não verificado com dois jogadores**: depende da API implantada. |
| I — Reutilização | O item completo serve a qualquer corpo pelo adaptador. Testado em partes; não ao vivo. |

### Autoteste do mundo
- A verificação no editor em modo batch não serve: os cliques simulados do menu do chão não chegam ao jogo sem janela.
- No jogo compilado com este código (`Builds/Windows`, 1280×720 em janela), em 5/12/2026: **`event=world_sync_check result=passed checks=443`**.
- **Fora deste trabalho:** a verificação de interface a 1280×720 falha numa checagem do tutorial (página 0 não cabe no cartão). Nada aqui toca o tutorial; está em `FALTA_FAZER.md`.

## 4. Limites conhecidos (honestos)
- **Normais:**
  - As normais do corpo não são recalculadas quando a forma muda, para não abrir costuras de UV.
  - Em valores extremos, a luz sobre a barriga ou o quadril muito deformados fica um pouco diferente da forma (manchas mais escuras nas fotos "cheio").
- **Extremos ainda fortes:** com vários controles no máximo juntos, a forma fica exagerada ("cheio" de perfil). Os controles isolados ficam plausíveis. Ajuste fino cabe à avaliação do dono nas fotos.
- **Corpos importados:** só foram vistos em teste os casos acima. Um corpo com proporções muito diferentes pode ter marcas do rosto mal achadas; a página de compatibilidade mostra o que faltou.
- **Pele:**
  - Imagens só entram num corpo com esqueleto e no perfil de UV para o qual foram feitas.
  - O corpo simples mostra só a cor.
- **Produção:** até a implantação da API e da migração, salvar com as chaves novas ou com pele de imagens dá erro, explicado na tela.

## 5. O que o dono precisa fazer
1. Autorizar a migração `20261206001953_Phase115AvatarSkin`: uma coluna `identity.avatar_appearances.skin_settings_json`, jsonb, padrão `{}`.
2. Autorizar a implantação da API nova.
3. Depois disso: verificação ao vivo com duas contas (testes A, B, C, H e I).

## 6. Arquivos

### Novos
- **Compartilhado:**
  - `shared/Avatar/ShapeCatalog.cs`
  - `shared/Avatar/ShapeFields.cs`
  - `shared/Avatar/ShapeAdapters.cs`
  - `shared/Avatar/SkinRules.cs`
  - `shared/Avatar/TgaImage.cs`
- **Unity:**
  - `Avatar/ShapeDeformer.cs`
  - `Avatar/SkeletalBody.Skin.cs`
  - `Avatar/ShapeShots.cs`
  - `UI/AppearanceSession.cs`
  - `UI/AppearanceEditorWindow.cs`
  - Testes: `Tests/EditMode/ShapeDeformerTests.cs`, `AppearanceSessionTests.cs`, `SkinTests.cs`
- **API:**
  - `backend/Modules/Users/AvatarSkin.cs`
  - migração `backend/Data/Migrations/20261206001953_Phase115AvatarSkin*.cs`
  - Testes: `tests/LifeVerse.Api.Tests/AvatarSkinTests.cs`, `ShapeSystemTests.cs`

### Alterados
- **Compartilhado:** `shared/Avatar/AvatarRules.cs` (faixas das chaves novas), `shared/Items/InventoryContextActions.cs` (Editar nas partes do corpo).
- **Unity, avatar:**
  - `Avatar/SkeletalBody.cs`: controles de osso e pontos de repouso.
  - `SkeletalBody.Cover.cs`
  - `AvatarAppearance.cs`
  - `AvatarWardrobe.cs`
  - `PlayerViews.cs`: redesenho no lugar e pele.
  - `FollowCamera.cs`: espelho.
- **Unity, interface:**
  - `UI/GameApp.cs` e `GameApp.Menus.cs`: entradas.
  - `ApiUi.cs`
  - `BodyPartWear.cs`
  - `CharacterWindow.cs`
  - `FilePicker.cs`: TGA.
  - `InventoryManagerWindow.Context.cs`
  - `SectionWindow.cs`: ícones.
  - `UiPreview.cs`: fotos do editor.
  - `Theme.uss`
- **API:**
  - `backend/Data/Entities.cs`
  - `LifeVerseDbContext.cs`
  - snapshot da migração
  - `Modules/Users/AvatarContracts.cs`
  - `UserEndpoints.cs`
  - `AvatarAnimations.cs`
  - `AvatarLooks.cs`
  - `Modules/Inventory/TextItems.cs`
