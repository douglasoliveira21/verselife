# Locomoção dos avatares: Fase 3 (pulos, quedas e aterrissagens)

29 e 30/11/2026. Feito e verificado nesta máquina. **Só o jogo mudou**: a física, o servidor de ilha, a API e o protocolo são os mesmos. Nada foi publicado.

Vídeo antes e depois: [fase-3/pulos.mp4](fase-3/pulos.mp4) (**"Depois" é o boneco da frente, à esquerda**). Nesta ordem: pulo parado, pulo correndo, queda de 2,5 m, queda de 12 m. As alturas e velocidades vêm da própria física da ilha.

Quadros: [pulo parado](fase-3/pulo.png) · [quedas](fase-3/quedas.png).

## O que mudou

| Antes | Agora |
|---|---|
| Pulo e queda com uma animação cada, o corpo deitado como se voasse | Impulso e pernas recolhidas na subida, flutuação no alto, corpo aberto em queda longa, pernas estendidas para o chão pouco antes de tocar |
| Nenhuma aterrissagem | Três intensidades, pela velocidade da queda: os joelhos cedem, o tronco inclina, os braços buscam equilíbrio e a pessoa se levanta |
| Sem som | Um baque, mais forte e grave quanto maior a queda (segue a opção "Som de passos") |
| Sem poeira | Poeira nas aterrissagens médias e fortes (segue a opção "Partículas") |
| Câmera parada | Um afundamento curto na terceira pessoa nas médias e fortes. **Opção nova: "Movimento da câmera ao aterrissar"** (Configurações, Câmera); "Reduzir movimento" também desliga, e na primeira pessoa mantém os olhos na altura |
| Depois de parar, os pés podiam ficar afastados | Um pé de cada vez volta ao lugar com um passo pequeno |

| Aterrissagem | Velocidade ao tocar | Exemplo | Quadril desce | Duração parado | Poeira |
|---|---|---|---:|---:|:-:|
| (não conta) | até 2,5 m/s | degrau | — | — | — |
| Leve | até 6,3 m/s | pulo no plano (5,2) | cerca de 12 cm | 0,4 s | não |
| Média | até 10 m/s | queda de 2,5 m (7,0) | cerca de 27 cm | 0,65 s | sim |
| Forte | acima | queda de 12 m (15,3) | cerca de 47 cm | 1,1 s | sim |

Andando ou correndo, a aterrissagem é mais rasa (45%) e mais curta, e **nunca prende o movimento**. Não há dano nem morte. O pulo começa no mesmo instante de sempre: o servidor lança a pessoa quando a tecla é apertada, e a preparação do salto é só desenho, durante a subida.

Quem enviou uma animação própria para pular, cair ou aterrissar continua vendo a sua, como foi gravada.

Todos os jogadores veem o mesmo, porque tudo sai do que o servidor já envia (posição, velocidade e estado).

## Medições do vídeo

| Cena | Tempo no ar | Velocidade ao tocar | Aterrissagem | Quadril no ponto mais baixo, antes | depois | Poeira (grãos) |
|---|---:|---:|---|---:|---:|---:|
| Pulo parado | 1,03 s | 5,18 m/s | leve | 0,99 m | 0,87 m | 0 |
| Pulo correndo | 1,03 s | 5,18 m/s | leve | 0,90 m | 0,89 m | 0 |
| Queda de 2,5 m | 0,70 s | 6,95 m/s | média | 0,99 m | 0,72 m | 16 |
| Queda de 12 m | 1,53 s | 15,32 m/s | forte | 0,99 m | 0,52 m | 34 |

Em pé, o quadril fica a cerca de 0,99 m. No pulo correndo, o "antes" mostra 0,90 m porque é o balanço normal da corrida antiga, não um agachamento.

Efeito no andar (Fase 2), medido de novo: andando, correndo, de costas, de lado e em curva continuam iguais (até 0,02 m/s de deslizamento em movimento contínuo). Na troca de correr para andar de costas melhorou (1,17 para 0,60 m/s).

## Testes

- **EditMode: 308 de 308.** Cinco são novos: a força da aterrissagem pela velocidade; a pose no ar pela velocidade e pela altura; um pulo pela física da ilha pousa leve uma vez, 2,5 m pousa médio, 12 m pousa forte, ser teleportado não conta; a câmera; o corpo do jogo recolhe as pernas, cede os joelhos com os pés no chão e respeita a animação própria.
- **Autoteste multiplayer no editor, com janela: aprovado, 407 verificações** (uma nova: outro jogador vê o pulo, o corpo no ar e a aterrissagem leve).
- Dois testes antigos foram ajustados, sem desativar nada: a contagem de opções das configurações (209 para 210) e um da primeira pessoa que dependia da duração do último quadro do editor.

## Desempenho

Nenhum custo mensurável a mais: 24 corpos completos andando continuam em cerca de 2,1 ms de processador por quadro (um clipe só: 1,5 ms). O pulo faz o mesmo tipo de trabalho; a poeira são no máximo 34 partículas por aterrissagem. FPS no jogo montado: não medido.

## Arquivos

- Novos em `unity/UnityClient/Assets/LifeVerse/Avatar/`: `Airtime.cs` (regras), `SkeletalBody.Air.cs`, `LandingDust.cs`.
- Alterados: `AvatarView.cs` (percebe a aterrissagem), `SkeletalBody.cs`, `SkeletalBody.Locomotion.cs`, `AvatarSounds.cs`, `FollowCamera.cs`, `LocalPlayer.cs`, `LocomotionShots.cs`, `Audio/Sounds.cs`, as configurações (`UI/SettingsCatalog*.cs`, `SettingsEffects.cs`, `GameApp.cs`) e o autoteste.
- `Tests/EditMode/AirtimeTests.cs`.

## Recursos e licenças

Nenhum recurso novo baixado. Usadas agora três animações do Universal Animation Library (CC0, já no jogo): `Jump_Start`, `Jump_Loop` e `Jump_Land`; a queda livre é a animação `Fall` que o jogo já tinha. O som do baque é calculado pelo próprio jogo, e a poeira usa o material de partículas que já existia.

## Limitações

1. O som e a poeira são simples: o baque é sintetizado (não é gravação) e não muda com o tipo de chão.
2. Não há rolamento nem animação de queda muito forte: a aterrissagem forte é um agachamento fundo.
3. A subida e o alto do pulo são parecidos entre pulo parado e correndo.
4. Ao cair na água não há respingo (não faz parte desta fase).
5. A opção nova de câmera não é guardada na conta (isso mudaria a API).
6. Não verificado: jogo montado, ouvir o som numa sessão real, a câmera jogando, outra pessoa no servidor real, quedas sobre objetos e escadas filmadas.
