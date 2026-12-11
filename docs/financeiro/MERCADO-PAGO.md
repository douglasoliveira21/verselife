# Mercado Pago: compra de VerseCoin (Fase 8)

Este documento explica como a compra de VerseCoin com o Mercado Pago funciona no LifeVerse e como ligá-la.

## Como funciona

1. **O jogador escolhe um pacote** na carteira e confirma.
   - A API cria o pedido e pede ao Mercado Pago uma página de pagamento (Checkout Pro).
   - O jogo abre essa página no navegador. O jogo só abre páginas `https` do Mercado Pago.
2. **O jogador paga na página do Mercado Pago**, por Pix ou cartão.
   - **Nenhum dado de cartão ou de banco passa pelo LifeVerse.**
   - A página vence junto com o pedido.
3. **O Mercado Pago avisa a API (webhook).** Antes de qualquer coisa, a API confere a assinatura do aviso (`x-signature`) com a assinatura secreta da aplicação.
   - Aviso sem assinatura ou com assinatura errada: é recusado, e o Mercado Pago nem chega a ser consultado.
4. **A API pergunta ao Mercado Pago como está o pagamento.** Só conta o que o Mercado Pago responde, nunca o que vem no aviso.
   - `approved`: as moedas entram, uma vez só, e só se o valor pago for exatamente o preço do pacote, em reais.
   - `refunded` ou `charged_back` (estorno ou contestação): as moedas saem. Se parte já foi gasta, a carteira fica em análise.
   - `rejected` ou `cancelled`: o pedido fica como falhou.
   - Qualquer outro estado (por exemplo, Pix ainda não pago): a API espera o próximo aviso.
5. **Se o Mercado Pago ou o Financial Core não responder**, a API responde 503 e o Mercado Pago manda o aviso de novo depois (a cada 15 minutos, segundo a documentação deles).

**Pagamentos feitos com credenciais de teste** (`live_mode` falso) nunca dão moedas, a não ser que `AcceptTestPayments` esteja ligado.

**De onde veio a regra da assinatura:** a documentação do Mercado Pago não traz a conta exata. Ela foi tirada do código do SDK oficial em .NET (`WebhookSignatureValidator`). A conta é HMAC-SHA256, em hexadecimal minúsculo, sobre `id:{data.id};request-id:{x-request-id};ts:{ts};`.

**O que ainda não está coberto:**
- **Estorno parcial:** o pagamento continua `approved` e as moedas não saem. Precisa ser resolvido à mão, pelo painel.
- **Conciliação diária com o extrato do Mercado Pago:** ainda não existe.

## O que você precisa fazer no Mercado Pago

1. Entre em **mercadopago.com.br/developers** com a conta que vai receber, e abra **Suas integrações**.
2. Crie uma aplicação do tipo **Checkout Pro** (pagamentos on-line).
3. **Credenciais de teste.** Em **Contas de teste**, crie duas contas: uma vendedora e uma compradora.
   - O Access Token de teste é o da conta vendedora de teste.
   - Na conta de teste, o Access Token começa com `APP_USR`. Confira no seu painel.
4. **Webhook.** Em **Webhooks**, depois **Configurar notificações**:
   - URL: `https://<endereço público da API>/api/v1/economy/payment-webhooks/mercadopago`;
   - evento: **Pagamentos**;
   - clique em **Salvar** e copie a **assinatura secreta** que aparece.

**Nunca me mande o Access Token nem a assinatura secreta.** Você mesmo coloca os dois no Easypanel.

## Ligar (no Easypanel, serviço app, Environment)

Primeiro faça o deploy desta versão da **app**. Ela traz a migração que acrescenta o link de pagamento ao pedido; a API aplica a migração sozinha ao subir.

Acrescente estas linhas:

```
Economy__Payments__Provider=mercadopago
Economy__Payments__MercadoPago__AccessToken=<o Access Token>
Economy__Payments__MercadoPago__WebhookSecret=<a assinatura secreta>
Economy__Payments__MercadoPago__AcceptTestPayments=true
```

Clique em **Save** e depois em **Deploy**.

`AcceptTestPayments=true` serve **só para o teste**. Com ele ligado, um pagamento de teste dá moedas de verdade no jogo.

## Testar

1. No jogo, entre com a **sua** conta, abra a carteira e compre o pacote mais barato.
2. A página do Mercado Pago abre. Entre com a **conta compradora de teste** e pague, com Pix ou com um cartão de teste do Mercado Pago.
3. As moedas devem aparecer na carteira em alguns segundos.
4. Me avise "comprei no Mercado Pago, conferir". Eu olho no log a linha `financial_core_moved path=Coins` (se a chave das moedas estiver ligada) e se os livros continuam `in_sync`.
5. Depois do teste:
   - troque `AcceptTestPayments` para `false`;
   - se quiser, tire as moedas do teste pelo ajuste do painel admin.

## Ir para produção

1. No painel do Mercado Pago, ative as **credenciais de produção**. O Mercado Pago pode pedir dados da conta para isso.
2. No Easypanel:
   - troque o Access Token pelo de produção;
   - troque a assinatura secreta pela do webhook de produção;
   - deixe `AcceptTestPayments=false`.
3. Faça uma compra real pequena e confira.

**Para desligar:** apague a linha `Economy__Payments__Provider`. A carteira passa a mostrar que a compra não está ligada.
