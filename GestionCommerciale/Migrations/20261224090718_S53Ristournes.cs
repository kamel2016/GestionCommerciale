using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace GestionCommerciale.Migrations
{
    /// <inheritdoc />
    public partial class S53Ristournes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PaliersRistourne",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Seuil = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    Pourcent = table.Column<decimal>(type: "numeric(5,2)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaliersRistourne", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "RistournesAccordees",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ClientId = table.Column<int>(type: "integer", nullable: false),
                    Annee = table.Column<int>(type: "integer", nullable: false),
                    ChiffreAffairesHt = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    Pourcent = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    MontantHt = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    Versement = table.Column<int>(type: "integer", nullable: false),
                    Note = table.Column<string>(type: "citext", maxLength: 200, nullable: true, collation: "francais"),
                    DateAccord = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    AccordeePar = table.Column<string>(type: "citext", maxLength: 256, nullable: true, collation: "francais")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RistournesAccordees", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RistournesAccordees_Clients_ClientId",
                        column: x => x.ClientId,
                        principalTable: "Clients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PaliersRistourne_Seuil",
                table: "PaliersRistourne",
                column: "Seuil",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RistournesAccordees_ClientId_Annee",
                table: "RistournesAccordees",
                columns: new[] { "ClientId", "Annee" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PaliersRistourne");

            migrationBuilder.DropTable(
                name: "RistournesAccordees");
        }
    }
}
