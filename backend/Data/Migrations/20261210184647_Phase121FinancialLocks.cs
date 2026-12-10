using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LifeVerse.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase121FinancialLocks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_accounts_users_user_id",
                schema: "economy",
                table: "accounts");

            migrationBuilder.DropForeignKey(
                name: "FK_ledger_entries_transactions_transaction_id",
                schema: "economy",
                table: "ledger_entries");

            migrationBuilder.DropForeignKey(
                name: "FK_wallets_users_user_id",
                schema: "economy",
                table: "wallets");

            migrationBuilder.AddForeignKey(
                name: "FK_accounts_users_user_id",
                schema: "economy",
                table: "accounts",
                column: "user_id",
                principalSchema: "identity",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ledger_entries_transactions_transaction_id",
                schema: "economy",
                table: "ledger_entries",
                column: "transaction_id",
                principalSchema: "economy",
                principalTable: "transactions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_wallets_users_user_id",
                schema: "economy",
                table: "wallets",
                column: "user_id",
                principalSchema: "identity",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(LocksUp);
        }

        /// <summary>
        /// Financial Core phase 2: the database itself refuses what must never happen to money, whatever code or hand sends it.
        /// Confirmed ledger rows (economy.transactions, economy.ledger_entries) and the administrators' audit (platform.admin_audits) can only be inserted: UPDATE, DELETE and TRUNCATE are refused (corrections are new, compensating transactions).
        /// Every transaction must close (debits = credits) and one that moves coins must have entries, checked when the database transaction commits.
        /// Wallets, group chests, holds and entries cannot go negative. The checks are added NOT VALID and then validated: if an old row breaks one, startup goes on, new rows are still checked, and a notice says which one stayed unvalidated.
        /// </summary>
        internal const string LocksUp = """
            CREATE OR REPLACE FUNCTION economy.refuse_ledger_change() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                RAISE EXCEPTION '% em %.% recusado: lançamentos financeiros e auditoria são permanentes (corrija com uma transação compensatória)', TG_OP, TG_TABLE_SCHEMA, TG_TABLE_NAME
                    USING ERRCODE = 'integrity_constraint_violation';
            END $$;

            CREATE TRIGGER transactions_permanent BEFORE UPDATE OR DELETE ON economy.transactions FOR EACH ROW EXECUTE FUNCTION economy.refuse_ledger_change();
            CREATE TRIGGER transactions_no_truncate BEFORE TRUNCATE ON economy.transactions FOR EACH STATEMENT EXECUTE FUNCTION economy.refuse_ledger_change();
            CREATE TRIGGER ledger_entries_permanent BEFORE UPDATE OR DELETE ON economy.ledger_entries FOR EACH ROW EXECUTE FUNCTION economy.refuse_ledger_change();
            CREATE TRIGGER ledger_entries_no_truncate BEFORE TRUNCATE ON economy.ledger_entries FOR EACH STATEMENT EXECUTE FUNCTION economy.refuse_ledger_change();
            CREATE TRIGGER admin_audits_permanent BEFORE UPDATE OR DELETE ON platform.admin_audits FOR EACH ROW EXECUTE FUNCTION economy.refuse_ledger_change();
            CREATE TRIGGER admin_audits_no_truncate BEFORE TRUNCATE ON platform.admin_audits FOR EACH STATEMENT EXECUTE FUNCTION economy.refuse_ledger_change();

            CREATE OR REPLACE FUNCTION economy.check_transaction_balanced() RETURNS trigger LANGUAGE plpgsql AS $$
            DECLARE d bigint; c bigint;
            BEGIN
                SELECT COALESCE(SUM(debit), 0), COALESCE(SUM(credit), 0) INTO d, c FROM economy.ledger_entries WHERE transaction_id = NEW.transaction_id;
                IF d <> c THEN
                    RAISE EXCEPTION 'a transação % não fecha: débitos %, créditos %', NEW.transaction_id, d, c USING ERRCODE = 'check_violation';
                END IF;
                RETURN NULL;
            END $$;
            CREATE CONSTRAINT TRIGGER ledger_entries_balanced AFTER INSERT ON economy.ledger_entries DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION economy.check_transaction_balanced();

            CREATE OR REPLACE FUNCTION economy.check_transaction_has_entries() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF NEW.amount <> 0 AND NOT EXISTS (SELECT 1 FROM economy.ledger_entries WHERE transaction_id = NEW.id) THEN
                    RAISE EXCEPTION 'a transação % (%) move % moedas sem lançamentos', NEW.id, NEW.type, NEW.amount USING ERRCODE = 'check_violation';
                END IF;
                RETURN NULL;
            END $$;
            CREATE CONSTRAINT TRIGGER transactions_have_entries AFTER INSERT ON economy.transactions DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION economy.check_transaction_has_entries();

            ALTER TABLE economy.wallets ADD CONSTRAINT ck_wallets_not_negative CHECK (available_coins >= 0) NOT VALID;
            ALTER TABLE social.group_treasuries ADD CONSTRAINT ck_group_treasuries_not_negative CHECK (balance >= 0) NOT VALID;
            ALTER TABLE economy.payment_holds ADD CONSTRAINT ck_payment_holds_not_negative CHECK (amount >= 0) NOT VALID;
            ALTER TABLE economy.ledger_entries ADD CONSTRAINT ck_ledger_entries_not_negative CHECK (debit >= 0 AND credit >= 0) NOT VALID;

            DO $$
            DECLARE item text[];
            BEGIN
                FOREACH item SLICE 1 IN ARRAY ARRAY[['economy.wallets', 'ck_wallets_not_negative'], ['social.group_treasuries', 'ck_group_treasuries_not_negative'], ['economy.payment_holds', 'ck_payment_holds_not_negative'], ['economy.ledger_entries', 'ck_ledger_entries_not_negative']]
                LOOP
                    BEGIN
                        EXECUTE format('ALTER TABLE %s VALIDATE CONSTRAINT %I', item[1], item[2]);
                    EXCEPTION WHEN check_violation THEN
                        RAISE WARNING 'Financial Core fase 2: % tem linhas antigas fora da regra %; as novas são conferidas, as antigas precisam de revisão', item[1], item[2];
                    END;
                END LOOP;
            END $$;
            """;

        internal const string LocksDown = """
            ALTER TABLE economy.ledger_entries DROP CONSTRAINT IF EXISTS ck_ledger_entries_not_negative;
            ALTER TABLE economy.payment_holds DROP CONSTRAINT IF EXISTS ck_payment_holds_not_negative;
            ALTER TABLE social.group_treasuries DROP CONSTRAINT IF EXISTS ck_group_treasuries_not_negative;
            ALTER TABLE economy.wallets DROP CONSTRAINT IF EXISTS ck_wallets_not_negative;
            DROP TRIGGER IF EXISTS transactions_have_entries ON economy.transactions;
            DROP TRIGGER IF EXISTS ledger_entries_balanced ON economy.ledger_entries;
            DROP TRIGGER IF EXISTS admin_audits_no_truncate ON platform.admin_audits;
            DROP TRIGGER IF EXISTS admin_audits_permanent ON platform.admin_audits;
            DROP TRIGGER IF EXISTS ledger_entries_no_truncate ON economy.ledger_entries;
            DROP TRIGGER IF EXISTS ledger_entries_permanent ON economy.ledger_entries;
            DROP TRIGGER IF EXISTS transactions_no_truncate ON economy.transactions;
            DROP TRIGGER IF EXISTS transactions_permanent ON economy.transactions;
            DROP FUNCTION IF EXISTS economy.check_transaction_has_entries();
            DROP FUNCTION IF EXISTS economy.check_transaction_balanced();
            DROP FUNCTION IF EXISTS economy.refuse_ledger_change();
            """;

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(LocksDown);

            migrationBuilder.DropForeignKey(
                name: "FK_accounts_users_user_id",
                schema: "economy",
                table: "accounts");

            migrationBuilder.DropForeignKey(
                name: "FK_ledger_entries_transactions_transaction_id",
                schema: "economy",
                table: "ledger_entries");

            migrationBuilder.DropForeignKey(
                name: "FK_wallets_users_user_id",
                schema: "economy",
                table: "wallets");

            migrationBuilder.AddForeignKey(
                name: "FK_accounts_users_user_id",
                schema: "economy",
                table: "accounts",
                column: "user_id",
                principalSchema: "identity",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_ledger_entries_transactions_transaction_id",
                schema: "economy",
                table: "ledger_entries",
                column: "transaction_id",
                principalSchema: "economy",
                principalTable: "transactions",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_wallets_users_user_id",
                schema: "economy",
                table: "wallets",
                column: "user_id",
                principalSchema: "identity",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
