using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LifeVerse.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase106AssetVersionParts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "parts_hash",
                schema: "inventory",
                table: "uploads",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "asset_version_parts",
                schema: "inventory",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    content_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    byte_size = table.Column<long>(type: "bigint", nullable: false),
                    triangles = table.Column<int>(type: "integer", nullable: false),
                    vertices = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_asset_version_parts", x => x.id);
                    table.ForeignKey(
                        name: "FK_asset_version_parts_asset_versions_asset_version_id",
                        column: x => x.asset_version_id,
                        principalSchema: "inventory",
                        principalTable: "asset_versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_asset_version_parts_asset_version_id_role",
                schema: "inventory",
                table: "asset_version_parts",
                columns: new[] { "asset_version_id", "role" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "asset_version_parts",
                schema: "inventory");

            migrationBuilder.DropColumn(
                name: "parts_hash",
                schema: "inventory",
                table: "uploads");
        }
    }
}
