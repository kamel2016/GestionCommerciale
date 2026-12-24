using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GestionCommerciale.Migrations
{
    /// <inheritdoc />
    public partial class S55AlerteMatin : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AlerteMatinActive",
                table: "ParametresSociete",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "AlerteMatinDimanche",
                table: "ParametresSociete",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "AlerteMatinHeure",
                table: "ParametresSociete",
                type: "integer",
                nullable: false,
                defaultValue: 7);

            migrationBuilder.AddColumn<int>(
                name: "TacheJoursDevis",
                table: "ParametresSociete",
                type: "integer",
                nullable: false,
                defaultValue: 3);

            migrationBuilder.AddColumn<int>(
                name: "TacheJoursPaiementFournisseur",
                table: "ParametresSociete",
                type: "integer",
                nullable: false,
                defaultValue: 7);

            migrationBuilder.AddColumn<int>(
                name: "TacheJoursRelanceUrgente",
                table: "ParametresSociete",
                type: "integer",
                nullable: false,
                defaultValue: 30);

            migrationBuilder.AddColumn<int>(
                name: "TacheJoursRemise",
                table: "ParametresSociete",
                type: "integer",
                nullable: false,
                defaultValue: 2);

            migrationBuilder.CreateTable(
                name: "AbonnementsAlerte",
                columns: table => new
                {
                    UtilisateurId = table.Column<string>(type: "citext", maxLength: 450, nullable: false, collation: "francais"),
                    DernierEnvoi = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AbonnementsAlerte", x => x.UtilisateurId);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AbonnementsAlerte");

            migrationBuilder.DropColumn(
                name: "AlerteMatinActive",
                table: "ParametresSociete");

            migrationBuilder.DropColumn(
                name: "AlerteMatinDimanche",
                table: "ParametresSociete");

            migrationBuilder.DropColumn(
                name: "AlerteMatinHeure",
                table: "ParametresSociete");

            migrationBuilder.DropColumn(
                name: "TacheJoursDevis",
                table: "ParametresSociete");

            migrationBuilder.DropColumn(
                name: "TacheJoursPaiementFournisseur",
                table: "ParametresSociete");

            migrationBuilder.DropColumn(
                name: "TacheJoursRelanceUrgente",
                table: "ParametresSociete");

            migrationBuilder.DropColumn(
                name: "TacheJoursRemise",
                table: "ParametresSociete");
        }
    }
}
