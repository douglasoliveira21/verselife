using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LifeVerse.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase117InventoryLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "look_id",
                schema: "inventory",
                table: "folders",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "links",
                schema: "inventory",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    folder_id = table.Column<Guid>(type: "uuid", nullable: true),
                    target_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_with_folder_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_links", x => x.id);
                    table.ForeignKey(
                        name: "FK_links_users_owner_user_id",
                        column: x => x.owner_user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_folders_look_id",
                schema: "inventory",
                table: "folders",
                column: "look_id");

            migrationBuilder.CreateIndex(
                name: "IX_links_owner_user_id_folder_id_deleted_at",
                schema: "inventory",
                table: "links",
                columns: new[] { "owner_user_id", "folder_id", "deleted_at" });

            migrationBuilder.CreateIndex(
                name: "IX_links_target_item_id",
                schema: "inventory",
                table: "links",
                column: "target_item_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "links",
                schema: "inventory");

            migrationBuilder.DropIndex(
                name: "IX_folders_look_id",
                schema: "inventory",
                table: "folders");

            migrationBuilder.DropColumn(
                name: "look_id",
                schema: "inventory",
                table: "folders");
        }
    }
}
