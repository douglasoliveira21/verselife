# Sentar, levantar e a câmera sentado (estilo Second Life)

Pedido do dono em 8/12/2026: um sistema único de sentar e levantar.
- Qualquer coisa que ponha o avatar sentado mostra o botão **Levantar** embaixo da tela: a tecla X, um clique em Sentar aqui, um script Lua, um veículo ou qualquer outra coisa da ilha.
- Sentado, **W A S D e as setas movem a câmera**, não o corpo.

![Sentado, com o botão Levantar](sentar-levantar.png)

## 1. Como funciona

**Quem decide é a ilha, como já era.**
- O servidor da ilha senta a pessoa no lugar livre mais perto do objeto, até 6 m (`IslandServer.Seats.cs`, `SeatRules`).
- Todos os jogadores veem a postura que ele manda.
- **Origens que passam pelo mesmo caminho** (`TrySeat`):
  - um clique em Sentar aqui;
  - um script (`avatar.sit`).
- **Saídas que passam pelo mesmo caminho** (`StandFromSeat` / `LeaveSeat`):
  - a tecla X e o botão Levantar;
  - um script (`avatar.stand`);
  - um teleporte;
  - sair da ilha;
  - o objeto ser apagado;
  - o dono tirar aquele lugar;
  - ser empurrado para fora de um terreno fechado;
  - entrar num veículo.

**No jogo, um só controlador:** `Avatar/AvatarSeating.cs`. Ele lê a postura que a ilha manda e não move o corpo.

| Estado | Quando |
|---|---|
| `Standing` | Em pé. As teclas andam. |
| `Sitting` | Acabou de sentar (0,35 s). As teclas já não andam. |
| `SeatedCamera` | Sentado e assentado. As teclas movem a câmera. |
| `StandingUp` | Pediu para levantar e espera a ilha. O botão mostra "Levantando…". Apertar de novo não manda outro pedido. Sem resposta em 6 s, volta a `SeatedCamera` e o botão funciona outra vez. |

Ele também sabe **de onde veio**: chão, objeto escolhido pela pessoa, objeto escolhido por um script (sentou num objeto sem ter clicado), ou veículo.

Standing → Sitting → SeatedCamera → StandingUp → Standing. Se a ilha levantar a pessoa por conta própria (teleporte, objeto apagado, script), o controlador vai direto a `Standing` e o botão some.

## 2. O botão Levantar (`UI/StandButton.cs`, na HUD)

- **Onde:** no meio, embaixo, logo acima da barra e do rosto, sem janela própria. Com a barra de lado ou escondida (modo imersivo), fica mais perto da borda.
- **Visual:** UI Toolkit, nas cores da HUD Varanda (azul-mar, borda de papel). Tem um ícone novo, "stand": uma pessoa e uma seta para cima.
- **Mouse:** sobe um pouco ao passar o mouse e encolhe ao clicar.
- **Teclado:** a tecla X faz o mesmo. Pela tecla Tab o botão recebe o foco, com borda dourada, e Enter ou Espaço o apertam.
- **Foco:** ao clicar, o botão larga o foco, para o Espaço voltar a ser da câmera.
- **Veículo:** o mesmo botão tira a pessoa do veículo, e W A S D continuam dirigindo.

## 3. A câmera sentado (`FollowCamera.MoveSeated`)

| Tecla | Terceira pessoa | Primeira pessoa |
|---|---|---|
| W / ↑ | aproxima (4 m/s) | olha para cima |
| S / ↓ | afasta | olha para baixo |
| A / ← | gira em volta do avatar, para a esquerda (75°/s) | vira a cabeça para a esquerda |
| D / → | gira para a direita | vira a cabeça para a direita |
| Espaço / C | sobe / desce a câmera (45°/s) | — |
| Mouse | como sempre: botão direito gira, roda aproxima, Alt inspeciona | como sempre |

- **Limites da câmera:** os mesmos de sempre, de 1,2 a 14 m e de -60° a 80°.
- **Ao olhar um ponto com Alt:** W e S aproximam ou afastam desse ponto.
- **O corpo:**
  - **Fica parado:** as teclas são tiradas da amostra de movimento antes de ir para a ilha (`LocalPlayer.ToCamera`), então nada chega ao corpo.
  - **Não gira com o olhar:** o rosto sentado é o do assento, mesmo olhando em primeira pessoa.
- **Os outros jogadores:** não recebem nada da câmera.

## 4. Lua

| Função | O que faz |
|---|---|
| `avatar.sit(avatarId)` | Senta o avatar neste objeto, com as mesmas regras do clique. Devolve verdadeiro, ou falso e o motivo: `not_here`, `not_found`, `occupied`, `too_far`, `not_possible`, `unavailable`. |
| `avatar.stand(avatarId)` | Levanta quem está sentado neste objeto, e só neste. |
| `avatar.seatedOn(avatarId)` | Diz em que objeto o avatar está sentado. |

**Quem um script pode sentar:**
- a pessoa que deu `CONTROL_AVATAR`;
- a pessoa que tocou o objeto nos últimos 30 s, por exemplo uma cadeira que responde ao clique (`function on_touch(e) avatar.sit(e.avatar.id) end`).
- **Limite:** 5 vezes a cada 10 s.
- **Sem permissão:** `avatar.sit` dá erro, e o dono do script é avisado.

**Eventos:**
- `on_sit`, com o motivo `asked` (clicou) ou `script`.
- `on_stand`, com o motivo `stood`, `script`, `teleport`, `left`, `removed`, `pushed` ou `vehicle`.

**Nenhum script prende ninguém:** o botão e a tecla X sempre funcionam. Um script parado ou apagado deixa a pessoa sentada, mas ela se levanta normalmente.

A referência está em [LUA_API.md](../LUA_API.md), gerada do catálogo.

### 4.1 Controles por tipo de assento (`shared/Building/SeatControls.cs`)

Cada assento escolhe para onde vão as teclas de quem senta nele:

| Modo (Lua) | W A S D e setas | Mouse | Uso |
|---|---|---|---|
| `SEATED_CAMERA` (padrão) | movem a câmera | câmera | cadeira, sofá, banco; todo script antigo |
| `VEHICLE_CONTROL` | vão para o script: W `ACCELERATE`, S `BRAKE`, A `STEER_LEFT`, D `STEER_RIGHT`, Espaço `UP`, C `DOWN` | câmera | carro, barco, avião |
| `CUSTOM_CONTROL` | só as teclas registradas vão para o script; as outras movem a câmera | câmera | cadeira de escritório que gira, brinquedo |

```lua
seat.setControlMode('CUSTOM_CONTROL')
seat.registerInput('A', 'GIRAR_ESQ')
seat.registerInput('D', 'GIRAR_DIR')
function on_seat_input(e) if e.action == 'GIRAR_ESQ' and e.pressed then girando = -1 end end
```

**Prioridade de cada tecla (uma tecla vai para um lugar só):**
1. o sistema: X, Esc e o botão Levantar sempre levantam;
2. as teclas registradas com `seat.registerInput`;
3. as do modo (`VEHICLE_CONTROL`);
4. a câmera.

**Regras:**
- A ilha manda os controles só para quem sentou (`seat_controls`); o jogo manda de volta só apertar e soltar (`seat_input`), até 40 por segundo; o excesso é descartado.
- Quando o script que escolheu os controles para ou é apagado, o assento volta ao padrão e as teclas voltam para a câmera.
- O botão Levantar aparece em todos os modos.
- Testes: `SeatControlsTests` (5, .NET) e `SeatingTests.EachSeatKeyGoesToOnePlaceTheCameraOrTheScript` (EditMode).

## 5. Casos de erro

| Caso | O que acontece |
|---|---|
| A conexão cai sentado | A ilha levanta a pessoa na hora: o lugar fica livre e o objeto ouve `on_stand` "left". Antes, o lugar ficava ocupado enquanto a ilha guardava a pessoa. |
| O assento é apagado ou perde aquele lugar | A pessoa levanta. No jogo, o botão some e as teclas voltam a andar. |
| O script termina | Nada muda: a pessoa continua sentada e se levanta quando quiser. |
| Teleporte ou troca de ilha | Levanta. O objeto ouve "teleport". |
| Lugar ocupado | "occupied", como antes. No Lua, `avatar.sit` devolve falso e "occupied". |
| Apertar Levantar duas vezes, ou durante a transição | Só um pedido sai. |
| A ilha não responde | Depois de 6 s o botão volta a funcionar. O pedido ao servidor também é repetido até 4 vezes, como já era. |
| Onde levantar | Onde estava antes de sentar. Se o assento foi levado para mais de 3 m de lá (ou um script sentou a pessoa de longe), levanta 0,8 m à frente do assento. Depois a ilha resolve obstáculos, para não ficar dentro de parede ou móvel. |

## 6. Testes e resultados (8/12/2026)

- **Servidor da ilha (.NET):** 97 testes; os 6 novos de `SeatScriptTests` passaram:
  1. a cadeira senta quem a toca, e ouve sentar e levantar;
  2. um script não senta quem não tocou nem permitiu;
  3. o script só levanta quem está no seu objeto, e um lugar ocupado é recusado;
  4. sair da ilha sentado libera o lugar na hora;
  5. teleporte sentado;
  6. levantar ao lado de um assento que foi levado para longe.
  
  Os testes que já existiam de sentar e postura também passaram. Na rodada completa, `LatencyTests` (64 jogadores com rede ruim) falhou uma vez por carga da máquina; sozinho passou duas vezes. Esse teste não tem relação com sentar.
- **Lua (.NET):** os 274 testes de catálogo, manual e exemplos passaram. O teste do depurador que já era instável falhou na primeira rodada e passou na seguinte.
- **EditMode:** 489 aprovados de 491, 0 falhas (2 medições manuais puladas). São 8 testes novos em `SeatingTests`:
  - estados;
  - sem resposta da ilha;
  - origens;
  - perder o assento;
  - teclas para a câmera;
  - movimento da câmera sem mover o avatar;
  - o botão;
  - o botão na HUD.
  
  `IconTests` passou a contar 112 ícones (mais o "stand").
- **Autoteste do mundo no jogo compilado:** `world_sync_check result=passed checks=482` (1280×720, com GPU, 9/12/2026). Antes de sentar, a pessoa ficava no mar: a ilha de teste fica toda abaixo do nível do mar a essa altura do autoteste. Agora o teste ergue um morro onde a pessoa está, como dono da ilha, e sobe nele.

  ![Sentado no banco, com o botão Levantar no meio, embaixo](sentar-levantar.png)
  - **Com dois jogadores:** sentado num banco, W e D não mudam onde o outro jogador vê a pessoa.
  - **Com o jogo inteiro:**
    - em pé não há botão;
    - Sentar aqui mostra Levantar no meio, sobre a barra;
    - W e A seguram 1 s: o corpo não sai do lugar e a câmera aproxima e gira;
    - apertar duas vezes manda um pedido;
    - levanta onde estava e o botão some;
    - W anda de novo;
    - sentar de novo traz o botão;
    - apagar o banco levanta a pessoa;
    - no chão (X), o mesmo botão, e D só move a câmera;
    - o botão levanta do chão.
- **Foto com GPU:** [sentar-levantar.png](sentar-levantar.png), do autoteste.

## 7. O que não foi verificado

- **Jogo de verdade:** duas pessoas com mouse e teclado em computadores diferentes, e um script de cadeira escrito pelo dono no editor.
- **Objetos importados (modelos):** usam o mesmo caminho (`TrySeat` não olha o tipo do objeto), mas não há teste com um modelo.
- **Animação de levantar:** não há animação própria. O corpo volta à pose em pé com a transição que já existia.
- **Passageiros de veículo:** só existe o motorista.
- **Implantação:** o servidor da ilha e a API (o manual do Lua) precisam ser implantados, e é preciso um pacote novo do jogo.
