-- LifeVerse Financial Core, Fase 2: um papel de banco só para a API, sem ser dono das tabelas.
--
-- Hoje a API entra no banco como "postgres", que é o dono de tudo. Quem toma a API toma o banco inteiro: pode desligar
-- as travas da Fase 2 (DROP TRIGGER), apagar tabelas, ler e mudar qualquer coisa.
--
-- Com este papel ("lifeverse_api"), a API:
-- - lê e grava as tabelas como hoje;
-- - NÃO pode alterar nem apagar lançamentos financeiros nem a auditoria (sem UPDATE, DELETE e TRUNCATE nelas);
-- - NÃO pode mudar o esquema, nem desligar ou apagar travas (não é dona de nada).
--
-- As migrações continuam rodando como "postgres", por uma segunda conexão (ConnectionStrings__PostgresMigrations).
--
-- Como usar (passo a passo em docs/financeiro/FASE-2.md):
-- 1. Troque TROQUE_ESTA_SENHA abaixo por uma senha longa e nova (só letras e números, 32 ou mais).
-- 2. Rode no banco "verselife" como "postgres".
-- 3. No serviço da API no Easypanel, mude as variáveis, salve e faça Deploy.
--
-- Repetir é seguro: o papel não é criado duas vezes, e as permissões são dadas de novo.

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'lifeverse_api') THEN
        CREATE ROLE lifeverse_api LOGIN PASSWORD 'TROQUE_ESTA_SENHA' NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS;
    END IF;
END $$;

DO $$
DECLARE s text;
BEGIN
    EXECUTE format('GRANT CONNECT, TEMPORARY ON DATABASE %I TO lifeverse_api', current_database());
    FOR s IN SELECT nspname FROM pg_namespace WHERE nspname NOT LIKE 'pg\_%' AND nspname <> 'information_schema' LOOP
        EXECUTE format('GRANT USAGE ON SCHEMA %I TO lifeverse_api', s);
        EXECUTE format('GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA %I TO lifeverse_api', s);
        EXECUTE format('GRANT USAGE, SELECT, UPDATE ON ALL SEQUENCES IN SCHEMA %I TO lifeverse_api', s);
        -- tabelas e sequências que as próximas migrações criarem (como "postgres") já nascem liberadas para a API
        EXECUTE format('ALTER DEFAULT PRIVILEGES FOR ROLE postgres IN SCHEMA %I GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO lifeverse_api', s);
        EXECUTE format('ALTER DEFAULT PRIVILEGES FOR ROLE postgres IN SCHEMA %I GRANT USAGE, SELECT, UPDATE ON SEQUENCES TO lifeverse_api', s);
    END LOOP;
END $$;

-- o que é permanente: só ler e acrescentar
REVOKE UPDATE, DELETE, TRUNCATE ON economy.transactions, economy.ledger_entries, platform.admin_audits FROM lifeverse_api;

-- o que ficou
SELECT table_schema || '.' || table_name AS tabela, string_agg(privilege_type, ', ' ORDER BY privilege_type) AS permissoes
FROM information_schema.role_table_grants
WHERE grantee = 'lifeverse_api' AND table_name IN ('transactions', 'ledger_entries', 'admin_audits', 'wallets')
GROUP BY 1 ORDER BY 1;
