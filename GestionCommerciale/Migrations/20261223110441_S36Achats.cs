using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace GestionCommerciale.Migrations
{
    /// <inheritdoc />
    public partial class S36Achats : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // S36 : factures et paiements fournisseurs, frais d'approche et coût de revient des réceptions.
            // Aucune donnée existante n'est modifiée : les bons déjà validés restent « Validé » (à facturer), le prix d'achat
            // des articles ne change pas (case désactivée), le coût moyen part du prix d'achat de la fiche à la prochaine réception.
            migrationBuilder.AddColumn<bool>(
                name: "PrixAchatSuitDerniereReception",
                table: "ParametresSociete",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "CoutRevientUnitaire",
                table: "LignesBonReception",
                type: "numeric(18,3)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "FactureAchatId",
                table: "BonsReception",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "FraisApproche",
                table: "BonsReception",
                type: "numeric(18,3)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "FacturesAchat",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Numero = table.Column<string>(type: "citext", maxLength: 20, nullable: false, collation: "francais"),
                    ReferenceFournisseur = table.Column<string>(type: "citext", maxLength: 50, nullable: false, collation: "francais"),
                    FournisseurId = table.Column<int>(type: "integer", nullable: false),
                    DateFacture = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    DateEcheance = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    MontantHT = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    MontantTVA = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    TimbreFiscal = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    MontantTTC = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    MontantRetenueSource = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    NetAPayer = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    MontantTtcFournisseur = table.Column<decimal>(type: "numeric(18,3)", nullable: true),
                    MontantPaye = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    Statut = table.Column<int>(type: "integer", nullable: false),
                    MotifAnnulation = table.Column<string>(type: "citext", maxLength: 250, nullable: true, collation: "francais"),
                    Commentaire = table.Column<string>(type: "citext", maxLength: 1000, nullable: true, collation: "francais"),
                    DateCreation = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FacturesAchat", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FacturesAchat_Fournisseurs_FournisseurId",
                        column: x => x.FournisseurId,
                        principalTable: "Fournisseurs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PaiementsFournisseur",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    FactureAchatId = table.Column<int>(type: "integer", nullable: false),
                    DatePaiement = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    Montant = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    Mode = table.Column<int>(type: "integer", nullable: false),
                    Reference = table.Column<string>(type: "citext", maxLength: 50, nullable: true, collation: "francais"),
                    Banque = table.Column<string>(type: "citext", maxLength: 100, nullable: true, collation: "francais"),
                    DateEcheance = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    Note = table.Column<string>(type: "citext", maxLength: 250, nullable: true, collation: "francais"),
                    Annule = table.Column<bool>(type: "boolean", nullable: false),
                    MotifAnnulation = table.Column<string>(type: "citext", maxLength: 250, nullable: true, collation: "francais"),
                    DateAnnulation = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    DateCreation = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaiementsFournisseur", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PaiementsFournisseur_FacturesAchat_FactureAchatId",
                        column: x => x.FactureAchatId,
                        principalTable: "FacturesAchat",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BonsReception_FactureAchatId",
                table: "BonsReception",
                column: "FactureAchatId");

            migrationBuilder.CreateIndex(
                name: "IX_FacturesAchat_FournisseurId_ReferenceFournisseur",
                table: "FacturesAchat",
                columns: new[] { "FournisseurId", "ReferenceFournisseur" });

            migrationBuilder.CreateIndex(
                name: "IX_FacturesAchat_Numero",
                table: "FacturesAchat",
                column: "Numero",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FacturesAchat_Statut_DateEcheance",
                table: "FacturesAchat",
                columns: new[] { "Statut", "DateEcheance" });

            migrationBuilder.CreateIndex(
                name: "IX_PaiementsFournisseur_FactureAchatId",
                table: "PaiementsFournisseur",
                column: "FactureAchatId");

            migrationBuilder.AddForeignKey(
                name: "FK_BonsReception_FacturesAchat_FactureAchatId",
                table: "BonsReception",
                column: "FactureAchatId",
                principalTable: "FacturesAchat",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_BonsReception_FacturesAchat_FactureAchatId",
                table: "BonsReception");

            migrationBuilder.DropTable(
                name: "PaiementsFournisseur");

            migrationBuilder.DropTable(
                name: "FacturesAchat");

            migrationBuilder.DropIndex(
                name: "IX_BonsReception_FactureAchatId",
                table: "BonsReception");

            migrationBuilder.DropColumn(
                name: "PrixAchatSuitDerniereReception",
                table: "ParametresSociete");

            migrationBuilder.DropColumn(
                name: "CoutRevientUnitaire",
                table: "LignesBonReception");

            migrationBuilder.DropColumn(
                name: "FactureAchatId",
                table: "BonsReception");

            migrationBuilder.DropColumn(
                name: "FraisApproche",
                table: "BonsReception");
        }
    }
}
