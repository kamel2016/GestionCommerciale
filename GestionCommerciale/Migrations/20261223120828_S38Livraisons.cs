using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace GestionCommerciale.Migrations
{
    /// <inheritdoc />
    public partial class S38Livraisons : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "TourneesActives",
                table: "ParametresSociete",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "DateLivraisonEffective",
                table: "BonsLivraison",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ModeEncaissement",
                table: "BonsLivraison",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "MontantEncaisse",
                table: "BonsLivraison",
                type: "numeric(18,3)",
                precision: 18,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotifEchec",
                table: "BonsLivraison",
                type: "citext",
                maxLength: 200,
                nullable: true,
                collation: "francais");

            migrationBuilder.AddColumn<int>(
                name: "OrdreTournee",
                table: "BonsLivraison",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "Receptionnaire",
                table: "BonsLivraison",
                type: "citext",
                maxLength: 80,
                nullable: true,
                collation: "francais");

            migrationBuilder.AddColumn<int>(
                name: "StatutLivraison",
                table: "BonsLivraison",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TourneeId",
                table: "BonsLivraison",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Emplacement",
                table: "Articles",
                type: "citext",
                maxLength: 30,
                nullable: true,
                collation: "francais");

            migrationBuilder.CreateTable(
                name: "Livreurs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Nom = table.Column<string>(type: "citext", maxLength: 80, nullable: false, collation: "francais"),
                    Telephone = table.Column<string>(type: "citext", maxLength: 20, nullable: true, collation: "francais"),
                    Vehicule = table.Column<string>(type: "citext", maxLength: 40, nullable: true, collation: "francais"),
                    UtilisateurId = table.Column<string>(type: "citext", maxLength: 450, nullable: true, collation: "francais"),
                    EstActif = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Livreurs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Tournees",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Numero = table.Column<string>(type: "citext", maxLength: 20, nullable: false, collation: "francais"),
                    Date = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    LivreurId = table.Column<int>(type: "integer", nullable: false),
                    Vehicule = table.Column<string>(type: "citext", maxLength: 40, nullable: true, collation: "francais"),
                    Statut = table.Column<int>(type: "integer", nullable: false),
                    DateDepart = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    DateRetour = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    Commentaire = table.Column<string>(type: "citext", maxLength: 250, nullable: true, collation: "francais")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Tournees", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Tournees_Livreurs_LivreurId",
                        column: x => x.LivreurId,
                        principalTable: "Livreurs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BonsLivraison_TourneeId",
                table: "BonsLivraison",
                column: "TourneeId");

            migrationBuilder.CreateIndex(
                name: "IX_Tournees_Date_Statut",
                table: "Tournees",
                columns: new[] { "Date", "Statut" });

            migrationBuilder.CreateIndex(
                name: "IX_Tournees_LivreurId",
                table: "Tournees",
                column: "LivreurId");

            migrationBuilder.CreateIndex(
                name: "IX_Tournees_Numero",
                table: "Tournees",
                column: "Numero",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_BonsLivraison_Tournees_TourneeId",
                table: "BonsLivraison",
                column: "TourneeId",
                principalTable: "Tournees",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_BonsLivraison_Tournees_TourneeId",
                table: "BonsLivraison");

            migrationBuilder.DropTable(
                name: "Tournees");

            migrationBuilder.DropTable(
                name: "Livreurs");

            migrationBuilder.DropIndex(
                name: "IX_BonsLivraison_TourneeId",
                table: "BonsLivraison");

            migrationBuilder.DropColumn(
                name: "TourneesActives",
                table: "ParametresSociete");

            migrationBuilder.DropColumn(
                name: "DateLivraisonEffective",
                table: "BonsLivraison");

            migrationBuilder.DropColumn(
                name: "ModeEncaissement",
                table: "BonsLivraison");

            migrationBuilder.DropColumn(
                name: "MontantEncaisse",
                table: "BonsLivraison");

            migrationBuilder.DropColumn(
                name: "MotifEchec",
                table: "BonsLivraison");

            migrationBuilder.DropColumn(
                name: "OrdreTournee",
                table: "BonsLivraison");

            migrationBuilder.DropColumn(
                name: "Receptionnaire",
                table: "BonsLivraison");

            migrationBuilder.DropColumn(
                name: "StatutLivraison",
                table: "BonsLivraison");

            migrationBuilder.DropColumn(
                name: "TourneeId",
                table: "BonsLivraison");

            migrationBuilder.DropColumn(
                name: "Emplacement",
                table: "Articles");
        }
    }
}
