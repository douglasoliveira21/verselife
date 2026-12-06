# Câmera livre com ALT (inspeção no estilo Second Life)

Pedido de 6/12/2026. Este documento traz a auditoria, o plano, os conflitos de teclas, o que foi feito, os testes e as diferenças em relação ao Second Life.

## 1. Auditoria: o que já existia

**Uma câmera só.** `Avatar/FollowCamera.cs` cuida de tudo:
- a terceira pessoa atrás do avatar;
- a primeira pessoa (V);
- a câmera solta (ALT + V);
- o foco por duplo clique;
- a "câmera livre" herdada do cliente Godot.

**A câmera livre herdada** só funcionava com clique:
- ALT + botão esquerdo: girava de lado e aproximava;
- CTRL + ALT + botão esquerdo: girava nos dois sentidos;
- CTRL + ALT + SHIFT + botão esquerdo: deslizava o ponto.

**Problemas encontrados:**
- **Ponto parado.** Ela usava um ponto fixo (`ZoomTarget`): não acompanhava quem se mexia.
- **Foco no meio do objeto.** O ponto era o meio da caixa do objeto, não a superfície clicada.
- **Atalho por dentro.** A posição deslizava em linha reta até o destino: num giro rápido a câmera cortava caminho por dentro da esfera.
- **Paredes.** Só o terreno parava a câmera; ela atravessava paredes.
- **Sem lupa** e sem configurações próprias.

**Quem escolhe o que está sob o cursor:** `GameApp.PickPoint` e `PickFocus`, mais estes três:
- `AvatarPick`: as pessoas, por uma cápsula.
- `WorldObjects.Pick`, pela caixa, e `WorldObjects.PickSurface`, pelos triângulos.
- `TerrainView.Raycast`.

**Os objetos não têm collider no cliente.** Quem simula a física é o servidor da ilha. Só o terreno tem `MeshCollider` no cliente.

**Quem já usa ALT:**

| Onde | Uso | Arquivo |
|---|---|---|
| Teclas do menu ⋮ | Alt+Shift+N, Alt+Shift+S, Alt+Shift+M, Ctrl+Alt+Q… | `GameApp.Menus.cs` |
| Câmera solta | ALT + V | `FollowCamera.cs` |
| Anexos | Alt durante o arraste: mover sem passo | `AttachmentEditor.cs` |
| Construção | Alt durante o arraste: mover sem passo | `BuildEditor.cs` |
| Andar | com Alt segurado, as letras não andam | `KeyBindings.Held` / `KeyBindings.Pressed` |

## 2. Plano e conflitos de teclas

Nenhuma câmera nova foi criada: o modo ALT é uma parte da própria `FollowCamera` (`FollowCamera.Inspect.cs`). As regras puras ficam em `shared/Camera/CameraInspect.cs`, onde são testadas sem o jogo.

**Conflitos resolvidos:**
- **Teclas do menu (Alt+Shift+…, Ctrl+Alt+…):** a câmera só **toma o ponto** quando o botão esquerdo é apertado ou a roda gira com ALT. Se outra tecla é apertada com ALT antes disso, aquele ALT não é da câmera e a vista não se move.
- **ALT + V (câmera solta):** pelo mesmo motivo, apertar ALT e logo V não mexe a vista.
- **Arraste sem passo (construção e anexos):** ALT apertado **durante** um arraste continua sendo do arraste, porque a câmera não começa com um botão já apertado. ALT **antes** do clique é da câmera, como no Second Life. A ajuda do editor de anexos foi atualizada para dizer isso.
- **Seleção na construção:** com a câmera ALT ativa, o clique não seleciona nem coloca objetos (`FollowCamera.AltCameraActive`), e a seleção fica como estava.
- **Chat, campos de texto e menus:** ALT não liga a câmera em três casos: quando se digita (chat ou qualquer campo), com o menu ⋮ aberto e com o menu radial aberto (`KeyboardTaken`).
- **Sobre uma janela:** ALT sobre a interface não liga a câmera.
- **Primeira pessoa e câmera solta:** ALT não liga a câmera nesses modos (o Second Life também não faz inspeção na visão em primeira pessoa).
- **Andar:** com ALT segurado as teclas de andar já não andam (`KeyBindings`). A câmera não muda nada do avatar.
- **Menu do botão direito:** com a câmera ALT ativa, o clique rápido do botão direito não abre o menu.

## 3. Como funciona

| Ação | O que acontece |
|---|---|
| Segurar ALT sobre o mundo | O cursor vira uma lupa. O ponto sob ela é achado uma vez: uma pessoa (o osso do corpo mais perto do raio: cabeça, mão, peito…), a superfície de um objeto (a peça atingida), o chão, ou um ponto 10 m à frente se não houver nada. A câmera não se move ainda. |
| Mover o mouse só com ALT (sem clicar) | Nada gira: a lupa só acompanha o mouse. |
| ALT + botão esquerdo, arrastando | A câmera toma o ponto sob a lupa, sem pular de lugar, e vira para ele deslizando. Enquanto o botão está apertado, o mouse gira em volta do ponto nos dois sentidos, sem CTRL. O cursor fica parado e a lupa é desenhada onde foi o clique. |
| Soltar o botão esquerdo, ALT ainda apertado | O giro para, a câmera fica onde está e a lupa volta a ser o cursor. Um novo ALT + clique toma o ponto que estiver sob a lupa. |
| Roda do mouse | Aproxima ou afasta do ponto pela distância de verdade, não pelo FOV. Com CTRL o passo é fino. |
| CTRL + ALT + botão esquerdo | Gira nos dois sentidos. |
| CTRL + ALT + SHIFT + botão esquerdo | Desliza o ponto, e continua seguindo a coisa que se mexe. |
| Soltar ALT | A lupa some, o cursor volta para onde estava e **a câmera fica onde está**. |
| Andar, Esc ou R | A câmera volta para trás do avatar, como no Second Life. |

**Acompanhamento:** o ponto é guardado no espaço de quem o carrega: o osso de uma pessoa ou a peça de um objeto. Quando essa coisa anda, gira ou é animada, o ponto vai junto, com a mesma distância e o mesmo ângulo. Se a coisa some, o ponto fica onde estava por último, sem salto.

**Órbita de verdade:** a câmera desliza pelos ângulos e pela distância, sempre sobre a esfera em volta do ponto, e não em linha reta até a posição nova. A inclinação para em ±85°, para a câmera nunca virar de cabeça para baixo. Um pulo do mouse maior que 120 px num quadro é cortado.

**Colisão:** uma esfera é varrida do ponto até a câmera (`Physics.SphereCast`) e a câmera fica logo à frente do que bate.
- **Tamanho da esfera:** ela é menor de perto (2 cm a 20 cm), para dar para olhar um anel num dedo.
- **O que não bloqueia:** a coisa em que o ponto está. Assim ela pode ser vista de todos os lados, inclusive por trás, onde a própria coisa tapa o ponto, como no Second Life.
- **Sem tremor:** a câmera chega perto da parede na hora e se afasta deslizando.
- **O chão:** é conferido pelo mapa do terreno.
- **Colliders dos objetos:** como os objetos não tinham collider no cliente, ao tomar o ponto os objetos num raio de até 80 m ganham um, até 24 peças por vez. A forma é a exata quando a malha pode ser lida e a caixa nos outros casos. Grama, fantasmas e zonas de gatilho não ganham.
- **Efeito colateral:** esses colliders não são simulados; eles só param a câmera e também os olhos da primeira pessoa (`KeepEyesOutOfWalls`).

**Desempenho:**
- O ponto é procurado quando ALT desce e de novo a cada clique, se o mouse andou.
- Por quadro: um `SphereCast`, um raio no terreno e contas simples, sem alocação.
- Os colliders são feitos aos poucos, só perto do ponto e só quando o ponto andou mais de 2 m.
- Nada é enviado ao servidor.

## 4. Configurações (Configurações › Câmera livre › Câmera ALT)

| Configuração | Padrão |
|---|---|
| Câmera de inspeção com Alt | ligada |
| Sensibilidade do giro com Alt | 1 (× a sensibilidade do mouse do jogo) |
| Velocidade de aproximação com Alt | 1 |
| Suavização da câmera Alt | 0,5 (0 = na hora; "Reduzir movimento" zera) |
| Distância mínima com Alt | 0,25 m |
| Distância máxima com Alt | 60 m |
| Inverter o giro horizontal / vertical com Alt | desligado (o vertical soma com "Inverter o eixo Y") |

Ficam no `SettingsStore` de cada usuário. Vão para a conta só se "Guardar as configurações na conta" estiver ligado.

## 5. Arquivos

**Novos:**
- `shared/Camera/CameraInspect.cs`: opções e regras.
- `Avatar/FollowCamera.Inspect.cs`: o modo ALT.
- `Avatar/InspectCursor.cs`: a lupa, desenhada pelo jogo em 32, 48 ou 64 px.
- `World/WorldObjects.CameraSolids.cs`: os colliders para a câmera.
- `Tests/EditMode/AltCameraTests.cs` e `tests/LifeVerse.Api.Tests/CameraInspectTests.cs`.

**Alterados:**
- `FollowCamera.cs`:
  - `ZoomTarget` virou propriedade e, quando outro código o define, a câmera para de seguir o que se mexia;
  - a órbita sobre a esfera;
  - a câmera vira para o ponto sem pular (também no foco por clique e no duplo clique).
- `WorldObjects.cs`: `PickSurface` diz também qual objeto e qual peça foram atingidos.
- `GameApp.cs`:
  - `PickTarget` e `NearestBone`;
  - a ligação com a câmera;
  - o clique no mundo e o menu do botão direito respeitam a câmera ALT.
- `BuildEditor.cs` e `AttachmentEditor.cs`: o clique com a câmera ALT ativa não seleciona nem pega alças.
- `SettingsCatalog.cs` e `SettingsEffects.cs`: as 8 configurações.
- `Hud.cs`: a ajuda das teclas.
- `Server/WorldSyncSelfCheck.cs`: os passos da câmera ALT no autoteste.

## 6. Diferenças em relação ao Second Life

- **Girar para cima e para baixo sem CTRL.** No Second Life, ALT + arraste vertical aproxima e afasta, e girar para cima e para baixo pede CTRL + ALT. Aqui ALT + arraste gira nos dois sentidos; aproximar é com a roda.
- **A lupa fica parada enquanto a câmera gira.** No Second Life o cursor some durante o arraste.
- **O ponto acompanha a coisa que se mexe.** No Second Life o ponto da câmera fica parado no mundo.
- **Tamanho da lupa:** é o cursor do sistema. No Windows ele pode aparecer em 32 px mesmo quando o desenho é maior.

## 7. Testes e resultados (6/12/2026)

- **.NET:** `CameraInspectTests`, 11 testes novos das regras: quando ALT é da câmera, giro, inversão, limite da inclinação, corte de saltos, roda, deslizamento, parede, tamanho da esfera e configurações ruins. Todos os 35 testes de câmera passam.
- **EditMode:** 471 aprovados de 473, 0 falhas (2 medições manuais puladas, como antes). `AltCameraTests` tem 10 testes novos, que confirmam que:
  - ALT só mostra a lupa e não move nada;
  - tomar o ponto não faz a câmera pular;
  - soltar ALT mantém a vista;
  - a órbita fica sobre a esfera, olhando para o ponto, de cima, de baixo e do outro lado;
  - a roda chega a 0,25 m;
  - a câmera acompanha uma coisa que anda e gira, e o ponto fica quando ela some;
  - a parede para a câmera, mas a coisa olhada não;
  - um anel numa prateleira pode ser visto de perto;
  - o desenho da lupa sai certo;
  - grama, fantasmas e gatilhos não viram sólidos;
  - os sólidos são feitos só perto do ponto e uma vez só.
- **O contador do catálogo de configurações** passou de 213 para 222 (as 9 configurações novas). O teste foi atualizado com a explicação.
- **Autoteste do mundo no jogo compilado** (1280×720): **aprovado, 453 verificações** (eram 443). Os 10 passos novos usam um teclado e um mouse de teste:
  - segurar Alt sobre o avatar: a lupa aparece e o avatar é achado, sem a câmera se mexer;
  - mover o mouse sem clicar gira em volta do avatar, olhando para ele;
  - o cursor fica parado com a lupa no lugar, e o avatar não se mexe;
  - mover para baixo olha de cima, sem CTRL;
  - a roda aproxima sem mexer o avatar;
  - soltar Alt deixa a câmera onde está e devolve o cursor;
  - Alt com Shift (tecla de menu) não move a vista;
  - digitando no chat, Alt não liga a câmera;
  - na construção, Alt + clique é da câmera e não seleciona.
- **Foto com GPU:** [alt-camera.png](alt-camera.png). A lupa está desenhada onde Alt foi apertado e a câmera olha o avatar de cima.

**Defeitos achados pelos testes e corrigidos nesta rodada:**
- O vidro da lupa saía escuro: uma condição a mais no desenho.
- `Texture2D.alphaIsTransparency` só existe no editor e quebrava a compilação do jogo. Foi retirado.

**Ajustes feitos nos passos novos do autoteste** (o código da câmera não mudou):
- **Inverter Y:** um passo anterior do autoteste deixa "Inverter o eixo Y" ligado, então o passo da câmera ALT agora leva a inversão em conta.
- **Ondas:** no autoteste o avatar boia nas ondas e a câmera o acompanha, como deve. Por isso "soltar Alt" mede a câmera em relação ao ponto olhado, não a posição absoluta.
- **Objeto visível:** o teste da construção agora escolhe um objeto à vista e fora das janelas, porque ALT sobre uma janela, corretamente, não liga a câmera.

## 7.1 Mudança pedida pelo dono (6/12/2026, depois da 0.9.11)

O dono testou e pediu: "o movimento tem que ser feito apenas quando não só apertar alt como o click do mouse botão esquerdo"; ao soltar o botão, nada se move e a lupa continua enquanto ALT estiver apertado.

**O que mudou no código:**
- Mover o mouse só com ALT não gira mais. A configuração "Girar só movendo o mouse" saiu (são 8 agora; o catálogo foi de 222 para 221).
- ALT + botão esquerdo toma o ponto sob a lupa e gira enquanto o botão estiver apertado (`InspectDragging`). Soltar o botão chama `ReleaseInspectDrag`: o cursor volta ao lugar do clique e a lupa volta a ser o cursor (`InspectCursor.Unpin`).
- Cada novo ALT + clique toma o ponto que estiver sob a lupa naquele momento.
- ALT + arraste vertical agora gira para cima e para baixo; antes aproximava, como no Second Life. A aproximação ficou com a roda.
- ALT + botão direito deixou de girar.
- A roda com ALT toma o ponto sem prender o cursor.

**Testes:**
- **.NET (câmera):** 53 aprovados de 53.
- **EditMode:** 473 aprovados de 475, 0 falhas (2 medições manuais puladas). Há 2 testes novos: soltar o botão para o giro e devolve a lupa; a roda toma o ponto sem prender o cursor.
- **Autoteste no jogo compilado:** aprovado, **455 verificações**. Dois passos são novos:
  - mover o mouse só com Alt não gira;
  - soltar o botão para o giro e volta a lupa.
  
  O passo de girar agora segura o botão esquerdo.
- **Ajuste no teste da construção:** ele agora escolhe um ponto do objeto em que a lupa realmente acerta o objeto, e não a água ou o chão à frente dele. Antes ele falhou porque a câmera estava mais baixa.
- **Foto:** [alt-camera.png](alt-camera.png), tirada com o botão segurado; a lupa aparece onde foi o clique.

**Atenção:** o pacote 0.9.11 (`f9ff79b`) ainda tem o comportamento antigo, em que mover o mouse com Alt gira. A 0.9.12 tem o novo; o autoteste no pacote passou com 455 verificações ([PUBLICAR-0.9.12.md](PUBLICAR-0.9.12.md)).

## 8. O que não foi verificado

- **Mouse e teclado de verdade, nas mãos de uma pessoa.** Os testes usam dispositivos de teste. Em especial, não foi visto:
  - o tamanho real da lupa como cursor do Windows;
  - a volta do cursor ao lugar (`WarpCursorPosition`) com um mouse físico.
- **Outra pessoa andando** com a câmera ALT nela: só foi testado no EditMode, com uma coisa que se move. O próprio avatar andando devolve a câmera para trás dele, como no Second Life.
- **Ilha grande:** não foi medido o custo de dar colliders aos objetos perto do ponto. São até 24 peças por vez e o cozimento de malhas grandes pode dar um pequeno tranco. O tempo por quadro também não foi medido numa ilha cheia.
- **Objetos que mudam depois:** um objeto que vira fantasma depois de ganhar collider continua parando a câmera até sair da ilha.
- **Cobertura dos testes:** veículos, corpos importados e malhas com esqueleto em movimento só foram cobertos pelo caminho comum (um osso ou uma peça como âncora). Não houve teste próprio para cada um.
