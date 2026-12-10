using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LifeVerse.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase116InventoryReceived : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "received_at",
                schema: "inventory",
                table: "items",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "received_from_user_id",
                schema: "inventory",
                table: "items",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "batch_id",
                schema: "inventory",
                table: "item_offers",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "folder_path",
                schema: "inventory",
                table: "item_offers",
                type: "character varying(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_items_owner_user_id_received_at",
                schema: "inventory",
                table: "items",
                columns: new[] { "owner_user_id", "received_at" });

            migrationBuilder.CreateIndex(
                name: "IX_item_offers_batch_id",
                schema: "inventory",
                table: "item_offers",
                column: "batch_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_items_owner_user_id_received_at",
                schema: "inventory",
                table: "items");

            migrationBuilder.DropIndex(
                name: "IX_item_offers_batch_id",
                schema: "inventory",
                table: "item_offers");

            migrationBuilder.DropColumn(
                name: "received_at",
                schema: "inventory",
                table: "items");

            migrationBuilder.DropColumn(
                name: "received_from_user_id",
                schema: "inventory",
                table: "items");

            migrationBuilder.DropColumn(
                name: "batch_id",
                schema: "inventory",
                table: "item_offers");

            migrationBuilder.DropColumn(
                name: "folder_path",
                schema: "inventory",
                table: "item_offers");
        }
    }
}
