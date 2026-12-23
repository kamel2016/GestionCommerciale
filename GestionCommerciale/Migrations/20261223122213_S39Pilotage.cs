using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace GestionCommerciale.Migrations
{
    /// <inheritdoc />
    public partial class S39Pilotage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Société déjà enregistrée : un produit est dormant après 90 jours sans vente (valeur du modèle, modifiable).
            migrationBuilder.AddColumn<bool>(
                name: "CommissionSurEncaisse",
                table: "ParametresSociete",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "JoursProduitDormant",
                table: "ParametresSociete",
                type: "integer",
                nullable: false,
                defaultValue: 90);

            migrationBuilder.AddColumn<decimal>(
                name: "CoutUnitaire",
                table: "LignesFacture",
                type: "numeric(18,3)",
                precision: 18,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CommercialId",
                table: "Factures",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CommercialId",
                table: "Clients",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Commerciaux",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Nom = table.Column<string>(type: "citext", maxLength: 80, nullable: false, collation: "francais"),
                    Telephone = table.Column<string>(type: "citext", maxLength: 20, nullable: true, collation: "francais"),
                    TauxCommission = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    UtilisateurId = table.Column<string>(type: "citext", maxLength: 450, nullable: true, collation: "francais"),
                    EstActif = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Commerciaux", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Factures_CommercialId_Date",
                table: "Factures",
                columns: new[] { "CommercialId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_Clients_CommercialId",
                table: "Clients",
                column: "CommercialId");

            migrationBuilder.AddForeignKey(
                name: "FK_Clients_Commerciaux_CommercialId",
                table: "Clients",
                column: "CommercialId",
                principalTable: "Commerciaux",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Factures_Commerciaux_CommercialId",
                table: "Factures",
                column: "CommercialId",
                principalTable: "Commerciaux",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Clients_Commerciaux_CommercialId",
                table: "Clients");

            migrationBuilder.DropForeignKey(
                name: "FK_Factures_Commerciaux_CommercialId",
                table: "Factures");

            migrationBuilder.DropTable(
                name: "Commerciaux");

            migrationBuilder.DropIndex(
                name: "IX_Factures_CommercialId_Date",
                table: "Factures");

            migrationBuilder.DropIndex(
                name: "IX_Clients_CommercialId",
                table: "Clients");

            migrationBuilder.DropColumn(
                name: "CommissionSurEncaisse",
                table: "ParametresSociete");

            migrationBuilder.DropColumn(
                name: "JoursProduitDormant",
                table: "ParametresSociete");

            migrationBuilder.DropColumn(
                name: "CoutUnitaire",
                table: "LignesFacture");

            migrationBuilder.DropColumn(
                name: "CommercialId",
                table: "Factures");

            migrationBuilder.DropColumn(
                name: "CommercialId",
                table: "Clients");
        }
    }
}
