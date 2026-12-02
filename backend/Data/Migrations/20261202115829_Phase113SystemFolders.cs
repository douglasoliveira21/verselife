using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LifeVerse.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase113SystemFolders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "system_type",
                schema: "inventory",
                table: "folders",
                type: "character varying(24)",
                maxLength: 24,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_folders_owner_user_id_system_type",
                schema: "inventory",
                table: "folders",
                columns: new[] { "owner_user_id", "system_type" },
                unique: true,
                filter: "system_type IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_folders_owner_user_id_system_type",
                schema: "inventory",
                table: "folders");

            migrationBuilder.DropColumn(
                name: "system_type",
                schema: "inventory",
                table: "folders");
        }
    }
}
