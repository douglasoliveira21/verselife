# Publicar a 0.9.11 (câmera ALT no estilo Second Life)

> **Atenção (6/12/2026):** depois deste pacote, o dono pediu que a câmera só gire com Alt + botão esquerdo segurado. Este pacote ainda gira só movendo o mouse com Alt. A mudança está na 0.9.12 ([PUBLICAR-0.9.12.md](PUBLICAR-0.9.12.md)), que substitui esta.

Preparado em 6/12/2026. O jogo foi compilado a partir do commit `f9ff79b`.

## O que muda em relação à 0.9.10
- **Câmera ALT:** segurar Alt mostra uma lupa e marca o ponto sob o cursor. O ponto pode ser uma pessoa (o osso do corpo), um objeto (a peça atingida) ou o chão.
- **Girar e aproximar:** mover o mouse com Alt gira a câmera em volta do ponto, na horizontal e na vertical, sem precisar de CTRL. A roda aproxima e afasta pela distância real.
- **Seguir e paredes:** a câmera acompanha o que se mexe e para antes das paredes.
- **Soltar Alt** deixa a câmera onde está; Esc ou andar a devolvem ao avatar.
- **Os gestos antigos continuam:** ALT, CTRL+ALT e CTRL+ALT+SHIFT com o botão esquerdo.
- **9 configurações** em Configurações › Câmera livre › Câmera ALT: ligar ou desligar, girar só arrastando, sensibilidade, velocidade da roda, suavidade, distâncias mínima e máxima, e inverter cada direção.
- **Sem conflito:** Alt não age enquanto se digita no chat, sobre janelas, na primeira pessoa, na câmera solta (ALT+V) nem nas teclas de menu ALT+SHIFT.
- **Documentação:** os scripts Lua agora descrevem o Unity (commit `847c21f`). Isso não muda nada no jogo.

## 1. API e servidor da ilha
Nada a fazer. A câmera roda só no cliente: não muda a API, o protocolo nem o servidor da ilha.

## 2. Publicar o jogo

| Arquivo (em `artifacts\unity-0.9.11\`, fora do git) | Bytes | SHA-256 |
|---|---|---|
| `LifeVerse-Setup-0.9.11-unity.exe` (enviar no painel) | 100.700.365 | `10b42e0cec90dc107ab769a37ade989077f8f8aa4d7ac5b07bf15553cd545278` |
| `LifeVerse-unity-windows-0.9.11.zip` (o jogo sem instalador) | 121.960.895 | `32d8bf8d140b12e333998d36f9b2da4d0efe892530b4ef616c8dbd19542021f3` |

Painel → **Versão do jogo** → escolher `LifeVerse-Setup-0.9.11-unity.exe` → **Opcional** → texto abaixo → **Enviar e publicar**.

- **Obrigatória ou não:** fica a seu critério. Nada muda para quem está na 0.9.10, que continua entrando nas mesmas ilhas.
- **Atenção:** a 0.9.10 está publicada como obrigatória (mínima 0.9.10). Publicar a 0.9.11 como opcional mantém a mínima em 0.9.10.

### Texto para "o que mudou"
> Nova câmera ALT: segure Alt e mova o mouse para girar em volta do que está sob a lupa; use a roda para chegar perto. A câmera acompanha o que se mexe e não atravessa paredes. Ajuste em Configurações › Câmera livre.

## 3. Conferir no jogo
1. Segurar Alt sobre um objeto: aparece a lupa.
2. Com Alt, mover o mouse: a câmera gira em volta do objeto nos dois sentidos.
3. Com Alt, girar a roda: chega perto até uns 25 cm, sem atravessar.
4. Soltar Alt: a câmera fica onde está. Andar (W) a devolve ao avatar.
5. Alt sobre outra pessoa andando: a câmera a acompanha.
6. Girar com uma parede atrás da câmera: ela para na frente da parede.
7. Digitar no chat com Alt (por exemplo AltGr): a câmera não se mexe.
8. Configurações › Câmera livre: mudar a sensibilidade e inverter a vertical, e conferir o efeito.

## Se algo der errado
- **O jogo:** retirar a publicação no painel volta a oferecer a 0.9.10.
- **Só a câmera:** cada pessoa pode desligar a Câmera ALT nas configurações. Os arrastes antigos com ALT + clique continuam.

## O que foi verificado
- **.NET:** 35 testes de câmera, 11 deles novos.
- **EditMode:** 471 aprovados de 473, 0 falhas (2 medições manuais puladas).
- **Autoteste do mundo:**
  - na build de desenvolvimento: aprovado, 453 verificações;
  - **no pacote 0.9.11** (`artifacts\unity-0.9.11\windows`, o mesmo conteúdo do instalador): **aprovado, 453 verificações**, com 10 da câmera ALT (teclado e mouse simulados).
- **A versão gravada no pacote é 0.9.11.**
- **Uma foto com GPU:** [`alt-camera.png`](alt-camera.png).

## O que não foi verificado
- Uma pessoa usando com mouse e teclado de verdade (os passos do item 3).
- O tamanho da lupa como cursor do Windows, em telas com escala diferente de 100%.
- O custo numa ilha cheia de objetos.
- O instalador rodando sobre uma versão já instalada.
