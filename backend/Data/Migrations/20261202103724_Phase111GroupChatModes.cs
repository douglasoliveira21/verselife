using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LifeVerse.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase111GroupChatModes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "pinned_at",
                schema: "social",
                table: "messages",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "chat_locked_until",
                schema: "social",
                table: "groups",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "chat_mode",
                schema: "social",
                table: "groups",
                type: "character varying(8)",
                maxLength: 8,
                nullable: false,
                defaultValue: "open");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "pinned_at",
                schema: "social",
                table: "messages");

            migrationBuilder.DropColumn(
                name: "chat_locked_until",
                schema: "social",
                table: "groups");

            migrationBuilder.DropColumn(
                name: "chat_mode",
                schema: "social",
                table: "groups");
        }
    }
}
