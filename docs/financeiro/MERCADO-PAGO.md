# Mercado Pago: compra de VerseCoin (Fase 8)

Este documento explica como a compra de VerseCoin com o Mercado Pago funciona no LifeVerse e como ligá-la.

## Como funciona

1. **O jogador escolhe um pacote** na carteira e confirma.
   - A API cria o pedido e cria uma order no Mercado Pago (Checkout Pro pela **API de Orders**, `POST /v1/orders`). A order traz a página de pagamento (`checkout_url`).
   - O Mercado Pago exige o e-mail de quem paga: a API manda o e-mail da conta do jogador. O e-mail não fica gravado no pedido.
   - O jogo abre essa página no navegador. O jogo só abre páginas `https` do Mercado Pago.
2. **O jogador paga na página do Mercado Pago**, por Pix ou cartão.
   - **Nenhum dado de cartão ou de banco passa pelo LifeVerse.**
   - A página vence junto com o pedido.
3. **O Mercado Pago avisa a API (webhook).** Antes de qualquer coisa, a API confere a assinatura do aviso (`x-signature`) com a assinatura secreta da aplicação.
   - Aviso sem assinatura ou com assinatura errada: é recusado, e o Mercado Pago nem chega a ser consultado.
4. **A API pergunta ao Mercado Pago como está a order** (`GET /v1/orders/{id}`). Só conta o que o Mercado Pago responde, nunca o que vem no aviso.
   - `processed`: as moedas entram, uma vez só, e só se o valor pago for exatamente o preço do pacote, em reais.
   - `refunded` ou `charged_back` (estorno ou contestação): as moedas saem. Se parte já foi gasta, a carteira fica em análise.
   - `failed`, `canceled` ou `expired`: o pedido fica como falhou.
   - Qualquer outro estado (`created`, `action_required`, `processing`, por exemplo Pix ainda não pago): a API espera o próximo aviso.
5. **Se o Mercado Pago ou o Financial Core não responder**, a API responde 503 e o Mercado Pago manda o aviso de novo depois (a cada 15 minutos, segundo a documentação deles).

**Orders de teste** nunca dão moedas, a não ser que `AcceptTestPayments` esteja ligado. A API reconhece uma order de teste pelo `live_mode` falso ou pelo número começando com `ORDTST` (é assim nos exemplos do Mercado Pago). Isso só se confirma no primeiro teste de verdade.

**Por que Orders e não Preferences:** o painel do Mercado Pago avisa que a API de Preferences será descontinuada. A documentação não dá data.

**De onde veio a regra da assinatura:** a documentação do Mercado Pago não traz a conta exata, nem para pagamentos nem para orders. Ela foi tirada do código do SDK oficial em .NET (`WebhookSignatureValidator`). A conta é HMAC-SHA256, em hexadecimal minúsculo, sobre `id:{data.id};request-id:{x-request-id};ts:{ts};`.

**O que ainda não está coberto:**
- **Estorno parcial:** a order continua `processed` e as moedas não saem. Precisa ser resolvido à mão, pelo painel.
- **Conciliação diária com o extrato do Mercado Pago:** ainda não existe.

## Versão do jogo

**O jogo precisa ser a 0.9.21 ou mais nova.** A 0.9.20 cria o pedido, mas não abre a página de pagamento: nela, clicar em Comprar parece não fazer nada.

- O botão **Comprar** pede dois cliques: o primeiro mostra o pacote e o preço, e o segundo, no mesmo botão e em até 6 segundos, confirma.
- **"Ver como está o último pedido"** abre de novo a página de pagamento enquanto o pedido espera o pagamento.

## O que aparece no log da API

- `event=coin_order_created`: pedido criado no Mercado Pago, com página de pagamento (`checkout=True`).
- `event=payment_provider_failed step=create_order reason=...`: o Mercado Pago recusou o pedido. O `reason` traz o código de erro deles, por exemplo `invalid_credentials`.
- `event=payment_webhook_unsigned ... note=signature_mismatch id_from=... request_id=... secret=...`: chegou um aviso com assinatura errada. O `note` nunca mostra o segredo. Ele diz de onde veio o ID (`query` ou `body`), se veio o `x-request-id` e se a `WebhookSecret` está preenchida (`set` ou `missing`). Se aparecer em todo aviso com `secret=set`, a `WebhookSecret` do Easypanel não é a do painel do Mercado Pago, na mesma aplicação e no mesmo modo (teste ou produção).
- `event=payment_webhook_ignored note=signature=...`: aviso conferido, mas sem nada a fazer. Pode ser outro tópico, um pedido de teste com `AcceptTestPayments` desligado ou um pedido ainda esperando pagamento.
- `event=payment_webhook status=... outcome=... note=signature=exact|lowercase_id`: aviso conferido e aplicado (`Credited` é moedas entregues). O `note` diz se a assinatura bateu com o ID como chegou (`exact`, que é o que os SDKs oficiais fazem) ou com o ID em minúsculas (`lowercase_id`, que é o que parte da documentação pede). O código aceita os dois.

**11/12/2026, depois da 0.9.21:** o log mostrou muitos `payment_webhook_unsigned has_signature=True`. O Mercado Pago está avisando, mas a assinatura não bateu. A versão com `note` diz por quê depois do próximo deploy.

## O que você precisa fazer no Mercado Pago

1. Entre em **mercadopago.com.br/developers** com a conta que vai receber, e abra **Suas integrações**.
2. Crie uma aplicação do tipo **Checkout Pro** (pagamentos on-line) e escolha a **API de Orders**.
3. **Credenciais.** A API de Orders **não aceita credenciais de teste**. O Mercado Pago manda usar as **credenciais de produção** junto com **usuários de teste**.
   - Em **Contas de teste**, crie uma conta **compradora** de teste. É com ela que você paga no teste.
   - O Access Token que vai no Easypanel é o **de produção** da aplicação.
4. **Webhook.** Em **Webhooks**, depois **Configurar notificações**:
   - URL: `https://<endereço público da API>/api/v1/economy/payment-webhooks/mercadopago`;
   - evento: **Order** (não Pagamentos);
   - clique em **Salvar** e copie a **assinatura secreta** que aparece.

**Nunca me mande o Access Token nem a assinatura secreta.** Você mesmo coloca os dois no Easypanel.

## Ligar (no Easypanel, serviço app, Environment)

Primeiro faça o deploy desta versão da **app**. Ela traz a migração que acrescenta o link de pagamento ao pedido; a API aplica a migração sozinha ao subir.

Acrescente estas linhas:

```
Economy__Payments__Provider=mercadopago
Economy__Payments__MercadoPago__AccessToken=<o Access Token de produção>
Economy__Payments__MercadoPago__WebhookSecret=<a assinatura secreta>
Economy__Payments__MercadoPago__AcceptTestPayments=true
```

Clique em **Save** e depois em **Deploy**.

`AcceptTestPayments=true` serve **só para o teste**. Com ele ligado, um pagamento de teste dá moedas de verdade no jogo.

## Testar

1. No jogo, entre com a **sua** conta, abra a carteira e compre o pacote mais barato.
2. A página do Mercado Pago abre. Entre com a **conta compradora de teste** e pague com um cartão de teste do Mercado Pago.
3. As moedas devem aparecer na carteira em alguns segundos.
4. Me avise "comprei no Mercado Pago, conferir". Eu olho no log a linha `financial_core_moved path=Coins` (se a chave das moedas estiver ligada) e se os livros continuam `in_sync`.
5. Depois do teste:
   - troque `AcceptTestPayments` para `false`;
   - se quiser, tire as moedas do teste pelo ajuste do painel admin.

## Ir para produção

O Access Token já é o de produção. Falta:
1. no Easypanel, deixar `AcceptTestPayments=false`;
2. fazer uma compra real pequena, com uma conta de verdade, e conferir.

**Para desligar:** apague a linha `Economy__Payments__Provider`. A carteira passa a mostrar que a compra não está ligada.
