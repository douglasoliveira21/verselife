using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LifeVerse.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase108SocialFriendSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "friend_settings",
                schema: "social",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    friend_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    favorite = table.Column<bool>(type: "boolean", nullable: false),
                    category = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    mute_notifications = table.Column<bool>(type: "boolean", nullable: false),
                    grants = table.Column<int>(type: "integer", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_friend_settings", x => x.id);
                    table.ForeignKey(
                        name: "FK_friend_settings_users_friend_user_id",
                        column: x => x.friend_user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_friend_settings_users_owner_user_id",
                        column: x => x.owner_user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_friend_settings_friend_user_id",
                schema: "social",
                table: "friend_settings",
                column: "friend_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_friend_settings_owner_user_id_category",
                schema: "social",
                table: "friend_settings",
                columns: new[] { "owner_user_id", "category" });

            migrationBuilder.CreateIndex(
                name: "IX_friend_settings_owner_user_id_friend_user_id",
                schema: "social",
                table: "friend_settings",
                columns: new[] { "owner_user_id", "friend_user_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "friend_settings",
                schema: "social");
        }
    }
}
