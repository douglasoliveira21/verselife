using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LifeVerse.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase109GroupsRulesFounderFavorite : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "founder_user_id",
                schema: "social",
                table: "groups",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "rules",
                schema: "social",
                table: "groups",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "is_favorite",
                schema: "social",
                table: "group_members",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "founder_user_id",
                schema: "social",
                table: "groups");

            migrationBuilder.DropColumn(
                name: "rules",
                schema: "social",
                table: "groups");

            migrationBuilder.DropColumn(
                name: "is_favorite",
                schema: "social",
                table: "group_members");
        }
    }
}
