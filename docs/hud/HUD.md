# HUDs de objeto (anexos de tela, estilo Second Life)

Um objeto pode ir para a tela da pessoa: um medidor, um painel de botões, um controle remoto. É o objeto de verdade (modelo importado, imagem ou construção com várias peças), desenhado em 3D por cima do jogo, visto só pelo dono. Os scripts dele continuam rodando e ouvem os cliques.

![As oito HUDs](hud-oito-pontos.png)

## 1. Como pôr um objeto na tela

| De onde | Como |
|---|---|
| Do mundo | Botão direito num objeto seu › **Anexar à HUD** › escolher o ponto. O objeto vai para o inventário e de lá para a tela. **Anexar ao avatar** faz o mesmo para a mão direita. |
| Do inventário | Botão direito num item (modelo, construção, objeto, acessório) › **Anexar à HUD** › escolher o ponto. |
| De um script | `attachment.toHud(avatarId, 'TOP_RIGHT')` num objeto do mundo. Só o dono do objeto pode receber, e ele precisa clicar em **Permitir**. |

**Escolher o ponto** (`UI/HudPointPicker.cs`, desde 9/12/2026): a janela mostra um desenho da tela com os oito pontos no lugar real. São os quatro cantos, o meio de cima, o meio de baixo e os dois centros lado a lado.
- Cada botão diz o ponto em duas linhas curtas (por exemplo, "Superior / esquerdo"). O nome inteiro aparece ao passar o mouse.
- Um número vermelho no botão diz quantas HUDs você já tem naquele ponto.
- Antes eram botões de um terço de 300 px, onde "Superior esquerdo" não cabia.

![Escolher o ponto da HUD](hud-escolher-ponto.png)

Limites (os da API, sem mudança): até 8 HUDs ao mesmo tempo, que contam no total de anexos.

## 2. O espaço da HUD (`shared/Avatar/HudLayout.cs`)

A HUD tem o seu próprio espaço, que não é o do mundo:

- **Unidade:** o metro da HUD = 200 pixels da interface. São os pixels da própria interface, então uma tela 4K, uma ultrawide ou uma interface aumentada mantêm o mesmo arranjo.
- **Os 8 pontos de partida:** os quatro cantos, o meio de cima, o meio de baixo, o centro e o segundo centro (logo abaixo do primeiro). Cada ponto é o meio de um quadrado de 160 pixels a 24 pixels da borda.
- **Posição:** X para a direita, Y para cima, a partir do ponto. Uma HUD pode ir até 24 metros da HUD do seu ponto (qualquer lugar de uma tela 8K), inclusive quase toda para fora da tela.
- **Z é a profundidade:** maior fica por cima. Nunca muda o tamanho, porque a projeção é ortográfica.
- **Rotação:** em graus. Z gira na tela, no sentido anti-horário.
- **Escala:** 1 = o objeto cabe em 80% do quadrado do ponto. Vai de 0,05 a 10, igual em todos os eixos ou um por eixo.
- **Quem fica por cima:** a camada maior (−50 a 50), depois a profundidade maior, depois a que foi posta por último.

## 3. Como é desenhada (`unity/.../UI/HudAttachments.cs`)

- As HUDs ficam numa camada só delas (a 29), longe do mundo, sem sombra e sem colisão com nada do mundo.
- Uma câmera ortográfica própria as desenha por cima do quadro do jogo (um `CustomPass` do HDRP depois dos efeitos), com um buffer de profundidade próprio. Por isso:
  - girar a câmera não borra a HUD;
  - a profundidade do mundo não muda;
  - a câmera do jogo nunca desenha essa camada.
- **Três detalhes do HDRP que fazem a HUD aparecer** (sem eles a passagem rodava a cada quadro e não desenhava nada):
  - a câmera da HUD faz a própria seleção de objetos (`Cull`), porque a do jogo não enxerga a camada 29 nem essa altura;
  - o teste de profundidade é forçado para "menor ou igual", porque os materiais opacos desenham a passagem Forward com teste "igual", à espera de uma pré-passagem de profundidade que aqui não existe;
  - os objetos são desenhados **sem luz** (`HDRP/Unlit`), como as HUDs do Second Life: a cor e a imagem aparecem como são, com chuva, de noite ou de dia. Com luz eles saíam quase pretos, porque são desenhados depois da exposição.
- **O que funciona:** geometria, cores, imagens (com repetição e deslocamento), transparência, modelos importados e as suas animações. O carregamento é o mesmo dos anexos do corpo (`AvatarAttachments.BuildAsync`).
- **Materiais:** cada material é trocado por uma cópia sem luz (opaca a 100% e misturada abaixo disso). A cópia acompanha o original a cada quadro, então uma imagem que chega depois ou uma cor mudada por script aparecem na hora. Os materiais do objeto nunca mudam.
- **Imagens das peças:** as peças de uma construção usada como anexo (no corpo ou na tela) não são objetos do mundo, então ninguém "pedia" as imagens delas. Agora elas carregam sempre e ficam na resolução cheia (`WorldObjects.BuildPackage`).
- **Só o dono vê:** o corpo que os outros veem nunca mostra um ponto de HUD, e a posição da HUD não vai para a ilha.

## 4. Mouse e prioridade

1. **As janelas e barras da interface** vêm primeiro.
2. **Depois as HUDs:**
   - cada peça tem a sua caixa de clique;
   - o clique vai para a ilha com a peça, o nome da peça, onde na HUD (0 a 1 a partir do canto superior esquerdo) e o botão;
   - o script ouve `on_hud_clicked`.
3. **Por último o mundo:** onde não há HUD, o clique e a câmera são do mundo.

Áreas que deixam o clique passar:
- **Uma HUD com "Recebe cliques" desligado** deixa o clique passar para o mundo. O editor e o menu ainda a alcançam.
- **Uma HUD oculta** não pega clique nenhum.

## 5. Editor (estilo Second Life) — `UI/HudEditor.cs`

**Como abrir:** botão direito na HUD › **Editar** ou **Propriedades**. Também por **Eu › Editar HUDs** (Alt+Shift+J): nesse modo, um clique em qualquer HUD abre o editor, e cada HUD ganha uma moldura com o nome.

**Alças sobre a HUD:**
- X vermelho para a direita, Y verde para cima, Z azul na diagonal (profundidade).
- **Mover:** M. A seta arrasta no eixo, e arrastar a própria HUD move livre.
- **Girar:** R.
- **Escalar:** E. Proporcional, ou só aquele eixo com "Manter as proporções" desligado.

**Painel:**
- **Os números:** posição, rotação e escala em X, Y e Z.
- **Identificação:** nome e ponto.
- **Aparência e comportamento:** opacidade, camada, "Visível", "Recebe cliques", "Travada" (não move sem querer) e "Minimizada" (fica pequena).

**Botões:**
- **Desfazer e Refazer** (Ctrl+Z e Ctrl+Y).
- **Restaurar posição:** volta ao meio do ponto.
- **Trazer para a tela.**

**O que acontece com as mudanças:**
- Tudo muda na hora.
- **Salvar:** guarda na plataforma (`PATCH /attachments/{id}`, `/{id}/hud` e `/{id}/move`), e os scripts ouvem `on_hud_position_changed` e `on_hud_visibility_changed`.
- **Cancelar** (ou fechar): volta como estava.

## 6. Menu da HUD (botão direito)

**Editar · Desanexar · Ocultar/Mostrar · Inspecionar · Propriedades · Restaurar posição · Remover da HUD**

- **Desanexar:** tira da tela, e o item fica no inventário.
- **Remover da HUD:** leva o objeto para o corpo (mão direita).

**No menu Eu:**
- **Mostrar anexos de tela** (Alt+Shift+H): esconde ou mostra todas.
- **HUDs…:** a lista, com Ocultar, Minimizar, Travar, Editar e Tirar de cada uma; também Recuperar, Modo edição e Ocultar todas.
- **Editar HUDs.**
- **Recuperar HUDs fora da tela:** traz de volta para o alcance as que ficaram fora depois de uma troca de resolução ou de escala, ou que um script empurrou para longe.

## 7. Lua (`scripting/ScriptHost.HudAttachment.cs`)

Os scripts de uma HUD rodam na ilha onde o dono está, só enquanto ele a usa:
- falam a partir da posição dele;
- ouvem o que ele ouve (20 m);
- não guardam estado no objeto do mundo.

| Função | Outro nome | O que faz |
|---|---|---|
| `attachment.toHud(avatarId, ponto)` | `AttachToHUD` | Pede para pôr este objeto do mundo na tela do dono. |
| `attachment.detach()` | `DetachFromHUD` | Tira a HUD da tela. |
| `attachment.setHudPosition(x, y, z)` | `SetHUDPosition` | Move a HUD (metros da HUD, até 24). |
| `attachment.setHudRotation(x, y, z)` | `SetHUDRotation` | Gira a HUD (graus). |
| `attachment.setHudScale(s)` ou `(x, y, z)` | `SetHUDScale` | Muda o tamanho (de 0,05 a 10). |
| `attachment.setHudVisible(v)` | `SetHUDVisible` | Mostra ou esconde. |
| `attachment.setHudInteractive(v)` | `SetHUDInteractive` | Diz se os cliques chegam ao script. |
| `attachment.getHudPosition()` | `GetHUDPosition` | Onde está; também `getHudRotation()` e `getHudScale()`. |
| `attachment.getHudPoint()` | `GetHUDAttachmentPoint` | `TOP_LEFT`, `TOP`, `TOP_RIGHT`, `CENTER`, `CENTER_2`, `BOTTOM_LEFT`, `BOTTOM` ou `BOTTOM_RIGHT`. |
| `attachment.isHud()`, `isHudVisible()`, `getOwner()` | | Se está na tela, se está visível e de quem é. |

**Eventos** (cada um com o outro nome `OnHUD…`):
- `on_hud_attached` (`point`);
- `on_hud_detached` (`reason`);
- `on_hud_clicked` (`part`, `part_name`, `x`, `y`, `button`);
- `on_hud_position_changed` (`point`, `position`, `rotation`, `scale`);
- `on_hud_visibility_changed` (`visible`).

**Segurança (sandbox):**
- Um script só mexe na sua própria HUD.
- **Limites:** até 20 mudanças por segundo e um pedido `toHud` a cada 5 s.
- Os cliques de outra pessoa (ou para a HUD de outra pessoa) são recusados.
- `toHud` só serve ao dono do objeto e precisa do "Permitir" dele.

A referência completa está em [LUA_API.md](../LUA_API.md).

```lua
-- um painel de dois botões (construção com as peças "Ligar" e "Desligar")
function on_hud_attached(e) chat.say('Painel pronto em ' .. e.point) end
function on_hud_clicked(e)
  if e.part_name == 'Ligar' then ligado = true elseif e.part_name == 'Desligar' then ligado = false end
  attachment.setHudScale(ligado and 1.2 or 1)
end
```

## 8. O que é guardado

**Fica com o anexo, na plataforma, sem migração:**
- o ponto, a posição, a rotação e a escala;
- em `settings.hud`: visível, travada, opacidade, camada, minimizada, nome e "recebe cliques".

Tudo volta no próximo login.

**Não é sincronizado com os outros jogadores:** só o dono vê.

## 9. Testes e resultados (8/12/2026)

- **API (.NET):** `HudAttachmentsApiTests` (13) e os anexos que já existiam: 55 aprovados.
- **Lua (.NET):** 416 aprovados. O catálogo agora confere também `seat` e `attachment`. Numa rodada, o teste de tempo `TheEventQueueIsBoundedAndSlowWorkIsSpreadOverTicks` falhou por carga da máquina; sozinho passou 3 de 3, e na rodada seguinte o grupo passou inteiro.
- **Ilha (.NET):** `HudScriptTests` (6), entre eles o que confere que os scripts e o jogo usam os mesmos 8 pontos. Com os de sentar, 17 aprovados.
- **EditMode:** 496 aprovados de 498, 0 falhas (2 pulados, como antes). Os 6 novos de `HudTests`:
  - os pontos em 7 resoluções (até 5120×1440 e 21:9);
  - recuperar fora da tela;
  - as configurações lidas da plataforma;
  - quem fica por cima;
  - os números do editor;
  - os menus.
- **Ilha (.NET), suíte inteira sem nada rodando junto:** 103 de 103 aprovados. Com o jogo rodando ao mesmo tempo, 3 testes de tempo (`LatencyTests` e um de controles de assento) falharam por carga; sozinhos passaram.
- **API (.NET), suíte inteira:** 2929 aprovados, 0 falhas, 55 ignorados (os de PostgreSQL). **Wire:** 33 de 33.
- **Autoteste do jogo compilado com GPU (1280×720):** `world_sync_check result=passed checks=482`. Na parte da HUD:
  - os 8 pontos, os três tipos de conteúdo e a animação;
  - **a imagem do jogo:** com e sem HUD, a cor da tela muda no lugar dela;
  - a HUD de imagem mostra a própria cor (laranja), sem ficar branca;
  - o clique na peça certa (Ligar/Desligar) e a posição dentro dela;
  - o clique que passa por uma HUD que não recebe cliques;
  - mover, girar, escalar, fora da tela e recuperar;
  - camadas, materiais sem luz e transparência;
  - o editor cabe na tela de 720 linhas com "Salvar" à vista, e os botões ficam numa linha só;
  - o menu do botão direito.

  ![As HUDs nos pontos do centro: a construção de duas peças (verde e vermelha), a imagem (laranja) e o chapéu de teste (branco: o arquivo de teste não tem material)](hud-oito-pontos.png)
  ![Camada e transparência: a construção a 40% por cima do chapéu](hud-camadas-transparencia.png)
  ![O editor com as alças X, Y e Z sobre a HUD](hud-editor.png)

  Os pontos de cima e de baixo ficam em parte sob as barras da interface na foto. O autoteste confere todos os 8 pelas posições e pelo clique.

## 10. O que não foi verificado

- **Sem teste manual com mouse:** ninguém arrastou as alças no jogo nem usou o menu de verdade. O autoteste faz isso pelo código.
- **O caminho completo "Pegar → inventário → Anexar à HUD" com a ilha e a API de verdade:** as partes foram testadas cada uma no seu lugar.
- **Implantação:** a API (as rotas `PATCH /attachments/{id}/hud` e `GET /platform/avatars/{id}/hud-scripts`) e o servidor da ilha precisam ser implantados, e é preciso um pacote novo do jogo.
