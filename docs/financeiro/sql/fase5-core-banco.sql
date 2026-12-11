-- Fase 5: as contas do banco do Financial Core (docs/financeiro/FASE-5.md).
-- Rodar UMA vez no PostgreSQL do Core (o serviço "financial-db" do Easypanel), como superusuário (postgres),
-- ANTES do primeiro deploy do serviço financial-core. Troque as duas senhas antes de rodar.
--
--   financial_owner: dono das tabelas; só aplica as migrações (ConnectionStrings__FinancialMigrations).
--   financial_app:   o que o serviço usa no dia a dia (ConnectionStrings__Financial). Lê e insere em tudo,
--                    só ATUALIZA saldos (accounts) e reservas (holds), e nunca apaga nada.
-- Mesmo com a senha do financial_app, ninguém consegue apagar ou reescrever o livro: as tabelas não são dele
-- e os gatilhos da migração recusam UPDATE e DELETE no que já foi escrito.

CREATE ROLE financial_owner LOGIN PASSWORD 'TROQUE-ESTA-SENHA-DO-DONO';
CREATE ROLE financial_app LOGIN PASSWORD 'TROQUE-ESTA-SENHA-DO-SERVICO';

CREATE DATABASE lifeverse_financial OWNER financial_owner;
\connect lifeverse_financial

REVOKE ALL ON SCHEMA public FROM PUBLIC;
GRANT USAGE, CREATE ON SCHEMA public TO financial_owner;     -- a tabela de histórico das migrações
CREATE SCHEMA fin AUTHORIZATION financial_owner;
GRANT USAGE ON SCHEMA fin TO financial_app;

-- o que as migrações criarem daqui para a frente já nasce com estas permissões
ALTER DEFAULT PRIVILEGES FOR ROLE financial_owner IN SCHEMA fin GRANT SELECT, INSERT ON TABLES TO financial_app;
ALTER DEFAULT PRIVILEGES FOR ROLE financial_owner IN SCHEMA fin GRANT USAGE, SELECT ON SEQUENCES TO financial_app;

-- Depois do primeiro deploy (quando as tabelas existirem), rodar também, conectado em lifeverse_financial:
--   GRANT UPDATE (balance, blocked, blocked_reason, daily_transfer_limit, updated_at) ON fin.accounts TO financial_app;
--   GRANT UPDATE (status, close_transaction_id, closed_at) ON fin.holds TO financial_app;
-- e conferir:
--   SELECT table_name, privilege_type FROM information_schema.role_table_grants WHERE grantee = 'financial_app' ORDER BY 1, 2;
