# Fase 2: travas no banco

Feita em 10/12/2026, depois da Fase 1, que foi publicada e conferida ("Tudo confere"). Ela fecha as vulnerabilidades **V5** (lançamentos podiam ser alterados ou apagados), **V6** (nada no banco impedia saldo negativo) e **V11** (apagar um usuário apagava a carteira), e prepara a parte de **V7** que não depende de servidor novo: um papel de banco próprio para a API.

Nenhuma rota, tela ou resposta mudou.

## O que o banco passa a recusar

Está na migração `Phase121FinancialLocks` (`backend/Data/Migrations/20261210184647_Phase121FinancialLocks.cs`). Ela roda **sozinha no próximo Deploy da API**, como todas as migrações.

| Regra | Vale para | O que acontece se alguém tentar |
|---|---|---|
| **Lançamentos permanentes:** só se pode inserir. `UPDATE`, `DELETE` e `TRUNCATE` são recusados. | `economy.transactions`, `economy.ledger_entries`, `platform.admin_audits` | Erro `23000`. Vale até para o dono do banco, por SQL manual. Correção só com uma transação compensatória. |
| **Toda transação fecha:** débitos = créditos. | cada transação, conferida no `COMMIT` | Erro `23514` e nada é gravado. |
| **Quem move moedas tem lançamentos:** uma transação com valor diferente de zero precisa de débito e crédito. | cada transação nova | Erro `23514` e nada é gravado. |
| **Nunca abaixo de zero.** | carteiras, cofres de grupo, reservas, débitos e créditos | Erro `23514`. |
| **Apagar uma pessoa não leva as moedas:** as chaves `carteira → usuário`, `conta → usuário` e `lançamento → transação` deixaram de ser em cascata. | `economy.wallets`, `economy.accounts`, `economy.ledger_entries` | Erro `23001`. Hoje o LifeVerse não apaga usuários de verdade (só marca como apagados), então nada muda no uso. |

As regras de "nunca abaixo de zero" entram primeiro sem conferir as linhas antigas e só depois conferem. Se alguma linha antiga quebrar uma regra, **a API sobe do mesmo jeito**: as linhas novas passam a ser conferidas, e o log da API mostra um aviso `Financial Core fase 2` dizendo qual regra ficou pendente.

Pela conferência da Fase 1, que mostrou tudo certo, isso não deve acontecer.

## Papel de banco próprio da API (opcional, recomendado)

Hoje a API entra no banco como `postgres`, que é o **dono de tudo**. Quem tomasse a API poderia desligar as travas acima (`DROP TRIGGER`) ou apagar tabelas.

O script [sql/fase2-papel-api.sql](sql/fase2-papel-api.sql) cria o papel `lifeverse_api`, que:
- lê e grava as tabelas como hoje;
- **não pode** alterar, apagar nem esvaziar lançamentos e auditoria;
- **não pode** mudar o esquema, desligar travas nem apagar tabelas, porque não é dono de nada.

As migrações continuam rodando como `postgres`, por uma segunda conexão que a API só usa na hora de subir.

**Passo a passo** (só depois do Deploy da Fase 2):
1. Abra o script e troque `TROQUE_ESTA_SENHA` por uma senha nova e longa, só letras e números, com 32 caracteres ou mais. Guarde a senha.
2. Rode o script no console do PostgreSQL, conectado ao banco `verselife` (`\c verselife`), como na Fase 1. No fim aparece a tabela com as permissões: `transactions`, `ledger_entries` e `admin_audits` só com `INSERT, SELECT`.
3. No Easypanel, abra o serviço **app** (a API) → **Environment**:
   - copie o valor atual de `ConnectionStrings__Postgres` para uma variável **nova**, `ConnectionStrings__PostgresMigrations`;
   - em `ConnectionStrings__Postgres`, troque `Username=postgres` por `Username=lifeverse_api` e a senha pela do passo 1.
4. Salve e faça **Deploy**.
5. Entre no jogo e no painel e confira que tudo funciona. A página **Economia** deve continuar dizendo "Tudo confere".

**Para voltar atrás:** devolva `ConnectionStrings__Postgres` ao valor antigo e faça Deploy. O papel pode ficar criado sem efeito.

**Quando uma migração futura criar um esquema novo** (não uma tabela nova num esquema que já existe), rode o script de novo para dar acesso a ele.

## Testes

Rodados em 10/12/2026 no PostgreSQL 18 local:
- **`LedgerLocksPostgresTests.TheDatabaseRefusesWhatMustNeverHappenToMoney`** confere que:
  - `UPDATE`, `DELETE` e `TRUNCATE` em lançamentos, transações e auditoria são recusados;
  - uma transação que não fecha é recusada;
  - uma transação que move moedas sem lançamentos é recusada;
  - um saldo negativo é recusado;
  - apagar uma pessoa com carteira é recusado;
  - as 4 regras de "nunca abaixo de zero" estão conferidas;
  - depois de tudo isso o livro continua fechado.
- **`LedgerLocksPostgresTests.TheApiRoleMovesMoneyButCannotTouchThePermanentRowsOrTheLocks`** roda o script do papel e faz uma transferência com ele, que funciona. Depois confere que o papel recebe "permissão negada" (`42501`) ao tentar:
  - apagar ou alterar lançamentos e auditoria;
  - esvaziar tabelas;
  - desligar uma trava;
  - tirar a regra de saldo;
  - apagar uma tabela.
- **Teste ajustado:** `EconomyPostgresTests.AFailureInTheMiddleOfCreditingLeavesNothingBehind` criava uma transação de compra sem lançamentos para simular uma tentativa anterior. O banco agora recusa isso, então o teste passou a criar a transação com os lançamentos dela. O que ele prova não mudou.
- **Bateria completa da API com o PostgreSQL ligado:** 3054 testes.
  - Na última rodada, 3053 passaram. Falhou só `InventoryScalePostgresTests.AnInventoryOfThousandsOfItemsAnswersEveryPageOfTheTreeQuicklyAndRight`, que mede tempo de resposta e não toca em dinheiro. Rodado sozinho, ele passou duas vezes seguidas.
  - Na rodada anterior, falharam dois testes que também não tocam em dinheiro e passam sozinhos: o do depurador de Lua e o do teleporte simultâneo. Eles são sensíveis à carga das 3054 rodando juntas.
  - Todos os testes de economia, terrenos, grupos e inventário com PostgreSQL passaram nas duas rodadas.

## O que a Fase 2 não resolve

- **O dono do banco (`postgres`) ainda pode desligar as travas de propósito.** As travas protegem contra erro, contra SQL descuidado e contra uma API comprometida (com o papel próprio), mas não contra quem tem a senha do `postgres`. Essa senha precisa ficar só com o dono, e na Fase 6 o banco financeiro sai para um servidor próprio.
- O MFA comum, os papéis de administrador e a segunda aprovação ficam para a **Fase 3**. A chave única das ilhas fica para a **Fase 4**.
