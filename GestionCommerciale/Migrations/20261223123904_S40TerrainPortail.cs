using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GestionCommerciale.Migrations
{
    /// <inheritdoc />
    public partial class S40TerrainPortail : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "PortailClientsActif",
                table: "ParametresSociete",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "Origine",
                table: "CommandesClient",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "UtilisateurPortailId",
                table: "Clients",
                type: "citext",
                maxLength: 450,
                nullable: true,
                collation: "francais");

            migrationBuilder.CreateIndex(
                name: "IX_CommandesClient_Origine_Statut",
                table: "CommandesClient",
                columns: new[] { "Origine", "Statut" });

            migrationBuilder.CreateIndex(
                name: "IX_Clients_UtilisateurPortailId",
                table: "Clients",
                column: "UtilisateurPortailId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CommandesClient_Origine_Statut",
                table: "CommandesClient");

            migrationBuilder.DropIndex(
                name: "IX_Clients_UtilisateurPortailId",
                table: "Clients");

            migrationBuilder.DropColumn(
                name: "PortailClientsActif",
                table: "ParametresSociete");

            migrationBuilder.DropColumn(
                name: "Origine",
                table: "CommandesClient");

            migrationBuilder.DropColumn(
                name: "UtilisateurPortailId",
                table: "Clients");
        }
    }
}
