# Publicar a 0.9.12 (câmera ALT: gira só com Alt + botão esquerdo)

Preparado em 6/12/2026. O jogo foi compilado da árvore de trabalho sobre o commit `368e7a3`, com a mudança da câmera ainda sem commit. Por isso o `release.json` diz `368e7a3`.

## O que muda em relação à 0.9.11
- **Alt sozinho:** só mostra a lupa, que acompanha o mouse. Mover o mouse não gira mais nada.
- **Alt + botão esquerdo segurado:** pega o ponto sob a lupa e gira a câmera em volta dele, para os lados e para cima e para baixo.
- **Soltar o botão com Alt ainda apertado:** o giro para e a câmera fica onde está. A lupa volta a ser o cursor, e um novo clique pega outro ponto.
- **Roda com Alt:** continua aproximando e afastando.
- **Configuração removida:** saiu "Girar só movendo o mouse"; agora são 8 configurações da câmera ALT.
- **Alt + botão direito** não gira mais.

Quem ainda não tem a 0.9.11 recebe também tudo o que ela trouxe: a câmera ALT inteira (ver [PUBLICAR-0.9.11.md](PUBLICAR-0.9.11.md)).

## 1. API e servidor da ilha
Nada a fazer: a mudança é só no jogo.

## 2. Publicar o jogo

| Arquivo (em `artifacts\unity-0.9.12\`, fora do git) | Bytes | SHA-256 |
|---|---|---|
| `LifeVerse-Setup-0.9.12-unity.exe` (enviar no painel) | 100.700.585 | `8a0aefbbfc0d366a4015f466da5ad397833a75c200524bae4f301ea961dca8ee` |
| `LifeVerse-unity-windows-0.9.12.zip` (o jogo sem instalador) | 121.960.319 | `13a2078c854b7b3135cbdf3a279180960a86883fc5c6cd00e5a91fc1e3c555d0` |

Painel → **Versão do jogo** → escolher `LifeVerse-Setup-0.9.12-unity.exe` → **Opcional** → texto abaixo → **Enviar e publicar**.

- **Substitui a 0.9.11:** se a 0.9.11 ainda não foi publicada, basta publicar a 0.9.12.
- **Obrigatória ou não:** fica a seu critério. Hoje a mínima é a 0.9.10.

### Texto para "o que mudou"
> Câmera ALT: segure Alt e arraste com o botão esquerdo para girar em volta do que está sob a lupa; use a roda para chegar perto. A câmera acompanha o que se mexe e não atravessa paredes.

## 3. Conferir no jogo
1. Segurar Alt sobre um objeto e mover o mouse: a lupa aparece e acompanha o mouse, e a câmera **não** gira.
2. Com Alt, apertar o botão esquerdo e arrastar: a câmera gira em volta do objeto, para os lados e para cima e para baixo.
3. Soltar o botão sem soltar Alt: o giro para e a lupa volta a acompanhar o mouse.
4. Clicar de novo, com Alt, sobre outra coisa e arrastar: agora gira em volta dela.
5. Alt + roda: aproxima e afasta.
6. Soltar Alt: a câmera fica onde está. Andar (W) a devolve ao avatar.

## Se algo der errado
- **O jogo:** retirar a publicação no painel volta a oferecer a versão anterior.
- **Só a câmera:** cada pessoa pode desligar "Câmera de inspeção com Alt" nas configurações.

## O que foi verificado
- **.NET (câmera):** 53 aprovados de 53.
- **EditMode:** 473 aprovados de 475, 0 falhas (2 medições manuais puladas).
- **Autoteste do mundo no pacote 0.9.12** (`artifacts\unity-0.9.12\windows`, o mesmo conteúdo do instalador): **aprovado, 455 verificações**. Incluem que mover o mouse só com Alt não gira e que soltar o botão para o giro.
  - Na primeira rodada no pacote, um passo sem relação com a câmera esgotou o tempo: abrir a janela "Sobre este terreno" onde não há parcela.
  - A segunda rodada, sem nenhuma mudança, passou inteira. Isso parece uma falha intermitente, mas ela não foi investigada.
- **A versão gravada no pacote é 0.9.12.**
- **Foto com GPU:** [alt-camera.png](alt-camera.png), com o botão segurado.

## O que não foi verificado
- Uma pessoa usando com mouse e teclado de verdade (os passos do item 3).
- O tamanho da lupa como cursor do Windows.
- O custo numa ilha cheia de objetos.
- O instalador rodando sobre uma versão já instalada.
