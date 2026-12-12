# Publicar a 0.9.21 ("Comprar VerseCoin pelo Mercado Pago")

Preparado em 11/12/2026, a partir do código em cima do commit `54900c6`. As mudanças desta versão entram no próximo commit. Fora do código, só mudou o número da versão em `ProjectSettings.asset`.

**Muda o jogo e a API.** O jogo precisa ser publicado. A API ganhou linhas novas no log e precisa de um deploy da **app** depois do commit. O Financial Core, a ilha e o protocolo (14) continuam como estão.

## Por que esta versão

Na 0.9.20, clicar em **Comprar** na carteira parecia não fazer nada:
- **O botão pede dois cliques.** O primeiro mostra o pacote e o preço; o segundo, no mesmo botão e em até 6 segundos, confirma. Isso não estava explicado na janela.
- **A 0.9.20 não abre a página do Mercado Pago.** Mesmo com o pedido criado, nenhuma página abria.

## O que muda

**No jogo:**
- **A página de pagamento abre sozinha.** Depois da confirmação, a página do Mercado Pago abre no navegador e a carteira avisa isso.
- **A carteira explica os dois cliques do botão Comprar.**
- **"Ver como está o último pedido" abre a página de novo** enquanto o pedido espera o pagamento.
- **Recusa do Mercado Pago:** a carteira diz "O Mercado Pago não aceitou o pedido agora", em vez de uma mensagem genérica.
- **Só abre páginas `https` do Mercado Pago.** Qualquer outro endereço é ignorado.

**Na API, linhas novas no log:**
- `coin_order_created`;
- `payment_provider_failed`, com o código de erro do Mercado Pago;
- `payment_webhook_unsigned`;
- `payment_webhook`.

O significado de cada uma está em [MERCADO-PAGO.md](MERCADO-PAGO.md).

## Publicar o jogo

Os arquivos estão em `artifacts\unity-0.9.21\`, fora do git.

| Arquivo | Bytes | SHA-256 |
|---|---|---|
| `LifeVerse-Setup-0.9.21-unity.exe` (enviar no painel) | 100.960.618 | `8fd010de764d0086b5f0b25f1766df6b830e9e3de7af30c14ff16fb4e33c4351` |
| `LifeVerse-unity-windows-0.9.21.zip` (o jogo sem instalador) | 122.847.939 | `e7eed8828627486ae3f97b10df882a014554e07d30287734ce4ce58c29fb0e7b` |

O `release.json` aponta o commit `54900c6`, porque o pacote foi gerado antes do commit com estas mudanças.

No painel, em **Versão do jogo**:
1. Envie o instalador.
2. **Obrigatória:** não precisa. Quem continuar na 0.9.20 só não consegue comprar VerseCoin.
3. Cole o texto abaixo e publique.

### Texto para "o que mudou"
> Agora dá para comprar VerseCoin pelo Mercado Pago: na Carteira, clique em Comprar e clique de novo para confirmar. A página de pagamento do Mercado Pago abre no navegador; as moedas chegam assim que o pagamento é confirmado.

## Testar

1. Instale a 0.9.21 e entre com a **sua** conta.
2. Na carteira, clique em **Comprar** no pacote mais barato e clique de novo para confirmar.
3. A página do Mercado Pago abre. Entre com a **conta compradora de teste** e pague com um cartão de teste.
4. Me avise "comprei no Mercado Pago, conferir". Eu procuro no log:
   - `coin_order_created`;
   - `payment_webhook ... outcome=Credited`;
   - os livros em `in_sync`.

   Se o Mercado Pago recusar, o `payment_provider_failed` mostra o motivo.

## Testes desta versão

- **API:**
  - os testes do Mercado Pago, da compra de moedas e dos pacotes passaram: 32 de 32;
  - um teste novo confere que o motivo da recusa do Mercado Pago aparece no log.
- **Jogo:**
  - o jogo compilou sem erros;
  - a checagem dos plugins passou (6 de 6);
  - a checagem do mundo no jogo gerado passou (508 de 508).
- **Pacote:** confirmei que a `LifeVerse.Unity.UI.dll` traz as frases novas da carteira e que a versão é a 0.9.21.
- **Não testado:** a janela aberta à mão e a compra de verdade em produção. Esse teste está em "Testar".
