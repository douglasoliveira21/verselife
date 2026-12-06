# O tempo das ilhas: chuva, chão molhado, poças, tempo fixo ou aleatório

Pedido do dono em 6/12/2026:
- melhorar os gráficos do tempo, principalmente a chuva, com gotas, poças e chão molhado em qualquer ilha;
- deixar o dono da ilha escolher entre um tempo fixo e um aleatório;
- tirar o som do vento no tempo limpo;
- diminuir o vento no tempo nublado e na neblina.

![As seis situações, fotos com GPU](clima-folha.png)

*Da esquerda para a direita, em cima: limpo; começo de chuva (anéis no chão); chão encharcado com poça. Embaixo: temporal no clarão de um raio; chuva à noite; sol depois da chuva, com as poças.*

## 1. Tempo fixo ou aleatório (dono da ilha)

**Onde:** Gerenciar a ilha › Ambiente › Clima. Há uma opção nova, **"Aleatório (muda a cada 20 min)"**, e uma predefinição nova, **"Tempo que muda"**. Os tempos fixos continuam os mesmos: limpo, nublado, neblina, chuva e tempestade.

**Como o aleatório funciona** (`shared/Land/WeatherCycle.cs`):
- **Períodos:** o dia é dividido em períodos de 20 minutos. O tempo de cada período sai da identidade da ilha e do número do período.
- **Sem servidor:** todo mundo na ilha vê o mesmo tempo ao mesmo tempo. O servidor não manda nada e nada é guardado.
- **Chances:** limpo 40 %, nublado 25 %, chuva 15 %, neblina 10 %, tempestade 10 %.
- **Tempestade:** nunca vem logo depois de um céu limpo ou de neblina. Nesse caso vira chuva.
- **Cada ilha tem o seu ciclo:** ilhas diferentes têm tempos diferentes na mesma hora.
- **Terrenos:** um terreno também pode escolher "random" no seu ambiente. A lista de tempos é a mesma do jogo e da API, e um teste confere isso.
- **A escolha pessoal continua valendo:** Mundo › hora e clima só na minha tela.

**API:** `LandPresentation.Weathers` passou a aceitar `random`, e a lista de predefinições ganhou "Tempo que muda".
- **Precisa de implantação**, com autorização do dono.
- **Até lá:** a produção recusa "Aleatório" com a mensagem "Clima desconhecido.".
- **Jogos antigos:** o jogo até a 0.9.12 não conhece `random` e mostra tempo limpo numa ilha aleatória.

## 2. Chuva (`World/IslandEnvironment.Rain.cs`)

| Parte | O que mudou |
|---|---|
| Gotas | Uma textura de gota com cabeça e cauda que some, em vez de um retângulo liso. São mais densas perto da câmera e de tamanhos diferentes. Uma gota colada ao olho continua fina (`maxParticleSize`). |
| Luz das gotas | Acompanha o céu: claras de dia, escuras à noite, brancas num raio. Antes tinham a mesma cor a qualquer hora. |
| Vento | Na tempestade a chuva cai inclinada; na chuva, um pouco. |
| Entrada e saída | A chuva entra e sai em 6 segundos, e as nuvens escurecem aos poucos. Antes mudava de uma vez. |
| Respingos | Anéis que se abrem onde a gota cai, no chão e no mar, até 16 m da câmera, uns 340 por segundo no temporal. Cada um solta duas gotinhas que pulam. |
| Raios | Só na tempestade, a cada 7 a 23 segundos. O clarão pisca duas vezes, ilumina o chão e o céu, e o trovão vem 0,6 a 4 segundos depois (som novo em `AmbientSynth`). |
| Brilho do sol | Na chuva, na tempestade e na neblina, o sol não faz reflexo no chão molhado. A luz dele continua chegando, como no Godot. |

## 3. Chão molhado e poças

**Chão molhado** (`TerrainView.SetWetness`), em qualquer ilha:
- **Aparência:** com a chuva o terreno fica mais escuro (até 62 % da cor) e brilhante (suavidade de 0,06 para 0,55, reflexo de 2 %, como a água).
- **Quanto tempo leva:** encharca em 30 s de tempestade ou 50 s de chuva. Seca em 2,5 min ao sol, e mais devagar à noite.

**Poças** (`World/RainPuddles.cs`):
- **Quando:** aparecem quando o chão passa de meio molhado e somem quando seca.
- **Onde:** só em chão plano e acima do mar, em lugares tirados da ilha e de uma grade de 6,5 m. Por isso uma poça está sempre no mesmo lugar, para todos.
- **Forma:** água escura, quase espelho, que reflete o céu. Cada poça tem um de quatro formatos, tamanho de 0,8 a 2,7 m e um giro próprio, e segue o relevo.
- **Quantas:** no máximo 64, as mais próximas, até 46 m. Elas só são refeitas quando a câmera anda 4 m ou o terreno muda.
- **Sem decalques:** os decalques do HDRP estão desligados no projeto e ligá-los pesaria em tudo, então as poças são malhas próprias.

**Materiais novos:** `WorldAssets.BuildWeatherBatch` cria `RainMaterial` (com a textura da gota), `RainSplashMaterial` e `PuddleMaterial`.

## 4. Som do vento (`Audio/AmbientSound.cs`)

| Tempo | Vento no chão antes | Agora |
|---|---|---|
| Limpo | 0,055 (mais no alto) | **0**, nem no alto |
| Neblina | 0,075 | **0,025** |
| Nublado | 0,09 | **0,04** |
| Chuva | 0,145 | 0,13 |
| Tempestade | 0,335 | 0,33 |

No alto, o vento é até 50 % mais forte. O barulho do voo rápido não mudou.

## 5. Testes e resultados (6/12/2026)

- **.NET:** 2915 aprovados, 0 falhas. São 7 testes novos em `WeatherCycleTests`:
  - todos veem o mesmo tempo, que dura 20 min;
  - o tempo muda ao longo do dia e é diferente entre ilhas;
  - as chances;
  - a tempestade nunca vem logo depois de céu limpo ou de neblina;
  - momentos antes de 1970;
  - a API aceita `random` e a lista é a mesma do jogo;
  - o trovão.

  O teste das predefinições passou de 6 para 7.
- **EditMode:** 481 aprovados de 483, 0 falhas (2 medições manuais puladas). São 8 testes novos em `WeatherTests`:
  - aleatório segue o ciclo e muda;
  - a chuva entra devagar, o chão encharca e seca;
  - o chão molhado fica escuro e brilhante;
  - poças só em chão plano e acima do mar, sempre no mesmo lugar;
  - poças aparecem com o chão molhado;
  - respingos;
  - raio e trovão só na tempestade;
  - o vento de cada tempo.

  `AudioTests` foi atualizado: o vento sobe com a altura agora é medido no tempo nublado, porque o limpo não tem vento.
- **Autoteste do mundo no jogo compilado:** aprovado, **461 verificações** (eram 455).
  - Numa rodada anterior, um passo sem relação com o tempo falhou: abrir duas vezes o "Sobre" abriu duas janelas. A rodada seguinte, sem mudar nada, passou.
  - O bloco do tempo põe o preset "Alto" e depois volta ao anterior. Um passo anterior deixa o jogo no "Baixo", em que a chuva é fina e não há neblina. Os passos novos conferem:
  - o tempo conhece a ilha e o chão;
  - no temporal a chuva cai, deixa anéis e molha o chão;
  - encharcado, as poças aparecem;
  - o raio clareia e o trovão vem depois;
  - no tempo limpo não há vento;
  - o aleatório é o do ciclo da ilha.
- **Fotos com GPU:** `LifeVerse.exe -lifeverse-weather-shots PASTA\weather` (`World/WeatherShots.cs`):
  - [folha](clima-folha.png);
  - [chuva](clima-rain.png);
  - [encharcado](clima-soaked.png);
  - [temporal](clima-storm.png);
  - [noite](clima-night.png);
  - [depois da chuva](clima-after.png).
- **Foto do jogo de verdade, no autoteste:** [temporal](clima-jogo-temporal.png), com a câmera do jogo no preset "Alto".

**Defeitos achados pelas fotos e corrigidos:**
- **Poças quadradas:** o reflexo do céu ia para o quadrado inteiro (`_EnableBlendModePreserveSpecularLighting` do HDRP). Além disso, a borda saía com 28 % de transparência, porque o `Mathf.SmoothStep` do Unity mistura dois valores e não é o `smoothstep` dos shaders.
- **Gotas quase invisíveis:** eram finas e esparsas demais.
- **Reflexo do sol no chão molhado durante a tempestade.**

## 6. O que não foi verificado

- **Jogar de verdade numa ilha com chuva:** com outra pessoa, para ver as poças nos mesmos lugares, e em telas e placas de vídeo diferentes. O custo em quadros por segundo não foi medido.
- **Dentro de casas:** a chuva e os respingos não sabem de telhados. Os objetos não têm colisor no cliente, então chove dentro de uma casa como antes. Os anéis aparecem no chão debaixo dela.
- **Objetos molhados:** só o terreno molha. Pedras, telhados e avatares não mudam.
- **A API com `random` em produção:** não foi implantada.
- **No preset "Baixo":** a chuva é menos densa (40 %) e a neblina está desligada, como já era. As fotos são do "Alto".
