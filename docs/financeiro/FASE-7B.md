# Fase 7b: os caminhos do dinheiro passam para o Financial Core, um por vez

Começada em 10/12/2026. Cada caminho tem a **sua própria chave**, `FinancialCore__Paths__<Caminho>=core`. Sem a chave, o caminho continua como antes, no livro da API.

**O que muda num caminho ligado ao Core:**
- **O Core move o dinheiro e decide.** Ele confere saldo, limites e reservas.
- A API continua gravando a mesma transação, os mesmos lançamentos e as mesmas carteiras de antes. Assim, a carteira, o extrato, os avisos e o painel mostram o mesmo de sempre.
- Essa transação fica marcada como **`native`** em `economy.core_mirror`, e a cópia da 7a nunca a manda de novo.

**Um caminho só liga com a cópia da 7a rodando** (`FinancialCore__Mirror__Enabled=true`). Enquanto houver caminhos na API, o Core decide com os saldos copiados dela. Sem a cópia, faltaria no Core o dinheiro que entrou pelos outros caminhos.

## Caminhos

| # | Caminho | Chave | Estado |
|---|---|---|---|
| 1 | Transferência entre jogadores | `FinancialCore__Paths__Transfer=core` | **Ligado em produção** em 11/12/2026, testado ao vivo pelo perfil (0.9.20) |
| 6 | Ajuste do administrador (crédito e débito, direto ou com aprovação) | `FinancialCore__Paths__Adjust=core` | **Ligado em produção** em 11/12/2026, crédito testado ao vivo pelo painel |
| 4, 5 | Compra e estorno de VerseCoin | `FinancialCore__Paths__Coins=core` | **Pronto e testado** (11/12/2026), desligado até o dono ligar |
| 7, 8 | Pagamentos de script (o jogador paga o objeto; o objeto paga alguém) | `FinancialCore__Paths__Scripts=core` | **Ligado em produção** em 11/12/2026; falta o teste ao vivo |
| 2, 3 | Compra no mercado e compra de objeto no mundo | `FinancialCore__Paths__Market=core` | **Ligado em produção** em 11/12/2026; falta o teste ao vivo |
| 9, 10, 11 | Terreno, ilha e hospedagem (venda, aluguel, renovação, caução, plano) | `FinancialCore__Paths__Land=core` | **Ligado em produção** em 11/12/2026; falta o teste ao vivo |
| Leitura | Saldo do jogador e do painel lido do Core | `FinancialCore__Reads__Balance=core` | **Ligado em produção** em 11/12/2026; falta abrir a Carteira ao vivo |
| 12 | Cofre do grupo (depósito, retirada, taxa de entrada) | `FinancialCore__Paths__Groups=core` | **Ligado em produção** em 11/12/2026; falta o teste ao vivo |

## A transferência pelo Core (caminho 1)

1. **Tranca as duas carteiras no banco da API** (`FOR UPDATE`, na ordem dos ids). Com isso, depois que o Core move o dinheiro, nada na API pode recusar o mesmo pedido.
2. **A API faz as conferências dela de sempre:**
   - a chave repetida responde `already_processed`;
   - conferem destinatário, bloqueio, saldo e limites da API.
3. **O Core move o dinheiro**, com a chave `transfer:<chave do pedido>`, o tipo `user_transfer` e a mensagem como memo.
   - **Se o Core diz que falta saldo mas a carteira da API tem,** o Core está atrasado: o dinheiro entrou há pouco por outro caminho, que só é copiado depois de 30 segundos. A API copia na hora o que falta e pergunta de novo, com a mesma chave.
   - **As recusas do Core viram as respostas que o jogo já conhece:**

     | Recusa do Core | Resposta ao jogo |
     |---|---|
     | `insufficient_funds`, `wallet_blocked` | `transfer_rejected` |
     | `transfer_limit`, `daily_limit` | `limit_exceeded` |
     | `try_again` | `try_again` |
     | Core fora do ar | `503 core_unavailable`: a transferência não acontece |
4. **A API grava como antes:** transação, lançamentos, carteiras e aviso de pagamento recebido. Ela também marca a linha `native` com o id da transação no Core.

**Limites:** valem os da API e os do Core (`FinancialCore__Ledger__MaxTransfer`, padrão 1.000.000, e `FinancialCore__Ledger__DailyTransfer`, padrão 5.000.000). O mais baixo ganha.

**O caso que ainda pode separar os livros:** o Core moveu o dinheiro e a API caiu antes de gravar (o servidor reiniciou naquele instante).
- Se o jogo repetir o pedido com a mesma chave, o Core devolve a mesma resposta sem mover de novo, e a API grava. Os livros voltam a bater.
- Se o pedido não for repetido, a comparação da 7a mostra `state=diverged` na conta da pessoa, e a correção é manual.

## O ajuste do administrador pelo Core (caminho 6)

1. **Tranca a carteira da pessoa** no banco da API.
2. **A API faz as conferências de sempre:**
   - o segundo fator;
   - o limite diário de emissão;
   - a aprovação por uma segunda pessoa acima do valor mínimo;
   - a chave repetida;
   - o saldo que ficaria negativo.
3. **O Core cria ou destrói as moedas:**
   - um crédito é uma **emissão** para a pessoa;
   - um débito é uma **queima** tirada da pessoa;
   - a chave é a mesma da API (`admin-adjust:<chave>`);
   - o Core guarda o motivo, quem pediu e quem aprovou no registro próprio de emissões e queimas (`fin.issuances`, `fin.burns`).
   - **As recusas do Core viram as respostas que o painel já conhece:**

     | Recusa do Core | Resposta ao painel |
     |---|---|
     | `insufficient_funds` | `would_be_negative` |
     | `try_again` | `try_again` |
     | Core fora do ar | `503 core_unavailable`: o ajuste não acontece e a aprovação continua pendente |
4. **A API grava como antes:** transação, lançamentos, carteira, auditoria, aprovação executada e aviso de crédito. Ela também marca a linha `native`.

Nenhuma função do painel muda: a tela, o segundo fator, a aprovação, os limites e a auditoria continuam iguais.

## No jogo: enviar VerseCoin pelo perfil (11/12/2026)

**O que é:** no perfil de outra pessoa, a seção **Ações** ganhou **"Enviar VerseCoin"**.
- Funciona **mesmo com a pessoa fora do jogo**: as moedas caem na carteira dela, e ela vê o aviso "Pagamento recebido" quando voltar.
- Antes não dava: o "Pagar…" só existia no avatar, e a Carteira pedia o identificador da pessoa.

**Como funciona na tela:**
- mostra o seu saldo;
- pede a quantidade e uma mensagem opcional;
- pede confirmação com o valor e o nome da pessoa;
- usa a mesma transferência do servidor (`POST /api/v1/economy/transfer`). Com a chave do caminho 1 ligada, ela passa pelo Core.

**As recusas do servidor viram frases:**

| Recusa | O que aparece |
|---|---|
| Saldo insuficiente ou carteira bloqueada | "saldo insuficiente ou uma das carteiras está bloqueada" |
| Limite por vez ou por dia | "passa do limite de envio" |
| Carteira mudou ao mesmo tempo | "tente de novo" |
| Core fora do ar | "o sistema financeiro está fora do ar agora" |

**O que muda e o que falta:**
- Só o jogo mudou: a API e a ilha continuam como estão.
- Para os jogadores verem, falta gerar e publicar uma versão nova do jogo.

**Código:** `ProfileHubWindow.SendCoins` (seção Ações).

**Testes:**
- Os testes EditMode estão em `ProfileCoinsTests`: a quantidade digitada (inclusive "1.000", zero, negativo, texto e acima do saldo) e as frases das recusas.
- Rodados no Unity 6000.6.9f1 em 11/12/2026, a suíte EditMode inteira passou: 525 de 527 testes, nenhuma falha. Os 2 restantes não rodam neste modo.

**Não testado:** a janela aberta na mão e uma transferência real pelo perfil. Para isso, falta a versão nova do jogo.

## Os pagamentos de script pelo Core (caminhos 7 e 8)

Uma chave só liga os dois: `FinancialCore__Paths__Scripts=core`.

- **Caminho 7, o jogador paga o objeto** (`script_payment`). O jogador confirma no diálogo da ilha e as moedas vão para o **dono do objeto**.
- **Caminho 8, o objeto paga alguém** (`script_payout`). As moedas saem da carteira do dono do objeto, que precisa ter autorizado aquele script, com limite por pagamento e por dia.

**Como funciona:**
1. A API tranca as duas carteiras no banco.
2. **A API continua conferindo tudo o que conferia antes:**
   - a chave da ilha;
   - o script, que tem de estar naquela ilha;
   - o comprovante assinado pelo jogo do jogador (Fase 4);
   - que ninguém pague o próprio objeto;
   - a chave repetida (responde `already_processed`);
   - a autorização do dono e os limites dela;
   - o saldo e o bloqueio.
3. **O Core move as moedas e decide.** A chave no Core é a mesma da API (`scriptpay-…` e `scriptpayout-…`).
4. **A API grava como antes:** transação, lançamentos, carteiras, registro do script e aviso de pagamento recebido. Ela marca a transação `native` e escreve no log `event=financial_core_moved path=Scripts kind=script_payment` (ou `script_payout`).

**As recusas do Core chegam ao script como motivo:**

| Recusa do Core | Motivo que o script recebe |
|---|---|
| `insufficient_funds` | `insufficient_balance` |
| `wallet_blocked` | `wallet_blocked` |
| limite do Core | `over_core_limit` |
| `try_again` | `try_again` |
| Core fora do ar | `core_unavailable` (HTTP 503) |
| qualquer outra | `core_refused` |

A ilha já repassa ao script qualquer motivo como texto, então **o servidor da ilha não muda**.

**Teste** (11/12/2026, no PostgreSQL com o Core de verdade):
- o pagamento de 100 a um objeto passa pelo Core, com a linha no log;
- o mesmo pedido da ilha de novo responde `already_processed` e nada se move;
- sem saldo, o pagamento é recusado antes do Core;
- o objeto paga 60 a uma terceira pessoa pelo Core, e a pessoa recebe o aviso;
- acima do limite da autorização, a recusa é `over_payment_limit`;
- sem saldo do dono, a recusa é `insufficient_balance`;
- as duas transações ficam `native` e os livros batem;
- com o Core fora do ar, a recusa é `core_unavailable` e nada se move.

**Suítes completas desta rodada:** os testes do Financial Core passaram (19 de 19) e os da API também (3076 de 3076).

## As compras pelo Core (caminhos 2 e 3)

Uma chave só liga os dois: `FinancialCore__Paths__Market=core`.

- **Caminho 2, compra no mercado** (`marketplace_purchase`). Inclui o presente para outra pessoa e o que um grupo vende.
- **Caminho 3, compra de um objeto à venda no mundo** (`object_purchase`): o original, uma cópia ou o conteúdo.

**Como funciona:**
1. A API tranca as carteiras e confere tudo o que conferia antes:
   - o produto ou objeto à venda;
   - o preço que o comprador viu;
   - que ninguém compre o que é seu;
   - o presente permitido;
   - o bloqueio entre as pessoas;
   - o saldo;
   - se a entrega é possível.
2. **O Core move as moedas num só movimento:** do comprador para o vendedor (ou para o cofre do grupo) e a taxa da plataforma para a conta de taxas. É a mesma conta que a cópia da 7a já usa.
3. A API grava a compra como antes, marca `native` e escreve no log `event=financial_core_moved path=Market kind=marketplace_purchase` (ou `object_purchase`).
4. Um produto grátis não passa pelo Core, porque não há moeda para mover.

**Se a API não conseguir gravar depois que o Core moveu,** por exemplo porque outra pessoa comprou a última unidade no mesmo instante:
- o Core devolve as moedas ao comprador com chaves próprias;
- o log registra `event=financial_core_undone`;
- se a devolução falhar, o log registra `event=financial_core_undo_failed` como erro, e a comparação passa a mostrar a diferença até alguém olhar.

No mundo, o Core cobra **antes** de entregar (uma cópia é guardada enquanto é feita). Se o Core recusar, nada é entregue.

**A mesma chave nunca vira um item grátis.** Cada tentativa leva ao Core o número da sua transação na API:
- a mesma tentativa repetida recebe a mesma resposta;
- outra tentativa com a mesma chave é recusada (`idempotency_conflict`, que o jogo recebe como `stale`).

Assim, uma compra devolvida não pode ser "repetida" de graça, e uma compra cuja resposta se perdeu não é cobrada duas vezes.

**As recusas do Core chegam ao jogo com os códigos que ele já conhece:**

| Recusa do Core | Código que o jogo recebe |
|---|---|
| sem saldo | `insufficient_balance` |
| carteira bloqueada | `wallet_blocked` |
| `try_again` ou `idempotency_conflict` | `try_again` (mercado) ou `stale` (mundo) |
| Core fora do ar | `core_unavailable` (HTTP 503) |
| qualquer outra | `core_refused` |

**Teste** (11/12/2026, no PostgreSQL com o Core de verdade):
- a compra de 40 no mercado passa pelo Core: o comprador paga 40, o vendedor recebe 40 menos a taxa, e o item chega uma vez só;
- a mesma chave de novo devolve o mesmo pedido, sem cobrar de novo;
- a compra de um objeto por 100 no mundo passa pelo Core, e o objeto muda de dono;
- quem não tem saldo é recusado antes do Core;
- as duas compras ficam `native` e os livros batem;
- uma compra feita no Core e devolvida deixa os saldos iguais, e a mesma chave depois é recusada (`idempotency_conflict`);
- com o Core fora do ar, a compra é recusada (`core_unavailable`) e nada é entregue.

**Suítes completas desta rodada:** os testes do Financial Core passaram (19 de 19) e os da API também (3076 de 3076).

## Terreno, ilha e hospedagem pelo Core (caminhos 9, 10 e 11)

Uma chave só liga os três: `FinancialCore__Paths__Land=core`. Ela vale para tudo o que move moeda nessa área, inclusive o que o servidor faz sozinho a cada minuto (renovação automática e fim de contrato):
- a venda de terreno e de ilha;
- o aluguel de terreno e de ilha, com a caução;
- a renovação;
- a devolução da caução;
- o plano de hospedagem e a sua renovação;
- a reserva que volta ao comprador.

**Como funciona:**
1. As operações continuam iguais, inclusive a reserva em duas fases.
   - **Reservar:** a moeda sai do comprador para a conta de reservas.
   - **Pagar:** na mesma gravação que muda o dono, a moeda vai da reserva para o vendedor e, no aluguel, a caução vai para a conta de cauções.
   - **Devolver:** se algo falhar, a moeda volta ao comprador.
2. **O que mudou é a gravação.** Antes de a API gravar, cada movimento que ela vai escrever é feito **no Core**:
   - com as mesmas contas (as da plataforma com o mesmo nome que a cópia da 7a usa);
   - com a chave da API;
   - com o número da sua transação na API.
3. **Só depois a API grava**, marca o movimento `native` e escreve no log `event=financial_core_moved path=Land kind=...`. Os tipos são `island_sale_hold`, `island_sale`, `land_rental`, `island_deposit_refund`, `island_rental` e outros.

**Quando algo não dá certo:**
- **O Core recusa:** nada é gravado e a operação responde com o código de sempre: `insufficient_balance`, `wallet_blocked`, `conflict` ou `core_refused`. Se o Core está fora do ar, a resposta é `core_unavailable` com HTTP 503.
- **A gravação da API falha depois que o Core moveu:** o Core desfaz cada movimento (`financial_core_undone`). Depois a reserva volta ao comprador como antes.
- **A reserva não pode voltar agora** porque o Core está fora do ar: ela fica reservada e o servidor tenta de novo a cada minuto (a mesma rotina das reservas esquecidas). Até lá, a moeda não fica com ninguém.

**Teste** (11/12/2026, no PostgreSQL com o Core de verdade):
- a venda de uma ilha por 300 passa pelo Core, na reserva e no pagamento;
- a mesma chave de novo não cobra outra vez;
- quem não tem saldo é recusado antes do Core;
- o aluguel de 50 com caução de 20 passa pelo Core: o dono recebe 50 e a caução fica separada;
- ao terminar o aluguel, a caução volta pelo Core;
- o plano de hospedagem de 100 passa pelo Core;
- os 6 movimentos ficam `native`, nenhuma reserva fica aberta e os livros batem;
- com o Core fora do ar, o aluguel é recusado (`core_unavailable`, HTTP 503) e nada fica reservado nem alugado.

**Limite deste teste:** o caso "a gravação da API falha depois que o Core moveu" não foi provocado nesta área. A devolução foi testada nas compras (caminhos 2 e 3), e aqui ela é feita pelo mesmo tipo de código, mas numa função própria.

**Suítes completas desta rodada:** os testes do Financial Core passaram (19 de 19) e os da API também (3076 de 3076).

## O cofre do grupo pelo Core (caminho 12)

A chave é `FinancialCore__Paths__Groups=core`. Ela vale para tudo o que entra ou sai do cofre de um grupo:
- o depósito de um membro;
- a retirada para um membro;
- a taxa de entrada de um grupo aberto.

O cofre é a conta do próprio grupo no Core (tipo `group`), a mesma que a cópia da 7a já usa. A venda de um produto do grupo no mercado já passa pelo Core no caminho 2, direto para essa conta.

**Como funciona:** do mesmo jeito que terreno e ilha.
1. **A API continua conferindo tudo:**
   - quem é membro e o cargo;
   - os limites de retirada por dia e a parte do cofre por dia;
   - o cofre congelado;
   - o saldo da carteira e do cofre.
2. **Na gravação, o Core move primeiro.**
3. **Depois a API grava**, marca o movimento `native` e escreve no log `event=financial_core_moved path=Groups kind=group_contribution` (ou `group_withdrawal`, `group_join_fee`).

**Quando algo não dá certo:**
- **O Core recusa:** nada é gravado. A resposta é `insufficient_funds`, `wallet_blocked`, `conflict` ou `core_refused`; com o Core fora do ar, `core_unavailable` (HTTP 503).
- **A gravação da API falha depois do Core:** o Core desfaz o movimento.

**Teste** (11/12/2026, no PostgreSQL com o Core de verdade):
- um depósito de 100 no cofre passa pelo Core, e o cofre no Core fica com 100;
- a mesma chave de novo não cobra outra vez;
- a retirada de 30 passa pelo Core, e o cofre fica com 70 nos dois livros;
- a retirada maior que o cofre é recusada pela API;
- os 2 movimentos ficam `native` e os livros batem;
- com o Core fora do ar, o depósito é recusado (`core_unavailable`, HTTP 503) e o cofre não muda.

**Suítes completas desta rodada:** os testes do Financial Core passaram (19 de 19) e os da API também (3076 de 3076).

## O saldo lido do Core

A chave é `FinancialCore__Reads__Balance=core`. Ela vale para três lugares:
- o saldo que o jogo mostra (`GET /api/v1/economy/wallet`, inclusive a Carteira e o envio pelo perfil);
- o saldo do painel do administrador na carteira de uma pessoa;
- o saldo na ficha de usuário do painel.

**Como funciona:**
1. **O saldo vem do Core.** A resposta ganha o campo `source`, que diz de onde ele veio:
   - `core`: lido do Core;
   - `api`: a chave está desligada;
   - `api_fallback`: o Core está fora do alcance e foi mostrado o número da API.
2. **No painel aparece também `apiCoins`,** o número da API, para comparar.
3. **Quando os dois números diferem,** o que a API gravou e a cópia ainda não levou é copiado na hora, e o Core é lido de novo. Isso cobre, por exemplo, a compra de moedas, que ainda é da API até a Fase 8: o jogador vê a compra na hora.
4. **Se a diferença continua,** o log registra um aviso `event=financial_core_read_differs difference=...` (sem a pessoa) e o número do Core é mostrado, porque ele é a autoridade.

**O extrato continua vindo da API.** Ele tem os nomes, os itens e as notas que o Core não guarda. Os movimentos são os mesmos nos dois livros, e a comparação confere isso a cada minuto.

**Fechar a cópia** (`AcceptMirror=false`) só pode ser feito com a compra e o estorno de VerseCoin também passando pelo Core. Eles estão prontos (caminhos 4 e 5, abaixo).

**Teste** (11/12/2026, no PostgreSQL com o Core de verdade):
- com os livros iguais, o saldo vem do Core (`source=core`);
- uma compra de moedas que o Core ainda não conhecia é copiada na hora da leitura, e o saldo mostrado já a inclui, sem aviso de diferença;
- com a chave desligada, o Core não é consultado (`source=api`);
- com o Core fora do ar, aparece o número da API marcado `api_fallback`, com o aviso `financial_core_read_unavailable` no log.

**Suítes completas desta rodada:**
- os testes do Financial Core passaram (19 de 19);
- os da API deram 3075 de 3076;
- a falha foi o teste de busca com 8000 itens, que mede tempo e rodou junto com outro teste pesado. Sozinho, ele passou.

## A compra e o estorno de VerseCoin pelo Core (caminhos 4 e 5)

A chave é `FinancialCore__Paths__Coins=core`. Ela vale para o momento em que o provedor de pagamento confirma ou estorna uma compra de VerseCoin.

**Como funciona:**
- **Pagamento confirmado:** as moedas são **criadas no Core** (uma emissão), e só depois a API grava, marca `native` e escreve no log `event=financial_core_moved path=Coins kind=coin_purchase`.
- **Estorno:** as moedas que ainda estão na carteira são **destruídas no Core** (uma queima, `kind=coin_refund`). A regra de sempre continua: se parte já foi gasta, a carteira fica em análise.
- **A API continua conferindo tudo:**
  - a assinatura do webhook;
  - o pedido;
  - o valor pago;
  - a repetição.
- **Se o Core não pode receber agora** (fora do ar, por exemplo), nada é gravado e o webhook responde **503**, para o provedor mandar de novo mais tarde. O pedido continua pendente.

**Diferente dos outros caminhos, aqui o Core não desfaz nada.** O provedor manda o mesmo aviso até receber resposta, e a chave é sempre a do pedido:
- se o Core criou as moedas e a resposta da API se perdeu, o próximo aviso pede ao Core exatamente o mesmo movimento;
- o Core devolve o que já fez, sem criar moedas de novo, e a API grava.

Desfazer travaria o pedido, porque o mesmo aviso nunca mais passaria. Até o próximo aviso chegar, a comparação mostra a diferença.

**Limite:** um estorno cujo valor mude entre duas entregas (a pessoa gastou parte entre elas, depois de o Core já ter queimado) fica recusado (`idempotency_conflict`) e o webhook segue pedindo para mandar de novo. É um caso raro, que precisa de alguém olhando, e aparece no log.

**Teste** (11/12/2026, no PostgreSQL com o Core de verdade, com o provedor de teste):
- a compra confirmada cria as moedas no Core e na API, com a linha no log;
- o mesmo aviso de novo não cria outra vez;
- o estorno queima as moedas nos dois livros;
- quando o Core já tinha criado as moedas e a resposta se perdeu, o aviso seguinte grava a compra sem criar moedas a mais;
- os 3 movimentos ficam `native` e os livros batem;
- com o Core fora do ar, o webhook pede para mandar de novo (503) e o pedido continua pendente.

**Suítes completas com este caminho:**
- os testes do Financial Core passaram (19 de 19);
- os da API deram 3075 de 3076;
- a falha foi de novo o teste de busca com 8000 itens, que mede tempo. Rodado sozinho antes, ele passou.

**O provedor escolhido foi o Mercado Pago** (11/12/2026). Como funciona e como ligar está em [MERCADO-PAGO.md](MERCADO-PAGO.md).

**Depois disto:** com as sete chaves ligadas e sem nada pendente de cópia, a cópia pode ser fechada com `FinancialCore__Ledger__AcceptMirror=false` no Core. O provedor de pagamento de verdade (Mercado Pago ou Asaas) ainda depende de você escolher e ter as chaves de teste.

## Também nesta rodada: a cópia não para mais numa recusa

**O problema:** a cópia da 7a segue a ordem em que as transações **começaram**, mas duas transações podem **terminar** na ordem contrária, quando uma esperou a trava da outra. Com isso, um débito podia chegar ao Core antes do crédito de que precisava. Na versão anterior, a cópia parava nesse débito para sempre, e o crédito nunca era copiado.

**Agora:**
- a transação recusada fica marcada como recusada, com o motivo, e a cópia segue com as próximas;
- a recusada é tentada de novo um minuto depois e passa quando o crédito já estiver lá;
- uma recusa que não se resolve fica visível no log (`state=refused count=... first=... error=...`) e no painel.

## Em produção (11/12/2026)

- **Chaves ligadas na app:** `FinancialCore__Mirror__Enabled=true`, `FinancialCore__Paths__Transfer=core` e `FinancialCore__Paths__Adjust=core`.
- **Transferência:** o dono enviou VerseCoin pelo perfil (0.9.20) para uma conta fora do jogo. Apareceu "Enviado" e os saldos mudaram nas duas contas.
- **Ajuste:** o dono deu um crédito pelo painel. O painel respondeu que deu certo, o saldo mudou e o aviso "Crédito da administração" chegou.
- **Log da API depois dos testes:** a cópia continuou `state=in_sync`, sem `diverged`, `refused` nem erro.
- **Limite:** a API e o Core não escrevem cada movimento no log. A confirmação veio do que o dono viu, junto com a regra de que a API só grava depois que o Core aceita.

## Uma linha no log para cada movimento (11/12/2026)

Depois dos testes ao vivo, a API passou a escrever no log (categoria `FinancialCorePaths`) cada movimento que o Core faz ou recusa num caminho ligado:

```
event=financial_core_moved path=Transfer kind=user_transfer amount=10 core_transaction=<id no Core>
event=financial_core_moved path=Adjust kind=issuance amount=10 core_transaction=<id no Core>
event=financial_core_refused path=Transfer kind=user_transfer amount=600 error=transfer_limit
event=financial_core_refused path=Adjust kind=issuance amount=10 error=unreachable
```

- **Sem nomes e sem ids de pessoas.** O id da transação no Core leva ao resto para quem tiver acesso.
- **O valor do débito aparece negativo** (`kind=burn amount=-50`).
- **O teste confere as linhas:** sucesso de transferência e de ajuste (crédito e débito), recusa por limite do Core, recusa com o Core fora do ar, e nenhuma pessoa no log.
- **Testes:** os do Core passaram (19 de 19), e os de economia, admin e livro da API também (168 de 168).

## Testes

Rodados em 10/12/2026 no PostgreSQL 18 local, com o banco da API, o Core de verdade em portas reais e o gateway com certificado.

- **Transferência pelo Core:**
  - o Core ainda não conhecia as moedas compradas há pouco: a API copiou na hora e a transferência passou;
  - a transferência fica marcada `native`, e a cópia não a manda de novo;
  - o aviso de pagamento recebido continua sendo criado;
  - a mesma chave não move nada;
  - um valor maior que a carteira é recusado pela API, antes do Core;
  - um valor acima do limite do Core (500 no teste, menor que o da API) é recusado pelo Core, e nada se move em nenhum dos dois livros;
  - **10 transferências de 100 ao mesmo tempo, de uma carteira com 700:** exatamente 7 passam, e os dois livros terminam iguais;
  - com o caminho desligado, a transferência volta a ser só da API e a cópia leva ao Core;
  - com o Core fora do ar, a resposta é `core_unavailable` e nada se move na API;
  - os dois livros batem depois de cada etapa.
- **Ajuste do administrador pelo Core** (11/12/2026):
  - um crédito de 100 vira emissão no Core em nome de quem pediu, com a linha `native`, o aviso e a auditoria criados;
  - a mesma chave não move nada;
  - um débito de 50 vira queima no Core;
  - um débito maior que o saldo é recusado (`would_be_negative`), sem mudar nada;
  - um ajuste acima do valor mínimo fica pendente; depois que uma segunda pessoa aprova, o Core registra quem pediu e quem aprovou;
  - aprovar de novo responde `not_pending` e nada se move;
  - com o Core fora do ar, a resposta é `core_unavailable` e nada se move na API;
  - os dois livros batem no fim.
- **Cópia fora de ordem:** um pagamento que começou antes da compra de que precisava é recusado, a compra segue, e o pagamento passa na tentativa seguinte. A transação impossível fica recusada e as seguintes são copiadas.
- **Rodada do ajuste (11/12/2026):**
  - Financial Core, suíte completa: 19 de 19 passaram;
  - API, suíte completa: 3075 de 3076 passaram. A que falhou, a de tempo do inventário com milhares de itens, passou rodada sozinha.
- **Rodada da transferência (10/12/2026)** — Financial Core, suíte completa: 19 de 19 passaram.
- **API, suíte completa:** 3073 de 3076 passaram. As 3 que falharam (aprovações do admin, credencial da ilha e a busca com 8.000 itens) estouraram o tempo com a suíte inteira rodando junto; rodadas sozinhas, as 3 passaram.

**Não testado:** o laço do `FinancialCoreMirrorWorker` (estados e mensagens no log). A lógica que ele chama está coberta.

O passo a passo para ligar a transferência e o ajuste está em [IMPLANTAR-FASE-7B.md](IMPLANTAR-FASE-7B.md).
