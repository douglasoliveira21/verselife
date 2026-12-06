# Aparência no estilo Second Life: forma, pele e inventário

Pedido do dono em 5/12/2026. É um sistema de aparência inspirado no Second Life, com:
- **Shape** (forma) e **Skin** (pele) como itens independentes do inventário;
- edição em tempo real;
- funcionamento também em corpos importados.

Este documento cobre a etapa 1 (auditoria) e a etapa 2 (arquitetura). O que foi feito e testado está em `RELATORIO.md`.

## 1. Auditoria: o que já existe

### Corpo e forma
| Peça | Onde | Como é hoje |
|---|---|---|
| Corpo padrão "o homem do LifeVerse" (`lifeverse_man`) | `assets/avatars/lifeverse_man.bin` (GLB, Character Creator), `Avatar/BuiltInBodies.cs` | **73 ossos** (pelve, 3 de coluna, pescoço, cabeça, mandíbula, olhos, dedos, torções). **Nenhum blend shape.** Materiais separados de pele: `Ga_Skin_Head`, `Ga_Skin_Body`, `Ga_Skin_Arm`, `Ga_Skin_Leg`. Um único `GltfImport` é dividido por todas as pessoas, então a malha também. |
| Corpos simples (`human_a`, `human_b`) | `Avatar/AvatarView.cs` | Feitos de primitivas (cápsulas e esferas). |
| Corpo próprio (GLB enviado) | `AvatarStudioWindow` → `/api/v1/users/me/avatar/models`, `SkeletalBody` | Os ossos são reconhecidos pelo nome (`BoneMapper`) e o servidor guarda o mapa (`BoneMapJson`). |
| Controles de forma | `shared/Avatar/AvatarRules.cs` (`BodyRanges`, `FaceRanges`) | **7 de corpo** (altura, ombros, tronco, braços, pernas, cabeça, quadril) e **7 de rosto** (tamanho e distância dos olhos, nariz, boca, mandíbula, sobrancelha, largura da cabeça), em fatores perto de 1. |
| Aplicar a forma num corpo com esqueleto | `SkeletalBody.ApplyShape` | Só **escala de ossos**: pernas e braços esticam, o tronco alarga, a cabeça cresce, altura e ombros escalam o corpo inteiro. **Os 7 controles de rosto e o de quadril não fazem nada no corpo padrão.** |
| Aplicar a forma no corpo simples | `AvatarView.ApplyAppearance` | Escala das primitivas (olhos, nariz, boca, mandíbula, sobrancelha). |

### Pele
- A pele é **só uma cor** (`skinColor`). Num corpo com esqueleto, `SkeletalBody.TintSkin` pinta os materiais cujo nome tem skin, body, face ou head.
- Não há textura de pele, brilho, rugosidade nem regiões.

### Inventário e itens de aparência
- **Partes do corpo já são itens de verdade** (projeto do inventário SL, 2/12/2026). São JSON de texto, na categoria `bodyparts` e na pasta de sistema "Partes do corpo".
- O servidor checa as partes em `backend/Modules/Inventory/TextItems.cs` (`CheckBodyPart`): `shape` (corpo e rosto dentro dos limites), `skin` e `eyes` (cor) e `hair` (estilo e cor).
- `UI/BodyPartWear.cs` veste uma parte: reescreve o avatar com aquela parte e salva por `PUT /api/v1/users/me/avatar`.
- No menu de um item: Vestir, Renomear, Copiar e Apagar (`shared/Items/InventoryContextActions.cs`).

### Persistência e sincronização
- O servidor guarda a aparência em `AvatarAppearance`: `SkinColor`, `BodySettingsJson` e `FaceSettingsJson` (jsonb), entre outros campos. Toda gravação passa por `AvatarRules.CheckSettings`, que **recusa nomes desconhecidos**.
- **Na entrada:** a ilha recebe o JSON da aparência (`AvatarAnimations.AppearanceJsonAsync`) e o repassa a quem está perto. Cada cliente desenha a aparência sozinho (`AvatarAppearance.Parse`).
- **Ao salvar:** a ilha é avisada e todos redesenham. Os controles nunca são enviados um por um.

### Interface
- **Janelas:** `CharacterWindow` (criação, com prévia num palco) e `AvatarStudioWindow` (visuais, corpo próprio, roupas próprias, animações e espelho).
- **Câmera:** o espelho (`Follow.Mirror`) põe a câmera de frente para o avatar.
- **Botão direito no próprio avatar** (`GameApp.ContextItems`, "self"): Meu perfil, Avatar, Gestos, Sentar no chão, Primeira pessoa e Inventário. Não há "Editar forma".
- Tudo é UI Toolkit.

### Roupas
- Roupas com esqueleto são religadas aos ossos do corpo (`AvatarWardrobe`). Por isso **acompanham a escala dos ossos**.
- Acessórios ficam presos a ossos.
- Nenhuma roupa acompanha deformação de malha, porque essa deformação ainda não existe.

## 2. Arquitetura

### Princípios
- **Os dados ficam separados do corpo.** Um Shape é uma lista de valores normalizados, sem saber de prefab nem de corpo. Cada corpo recebe os valores por um **adaptador**, que declara o que consegue mudar.
- **Reaproveitar o que já existe:**
  - os campos `bodySettingsJson` e `faceSettingsJson`, que ganham as chaves novas;
  - os itens `bodyparts` do inventário;
  - `BodyPartWear`;
  - a rota do avatar;
  - a sincronização pela ilha;
  - o espelho.
- **Nada de controle decorativo:** um controle que o corpo atual não consegue aplicar aparece desabilitado, com "sem efeito neste corpo".

### Catálogo de parâmetros (`shared/Avatar/ShapeCatalog.cs`)
- **Grupos, na ordem do Edit Shape do Second Life:** Corpo, Cabeça, Olhos, Orelhas, Nariz, Boca, Queixo e mandíbula, Tronco, Braços e Pernas.
- **Os 14 controles antigos continuam** com as chaves e os fatores de hoje, para não quebrar aparências salvas nem clientes antigos. Eles entram no grupo certo; a tela mostra todos de 0 a 100.
- **Os novos** guardam de 0 a 100, com padrão 50, como no Second Life.
- **Onde ficam salvos:** as chaves novas de corpo vão para `bodySettingsJson` e as de rosto para `faceSettingsJson`. Por isso `BodyRanges` e `FaceRanges` crescem, e o servidor passa a aceitá-las **depois de implantada a API nova**. Um cliente antigo ignora as chaves que não conhece (`ReadSettings`).

### Deformação (`shared/Avatar/ShapeFields.cs` e `Avatar/ShapeDeformer.cs`)
Os efeitos são de dois tipos.

1. **Ossos:**
   - altura, comprimento de pernas, braços, tronco e pescoço;
   - tamanho da cabeça, das mãos e dos pés;
   - largura dos ombros.

   Feito pela escala dos ossos do `SkeletalBody`, como hoje. As roupas com esqueleto acompanham sozinhas, e os pés continuam no chão.
2. **Campos de deformação por região:**
   - gordura, músculo, peito, barriga, pneuzinhos, cintura, quadril, nádegas e culote;
   - espessura de braços, coxas e panturrilhas;
   - todo o rosto: testa, sobrancelha, olhos, orelhas, nariz, boca, queixo e mandíbula.

   **Como uma região é definida:**
   - **Forma:** um elipsoide suave, com o centro preso a um ponto do corpo.
   - **Pontos do corpo:**
     - os ossos;
     - pontos achados na própria malha, como a ponta do nariz (o vértice mais à frente da cabeça), as orelhas (os mais laterais na altura dos olhos) e o topo da cabeça.
   - **Medidas:** na **escala do corpo** (a altura dele) e nos **eixos do corpo** (para cima, da direita para a esquerda, para a frente).
   - **Filtro por ossos:** cada região só alcança os vértices presos aos ossos certos (os pesos do skinning). Assim um braço encostado no quadril não engorda com o quadril.

   **Cálculo:**
   - O campo de cada parâmetro é um vetor por vértice, linear no valor do controle. Ele é calculado **uma vez por malha** e fica em cache.
   - Ao mexer um controle, o vértice vira `base + Σ (valor−padrão) × campo`, só nos vértices que a região alcança.
   - Fica no máximo uma atualização por quadro, sem alocar memória a cada passo.
   - Normais, tangentes, UVs, pesos, materiais e hierarquia não mudam. O `bounds` é recalculado.

**Por pessoa:** a malha é copiada só quando a forma difere do padrão, porque a malha original é dividida entre todos.

**Roupas com esqueleto:** recebem o mesmo campo, calculado nos vértices delas, no espaço do corpo. Por isso alargam junto com o corpo.

**Adaptadores**, cada um com a lista do que consegue aplicar:
| Adaptador | Quando | O que aplica |
|---|---|---|
| Corpo padrão do LifeVerse | `lifeverse_man` | Tudo: ossos e campos, com pontos do rosto calibrados nele. |
| Esqueleto humano (GLB importado) | Corpo próprio com os ossos mínimos reconhecidos | Ossos e campos. Pontos do rosto achados na malha; o que não for achado fica desligado. |
| Blend shapes | O corpo tem blend shapes com nomes conhecidos (fat, muscle, breast, belly…) | Usa o blend shape no lugar do campo daquele parâmetro. |
| Corpo simples | `human_a` e `human_b` (primitivas) | Só os 14 controles antigos. Os outros aparecem como "sem efeito neste corpo". |

O Shape não muda: o mesmo item serve a qualquer corpo, e a conversão é feita pelo adaptador.

### Pele (Skin)
- **Item de pele (versão 2):**
  - cor;
  - brilho/suavidade;
  - texturas por região (rosto e cabeça, parte de cima, parte de baixo), que são imagens do inventário, por id de asset;
  - mapa de normais por região, opcional;
  - o **perfil de UV** para o qual as texturas foram feitas (`lifeverse_man`, ou o id do corpo próprio).
- **Na aparência:** um campo novo, `SkinSettingsJson`. É **uma coluna nova no banco**, então pede migração e implantação da API, com autorização do dono.
- **Aplicação:**
  - Os materiais de pele são achados pelo nome e cada um vai para uma região. No corpo padrão: `Ga_Skin_Head` → rosto; `Body` e `Arm` → parte de cima; `Leg` → parte de baixo.
  - Cada pessoa recebe a própria cópia dos materiais.
  - Olhos, cabelo, roupas e outros materiais não são tocados.
  - **Textura só entra quando o perfil de UV da pele é o do corpo atual.** Senão vale só a cor, com o aviso "estas texturas foram feitas para outro corpo".

### Interface
- **Janela "Aparência"**, nova (`UI/AppearanceEditorWindow.cs`), no lugar do editor de forma:
  - à esquerda, abas Forma, Pele, Cabelo e Olhos;
  - em Forma, os grupos do Second Life e, dentro deles, os controles;
  - cada controle tem número, barra e "padrão";
  - botões: restaurar o grupo, restaurar tudo, desfazer e refazer, Salvar, Salvar como (forma ou pele nova no inventário) e Cancelar;
  - a câmera é o espelho, perto do rosto nos grupos da cabeça e no corpo inteiro nos outros, girando com os botões e com o mouse.
- **Entradas:**
  - Botão direito em si mesmo: Editar aparência, Editar forma, Editar pele, Editar roupa (→ roupas) e Editar corpo (→ corpo próprio).
  - Menu Eu → Aparência…
  - Inventário: numa forma ou pele, Aplicar, Editar (abre o editor e "Salvar" grava no mesmo item), Copiar, Renomear, Apagar e Propriedades.

### Sincronização
- Durante a edição tudo é local: o avatar muda só na própria tela.
- **Ao salvar:**
  - uma gravação da aparência (as mesmas regras do servidor);
  - a ilha é avisada;
  - os outros clientes redesenham com os mesmos campos.
- As texturas vão por id de asset, baixadas uma vez e guardadas em cache.
