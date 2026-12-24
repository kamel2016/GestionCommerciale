using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GestionCommerciale.Migrations
{
    /// <inheritdoc />
    public partial class S64Comptoir : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ClientComptoirId",
                table: "ParametresSociete",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "EspecesRecues",
                table: "Factures",
                type: "numeric(18,3)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "VenteComptoir",
                table: "Factures",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ClientComptoirId",
                table: "ParametresSociete");

            migrationBuilder.DropColumn(
                name: "EspecesRecues",
                table: "Factures");

            migrationBuilder.DropColumn(
                name: "VenteComptoir",
                table: "Factures");
        }
    }
}
