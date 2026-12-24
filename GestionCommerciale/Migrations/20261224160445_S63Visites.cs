using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace GestionCommerciale.Migrations
{
    /// <inheritdoc />
    public partial class S63Visites : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "JoursSansVisite",
                table: "ParametresSociete",
                type: "integer",
                nullable: false,
                defaultValue: 30);   // S63 : 30 jours sur la fiche société existante

            migrationBuilder.CreateTable(
                name: "Visites",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CommercialId = table.Column<int>(type: "integer", nullable: false),
                    ClientId = table.Column<int>(type: "integer", nullable: false),
                    DatePrevue = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    DateVisite = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    Statut = table.Column<int>(type: "integer", nullable: false),
                    Resultat = table.Column<int>(type: "integer", nullable: true),
                    CompteRendu = table.Column<string>(type: "citext", maxLength: 1000, nullable: true, collation: "francais"),
                    CommandeClientId = table.Column<int>(type: "integer", nullable: true),
                    DateCreation = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    CreePar = table.Column<string>(type: "citext", maxLength: 256, nullable: true, collation: "francais")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Visites", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Visites_Clients_ClientId",
                        column: x => x.ClientId,
                        principalTable: "Clients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Visites_Commerciaux_CommercialId",
                        column: x => x.CommercialId,
                        principalTable: "Commerciaux",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Visites_ClientId_Statut_DateVisite",
                table: "Visites",
                columns: new[] { "ClientId", "Statut", "DateVisite" });

            migrationBuilder.CreateIndex(
                name: "IX_Visites_CommercialId_DatePrevue",
                table: "Visites",
                columns: new[] { "CommercialId", "DatePrevue" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Visites");

            migrationBuilder.DropColumn(
                name: "JoursSansVisite",
                table: "ParametresSociete");
        }
    }
}
