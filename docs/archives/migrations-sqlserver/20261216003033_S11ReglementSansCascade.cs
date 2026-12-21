using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GestionCommerciale.Migrations
{
    /// <inheritdoc />
    public partial class S11ReglementSansCascade : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Reglements_Factures_FactureId",
                table: "Reglements");

            migrationBuilder.AddForeignKey(
                name: "FK_Reglements_Factures_FactureId",
                table: "Reglements",
                column: "FactureId",
                principalTable: "Factures",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Reglements_Factures_FactureId",
                table: "Reglements");

            migrationBuilder.AddForeignKey(
                name: "FK_Reglements_Factures_FactureId",
                table: "Reglements",
                column: "FactureId",
                principalTable: "Factures",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
