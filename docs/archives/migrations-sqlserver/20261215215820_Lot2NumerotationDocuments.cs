using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GestionCommerciale.Migrations
{
    /// <inheritdoc />
    public partial class Lot2NumerotationDocuments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Garde-fous AVANT toute modification : sur une base qui contiendrait des données incompatibles, la migration s'arrête avec un
            // message clair (la transaction de la migration est annulée, rien n'est modifié) au lieu d'échouer au milieu ou de tronquer.
            migrationBuilder.Sql(
                "IF EXISTS (SELECT 1 FROM CommandesFournisseur WHERE LEN(NumeroCommande) > 30) " +
                "THROW 50001, N'Migration Lot2NumerotationDocuments refusee : au moins un numero de commande fournisseur depasse 30 caracteres. Corrigez-le avant de recommencer.', 1;");
            migrationBuilder.Sql(
                "IF EXISTS (SELECT NumeroCommande FROM CommandesFournisseur GROUP BY NumeroCommande HAVING COUNT(*) > 1) " +
                "THROW 50002, N'Migration Lot2NumerotationDocuments refusee : des commandes fournisseur ont le meme numero. Corrigez les doublons avant de recommencer.', 1;");
            migrationBuilder.Sql(
                "IF EXISTS (SELECT NumeroInterne FROM BonsReception GROUP BY NumeroInterne HAVING COUNT(*) > 1) " +
                "THROW 50003, N'Migration Lot2NumerotationDocuments refusee : des bons de reception ont le meme numero interne. Corrigez les doublons avant de recommencer.', 1;");

            migrationBuilder.AlterColumn<string>(
                name: "NumeroCommande",
                table: "CommandesFournisseur",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.CreateIndex(
                name: "IX_CommandesFournisseur_NumeroCommande",
                table: "CommandesFournisseur",
                column: "NumeroCommande",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BonsReception_NumeroInterne",
                table: "BonsReception",
                column: "NumeroInterne",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CommandesFournisseur_NumeroCommande",
                table: "CommandesFournisseur");

            migrationBuilder.DropIndex(
                name: "IX_BonsReception_NumeroInterne",
                table: "BonsReception");

            migrationBuilder.AlterColumn<string>(
                name: "NumeroCommande",
                table: "CommandesFournisseur",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(30)",
                oldMaxLength: 30);
        }
    }
}
