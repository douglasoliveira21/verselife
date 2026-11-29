# Locomoção dos avatares: Fase 2 (andar, correr, direções, giros, pés)

29 e 30/11/2026. Feito e verificado nesta máquina. **Só o jogo mudou**: servidor de ilha, API e protocolo são os mesmos. Nada foi publicado.

Vídeo antes e depois: [fase-2/locomocao.mp4](fase-2/locomocao.mp4) (na tela, **"Depois" é o boneco da esquerda** e "Antes" o da direita; chão com quadrados de 1 m). Movimentos, nesta ordem: parado, andando, correndo, parando, de costas, de lado, diagonal, curva, giro de 90°, giro de 180°, sentado no chão.

Quadros: [andando](fase-2/andando.png) · [de costas](fase-2/costas.png) · [corrida, lado, giros e sentar](fase-2/outros.png).

## O que mudou

| Antes | Agora |
|---|---|
| Uma animação por vez, sempre na mesma velocidade | Andar e correr misturados em fase; ritmo e comprimento da passada acompanham a velocidade real, medida no esqueleto de cada corpo (pernas e altura contam) |
| Pé no chão escorregava | Pé travado onde pisou (IK de duas juntas), solto quando levanta, quando a animação se afasta ou quando a perna não alcançaria |
| Terreno inclinado ignorado | O pé segue a altura do terreno e dos objetos; o quadril baixa quando a perna não alcança |
| Andar de costas tocava a animação de frente | Usa a animação de costas, com o pé levantado um pouco mais para não raspar |
| Sem andar de lado | As pernas giram para a direção do movimento e o tronco continua olhando para a frente |
| Parado, o corpo girava como um bloco | Os pés ficam no lugar e dão um passo quando o giro passa de 50° |
| Parte e para de repente | O primeiro passo começa com o pé direito apoiado; o tronco inclina ao acelerar, frear e fazer curva; a cabeça olha para a curva antes (não em primeira pessoa) |
| — | Respiração parado e uma segunda pose de espera de tempos em tempos |
| Sentado no chão flutuava cerca de meio metro | O quadril fica sobre a superfície, qualquer que seja a altura do corpo |

A velocidade de movimento do jogo **não mudou** (andar 3,2 m/s, correr 6,4 m/s). Quem usa uma animação própria para andar, correr ou ficar parado continua vendo a própria animação como foi gravada, sem estes ajustes.

## Deslizamento do pé no chão

Medido no vídeo, no corpo do jogo: quanto o tornozelo anda sobre o chão enquanto está a menos de 3,5 cm da sua altura mais baixa. A coluna "sem travar o pé" é um terceiro boneco, fora da câmera, que só ajusta ritmo e passada: separa o que é ajuste da animação do que é trava.

**Em movimento contínuo** (m/s):

| Movimento | Antes | Depois, sem travar o pé | Depois |
|---|---:|---:|---:|
| Parado | 0,03 | 0,03 | **0,00** |
| Andando (3,2 m/s) | 1,65 | 0,33 | **0,01** |
| Correndo (6,4 m/s) | 1,19 | 0,41 | **0,00** |
| De costas | 4,73 | 0,88 | **0,02** |
| De lado | 3,57 | 0,33 | **0,02** |
| Diagonal | 2,36 | 0,33 | **0,01** |
| Em curva | 1,67 | 0,44 | **0,02** |

**Na mudança de movimento** (primeiros 0,6 s):

| Mudança para | Antes | Depois, sem travar o pé | Depois |
|---|---:|---:|---:|
| Andando (3,2 m/s) | 1,63 | 0,67 | **0,00** |
| Correndo (6,4 m/s) | 1,10 | 2,50 | **2,25** |
| Parando | 0,43 | 0,61 | **0,01** |
| De costas | 4,20 | 1,92 | **1,17** |
| De lado | 3,57 | 2,71 | **2,08** |
| Diagonal | 2,40 | 0,61 | **0,02** |
| Em curva | 1,73 | 0,35 | **0,02** |
| Giro de 90° | 0,76 | 0,68 | **0,00** |
| Giro de 180° | 0,49 | 0,46 | **0,43** |

O número "depois" é favorecido pela própria trava (ela segura justamente o pé que a medida conta); por isso a coluna do meio e o vídeo importam.

### Velocidades medidas e quanto foi preciso esticar

| Animação | Velocidade gravada (no corpo do jogo) | No jogo | Ritmo | Passada |
|---|---:|---:|---:|---:|
| Andar | 1,61 m/s | 3,2 m/s | 1,56× | 1,28× |
| Correr | 5,32 m/s | 6,4 m/s | 1,10× | 1,10× |
| De costas | 0,84 m/s | 3,2 m/s | 1,85× | 1,50× (o resto, a trava) |

As razões da auditoria (1,9× andando, 1,4× correndo, 2,6× de costas) eram medidas de outro modo; com a medida feita no próprio corpo, a corrida pede menos e o andar de costas pede mais.

## Desempenho

Teste no editor, 24 corpos completos do jogo andando, tempo de processador por quadro só da animação:

| | Por quadro |
|---|---:|
| Antes (um clipe) | 1,25 ms |
| Passada completa, com os pés (perto) | 1,93 ms |
| Passada sem ajuste dos pés (longe) | 1,84 ms |

Em três medições o acréscimo para 24 corpos ficou entre 0,4 e 0,7 ms, dentro dos cerca de 5 ms livres da auditoria.

A placa de vídeo não mudou de trabalho (nenhuma alteração de desenho). **O benchmark de FPS no jogo montado não foi repetido**: os 24 avatares dele são do corpo simples, que esta fase quase não toca. Fica para a fase de rede e desempenho, com corpos completos.

## Testes

- **EditMode: 303 de 303.** Cinco são novos: regras de ritmo e passada; o IK alcança o alvo sem mudar o tamanho da perna; o corpo do jogo fica parado, gira, anda, corre e anda de costas com o pé deslizando no máximo 0,15, 0,30 e 0,20 m/s (medido: 0,03, 0,00 e 0,02), e senta sobre a superfície; custo de 24 corpos.
- **Autoteste multiplayer no editor, com janela: aprovado, 406 verificações** (servidor de ilha e três jogadores no mesmo processo). A primeira execução falhou porque o sistema novo não dizia qual animação estava tocando; corrigido.
- Durante o trabalho os testes pegaram duas falhas, corrigidas: a animação própria do usuário deixava de tocar parado e andando; o pé de costas raspava o chão depois de vir correndo.
- **Não** feito: jogo montado (build) com esta mudança, verificação ao vivo contra uma API local e teste com outra pessoa.

## Arquivos

- Novos em `unity/UnityClient/Assets/LifeVerse/Avatar/`: `Gait.cs` (regras de ritmo e passada), `TwoBoneIk.cs`, `SkeletalBody.Locomotion.cs`, `LocomotionShots.cs` (grava o vídeo), `Resources/Animations/ual_animations.bytes`.
- Alterados: `SkeletalBody.cs`, `AvatarView.cs`, `PlayerViews.cs`, `DefaultClips.cs`.
- `Editor/VideoFromFrames.cs` (quadros para MP4 com o codificador do próprio editor; sem pacote novo).
- `Tests/EditMode/LocomotionTests.cs`.
- `unity/tools/animations/strip_ual.py` (gera o arquivo de animações a partir do pacote original).

## Recursos e licenças

| Recurso | Origem | Licença | O que entrou |
|---|---|---|---|
| Universal Animation Library, versão Standard, de Quaternius | [itch.io](https://quaternius.itch.io/universal-animation-library) | CC0 1.0 | 18 animações sem malha (1,3 MB). SHA-256 do pacote baixado: `cc73fc4e495b82958207316596317a3f40b9fa38065bde1027937452da537724` |

Licença em `assets/licenses/UniversalAnimationLibrary-CC0.txt` e nos avisos do jogo (itens 12 e 13; o 13 registra as animações Mixamo que faltavam).

**Em uso agora**, desse pacote: só a segunda pose de espera. Andar e correr continuam com as animações que o jogo já tinha, que pedem menos esticamento na corrida. Pulo, agachar, sentar em assento e disparada estão carregadas para as Fases 3 e 4.

## Limitações

1. **Os outros jogadores não veem andar de costas nem de lado.** O servidor envia a direção do movimento, não a direção do corpo; em terceira pessoa o corpo vira para onde anda. Para os outros verem, é preciso a versão nova do protocolo (jogo e servidor de ilha publicados juntos).
2. **Andar de costas é o movimento mais fraco:** a animação é lenta e foi esticada ao limite. Uma corrida de costas resolveria.
3. **De lado é calculado** (pernas giradas sobre a animação de frente), não é uma animação de passo lateral.
4. **Trocas bruscas ainda deslizam** por um instante. De andar para correr ficou **pior que antes** (2,25 contra 1,10 m/s nos primeiros 0,6 s); de frente para costas, de costas para o lado e o giro de 180° melhoraram pouco ou parcialmente.
5. O passo andando é largo: 3,2 m/s é rápido para quem caminha.
6. Corpos próprios com esqueletos muito diferentes do corpo do jogo não foram testados andando.
7. Cada tamanho de perna novo custa uma medição na primeira vez (cerca de 20 ms, um engasgo de um quadro).
8. Sentar em objeto continua visível só para quem sentou (Fase 4).
9. Não verificado: jogando com outras pessoas no servidor real; terreno muito inclinado ou escadas filmados.

## Animações para baixar no Mixamo, se você quiser (opcional)

Melhorariam os itens 2 a 4. Não consegui conferir o catálogo (exige a sua conta): são os termos para a busca, confira a prévia antes de baixar. Em cada uma: formato **FBX Binary**, **Without Skin**, 30 quadros, marcando **In Place** quando a opção aparecer. Eu converto.

| Buscar por | Para |
|---|---|
| Running Backward | correr de costas |
| Walking Backwards | andar de costas mais rápido que o atual |
| Left Strafe Walking, Right Strafe Walking | andar de lado |
| Left Strafe, Right Strafe | correr de lado |
| Left Turn 90, Right Turn 90 | girar no lugar |
| Start Walking, Stop Walking | partir e parar |
| Sitting On Ground (parado, sentar e levantar) | sentar no chão (Fase 4) |

O pacote "Male Locomotion Pack" do Mixamo costuma reunir as de andar de lado e de girar. Elas podem ir embutidas no jogo, mas não ser distribuídas como arquivos soltos.
