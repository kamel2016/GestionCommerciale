using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GestionCommerciale.Migrations
{
    /// <inheritdoc />
    public partial class S35Credit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // S35 : société déjà paramétrée : avertissement au dépassement du plafond, effets non encaissés et commandes en cours comptés dans l'encours.
            // Les chèques et traites déjà saisis restent sans état (non suivis) : on ne suppose pas qu'ils sont encaissés.
            migrationBuilder.AddColumn<string>(
                name: "BanqueRemise",
                table: "Reglements",
                type: "citext",
                maxLength: 100,
                nullable: true,
                collation: "francais");

            migrationBuilder.AddColumn<DateTime>(
                name: "DateEcheance",
                table: "Reglements",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DateEncaissement",
                table: "Reglements",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DateRemise",
                table: "Reglements",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Etat",
                table: "Reglements",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NumeroRemise",
                table: "Reglements",
                type: "citext",
                maxLength: 20,
                nullable: true,
                collation: "francais");

            migrationBuilder.AddColumn<int>(
                name: "ControlePlafondCredit",
                table: "ParametresSociete",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<bool>(
                name: "EncoursInclutCommandes",
                table: "ParametresSociete",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "EncoursInclutEffets",
                table: "ParametresSociete",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.CreateIndex(
                name: "IX_Reglements_Etat_DateEcheance",
                table: "Reglements",
                columns: new[] { "Etat", "DateEcheance" });

            migrationBuilder.CreateIndex(
                name: "IX_Reglements_NumeroRemise",
                table: "Reglements",
                column: "NumeroRemise");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Reglements_Etat_DateEcheance",
                table: "Reglements");

            migrationBuilder.DropIndex(
                name: "IX_Reglements_NumeroRemise",
                table: "Reglements");

            migrationBuilder.DropColumn(
                name: "BanqueRemise",
                table: "Reglements");

            migrationBuilder.DropColumn(
                name: "DateEcheance",
                table: "Reglements");

            migrationBuilder.DropColumn(
                name: "DateEncaissement",
                table: "Reglements");

            migrationBuilder.DropColumn(
                name: "DateRemise",
                table: "Reglements");

            migrationBuilder.DropColumn(
                name: "Etat",
                table: "Reglements");

            migrationBuilder.DropColumn(
                name: "NumeroRemise",
                table: "Reglements");

            migrationBuilder.DropColumn(
                name: "ControlePlafondCredit",
                table: "ParametresSociete");

            migrationBuilder.DropColumn(
                name: "EncoursInclutCommandes",
                table: "ParametresSociete");

            migrationBuilder.DropColumn(
                name: "EncoursInclutEffets",
                table: "ParametresSociete");
        }
    }
}
