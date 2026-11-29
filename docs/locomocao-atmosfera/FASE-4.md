# Locomoção dos avatares: Fase 4 (agachar, assentos, direção do corpo e protocolo 13)

29 e 30/11/2026. Feito e verificado nesta máquina. **Muda o jogo e o servidor de ilha. A API e o banco não mudam.** Nada foi publicado.

> **Para publicar:** o jogo e o servidor de ilha precisam subir **juntos**. Um jogo antigo numa ilha nova (ou o contrário) é recusado com a versão que o servidor exige. Anuncie o jogo novo como versão mínima (obrigatória) no mesmo momento em que a ilha for atualizada. A implantação em produção só com a sua autorização.

Vídeo antes e depois: [fase-4/agachar-sentar.mp4](fase-4/agachar-sentar.mp4) (**"Depois" é o boneco da frente, à esquerda**). Nesta ordem: parado, agachar, andar agachado, agachado de costas, levantar, sentar numa cadeira de 45 cm, levantar, sentar no chão, levantar.

Quadros: [agachar](fase-4/agachar.png) · [cadeira](fase-4/sentar.png).

## O que mudou

| Antes | Agora |
|---|---|
| Não dava para agachar | Segure a tecla de descer (C ou Ctrl) no chão: anda a 1,4 m/s, passa por baixo de coisas a partir de 1,15 m e **não levanta nem pula** enquanto houver algo sobre a cabeça. A câmera baixa um pouco |
| Sentar num objeto só aparecia para quem sentou; os outros viam a pessoa sentada no chão | **A ilha decide o lugar** e todos veem a pessoa no mesmo ponto e virada para o mesmo lado, inclusive quem entra depois |
| Várias pessoas podiam "sentar" no mesmo objeto | Um lugar, uma pessoa; quem chega recebe o aviso de lugares ocupados |
| Sempre no topo do objeto | O construtor define os lugares: botão **"Assentos…"** no menu do objeto (quantos, altura, mais à frente ou atrás, para que lado) |
| Sentado era uma pose com as pernas esticadas | Com chão abaixo (cadeira, banco), a pessoa abaixa até o assento com os pés no chão, descansa e levanta do mesmo jeito. Em superfícies largas, as pernas ficam estendidas |
| Os outros nunca viam alguém andando de lado ou de costas | O jogo envia para onde o corpo olha. Em primeira pessoa, os outros veem o passo lateral e de costas |

## Protocolo 13

| Item | Antes (12) | Agora (13) |
|---|---|---|
| Teclas enviadas | 8 bits, todos usados | 16 bits; o nono é agachar |
| Direção do corpo | não enviada (os outros usavam a direção do movimento) | enviada na entrada e repassada nos snapshots |
| Postura | não existia | um byte por pessoa: de pé, agachado, sentado no chão, sentado num objeto, ao volante |
| Mensagens | 44 | 46: `SitOnObject` (jogo → ilha) e `SeatRejected` (ilha → jogo) |
| Tamanho por pessoa no snapshot | 23 bytes | 24 bytes (40 pessoas = 966 bytes, ainda num pacote) |

Teclas, estado da física e postura são coisas separadas. A versão é conferida na entrada. A API continua carimbando os bilhetes com o número dela (11), que **não mudou**, por isso não precisa ser publicada.

Os lugares ficam dentro das configurações de física do objeto (`seat`), que a API já guarda sem interpretar: não há migração de banco.

Pulos, quedas e aterrissagens continuam saindo da posição e velocidade que a ilha envia (Fase 3), sem campo novo.

## Medições

| Cena | Quadril, antes | Quadril, depois | Cabeça, depois |
|---|---:|---:|---:|
| Parado | 0,99 m | 0,99 m | 1,61 m |
| Agachado | 1,00 m | 0,51 m | 0,98 m |
| Andando agachado (1,4 m/s) | 0,92 m | 0,53 m | 1,00 m |
| Agachado de costas | 0,93 m | 0,52 m | 0,98 m |
| Sentado na cadeira de 45 cm | 0,95 m | 0,56 m | 1,18 m |
| Sentado no chão | 0,50 m | 0,11 m | 0,73 m |

Andando agachado, o pé no chão não deslizou no vídeo nem no teste (0,00 m/s; antes da correção do pé levantado eram 0,37). O andar em pé, medido de novo, continua igual (até 0,02 m/s em movimento contínuo); no giro de 90° parado o instante da troca subiu de 0,04 para 0,11 m/s.

## Testes

- **Servidor e protocolo (dotnet):** Wire 33 de 33; servidor de ilha 68 de 69; API e código compartilhado 2655 aprovados, 49 pulados por exigirem PostgreSQL. Novos: outra pessoa vê sentar e levantar no mesmo lugar; um lugar por pessoa e quem entra depois vê; fora de alcance e objeto inexistente recusados; direção do corpo e agachar vistos; jogo do protocolo 12 recusado com "13"; agachar sob uma mesa, sem levantar nem pular; paredes não contam como teto; regras dos assentos.
- **Unity, EditMode:** 311 de 311 (3 novos, de postura).
- **Autoteste multiplayer no editor, com janela: aprovado, 410 verificações**, com servidor de ilha real e três jogadores: banco criado, lugar decidido pela ilha visto igual pelos dois, levantar de volta, agachar visto, andar de lado em primeira pessoa visto com o corpo virado para o olhar.
- **Instabilidades que apareceram:** o teste de rede com 64 jogadores e perda falha às vezes (também no código anterior); o autoteste falhou quando rodado com fotos (a câmera das fotos deixa um objeto na frente do avatar) e uma vez no passo da música da ilha. Nas condições citadas acima ele passou.
- **Custo:** 24 corpos andando, cerca de 2,6 ms de processador por quadro nesta máquina (as medições anteriores variaram de 1,9 a 2,6 ms).

## Também corrigido

- **Motorista escondido no carro:** a correção de sentar no chão (Fase 2) tinha baixado também quem dirige, para dentro do carro. Agora a postura "ao volante" usa o assento de antes.
- **Altura do quadril em animações de outro pacote:** o eixo usado estava errado para as animações do Universal Animation Library (a segunda pose de espera podia flutuar alguns centímetros).
- **Direção dos personagens controlados por scripts (NPCs):** era enviada espelhada; passou a ser usada e foi corrigida.

## Arquivos

- Compartilhado (`shared/`): `NetworkProtocol.cs`, `SnapshotCodec.cs`, `AuthoritativeMovement.cs`, `ObstacleField.cs`, `NpcWorld.cs`, `Avatar/AnimationClips.cs`, `Building/SeatRules.cs` (novo).
- Protocolo (`unity/UnityWire/`) e servidor (`unity/UnityIslandServer/Core/`, com `IslandServer.Seats.cs` novo).
- Jogo: `SkeletalBody.Seat.cs` e `UI/SeatWindow.cs` (novos), `SkeletalBody*.cs`, `AvatarView.cs`, `LocalPlayer.cs`, `FollowCamera.cs`, `GameApp.cs`, `WorldClient.cs`, autoteste e testes.
- As três bibliotecas do Unity foram recompiladas com os passos do `build-plugins.ps1`, um a um (o script não roda nesta máquina por causa da política do PowerShell, que não foi alterada).

## Recursos e licenças

Nenhum recurso novo. Usadas agora do Universal Animation Library (CC0): `Crouch_Idle_Loop`, `Crouch_Fwd_Loop`, `Sitting_Enter`, `Sitting_Idle_Loop` e `Sitting_Exit`.

## Limitações

1. **Agachado de costas, o corpo se vira para onde vai:** não há animação gratuita de recuar agachado, e tocar a de frente ao contrário foi descartado. Agachado de lado também vira as pernas.
2. Andar agachado ainda desliza um pouco mais que andar em pé.
3. A janela de assentos não mostra os lugares no mundo antes de salvar, e vale para um objeto por vez. Em conjuntos ligados, o lugar é definido na peça clicada.
4. A direção "Girado 90°/270°" é relativa ao objeto, sem uma seta para conferir.
5. Cadeiras com encosto precisam da altura do assento ajustada no construtor; sem definição, a pessoa senta no topo da peça (no encosto, se for o ponto mais alto).
6. Sentar no chão continua sem animação de abaixar e levantar (só a transição suave).
7. Objetos que se movem por física: o lugar acompanha o que a ilha sabe do objeto, não testado com objeto em movimento.
8. Agachar usa a mesma tecla de descer; não há opção de alternar (apertar uma vez).
9. Um teste de rede com 64 jogadores e perda de pacotes falha às vezes porque um jogador não recebe a mensagem de chat; acontece igual no código anterior a esta fase.
10. Não verificado: jogo montado, servidor de ilha publicado (contêiner Linux), outra pessoa jogando, FPS.
