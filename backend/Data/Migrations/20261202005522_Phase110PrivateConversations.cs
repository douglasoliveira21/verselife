using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LifeVerse.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase110PrivateConversations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "delivered_at",
                schema: "social",
                table: "messages",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "edited_at",
                schema: "social",
                table: "messages",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "reply_to_message_id",
                schema: "social",
                table: "messages",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "conversation_settings",
                schema: "social",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    other_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    pinned = table.Column<bool>(type: "boolean", nullable: false),
                    archived = table.Column<bool>(type: "boolean", nullable: false),
                    muted = table.Column<bool>(type: "boolean", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_conversation_settings", x => x.id);
                    table.ForeignKey(
                        name: "FK_conversation_settings_users_other_user_id",
                        column: x => x.other_user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_conversation_settings_users_owner_user_id",
                        column: x => x.owner_user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "message_hides",
                schema: "social",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_message_hides", x => x.id);
                    table.ForeignKey(
                        name: "FK_message_hides_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_conversation_settings_other_user_id",
                schema: "social",
                table: "conversation_settings",
                column: "other_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_conversation_settings_owner_user_id_other_user_id",
                schema: "social",
                table: "conversation_settings",
                columns: new[] { "owner_user_id", "other_user_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_message_hides_message_id",
                schema: "social",
                table: "message_hides",
                column: "message_id");

            migrationBuilder.CreateIndex(
                name: "IX_message_hides_user_id_message_id",
                schema: "social",
                table: "message_hides",
                columns: new[] { "user_id", "message_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "conversation_settings",
                schema: "social");

            migrationBuilder.DropTable(
                name: "message_hides",
                schema: "social");

            migrationBuilder.DropColumn(
                name: "delivered_at",
                schema: "social",
                table: "messages");

            migrationBuilder.DropColumn(
                name: "edited_at",
                schema: "social",
                table: "messages");

            migrationBuilder.DropColumn(
                name: "reply_to_message_id",
                schema: "social",
                table: "messages");
        }
    }
}
