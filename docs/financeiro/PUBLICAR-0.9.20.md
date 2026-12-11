# Publicar a 0.9.20 ("Enviar VerseCoin pelo perfil")

Preparado em 11/12/2026, a partir do commit `abb9709`. Fora do código, só mudou o número da versão em `ProjectSettings.asset`.

**Muda só o jogo.** A API, o Financial Core e o servidor da ilha continuam como estão, e o protocolo continua o 14. Não é preciso fazer nenhum deploy.

## O que muda

- **No perfil de outra pessoa, a seção Ações ganhou "Enviar VerseCoin".**
  - Funciona **mesmo com a pessoa fora do jogo**: as moedas caem na carteira dela, e ela vê o aviso "Pagamento recebido" quando entrar.
  - A seção mostra o seu saldo, pede a quantidade e uma mensagem opcional, e confirma com o valor e o nome antes de enviar.
- **Por baixo,** usa a mesma transferência da Carteira. Como a chave `FinancialCore__Paths__Transfer=core` está ligada, ela passa pelo Financial Core.
- **Recusas em frases claras:** saldo insuficiente ou carteira bloqueada, limite de envio, "tente de novo" e sistema financeiro fora do ar.

## Publicar o jogo

Os arquivos estão em `artifacts\unity-0.9.20\`, fora do git.

| Arquivo | Bytes | SHA-256 |
|---|---|---|
| `LifeVerse-Setup-0.9.20-unity.exe` (enviar no painel) | 100.962.660 | `d61dc7a6dbc439f25d46380cdca3b41e10e9b70040cbdde2538ddcbacb284326` |
| `LifeVerse-unity-windows-0.9.20.zip` (o jogo sem instalador) | 122.847.649 | `325f04c8781a47f598d5fe927143fa1dfb6855377ee9eb641bbe0a19c4f8a3a0` |

No painel, em **Versão do jogo**:
1. Envie o instalador.
2. **Obrigatória:** não precisa. Quem continuar na 0.9.19 só não terá a opção no perfil.
3. Cole o texto abaixo e publique.

### Texto para "o que mudou"
> Agora dá para enviar VerseCoin pelo perfil de outra pessoa, mesmo que ela esteja fora do jogo: abra o perfil, vá em Ações e use "Enviar VerseCoin". O jogo mostra o seu saldo e pede confirmação antes de enviar.

## Conferir no jogo

1. Com a conta que tem saldo, abra o perfil de outra conta sua **que esteja fora do jogo**. Dá para chegar pela busca, pelos amigos ou pela conversa.
2. Vá em **Ações** e use **Enviar VerseCoin** com uma quantidade pequena, por exemplo 10.
3. Confirme. O jogo avisa "Enviado: 10 VerseCoin para ...", e o seu saldo diminui.
4. Entre com a outra conta: o saldo aumentou e o aviso "Pagamento recebido" está lá.
5. Me avise "testei, conferir" que eu confiro no log se a transferência passou pelo Core e se os livros continuam batendo.

## Testes desta versão

- **Unity:**
  - a suíte EditMode inteira passou: 525 de 527 testes, nenhuma falha. Os 2 restantes não rodam neste modo;
  - os 2 testes novos em `ProfileCoinsTests` conferem a quantidade digitada e as frases das recusas.
- **Self-check do mundo, no jogo gerado:**
  - **2ª rodada:** passou, com 508 checagens.
  - **1ª rodada:** parou num passo de textura ("a imagem chega ao material do objeto"). O raio de teste não acertou a face da caixa, então foi falha de tempo e posição, sem relação com o perfil.
- **Pacote:** contém o código novo (as frases do perfil estão na `LifeVerse.Unity.UI.dll`) e a versão 0.9.20.
- **Não testado:** a janela aberta na mão e uma transferência real pelo perfil em produção. Esse teste está em "Conferir no jogo".
