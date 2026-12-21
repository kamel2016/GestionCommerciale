using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GestionCommerciale.Migrations
{
    /// <inheritdoc />
    public partial class S12FactureParametresCalcul : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "BaseTvaInclutFodec",
                table: "Factures",
                type: "bit",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "TauxFodec",
                table: "Factures",
                type: "decimal(5,2)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BaseTvaInclutFodec",
                table: "Factures");

            migrationBuilder.DropColumn(
                name: "TauxFodec",
                table: "Factures");
        }
    }
}
