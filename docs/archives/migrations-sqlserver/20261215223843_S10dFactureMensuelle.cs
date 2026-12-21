using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GestionCommerciale.Migrations
{
    /// <inheritdoc />
    public partial class S10dFactureMensuelle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FacturesBonsLivraison",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FactureId = table.Column<int>(type: "int", nullable: false),
                    BonLivraisonId = table.Column<int>(type: "int", nullable: false),
                    Actif = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FacturesBonsLivraison", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FacturesBonsLivraison_BonsLivraison_BonLivraisonId",
                        column: x => x.BonLivraisonId,
                        principalTable: "BonsLivraison",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FacturesBonsLivraison_Factures_FactureId",
                        column: x => x.FactureId,
                        principalTable: "Factures",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FacturesBonsLivraison_BonLivraisonId",
                table: "FacturesBonsLivraison",
                column: "BonLivraisonId",
                unique: true,
                filter: "[Actif] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_FacturesBonsLivraison_FactureId",
                table: "FacturesBonsLivraison",
                column: "FactureId");

            // Reprise : chaque facture existante d'un seul BL reçoit son lien (actif si la facture n'est pas annulée ; 2 = StatutFacture.Annulee).
            // Aucune donnée n'est modifiée ni supprimée. L'index unique filtré de Factures garantit au plus une facture non annulée par BL,
            // donc cette reprise ne peut pas créer deux liens actifs pour un même BL.
            migrationBuilder.Sql(
                "INSERT INTO FacturesBonsLivraison (FactureId, BonLivraisonId, Actif) " +
                "SELECT Id, BonLivraisonId, CASE WHEN Statut <> 2 THEN 1 ELSE 0 END FROM Factures WHERE BonLivraisonId IS NOT NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FacturesBonsLivraison");
        }
    }
}
