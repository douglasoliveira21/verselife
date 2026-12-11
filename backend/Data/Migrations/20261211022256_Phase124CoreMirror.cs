using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LifeVerse.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase124CoreMirror : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "core_mirror",
                schema: "economy",
                columns: table => new
                {
                    transaction_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    core_transaction_id = table.Column<Guid>(type: "uuid", nullable: true),
                    error = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_core_mirror", x => x.transaction_id);
                    table.ForeignKey(
                        name: "FK_core_mirror_transactions_transaction_id",
                        column: x => x.transaction_id,
                        principalSchema: "economy",
                        principalTable: "transactions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_transactions_created_at",
                schema: "economy",
                table: "transactions",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "IX_core_mirror_status",
                schema: "economy",
                table: "core_mirror",
                column: "status");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "core_mirror",
                schema: "economy");

            migrationBuilder.DropIndex(
                name: "IX_transactions_created_at",
                schema: "economy",
                table: "transactions");
        }
    }
}
