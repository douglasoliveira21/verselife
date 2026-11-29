# Locomoção dos avatares: Fase 5 (voo)

29 e 30/11/2026. Feito e verificado nesta máquina. Muda o jogo e, para o voo rápido, a física compartilhada: **o servidor de ilha precisa ser publicado junto** (como já exigia a Fase 4). O protocolo (13), a API e o banco não mudam em relação à Fase 4. Nada foi publicado.

Vídeo antes e depois: [fase-5/voo.mp4](fase-5/voo.mp4) (**"Depois" é o boneco da frente, mais perto da câmera**). Nesta ordem: no chão, decolar, pairar, para a frente, rápido, curva, frear, de costas, de lado, subir, descer, soltar o voo (queda), voar de novo e pousar.

Quadros: [em frente, rápido e curva](fase-5/frente.png) · [outros movimentos](fase-5/outros.png).

## O que mudou

| Antes | Agora |
|---|---|
| Duas animações: pairando ou voando, trocadas de uma vez | Mistura contínua: em pé pairando, o corpo se deita no caminho ao ganhar velocidade |
| Sem voo rápido | Segure correr (Shift) voando: 14 m/s (antes só 7,5). A câmera abre um pouco (não com "Reduzir movimento") |
| Corpo rígido | No voo rápido os braços vão à frente; nas curvas o corpo inclina; ao frear ele se ergue; subindo, um braço para o alto; descendo, braços abertos; de costas e de lado, inclina para o lado do movimento |
| Subir ou descer não mudava a postura | Deitado, o corpo acompanha a inclinação do caminho |
| Decolava e pousava sem transição | Impulso na decolagem; as pernas se estendem antes do chão e o pouso é suave |
| Soltar o voo no alto | Vira queda, com as fases e a aterrissagem da Fase 3 |

O desenho **não move a pessoa**: a posição continua vindo da ilha. Quem enviou animação própria de voo continua vendo a sua.

## Medições do vídeo

Fim de cada trecho, no corpo "Depois" (inclinação positiva: cabeça para baixo; rolagem positiva: lado direito para baixo):

| Trecho | Velocidade horizontal | Deitado (0 a 1) | Inclinação | Rolagem | Braços à frente (0 a 1) |
|---|---:|---:|---:|---:|---:|
| Pairando | 0,0 m/s | 0,0 | 0° | 0° | 0,0 |
| Para a frente | 7,5 m/s | 1,0 | 0° | 0° | 0,0 |
| Rápido | 14,0 m/s | 1,0 | 0° | 0° | 1,0 |
| Curva rápida | 14,0 m/s | 1,0 | 0° | 29° | 1,0 |
| De costas | 7,5 m/s | 0,0 | -20° | 0° | 0,0 |
| De lado | 7,5 m/s | 0,0 | 0° | 24° | 0,0 |
| Subindo | 6,0 m/s | 0,0 | 6° | 0° | 0,0 |
| Descendo | 0,0 m/s | 0,0 | -8° | 0° | 0,0 |

A velocidade é a maior do trecho; em "Subindo" ela ainda é a do voo de lado que terminou.

## Testes

- **Unity, EditMode: 315 de 315.** Quatro são novos: as regras da pose (pairar, frente, costas, curva, freio, subida, descida, chão); o voo rápido na física; o corpo do jogo decola, paira em pé, se deita com os braços à frente, inclina na curva, freia, solta o voo e cai, e pousa suave, sem o desenho mover a pessoa.
- **Autoteste multiplayer no editor, com janela, sem fotos: aprovado, 411 verificações** (uma nova: outro jogador vê o voo rápido).
- **Fora do Unity:** servidor de ilha 69 de 69; API e código compartilhado 2655 aprovados e 49 pulados por exigirem PostgreSQL. Um teste de velocidade de busca falhou numa execução com a máquina carregada e passou ao repetir.
- Corrigido no autoteste: o passo da música da ilha falhou duas vezes porque o serviço relia a ilha no meio dele; o serviço agora fica parado durante o passo.
- Corrigido no gravador de vídeos: a primeira gravação deste voo mostrava o corpo puxado para a direção errada (só o gravador; o jogo não).

## Arquivos

- Novos em `unity/UnityClient/Assets/LifeVerse/Avatar/`: `Flight.cs` (regras), `SkeletalBody.Flight.cs`.
- `shared/Networking/AuthoritativeMovement.cs` (voo rápido).
- Alterados: `SkeletalBody.cs`, `AvatarView.cs`, `LocalPlayer.cs`, `FollowCamera.cs`, `LocomotionShots.cs`, `SettingsEffects.cs`, `ControlWindows.cs`, autoteste.
- `Tests/EditMode/FlightTests.cs`.

## Recursos e licenças

Nenhum recurso novo. Animações usadas: `FlyIdle` e `FlyMove` (já no jogo) e `Jump_Start` e `Jump_Land` do Universal Animation Library (CC0) na decolagem e no pouso. Não foi encontrado pacote gratuito adequado de voo: o resto é calculado.

## Limitações

1. Os movimentos de voo são calculados sobre duas animações; não têm o acabamento de animações feitas para cada situação. É a parte com maior risco de não parecer natural, como dito na auditoria.
2. De costas e de lado só aparecem em primeira pessoa (em terceira o corpo vira para onde vai).
3. Sem som de vento nem rastro no voo rápido.
4. O voo continua sem inércia própria: a ilha acelera e freia depressa, como antes.
5. Corpos simples (sem esqueleto) só deitam mais no voo rápido.
6. Não verificado: jogo montado, servidor publicado, outra pessoa jogando, FPS.
