using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace GestionCommerciale.Migrations
{
    /// <inheritdoc />
    public partial class S62RapprochementBancaire : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LignesBanque",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Compte = table.Column<string>(type: "citext", maxLength: 60, nullable: false, collation: "francais"),
                    Date = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    Libelle = table.Column<string>(type: "citext", maxLength: 250, nullable: false, collation: "francais"),
                    Reference = table.Column<string>(type: "citext", maxLength: 60, nullable: true, collation: "francais"),
                    Montant = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    Empreinte = table.Column<string>(type: "citext", maxLength: 64, nullable: false, collation: "francais"),
                    Lot = table.Column<string>(type: "citext", maxLength: 40, nullable: false, collation: "francais"),
                    DateImport = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    Statut = table.Column<int>(type: "integer", nullable: false),
                    ReglementId = table.Column<int>(type: "integer", nullable: true),
                    NumeroRemise = table.Column<string>(type: "citext", maxLength: 20, nullable: true, collation: "francais"),
                    PaiementFournisseurId = table.Column<int>(type: "integer", nullable: true),
                    Commentaire = table.Column<string>(type: "citext", maxLength: 250, nullable: true, collation: "francais"),
                    Automatique = table.Column<bool>(type: "boolean", nullable: false),
                    RapprochePar = table.Column<string>(type: "citext", maxLength: 256, nullable: true, collation: "francais"),
                    DateRapprochement = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LignesBanque", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LignesBanque_PaiementsFournisseur_PaiementFournisseurId",
                        column: x => x.PaiementFournisseurId,
                        principalTable: "PaiementsFournisseur",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LignesBanque_Reglements_ReglementId",
                        column: x => x.ReglementId,
                        principalTable: "Reglements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LignesBanque_Empreinte",
                table: "LignesBanque",
                column: "Empreinte",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LignesBanque_NumeroRemise",
                table: "LignesBanque",
                column: "NumeroRemise",
                unique: true,
                filter: "\"NumeroRemise\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_LignesBanque_PaiementFournisseurId",
                table: "LignesBanque",
                column: "PaiementFournisseurId",
                unique: true,
                filter: "\"PaiementFournisseurId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_LignesBanque_ReglementId",
                table: "LignesBanque",
                column: "ReglementId",
                unique: true,
                filter: "\"ReglementId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_LignesBanque_Statut_Date",
                table: "LignesBanque",
                columns: new[] { "Statut", "Date" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LignesBanque");
        }
    }
}
