# Publicar a 0.9.18 (clique para comprar)

Preparado em 10/12/2026, compilado do commit `cd8567d`. Fora do código, só a versão em `ProjectSettings.asset` mudou.

**Só o jogo muda.** A API e o servidor da ilha continuam os mesmos da 0.9.17, e o protocolo continua o 14. Não há nada para implantar no Easypanel.

## O que muda em relação à 0.9.17

- **O clique esquerdo faz a "Ação do clique" que o dono escolheu na aba Geral**, para quem pode usá-la:
  - **Comprar objeto:** abre direto a janela de compra;
  - **Pagar objeto**, **Sentar no objeto**, **Abrir objeto** e **Zoom no objeto** também funcionam direto.
- Com **Tocar (padrão)**, ou quando a ação não está disponível para quem clica, o clique continua abrindo o menu do objeto.
- **O dono do objeto sempre vê o menu**, porque ninguém compra o próprio objeto.

Antes, a escolha ficava salva no objeto, mas o clique sempre abria o menu. E o dono, testando com a própria conta, nunca via "Comprar".

## Publicar o jogo

Os arquivos estão em `artifacts\unity-0.9.18\`, fora do git.

| Arquivo | Bytes | SHA-256 |
|---|---|---|
| `LifeVerse-Setup-0.9.18-unity.exe` (enviar no painel) | 100.961.127 | `01dd67f9aca1efad54ab789e73030ffb662aad507bba339f340915f971bd2cd1` |
| `LifeVerse-unity-windows-0.9.18.zip` (o jogo sem instalador) | 122.848.301 | `e23b9969e89835bf1d38fa0e7c76da265f435a64eba5cd06f34f1ef4082b985c` |

Passos no painel:
1. Abra **Versão do jogo**.
2. Escolha `LifeVerse-Setup-0.9.18-unity.exe`.
3. **Obrigatória:** não é preciso. Quem ficar na 0.9.17 ainda compra pelo menu do objeto. Marque se quiser que todos tenham o clique direto.
4. Cole o texto abaixo.
5. Clique em **Enviar e publicar**.

### Texto para "o que mudou"
> Objetos à venda: um clique no objeto já abre a compra, quando o dono escolheu "Comprar objeto" como ação do clique. O mesmo vale para pagar, sentar, abrir e aproximar.

## Conferir no jogo

1. Com a sua conta, selecione o objeto. Na aba **Geral**, marque **À venda**, escolha o tipo, ponha o preço e confirme.
2. **Só depois** escolha **Comprar objeto** em "Ação do clique". A API recusa essa escolha num objeto que ainda não está à venda.
3. Entre com **outra conta** e clique no objeto: a janela "Comprar objeto" deve abrir direto, com o preço.
4. Clique em **Comprar**. O saldo de quem compra cai, o de quem vende sobe, e o item chega ao inventário.

## Testes desta versão

- Os 523 testes EditMode e a conferência do mundo (508 checagens) passaram com a correção.
- O jogo empacotado contém a correção.
- **Não testado:** a compra pelo clique dentro de uma ilha de verdade, com duas contas.
