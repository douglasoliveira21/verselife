# Publicar a 0.9.9 (sons de movimento)

Preparado em 5/12/2026. A 0.9.9 é a 0.9.8 ([como foi publicada](PUBLICAR-0.9.8.md)) com os sons de movimento novos:
- **uma pisada a cada passo**, quando o pé firma no chão, com o som do que está embaixo: grama, terra, areia, neve e grama seca (macio), rocha (duro), cascalho, lama, piso em construções e objetos, e respingo em água rasa. Correndo, a pisada é mais pesada; agachado, mais leve. A mesma gravação nunca toca duas vezes seguidas. Antes era um único som contínuo de tênis no concreto.
- **pular:** a roupa farfalha e o pé dá o impulso. **Cair:** o baque de antes, mais as duas pisadas no chão.
- **voar:** o ar passando, mais alto e agudo quanto mais rápido (também numa queda rápida).
- **nadar:** braçadas para todos os avatares, em 3D (antes só a sua, sem posição no espaço).

32 gravações CC0 (domínio público), créditos em `assets/licenses/Steps-CC0.txt`. O vento e a braçada são feitos pelo próprio jogo.

O jogo foi compilado a partir do commit `9ab3a29`.

## 1. API e servidor da ilha
**Nada a fazer.** Continuam valendo a API do `main` e o servidor da ilha `unity-server-0.9.8` ([publicação da 0.9.8](PUBLICAR-0.9.8.md)). Os sons são só do jogo.

## 2. Publicar o jogo
| Arquivo (em `artifacts\unity-0.9.9\`, fora do git) | Bytes | SHA-256 |
|---|---|---|
| `LifeVerse-Setup-0.9.9-unity.exe` (enviar no painel) | 100.650.604 | `f03a72f998b0df6fa1075dfc6eaeb65c61cd255102aa013c5a212524d0c9d57c` |
| `LifeVerse-unity-windows-0.9.9.zip` (o jogo sem instalador) | 121.889.566 | `7497935ac482d926bc3fa09b76377cbecc3064bc30225d5960ef36d3233b53b1` |

Painel → **Versão do jogo** → escolher `LifeVerse-Setup-0.9.9-unity.exe` → **Opcional** → texto abaixo → **Enviar e publicar**.

Tornar obrigatória ou não fica a seu critério: quem está na 0.9.8 entra nas mesmas ilhas, só com os sons antigos.

### Texto para "o que mudou"
> Os passos agora soam a cada pisada e mudam com o chão: grama, areia, pedra, cascalho, lama, piso e água rasa. Pular, cair, voar e nadar ganharam sons próprios.

## 3. Conferir no jogo
- Andar na grama e depois sobre uma construção: o som da pisada muda.
- Correr: as pisadas ficam mais rápidas e pesadas. Parar: o som para junto.
- Pular e cair de um lugar alto: a roupa no pulo; o baque e os pés na queda.
- Voar devagar e depois rápido (Shift): o vento cresce.
- Nadar: as braçadas; com outra pessoa por perto, ouvir as dela vindo do lado dela.
- Configuração → desligar os passos: somem pisadas, vento, pulo e braçadas.

## Se algo der errado
- Retirar a publicação no painel volta a oferecer a 0.9.8.

## O que foi verificado (5/12/2026)
- **EditMode:** 443 aprovados de 445, 0 falhas (2 medições manuais puladas).
- **Autoteste do mundo** na build de desenvolvimento: aprovado, 443 verificações (a nova confere as 32 gravações no build, uma pisada por passo e mais na corrida, rocha e grama, água rasa, o vento pela velocidade, as braçadas e o pulo).
- **Autoteste do mundo no pacote 0.9.9** (`artifacts\unity-0.9.9\windows`, o mesmo conteúdo do instalador): **aprovado, 443 verificações**. A versão gravada no pacote é 0.9.9.

## O que não foi verificado
- Ouvir no jogo de verdade: os volumes e a gravação escolhida para cada chão foram decididos por medição, não de ouvido.
- O instalador sendo executado sobre uma versão instalada.
