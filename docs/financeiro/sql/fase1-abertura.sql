-- LifeVerse Financial Core, Fase 1: lançamentos de abertura.
--
-- Antes da Fase 1, transferências, compras e estornos de VerseCoin, ajustes da administração e pagamentos de scripts
-- mudavam o saldo da carteira sem gravar débito e crédito. Por isso o saldo de muitas carteiras não bate com a soma dos lançamentos.
--
-- Este script grava, UMA VEZ, um lançamento de abertura para cada carteira, cofre de grupo e reserva de terreno cuja diferença não é zero.
-- A diferença vai contra a conta "opening_balance".
-- Ele não muda nenhum saldo, não altera nem apaga nenhuma linha antiga: só insere.
--
-- Quando rodar: DEPOIS de publicar a API da Fase 1. Desde então todo movimento grava os próprios lançamentos, e a diferença de cada carteira não muda mais.
-- Repetir é seguro: quem já tem lançamento de abertura é pulado.
-- Se uma diferença aparecer depois disso, ela é um erro novo, e a conferência do painel continua mostrando.
--
-- As escritas na economia esperam alguns segundos enquanto o script roda (LOCK abaixo).

BEGIN;

LOCK TABLE economy.wallets, economy.accounts, economy.transactions, economy.ledger_entries, economy.payment_holds, social.group_treasuries IN SHARE ROW EXCLUSIVE MODE;

-- 1. As contas que faltam.
INSERT INTO economy.accounts (id, user_id, group_id, account_type, balance, created_at)
SELECT gen_random_uuid(), NULL, NULL, 'opening_balance', 0, now()
WHERE NOT EXISTS (SELECT 1 FROM economy.accounts WHERE account_type = 'opening_balance' AND user_id IS NULL);

INSERT INTO economy.accounts (id, user_id, group_id, account_type, balance, created_at)
SELECT gen_random_uuid(), NULL, NULL, 'land_hold', 0, now()
WHERE NOT EXISTS (SELECT 1 FROM economy.accounts WHERE account_type = 'land_hold' AND user_id IS NULL);

INSERT INTO economy.accounts (id, user_id, group_id, account_type, balance, created_at)
SELECT gen_random_uuid(), w.user_id, NULL, 'user', 0, now()
FROM economy.wallets w
WHERE NOT EXISTS (SELECT 1 FROM economy.accounts a WHERE a.user_id = w.user_id AND a.account_type = 'user');

INSERT INTO economy.accounts (id, user_id, group_id, account_type, balance, created_at)
SELECT gen_random_uuid(), NULL, t.group_id, 'group_treasury', 0, now()
FROM social.group_treasuries t
WHERE NOT EXISTS (SELECT 1 FROM economy.accounts a WHERE a.group_id = t.group_id AND a.account_type = 'group_treasury');

-- 2. As diferenças: o que a carteira, o cofre ou as reservas mostram menos o que os lançamentos dizem.
CREATE TEMP TABLE opening_gaps (key text PRIMARY KEY, tx_id uuid NOT NULL DEFAULT gen_random_uuid(), account_id uuid NOT NULL, gap bigint NOT NULL, about jsonb NOT NULL) ON COMMIT DROP;

INSERT INTO opening_gaps (key, account_id, gap, about)
SELECT 'opening:user:' || w.user_id, acc.id, w.available_coins - COALESCE(led.balance, 0), jsonb_build_object('userId', w.user_id)
FROM economy.wallets w
CROSS JOIN LATERAL (SELECT a.id FROM economy.accounts a WHERE a.user_id = w.user_id AND a.account_type = 'user' ORDER BY a.created_at, a.id LIMIT 1) acc
LEFT JOIN (SELECT a.user_id, SUM(e.credit - e.debit) AS balance FROM economy.ledger_entries e JOIN economy.accounts a ON a.id = e.account_id WHERE a.account_type = 'user' GROUP BY a.user_id) led ON led.user_id = w.user_id
WHERE w.available_coins <> COALESCE(led.balance, 0);

INSERT INTO opening_gaps (key, account_id, gap, about)
SELECT 'opening:group:' || t.group_id, acc.id, t.balance - COALESCE(led.balance, 0), jsonb_build_object('groupId', t.group_id)
FROM social.group_treasuries t
CROSS JOIN LATERAL (SELECT a.id FROM economy.accounts a WHERE a.group_id = t.group_id AND a.account_type = 'group_treasury' ORDER BY a.created_at, a.id LIMIT 1) acc
LEFT JOIN (SELECT a.group_id, SUM(e.credit - e.debit) AS balance FROM economy.ledger_entries e JOIN economy.accounts a ON a.id = e.account_id WHERE a.account_type = 'group_treasury' GROUP BY a.group_id) led ON led.group_id = t.group_id
WHERE t.balance <> COALESCE(led.balance, 0);

INSERT INTO opening_gaps (key, account_id, gap, about)
SELECT 'opening:land_hold', acc.id, held.amount - COALESCE(led.balance, 0), jsonb_build_object('account', 'land_hold')
FROM (SELECT COALESCE(SUM(amount), 0) AS amount FROM economy.payment_holds WHERE status = 'held') held
CROSS JOIN LATERAL (SELECT a.id FROM economy.accounts a WHERE a.account_type = 'land_hold' AND a.user_id IS NULL ORDER BY a.created_at, a.id LIMIT 1) acc
LEFT JOIN (SELECT SUM(e.credit - e.debit) AS balance FROM economy.ledger_entries e JOIN economy.accounts a ON a.id = e.account_id WHERE a.account_type = 'land_hold') led ON true
WHERE held.amount <> COALESCE(led.balance, 0);

-- quem já recebeu a abertura numa rodada anterior fica como está
DELETE FROM opening_gaps g WHERE EXISTS (SELECT 1 FROM economy.transactions t WHERE t.idempotency_key = g.key);

-- 3. Uma transação por diferença, sem iniciador (não aparece no extrato do jogador), e dois lançamentos que fecham.
INSERT INTO economy.transactions (id, idempotency_key, type, status, amount, initiator_user_id, counterparty_user_id, metadata_json, created_at, completed_at)
SELECT g.tx_id, g.key, 'opening_balance', 'completed', abs(g.gap), NULL, NULL,
       g.about || jsonb_build_object('gap', g.gap, 'reason', 'saldo anterior aos lançamentos completos (Fase 1 do Financial Core)'), now(), now()
FROM opening_gaps g;

INSERT INTO economy.ledger_entries (id, transaction_id, account_id, debit, credit, created_at)
SELECT gen_random_uuid(), g.tx_id,
       CASE WHEN g.gap > 0 THEN (SELECT a.id FROM economy.accounts a WHERE a.account_type = 'opening_balance' AND a.user_id IS NULL ORDER BY a.created_at, a.id LIMIT 1) ELSE g.account_id END,
       abs(g.gap), 0, now()
FROM opening_gaps g;

INSERT INTO economy.ledger_entries (id, transaction_id, account_id, debit, credit, created_at)
SELECT gen_random_uuid(), g.tx_id,
       CASE WHEN g.gap > 0 THEN g.account_id ELSE (SELECT a.id FROM economy.accounts a WHERE a.account_type = 'opening_balance' AND a.user_id IS NULL ORDER BY a.created_at, a.id LIMIT 1) END,
       0, abs(g.gap), now()
FROM opening_gaps g;

-- 4. O que foi feito.
SELECT count(*) AS aberturas_gravadas, COALESCE(SUM(gap), 0) AS soma_das_diferencas FROM opening_gaps;

COMMIT;
