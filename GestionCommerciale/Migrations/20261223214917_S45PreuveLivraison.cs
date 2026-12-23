using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace GestionCommerciale.Migrations
{
    /// <inheritdoc />
    public partial class S45PreuveLivraison : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "PhotoLivraisonObligatoire",
                table: "ParametresSociete",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "SignatureLivraisonObligatoire",
                table: "ParametresSociete",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "PreuvesLivraison",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BonLivraisonId = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    Signature = table.Column<byte[]>(type: "bytea", nullable: true),
                    Photo = table.Column<byte[]>(type: "bytea", nullable: true),
                    Remarque = table.Column<string>(type: "citext", maxLength: 300, nullable: true, collation: "francais"),
                    Latitude = table.Column<double>(type: "double precision", nullable: true),
                    Longitude = table.Column<double>(type: "double precision", nullable: true),
                    Precision = table.Column<double>(type: "double precision", nullable: true),
                    Utilisateur = table.Column<string>(type: "citext", maxLength: 256, nullable: false, collation: "francais")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PreuvesLivraison", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PreuvesLivraison_BonsLivraison_BonLivraisonId",
                        column: x => x.BonLivraisonId,
                        principalTable: "BonsLivraison",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PreuvesLivraison_BonLivraisonId",
                table: "PreuvesLivraison",
                column: "BonLivraisonId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PreuvesLivraison");

            migrationBuilder.DropColumn(
                name: "PhotoLivraisonObligatoire",
                table: "ParametresSociete");

            migrationBuilder.DropColumn(
                name: "SignatureLivraisonObligatoire",
                table: "ParametresSociete");
        }
    }
}
