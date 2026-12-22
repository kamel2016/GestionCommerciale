using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GestionCommerciale.Migrations
{
    /// <inheritdoc />
    public partial class S20CycleAchat : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "QuantiteRecue",
                table: "LignesCommandeFournisseur",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "TauxTVA",
                table: "LignesCommandeFournisseur",
                type: "numeric(5,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "LigneCommandeFournisseurId",
                table: "LignesBonReception",
                type: "integer",
                nullable: true);

            // Reprise : les lignes de commande déjà enregistrées prennent le taux de TVA actuel de leur article
            // (avant S20, aucune TVA n'était gardée par ligne). Aucune réception n'avait jamais été validée : QuantiteRecue = 0 est juste.
            migrationBuilder.Sql(@"UPDATE ""LignesCommandeFournisseur"" AS l SET ""TauxTVA"" = a.""TauxTVA""
FROM ""Articles"" AS a WHERE a.""ID"" = l.""ArticleId"";");

            migrationBuilder.CreateIndex(
                name: "IX_LignesBonReception_LigneCommandeFournisseurId",
                table: "LignesBonReception",
                column: "LigneCommandeFournisseurId");

            migrationBuilder.AddForeignKey(
                name: "FK_LignesBonReception_LignesCommandeFournisseur_LigneCommandeF~",
                table: "LignesBonReception",
                column: "LigneCommandeFournisseurId",
                principalTable: "LignesCommandeFournisseur",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_LignesBonReception_LignesCommandeFournisseur_LigneCommandeF~",
                table: "LignesBonReception");

            migrationBuilder.DropIndex(
                name: "IX_LignesBonReception_LigneCommandeFournisseurId",
                table: "LignesBonReception");

            migrationBuilder.DropColumn(
                name: "QuantiteRecue",
                table: "LignesCommandeFournisseur");

            migrationBuilder.DropColumn(
                name: "TauxTVA",
                table: "LignesCommandeFournisseur");

            migrationBuilder.DropColumn(
                name: "LigneCommandeFournisseurId",
                table: "LignesBonReception");
        }
    }
}
