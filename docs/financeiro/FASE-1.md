# Fase 1: livro contábil completo

Feita em 10/12/2026 sobre a auditoria [AUDITORIA-FINANCEIRA.md](AUDITORIA-FINANCEIRA.md). Ela fecha as vulnerabilidades **V4** (livro incompleto) e parte da **V9** (sem conciliação), e cria a base para emissão e destruição contábeis (parte da **V2**).

Nenhuma rota mudou de endereço, e nenhuma resposta antiga mudou de forma. Não há mudança no esquema do banco.

## O que mudou

**1. Todo movimento grava débito e crédito.** Os 6 caminhos que só gravavam a linha da transação agora gravam também os dois lançamentos, na mesma transação do banco que muda o saldo:

| Caminho | Sai de | Entra em |
|---|---|---|
| Transferência entre jogadores | conta de quem envia | conta de quem recebe |
| Pagamento a objeto por script | conta de quem paga | conta do dono do objeto |
| Pagamento feito por script | conta do dono do script | conta de quem recebe |
| Compra de VerseCoin confirmada | conta **`issuance`** (emissão) | conta de quem comprou |
| Estorno de VerseCoin | conta de quem comprou (o que ainda havia) | conta **`burn`** (destruição) |
| Ajuste da administração: crédito | `issuance` | conta do jogador |
| Ajuste da administração: débito | conta do jogador | `burn` |

Com isso:
- **moedas só nascem** pela conta `issuance`, numa compra confirmada pelo provedor ou num crédito da administração;
- **moedas só morrem** pela conta `burn`;
- emitidas menos destruídas (mais a abertura, abaixo) é o total em circulação.

O código fica em `backend/Modules/Economy/Ledger.cs`.

**2. Conferência do livro** (`backend/Modules/Economy/Reconciliation.cs`, rota `GET /api/v1/admin/economy/reconciliation`, só para administradores). Ela só lê, e confere:
- cada carteira contra créditos menos débitos da conta do jogador;
- cada cofre de grupo contra a conta `group_treasury` dele;
- as reservas de terreno ainda abertas contra a conta `land_hold`;
- se cada transação fecha (débitos = créditos);
- se a soma de todas as contas é zero.

Ela também mostra quanto foi emitido, destruído e aberto, o total em circulação e quantas transações antigas não têm lançamentos.

**3. Painel:** a página **Economia VerseCoin** ganhou o cartão **"Conferência do livro contábil"**:
- diz se tudo confere ou não;
- mostra os números da conferência;
- lista as carteiras e os cofres com diferença. Clicar numa carteira abre a carteira do jogador, como na lista de suspeitas.

Nada foi tirado da página.

**4. Corrida perdida por deadlock:** quando o PostgreSQL escolhe uma operação para desistir (deadlock), a camada do banco embrulha o erro. Antes, a economia não reconhecia o erro embrulhado e devolvia um erro do servidor. Agora ela responde "tente de novo" (409), como nas outras corridas. Isso apareceu nos testes com PostgreSQL de verdade e vale também para o que já existia.

**5. Resumo da economia:** "Transações em 24 h" e "Volume em 24 h" ignoram os lançamentos de abertura, para não darem um salto no dia do script.

## Lançamentos de abertura (o histórico antigo)

O histórico de antes da Fase 1 continua sem lançamentos: nenhuma linha antiga é alterada. Por isso a conferência vai mostrar diferença em muitas carteiras até que o script [sql/fase1-abertura.sql](sql/fase1-abertura.sql) rode **uma vez**. O script:
- cria as contas que faltam;
- calcula a diferença de cada carteira, cofre e reserva;
- grava **uma transação `opening_balance` por diferença**, contra a conta `opening_balance`;
- **não muda nenhum saldo** e só insere;
- não põe essas transações no extrato do jogador, porque elas não têm iniciador;
- pode ser repetido sem efeito.

**Ordem de publicação:**
1. Publicar a API com a Fase 1 (Deploy da API no Easypanel).
2. Abrir a página Economia do painel e ver o cartão de conferência, que deve mostrar diferenças: é o histórico antigo.
3. Rodar `docs/financeiro/sql/fase1-abertura.sql` no banco de produção. Isso é com você: ele trava as escritas da economia por alguns segundos e mostra quantas aberturas gravou.
4. Recarregar a página: o cartão deve dizer **"Tudo confere"**.

Se depois disso aparecer qualquer diferença, ela é um erro novo, e o cartão mostra qual carteira é.

## Testes

Rodados em 10/12/2026:
- **Economia com o banco em memória:** 109 testes, 104 aprovados e 5 pulados (os de PostgreSQL), 0 falhas. Novos testes:
  - transferência, compra e estorno de VerseCoin, pagamento a objeto e pagamento por script: cada um deixa o livro fechado, sem diferença nova e sem transação sem lançamento;
  - ajuste: crédito emite, débito destrói, nunca abaixo de zero;
  - a conferência acusa um saldo mudado à mão.
- **PostgreSQL de verdade (18, local):** os 60 testes de PostgreSQL passaram, entre eles o novo `LedgerOpeningPostgresTests`. Ele:
  1. cria um histórico antigo sem lançamentos (carteiras, um cofre e uma reserva);
  2. vê a conferência acusar as diferenças;
  3. roda o script de abertura e confere que gravou 4 aberturas e não mudou nenhum saldo;
  4. vê tudo conferir;
  5. roda o script de novo e confere que não gravou nada;
  6. faz uma transferência nova e vê tudo continuar conferindo.
- **Bateria completa da API, com o PostgreSQL ligado:** 3052 testes, 3052 aprovados, 0 falhas.

## O que a Fase 1 não resolve

O resto continua para as próximas fases da auditoria:
- a chave única das ilhas (V1, fase 4);
- o código MFA comum e a falta de papéis e de segunda aprovação (V2 e V3, fase 3);
- as travas no banco contra apagar lançamentos e contra saldo negativo (V5 e V6, fase 2);
- o banco separado (V7, fases 5 a 7).

Um jogador novo que faz a primeira movimentação ganha a conta contábil nessa hora. Se duas operações dele chegarem ao mesmo tempo nesse primeiro momento, uma recebe "tente de novo".
