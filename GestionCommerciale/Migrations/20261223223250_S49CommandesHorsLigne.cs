using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GestionCommerciale.Migrations
{
    /// <inheritdoc />
    public partial class S49CommandesHorsLigne : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CleHorsLigne",
                table: "CommandesClient",
                type: "citext",
                maxLength: 36,
                nullable: true,
                collation: "francais");

            migrationBuilder.AddColumn<DateTime>(
                name: "DateSaisieHorsLigne",
                table: "CommandesClient",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_CommandesClient_CleHorsLigne",
                table: "CommandesClient",
                column: "CleHorsLigne",
                unique: true,
                filter: "\"CleHorsLigne\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CommandesClient_CleHorsLigne",
                table: "CommandesClient");

            migrationBuilder.DropColumn(
                name: "CleHorsLigne",
                table: "CommandesClient");

            migrationBuilder.DropColumn(
                name: "DateSaisieHorsLigne",
                table: "CommandesClient");
        }
    }
}
