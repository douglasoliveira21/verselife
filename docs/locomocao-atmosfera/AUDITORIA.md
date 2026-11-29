# Locomoção dos avatares e atmosfera: auditoria (Fase 1)

29/11/2026. Leitura do código, medições nesta máquina e pesquisa de recursos. **Nenhum código do jogo foi alterado** nesta fase. Continuação: [Fase 2](FASE-2.md).

## 1. Resumo

O jogo tem uma base pequena e coerente (movimento decidido pelo servidor, animações próprias, céu e mar próprios), mas está longe do pedido. Cinco pontos mudam o plano:

1. **Os pés patinam por construção.** As animações tocam sempre na mesma velocidade, e o personagem anda 1,4 a 2,6 vezes mais rápido que elas.
2. **O protocolo de rede está sem espaço.** Os 8 bits das teclas estão todos usados: agachar e correr em três ritmos exigem uma versão nova do protocolo, com jogo e servidor de ilha publicados juntos.
3. **Cada jogador vê um horário diferente**, a não ser que o dono fixe a hora da ilha. O dia corre no computador de cada um, começando ao meio-dia quando ele entra (um dia a cada 20 minutos).
4. **Sentar em objetos só aparece para quem sentou.** Os outros veem a pessoa sentada no chão, e no chão ela flutua cerca de meio metro.
5. **Faltam animações gratuitas para parte dos 55 estados.** O melhor pacote livre encontrado cobre, na versão grátis, menos direções do que o pedido.

## 2. Como é hoje

| Área | Estado atual | Onde |
|---|---|---|
| Física | Servidor a 60 Hz com as mesmas regras no cliente (previsão e reconciliação). Andar 3,2 m/s, correr 6,4, voar 7,5, nadar 3,5/5; pulo 5,2 m/s; acelera a 40 e freia a 60 m/s² (velocidade cheia em 0,1 a 0,2 s) | `shared/Networking/AuthoritativeMovement.cs` |
| Colisão | Terreno e formas simples; cápsula fixa de 1,8 m; degrau de 0,4 m; não há agachar | `shared/Networking/ObstacleField.cs` |
| Rede | Posição, velocidade, direção e um estado (11 valores); 20 fotos por segundo; raio de 100 m | `NetworkProtocol.cs`, `unity/UnityWire` |
| Outros jogadores | Aproximação suave até a posição recebida, com previsão de até 0,2 s | `Avatar/AvatarView.cs` |
| Animação | **Sem Animator do Unity.** Amostrador próprio que aplica rotações a qualquer esqueleto humanoide carregado em tempo de execução; uma animação por vez, com cruzamento fixo de 0,2 s; sentar, gestos e o corpo simples são poses calculadas | `Avatar/SkeletalBody.cs`, `shared/Avatar/AnimationClips.cs` |
| Animações incluídas | Idle, Walk, Run, Jump, Fall, FlyIdle, FlyMove, Swim, SwimIdle, WalkBackwards, JumpDown, FallFlat, DynamicPose, Typing (esqueleto Mixamo) | `Avatar/Resources/Animations` |
| Substituição pelo jogador | Existe: 18 estados, arquivos próprios `.glb` validados, variações prontas | `AnimationStates` |
| IK | Nenhum (pés, mãos ou quadril). Só a inclinação da cabeça de quem está em primeira pessoa é enviada aos outros | `HeadLook` |
| Detalhe por distância | Existe: completo, reduzido, simples e oculto, com orçamento de triângulos | `AvatarDetailPlanner` |
| Câmera | Própria (órbita, primeira pessoa, solta, foco), sem Cinemachine | `Avatar/FollowCamera.cs` |
| Sons de passos | Um laço único, mais rápido ao correr; sem som de impacto | `AvatarSounds.cs` |
| Céu | Shader próprio (degradê, disco do sol, nuvens de ruído); **sem lua visível, fases ou estrelas** | `World/IslandSky.cs` |
| Luz | Sol direcional; "lua" é uma luz azulada sem sombra no lado oposto ao sol; exposição fixa (EV 13,5) | `World/IslandEnvironment.cs` |
| Ambiente por ilha | API com horário, clima, névoa, luz e cor do céu; 6 predefinições e 8 salvas pelo dono; consultada a cada 30 s | `backend/Modules/Worlds/IslandEnvironment.cs` |
| Mar | Shader próprio com ondas, espuma e reflexo do sol | `World/Shaders/Ocean.shader` |
| Luzes de objetos | Existem (até 16, 4 com sombra); sem horário de acender | `WorldObjects.Resources.cs` |
| HDRP | Volumetria, SSAO, SSR e sombras de contato disponíveis; **nuvens volumétricas e água do HDRP desligadas** | `Settings/LifeVerse-HDRP.asset` |

## 3. Problemas encontrados

| # | Problema | Evidência | Efeito |
|---|---|---|---|
| 1 | Velocidade da animação independe da velocidade real | Medido nos arquivos: o passo de `Walk` equivale a 1,66 m/s contra 3,2 do jogo (1,9×); `Run`, 4,55 contra 6,4 (1,4×); de costas, 1,21 contra 3,2 (2,6×) | patinação |
| 2 | `WalkBackwards` e `JumpDown` nunca são pedidas; não há lateral | `DefaultClips.StateOf` só pede `Walk`; em terceira pessoa o corpo vira para onde anda, em primeira anda de costas com a animação de frente | direção errada |
| 3 | Pulo e queda têm uma animação cada, sem relação com a física; não há aterrissagem | `SkeletalBody.Tick`; "Landing" só toca se o jogador enviar a própria | sem peso nem impacto |
| 4 | Voo usa só a velocidade horizontal | `ActivityOf`: subir, descer, lado e ré usam a mesma animação | voo rígido |
| 5 | Sem início, parada nem giro no lugar | corpo parado gira como um bloco | movimento artificial |
| 6 | Assento conhecido só localmente | comentário em `LocalPlayer.cs` | outros veem a pessoa no chão |
| 7 | Sentar no chão flutua | [foto](../design/primeira-pessoa/depois-ar-e-agua.jpg), última linha | defeito visível |
| 8 | Horário não sincronizado | `IslandEnvironment.Update` soma o tempo local; nada define a hora ao entrar | jogadores veem céus diferentes |
| 9 | Noite quase preta, sem estrelas nem lua | [noite](../design/atmosfera/antes/ceu-night.jpg) | não se enxerga |
| 10 | Pôr do sol sem tons quentes | [17h57](../design/atmosfera/antes/ceu-sunset.jpg) | sem golden hour |
| 11 | Borda do fundo do mar aparece como uma linha reta | [ilha](../design/atmosfera/antes/ceu-island.jpg), canto inferior esquerdo | acabamento |
| 12 | Animações Mixamo sem registro de origem e licença | `THIRD-PARTY-NOTICES.txt` não as cita | risco de distribuição |

Outras fotos do estado atual: [terreno](../design/atmosfera/antes/ceu-ground.jpg), [praia](../design/atmosfera/antes/ceu-beach.jpg), [ondas](../design/atmosfera/antes/ceu-waves.jpg), [chuva](../design/atmosfera/antes/ceu-rain.jpg), [tempestade](../design/atmosfera/antes/ceu-storm.jpg), [submerso](../design/atmosfera/antes/ceu-under.jpg).

## 4. Desempenho de referência

RTX 2060 SUPER, i5-12400, janela 1920×1080, jogo 0.7.5; 600 objetos e 24 avatares **do corpo simples** andando (não representa 24 corpos completos).

| Predefinição | FPS | Quadro médio | Pior 1% | CPU | GPU | Chamadas de desenho |
|---|---:|---:|---:|---:|---:|---:|
| Baixo | 94 | 10,6 ms | 16,0 ms | 10,6 ms | 9,5 ms | 5.384 |
| Médio | 95 | 10,6 ms | 13,6 ms | 10,5 ms | 8,7 ms | 4.670 |
| Alto | 88 | 11,3 ms | 15,6 ms | 11,3 ms | 10,0 ms | 7.735 |
| Ultra | 86 | 11,6 ms | 17,2 ms | 11,6 ms | 9,7 ms | 11.327 |

Para 60 FPS sobram cerca de 5 ms. Nuvens volumétricas, IK e corpos completos precisam caber aí; a medição será refeita com os corpos do jogo antes e depois de cada fase.

## 5. Os 55 estados

**Hoje:** ✔ animação própria · ◐ genérica ou pose calculada · ✘ não existe.
**Fonte proposta:** **J** já no jogo · **U** Universal Animation Library, versão grátis (CC0) · **C** calculada ou combinada pelo jogo · **M** baixada do Mixamo por você.

| # | Estado | Hoje | Fonte | # | Estado | Hoje | Fonte |
|---|---|:-:|:-:|---|---|:-:|:-:|
| 01 | Idle | ✔ | J | 29 | Land Recovery | ✘ | C |
| 02 | Idle Variation | ✘ | U+C | 30 | Crouch Enter | ✘ | C |
| 03 | Walk Start | ✘ | C | 31 | Crouch Idle | ✘ | U |
| 04 | Walk Forward | ◐ patina | J | 32 | Crouch Forward | ✘ | U |
| 05 | Walk Backward | ✘ (arquivo sem uso) | J | 33 | Crouch Backward | ✘ | C/M |
| 06 | Walk Left | ✘ | C/M | 34 | Crouch Left | ✘ | C/M |
| 07 | Walk Right | ✘ | C/M | 35 | Crouch Right | ✘ | C/M |
| 08 | Walk Stop | ✘ | C | 36 | Crouch Exit | ✘ | C |
| 09 | Run Start | ✘ | C | 37 | Sit Enter | ✘ | U |
| 10 | Run Forward | ◐ patina | J/U | 38 | Sit Idle | ◐ | U |
| 11 | Run Backward | ✘ | C/M | 39 | Sit Variation | ◐ só corpo simples | U+C |
| 12 | Run Left | ✘ | C/M | 40 | Sit Exit | ✘ | U |
| 13 | Run Right | ✘ | C/M | 41 | Ground Sit | ◐ flutua | C/M |
| 14 | Run Stop | ✘ | C | 42 | Ground Sit Exit | ✘ | C/M |
| 15 | Sprint | ✘ | U | 43 | Fly Takeoff | ✘ | C |
| 16 | Turn Left | ✘ | C/M | 44 | Fly Hover | ✔ | J |
| 17 | Turn Right | ✘ | C/M | 45 | Fly Forward | ✔ | J |
| 18 | Turn 180 | ✘ | C/M | 46 | Fly Backward | ✘ | C |
| 19 | Jump Start | ◐ | U | 47 | Fly Left | ✘ | C |
| 20 | Jump Ascend | ◐ | J/U | 48 | Fly Right | ✘ | C |
| 21 | Jump Apex | ✘ | C | 49 | Fly Ascend | ✘ | C |
| 22 | Jump Descend | ◐ | J | 50 | Fly Descend | ✘ | C |
| 23 | Fall Short | ◐ | J+C | 51 | Fly Fast | ✘ | C |
| 24 | Fall Long | ◐ | J | 52 | Fly Brake | ✘ | C |
| 25 | Fall Fast | ✘ | C | 53 | Fly Turn | ✘ | C |
| 26 | Land Soft | ✘ | U+C | 54 | Fly Landing | ✘ | C |
| 27 | Land Medium | ✘ | U+C | 55 | Fly To Fall | ◐ | C |
| 28 | Land Hard | ✘ | U+C | | | | |

Voo (43 a 55) não tem pacote gratuito adequado encontrado: sai da combinação das duas animações atuais com inclinação e membros calculados. É a parte com maior risco de não parecer natural.

## 6. Recursos gratuitos

| Nome | Link | Licença | Grátis | Unity 6 / HDRP | Uso em execução | Utilidade | Custo |
|---|---|---|---|---|---|---|---|
| Universal Animation Library (Quaternius) | [site](https://quaternius.com/packs/universalanimationlibrary.html) | CC0 | sim, versão "Standard" | arquivos GLB: servem ao nosso amostrador | sim | **recomendado**: Walk, Jog, Sprint, Crouch_Idle/Fwd, Jump_Start/Jump/Land, Sitting_Enter/Idle/Exit, Swim. Direções, giros, agachar de costas e sentar no chão são da versão paga | baixo; mapear os ossos precisa ser testado |
| Universal Animation Library 2 | [site](https://quaternius.com/packs/universalanimationlibrary2.html) | CC0 | parte grátis | idem | sim | gestos e parkour; pouco útil agora | baixo |
| Mixamo | [perguntas](https://helpx.adobe.com/creative-cloud/faq/mixamo-faq.html) | uso livre em jogos; fóruns da Adobe vedam redistribuir os arquivos soltos | sim, com conta | GLB após conversão | sim, embutido | cobre as direções que faltam; **não** oferecer como item do inventário. A página oficial não pôde ser lida nesta auditoria | baixo |
| Animation Rigging (Unity) | [manual](https://docs.unity3d.com/6000.6/Documentation/Manual/com.unity.animation.rigging.html) | licença de pacote Unity (conferir) | sim | sim | exige Animator | IK; **não se aplica** sem trocar o sistema de animação | médio |
| Animancer Lite | [site](https://kybernetik.com.au/animancer/) | Asset Store EULA | com limites | sim | **recursos pagos não funcionam no jogo montado** | descartado | — |
| Starter Assets ThirdPerson | [loja](https://assetstore.unity.com/packages/essentials/starter-assets-third-person-character-controller-196526) | Unity Companion | sim | pede Input System e Cinemachine | exige Animator | só referência | — |
| Human Basic Motions FREE | [itch](https://kevdev.itch.io/basic-motions-free) | texto da licença grátis não confirmado | sim | FBX para Animator | — | descartado até confirmar | — |
| CMU Mocap | [site](https://mocap.cs.cmu.edu/) | uso comercial indicado por terceiros; conversões podem ser NC | sim | precisa converter | sim | reserva; trabalhoso | — |
| Cinemachine 3 (Unity) | [manual](https://docs.unity3d.com/6000.2/Documentation/Manual/com.unity.cinemachine.html) | licença de pacote Unity (conferir) | sim | sim | sim | dispensável: a câmera própria já faz o pedido | — |
| HDRP: Physically Based Sky e Volumetric Clouds | [manual](https://docs.unity3d.com/Packages/com.unity.render-pipelines.high-definition@17.0/manual/create-a-physically-based-sky.html) | parte do HDRP já usado | sim | nativo | sim | **recomendado** para o céu; sem números para a RTX 2060: medir | alto nas nuvens |
| CGI Moon Kit (NASA) | [SVS 4720](https://svs.gsfc.nasa.gov/4720) | pede crédito; confirmar as diretrizes de mídia da NASA | sim | textura | sim | textura da lua | desprezível |
| Poly Haven | [licença](https://polyhaven.com/license) | CC0 | sim | sim | sim | materiais da cena de testes | — |
| Unity Particle Pack | [loja](https://assetstore.unity.com/?q=Unity%20Particle%20Pack) | Asset Store EULA (não conferida) | sim | conferir HDRP | sim | poeira de impacto; dá para fazer sem ele | baixo |

Regra geral da Asset Store: o conteúdo pode ir embutido no jogo, nunca solto para o jogador baixar ([termos](https://unity.com/legal/as-terms)). Nada foi baixado nesta fase.

## 7. Arquitetura proposta

**Manter o amostrador próprio e evoluí-lo**, em vez de migrar para o Animator do Unity. Os corpos e as animações dos jogadores chegam em tempo de execução; o Animator e o Animation Rigging pediriam avatar humanoide gerado em execução, um controlador compilado no editor e a conversão de cada arquivo enviado, trocando um sistema que funciona.

```
estado do servidor (posição, velocidade, direção, estado)
        │  derivado no cliente: velocidade relativa ao corpo, vertical, altura do chão, impacto
        ▼
máquina de estados (regras puras em shared/, testáveis sem Unity)
        ▼
camadas: base (mistura 2D por direção e velocidade, passos em fase)
         + ação (pulo, aterrissagem, giro, voo)
         + máscara do tronco (gestos, digitar)
         + aditivas (respiração, peso, olhar)
        ▼
ajustes no esqueleto: velocidade da passada, IK de duas juntas nos pés e mãos, quadril, cabeça
        ▼
corpo (próprio do jogador ou do jogo) + roupas e anexos
```

A maior parte sai **do que o servidor já envia**, igual para quem joga e para quem assiste, sem mudar o protocolo.

## 8. O que precisa da sua autorização

| # | Decisão | Recomendação | Consequência |
|---|---|---|---|
| D1 | Sistema de animação | evoluir o próprio | sem Animator nem Animation Rigging |
| D2 | Protocolo 13 (agachar, voo rápido, três ritmos, assento visível a todos, animação do assento) | sim, na Fase 4, tudo de uma vez | publicar jogo **e** servidor de ilha juntos |
| D3 | Aceleração e freio mais suaves no servidor | ajustar e comparar jogando | muda a sensação de controle |
| D4 | Céu: trocar o próprio pelo do HDRP | sim, com o atual como opção do preset Baixo até medir | aparência muda bastante |
| D5 | Horário da ilha pela API | horário-base e duração do dia no ambiente da ilha | mudança na API, sem migração de banco prevista; implantar |
| D6 | Baixar recursos | Universal Animation Library Standard (cerca de 15 MB) e textura da lua da NASA | você autoriza o download, ou baixa e me indica a pasta |
| D7 | Animações do Mixamo para o que falta | decidir depois de ver a Fase 2 | exige a sua conta |
| D8 | Gravar os vídeos pedidos | pacote Unity Recorder, só no editor | dependência nova; não há ffmpeg nesta máquina |

## 9. Fases

| Fase | Entrega | Precisa | Publica |
|---|---|---|---|
| 2 Locomoção | passada na velocidade real, direções, início e parada, giros, IK dos pés, olhar, respiração; sentar no chão sem flutuar | D1, D6 | só o jogo |
| 3 Pulos e quedas | fases pela velocidade, três quedas, aterrissagem por impacto, som, poeira, tremor de câmera opcional | — | só o jogo |
| 4 Interações | agachar com teste de teto, assentos com pontos definidos no construtor e vistos por todos | D2 | jogo, servidor e API |
| 5 Voo | decolagem, direções, subida, descida, frenagem, pouso, queda | D2 para voo rápido | jogo (e servidor) |
| 6 Atmosfera | céu, sol, lua com fases, estrelas, nuvens, horário igual para todos, predefinições, luzes programadas | D4, D5 | jogo e API |
| 7 Rede e desempenho | detalhe de animação por distância, interpolação, medições com vários jogadores | — | jogo |
| 8 Validação | cena de testes, vídeos, comparativos, relatório final | D8 | — |

Cada fase termina com testes, fotos ou vídeos reais e a sua aprovação antes da seguinte. "Qualidade AAA" não é prometida: o resultado será mostrado e julgado por você.

## 10. O que não foi verificado

- Animações foram avaliadas pelo código, pelas medições e por fotos; **não há vídeos** do estado atual.
- O desempenho não incluiu corpos completos nem voo.
- Licenças marcadas "conferir" ou "não confirmado" precisam ser lidas no pacote antes de usar.
- Nenhum recurso externo foi importado: a compatibilidade dos ossos é suposição até o teste.
