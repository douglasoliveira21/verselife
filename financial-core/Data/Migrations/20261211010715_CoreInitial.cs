using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LifeVerse.FinancialCore.Data.Migrations
{
    /// <inheritdoc />
    public partial class CoreInitial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "fin");

            migrationBuilder.CreateTable(
                name: "accounts",
                schema: "fin",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    balance = table.Column<long>(type: "bigint", nullable: false),
                    blocked = table.Column<bool>(type: "boolean", nullable: false),
                    blocked_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    daily_transfer_limit = table.Column<long>(type: "bigint", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_accounts", x => x.id);
                    table.CheckConstraint("ck_accounts_not_negative", "balance >= 0 OR type IN ('issuance', 'opening_balance')");
                });

            migrationBuilder.CreateTable(
                name: "audit_logs",
                schema: "fin",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    source = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    operation = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    idempotency_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    amount = table.Column<long>(type: "bigint", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    transaction_id = table.Column<Guid>(type: "uuid", nullable: true),
                    result = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    remote_address = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audit_logs", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "idempotency_keys",
                schema: "fin",
                columns: table => new
                {
                    source = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    operation = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    request_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    response_json = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_idempotency_keys", x => new { x.source, x.key });
                });

            migrationBuilder.CreateTable(
                name: "limit_changes",
                schema: "fin",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    change = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    value = table.Column<long>(type: "bigint", nullable: true),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_limit_changes", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "transactions",
                schema: "fin",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    amount = table.Column<long>(type: "bigint", nullable: false),
                    source = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    idempotency_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    memo = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    metadata_json = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_transactions", x => x.id);
                    table.CheckConstraint("ck_transactions_amount", "amount >= 0");
                });

            migrationBuilder.CreateTable(
                name: "holds",
                schema: "fin",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    purpose = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    reserve_transaction_id = table.Column<Guid>(type: "uuid", nullable: false),
                    close_transaction_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_holds", x => x.id);
                    table.CheckConstraint("ck_holds_amount", "amount > 0");
                    table.ForeignKey(
                        name: "FK_holds_accounts_account_id",
                        column: x => x.account_id,
                        principalSchema: "fin",
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "burns",
                schema: "fin",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    transaction_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<long>(type: "bigint", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    approved_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_burns", x => x.id);
                    table.CheckConstraint("ck_burns_amount", "amount > 0");
                    table.ForeignKey(
                        name: "FK_burns_transactions_transaction_id",
                        column: x => x.transaction_id,
                        principalSchema: "fin",
                        principalTable: "transactions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "entries",
                schema: "fin",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    transaction_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    debit = table.Column<long>(type: "bigint", nullable: false),
                    credit = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_entries", x => x.id);
                    table.CheckConstraint("ck_entries_one_side", "(debit > 0 AND credit = 0) OR (credit > 0 AND debit = 0)");
                    table.ForeignKey(
                        name: "FK_entries_accounts_account_id",
                        column: x => x.account_id,
                        principalSchema: "fin",
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_entries_transactions_transaction_id",
                        column: x => x.transaction_id,
                        principalSchema: "fin",
                        principalTable: "transactions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "issuances",
                schema: "fin",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    transaction_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<long>(type: "bigint", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    approved_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_issuances", x => x.id);
                    table.CheckConstraint("ck_issuances_amount", "amount > 0");
                    table.ForeignKey(
                        name: "FK_issuances_transactions_transaction_id",
                        column: x => x.transaction_id,
                        principalSchema: "fin",
                        principalTable: "transactions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_accounts_type_owner_id",
                schema: "fin",
                table: "accounts",
                columns: new[] { "type", "owner_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_audit_logs_created_at",
                schema: "fin",
                table: "audit_logs",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "IX_burns_transaction_id",
                schema: "fin",
                table: "burns",
                column: "transaction_id");

            migrationBuilder.CreateIndex(
                name: "IX_entries_account_id_created_at",
                schema: "fin",
                table: "entries",
                columns: new[] { "account_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_entries_transaction_id",
                schema: "fin",
                table: "entries",
                column: "transaction_id");

            migrationBuilder.CreateIndex(
                name: "IX_holds_account_id",
                schema: "fin",
                table: "holds",
                column: "account_id");

            migrationBuilder.CreateIndex(
                name: "IX_holds_status_expires_at",
                schema: "fin",
                table: "holds",
                columns: new[] { "status", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "IX_issuances_transaction_id",
                schema: "fin",
                table: "issuances",
                column: "transaction_id");

            migrationBuilder.CreateIndex(
                name: "IX_limit_changes_account_id_created_at",
                schema: "fin",
                table: "limit_changes",
                columns: new[] { "account_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_transactions_created_at",
                schema: "fin",
                table: "transactions",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "IX_transactions_source_idempotency_key",
                schema: "fin",
                table: "transactions",
                columns: new[] { "source", "idempotency_key" },
                unique: true);

            // what is written is never changed or deleted: transactions, entries, issuances, burns, limit history, audit and idempotency keys
            migrationBuilder.Sql(@"
CREATE FUNCTION fin.refuse_change() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN RAISE EXCEPTION 'fin.% is append-only', TG_TABLE_NAME USING ERRCODE = 'P0001'; END $$;
CREATE TRIGGER transactions_append_only BEFORE UPDATE OR DELETE ON fin.transactions FOR EACH ROW EXECUTE FUNCTION fin.refuse_change();
CREATE TRIGGER entries_append_only BEFORE UPDATE OR DELETE ON fin.entries FOR EACH ROW EXECUTE FUNCTION fin.refuse_change();
CREATE TRIGGER issuances_append_only BEFORE UPDATE OR DELETE ON fin.issuances FOR EACH ROW EXECUTE FUNCTION fin.refuse_change();
CREATE TRIGGER burns_append_only BEFORE UPDATE OR DELETE ON fin.burns FOR EACH ROW EXECUTE FUNCTION fin.refuse_change();
CREATE TRIGGER limit_changes_append_only BEFORE UPDATE OR DELETE ON fin.limit_changes FOR EACH ROW EXECUTE FUNCTION fin.refuse_change();
CREATE TRIGGER audit_logs_append_only BEFORE UPDATE OR DELETE ON fin.audit_logs FOR EACH ROW EXECUTE FUNCTION fin.refuse_change();
CREATE TRIGGER idempotency_keys_append_only BEFORE UPDATE OR DELETE ON fin.idempotency_keys FOR EACH ROW EXECUTE FUNCTION fin.refuse_change();
CREATE TRIGGER transactions_no_truncate BEFORE TRUNCATE ON fin.transactions FOR EACH STATEMENT EXECUTE FUNCTION fin.refuse_change();
CREATE TRIGGER entries_no_truncate BEFORE TRUNCATE ON fin.entries FOR EACH STATEMENT EXECUTE FUNCTION fin.refuse_change();
CREATE TRIGGER audit_logs_no_truncate BEFORE TRUNCATE ON fin.audit_logs FOR EACH STATEMENT EXECUTE FUNCTION fin.refuse_change();

-- every transaction balances when it is committed: the sum of its debits equals the sum of its credits
CREATE FUNCTION fin.check_balanced() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE d bigint; c bigint;
BEGIN
  SELECT COALESCE(SUM(debit), 0), COALESCE(SUM(credit), 0) INTO d, c FROM fin.entries WHERE transaction_id = NEW.transaction_id;
  IF d <> c THEN RAISE EXCEPTION 'transaction % does not balance (debits %, credits %)', NEW.transaction_id, d, c USING ERRCODE = 'P0002'; END IF;
  RETURN NULL;
END $$;
CREATE CONSTRAINT TRIGGER entries_balanced AFTER INSERT ON fin.entries DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION fin.check_balanced();

-- a hold changes only from active to one final state, and never its amount or owner
CREATE FUNCTION fin.check_hold() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'fin.holds rows are never deleted' USING ERRCODE = 'P0001'; END IF;
  IF OLD.status <> 'active' OR NEW.amount <> OLD.amount OR NEW.account_id <> OLD.account_id OR NEW.reserve_transaction_id <> OLD.reserve_transaction_id THEN
    RAISE EXCEPTION 'hold % cannot change this way', OLD.id USING ERRCODE = 'P0001'; END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER holds_guard BEFORE UPDATE OR DELETE ON fin.holds FOR EACH ROW EXECUTE FUNCTION fin.check_hold();
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS fin.refuse_change() CASCADE; DROP FUNCTION IF EXISTS fin.check_balanced() CASCADE; DROP FUNCTION IF EXISTS fin.check_hold() CASCADE;");
            migrationBuilder.DropTable(
                name: "audit_logs",
                schema: "fin");

            migrationBuilder.DropTable(
                name: "burns",
                schema: "fin");

            migrationBuilder.DropTable(
                name: "entries",
                schema: "fin");

            migrationBuilder.DropTable(
                name: "holds",
                schema: "fin");

            migrationBuilder.DropTable(
                name: "idempotency_keys",
                schema: "fin");

            migrationBuilder.DropTable(
                name: "issuances",
                schema: "fin");

            migrationBuilder.DropTable(
                name: "limit_changes",
                schema: "fin");

            migrationBuilder.DropTable(
                name: "accounts",
                schema: "fin");

            migrationBuilder.DropTable(
                name: "transactions",
                schema: "fin");
        }
    }
}
