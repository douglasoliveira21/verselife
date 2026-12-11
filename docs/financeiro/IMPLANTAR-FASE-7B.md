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
