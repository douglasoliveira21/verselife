# Como ligar a transferência entre jogadores pelo Core (Fase 7b, caminho 1), passo a passo

**O que muda:** a transferência de VerseCoin entre jogadores passa a ser decidida e movida pelo Financial Core. Para o jogador, nada muda na tela: o saldo, o extrato e o aviso de "pagamento recebido" continuam iguais.

**Antes de começar, confira:**
- A Fase 7a está ligada (`FinancialCore__Mirror__Enabled=true` na API).
- O log da API mostra `event=financial_core_mirror state=in_sync`. Se mostrar `diverged` ou `refused`, **não ligue**: me avise primeiro.

**Tempo:** uns 10 minutos.

---

## Passo 1: atualizar o Core e a API (sem ligar ainda)

1. No serviço **financial-core**, clique em **Deploy** e espere terminar.
2. No serviço **app** (a API), clique em **Deploy** e espere terminar.

Esta versão traz a nova cópia, que não para numa recusa. A transferência continua pelo caminho antigo, porque a chave ainda não está ligada.

## Passo 2: conferir que a cópia continua batendo

Me avise "atualizei, conferir" que eu leio o log. Deve aparecer `event=financial_core_mirror state=in_sync`.

## Passo 3: ligar a transferência pelo Core

1. No serviço **app**, vá em **Environment**.
2. Acrescente esta linha no fim:
   ```
   FinancialCore__Paths__Transfer=core
   ```
3. Clique em **Save** e depois em **Deploy**.

## Passo 4: testar

1. No jogo (ou no painel, na carteira), envie uma quantia pequena de VerseCoin de uma conta sua para outra.
2. Confira o saldo das duas contas e o aviso de pagamento recebido.
3. Me avise "transferi, conferir" que eu confiro no log se os dois livros continuam `in_sync`.

## Se der algum problema

| O que aparece | O que fazer |
|---|---|
| A transferência falha com "core_unavailable" | O Core está fora do ar. Confira o serviço `financial-core`. Para voltar ao caminho antigo, faça o passo abaixo. |
| `state=diverged` no log | Me avise. |

**Para voltar ao caminho antigo:**
1. No serviço **app**, em **Environment**, apague a linha `FinancialCore__Paths__Transfer=core` (ou troque `core` por `api`).
2. Clique em **Save** e depois em **Deploy**.

As transferências voltam a ser só da API, e a cópia da 7a continua levando tudo ao Core.

---

# Ajuste do administrador pelo Core (caminho 6)

**O que muda:** quando você dá ou tira VerseCoin de alguém pelo painel, as moedas passam a ser criadas ou destruídas no Financial Core, que guarda quem pediu e quem aprovou. A tela, o segundo fator e a aprovação por outra pessoa continuam iguais.

**Antes de começar:**
- Faça o deploy desta versão só na **app**. O Core não mudou nesta rodada.
- De preferência, ligue e teste a transferência (passos acima) antes. Assim você liga um caminho de cada vez.

## Passo A: ligar

1. No serviço **app**, vá em **Environment** e acrescente no fim:
   ```
   FinancialCore__Paths__Adjust=core
   ```
2. Clique em **Save** e depois em **Deploy**.

## Passo B: testar

1. No painel admin, dê um crédito pequeno a uma conta sua, por exemplo **10 VerseCoin**, com um motivo como "teste do Core".
2. Confira o saldo da conta e o aviso "Crédito da administração".
3. Se quiser, tire os mesmos 10 depois, com um débito.
4. Me avise "ajustei, conferir" que eu confiro no log se os dois livros continuam `in_sync`.

**Se o ajuste falhar com "core_unavailable":** o Core está fora do ar. Um ajuste que esperava aprovação continua pendente e pode ser aprovado depois.

**Para voltar ao caminho antigo:** apague a linha `FinancialCore__Paths__Adjust=core`, clique em **Save** e depois em **Deploy**.

---

# Pagamentos de script pelo Core (caminhos 7 e 8)

**O que muda:** o pagamento que um jogador faz a um objeto com script, e o pagamento que um objeto faz a alguém, passam a ser movidos pelo Financial Core. Para o jogador nada muda: o diálogo de pagamento, a autorização do dono e os limites continuam iguais.

**Antes de começar:** faça o deploy desta versão só na **app**. O Core e a ilha não mudaram.

## Passo A: ligar

1. No serviço **app**, em **Environment**, acrescente no fim:
   ```
   FinancialCore__Paths__Scripts=core
   ```
2. Clique em **Save** e depois em **Deploy**.

## Passo B: testar

1. Numa ilha, use um objeto com script de pagamento que pertença a uma conta sua. Pague com outra conta sua um valor pequeno.
2. Confira os dois saldos.
3. Me avise "paguei o script, conferir". No log deve aparecer `event=financial_core_moved path=Scripts kind=script_payment`.

**Para voltar ao caminho antigo:** apague a linha `FinancialCore__Paths__Scripts=core`, clique em **Save** e depois em **Deploy**.

---

# Compras pelo Core (caminhos 2 e 3)

**O que muda:** a compra no mercado e a compra de um objeto à venda no mundo passam a ser movidas pelo Financial Core: o comprador paga o vendedor (ou o cofre do grupo) e a taxa da plataforma. Para o jogador nada muda.

**Antes de começar:** faça o deploy desta versão só na **app**. O Core e a ilha não mudaram.

## Passo A: ligar

1. No serviço **app**, em **Environment**, acrescente no fim:
   ```
   FinancialCore__Paths__Market=core
   ```
2. Clique em **Save** e depois em **Deploy**.

## Passo B: testar

1. Com uma conta sua, compre no mercado um produto barato de outra conta sua.
2. Confira os dois saldos e se o item chegou ao inventário.
3. Se quiser, compre também um objeto à venda no mundo.
4. Me avise "comprei, conferir". No log deve aparecer `event=financial_core_moved path=Market kind=marketplace_purchase` (ou `object_purchase`).

**Para voltar ao caminho antigo:** apague a linha `FinancialCore__Paths__Market=core`, clique em **Save** e depois em **Deploy**.

---

# Terreno, ilha e hospedagem pelo Core (caminhos 9, 10 e 11)

**O que muda:** tudo o que move VerseCoin em terrenos, ilhas e hospedagem passa a ser movido pelo Financial Core:
- venda;
- aluguel e renovação;
- caução;
- plano de hospedagem;
- reserva devolvida.

Para o jogador nada muda.

**Antes de começar:** faça o deploy desta versão só na **app**. O Core e a ilha não mudaram.

## Passo A: ligar

1. No serviço **app**, em **Environment**, acrescente no fim:
   ```
   FinancialCore__Paths__Land=core
   ```
2. Clique em **Save** e depois em **Deploy**.

## Passo B: testar

1. Com duas contas suas, faça uma operação barata: alugar um terreno ou uma ilha por um período, ou comprar um terreno à venda.
2. Confira os dois saldos.
3. Me avise "aluguei, conferir". No log deve aparecer `event=financial_core_moved path=Land` (por exemplo `kind=land_rental_hold` e `kind=land_rental`).

**Para voltar ao caminho antigo:** apague a linha `FinancialCore__Paths__Land=core`, clique em **Save** e depois em **Deploy**.

---

# Cofre do grupo pelo Core (caminho 12)

**O que muda:** o que entra e sai do cofre de um grupo passa a ser movido pelo Financial Core:
- o depósito;
- a retirada;
- a taxa de entrada.

Para o jogador nada muda.

**Antes de começar:** faça o deploy desta versão só na **app**. O Core e a ilha não mudaram.

## Passo A: ligar

1. No serviço **app**, em **Environment**, acrescente no fim:
   ```
   FinancialCore__Paths__Groups=core
   ```
2. Clique em **Save** e depois em **Deploy**.

## Passo B: testar

1. Num grupo seu, deposite um valor pequeno no cofre.
2. Se quiser, retire um pouco de volta.
3. Confira o saldo da carteira e o do cofre.
4. Me avise "mexi no cofre, conferir". No log deve aparecer `event=financial_core_moved path=Groups kind=group_contribution`.

**Para voltar ao caminho antigo:** apague a linha `FinancialCore__Paths__Groups=core`, clique em **Save** e depois em **Deploy**.

---

# Saldo lido do Core

**O que muda:** o saldo que o jogo e o painel mostram passa a ser lido do Financial Core. Para o jogador nada muda: o número é o mesmo, porque os livros batem.

**Antes de começar:** faça o deploy desta versão só na **app**. O Core e a ilha não mudaram.

## Passo A: ligar

1. No serviço **app**, em **Environment**, acrescente no fim:
   ```
   FinancialCore__Reads__Balance=core
   ```
2. Clique em **Save** e depois em **Deploy**.

## Passo B: testar

1. Abra a Carteira no jogo e confira o saldo.
2. Me avise "abri a carteira, conferir". No log não deve aparecer `financial_core_read_differs` nem `financial_core_read_unavailable`.

**Para voltar ao caminho antigo:** apague a linha `FinancialCore__Reads__Balance=core`, clique em **Save** e depois em **Deploy**.

---

# Compra e estorno de VerseCoin pelo Core (caminhos 4 e 5)

**O que muda:** quando o provedor confirma ou estorna uma compra de VerseCoin, as moedas são criadas ou destruídas no Financial Core. Para o jogador nada muda.

**Antes de começar:** faça o deploy desta versão só na **app**. O Core e a ilha não mudaram.

## Passo A: ligar

1. No serviço **app**, em **Environment**, acrescente no fim:
   ```
   FinancialCore__Paths__Coins=core
   ```
2. Clique em **Save** e depois em **Deploy**.

## Passo B: testar

Hoje não há provedor de pagamento de verdade ligado em produção. Por isso não existe compra de verdade para testar.

Para conferir, me avise "liguei as moedas, conferir". Eu olho no log se a API subiu sem erro e se os livros continuam `in_sync`. O teste de verdade vem quando o provedor for ligado.

**Para voltar ao caminho antigo:** apague a linha `FinancialCore__Paths__Coins=core`, clique em **Save** e depois em **Deploy**.
