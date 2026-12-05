# Publicar a 0.9.7 (o seu nome não some mais da cabeça)

Preparado em 5/12/2026. A 0.9.7 é a 0.9.6 ([como foi publicada](PUBLICAR-0.9.6.md)) com uma correção:
- o seu nome e o seu grupo, em cima da cabeça, não somem mais "do nada". A causa era a câmera da cena inicial, que ficava ligada durante a partida: os nomes mediam a distância a partir dela, e não da câmera do jogo, então o seu sumia a 45 m daquele ponto. Agora essa câmera fica desligada enquanto a ilha está aberta. Os textos sobre objetos tinham o mesmo problema e também foram corrigidos. Além disso, ela deixa de desenhar a ilha uma segunda vez e de ter um segundo ouvido de áudio.
- o seu nome também não some mais quando o chão atrás puxa a câmera para perto da cabeça; ele só some em primeira pessoa.

O jogo foi compilado a partir do commit `4699fb4`. O GPU Resident Drawer continua ligado, como na 0.9.6.

> Um primeiro pacote 0.9.7, montado de `73dbe8d`, não corrigia a causa real e foi substituído por este (os arquivos abaixo são os novos).

## 1. API e servidor da ilha
**Nada a fazer.** A 0.9.7 não muda a API, o protocolo nem o servidor da ilha. Continuam valendo a API do `main` e o servidor `unity-server-0.9.5` da [publicação da 0.9.5](../edicao/PUBLICAR-0.9.5.md).

## 2. Publicar o jogo
| Arquivo (em `artifacts\unity-0.9.7\`, fora do git) | Bytes | SHA-256 |
|---|---|---|
| `LifeVerse-Setup-0.9.7-unity.exe` (enviar no painel) | 99.998.969 | `3864c0ebc071a883a3d81c850ba289c5907b6f4ede2d110e605d74e1f5fdb73d` |
| `LifeVerse-unity-windows-0.9.7.zip` (o jogo sem instalador) | 121.126.911 | `197bb2a22eccffdc0cd26acabf19b5874416931e1491ee81a4ed317c0935b504` |

Painel → **Versão do jogo** → escolher `LifeVerse-Setup-0.9.7-unity.exe` → **Opcional** → texto abaixo → **Enviar e publicar**.

Tornar a atualização obrigatória ou não fica a seu critério: quem está na 0.9.6 continua entrando nas mesmas ilhas.

### Texto para "o que mudou"
> O seu nome e o seu grupo não somem mais de cima da cabeça enquanto você anda pela ilha, e os textos sobre os objetos aparecem quando devem.

## 3. Conferir no jogo
- Andar para longe pela ilha, a mais de 50 m do ponto de chegada, e girar a câmera em volta: o seu nome continua em cima da cabeça.
- Passar para primeira pessoa: o seu nome some; ao voltar para terceira pessoa, ele volta.

## Se algo der errado
- Retirar a publicação no painel volta a oferecer a 0.9.6.

## O que foi verificado (5/12/2026)
- **EditMode:** 443 aprovados de 445, 0 falhas (2 medições manuais puladas), com o teste `NameTagTests`.
- **Autoteste do mundo no pacote 0.9.7** (`artifacts\unity-0.9.7\windows`, o mesmo conteúdo do instalador): **aprovado, 442 verificações**. Duas são novas: só a câmera do jogo é a principal e só ela ouve; e o próprio nome fica sobre a cabeça com a câmera girando 360°, de cima e de baixo. A versão gravada no pacote é 0.9.7.

## O que não foi verificado
- A correção vista no jogo de verdade, andando pela ilha.
- O ganho de desempenho de não desenhar a ilha duas vezes (não medido).
- O instalador sendo executado sobre uma versão instalada.
- Outra placa de vídeo além da RTX 2060 Super desta máquina.
