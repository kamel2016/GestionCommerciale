using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GestionCommerciale.Migrations
{
    /// <inheritdoc />
    public partial class S42WhatsApp : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Société déjà enregistrée : valeurs du modèle (WhatsApp proposé, lien PDF 30 jours, indicatif 216), modifiables.
            migrationBuilder.AddColumn<string>(
                name: "IndicatifPays",
                table: "ParametresSociete",
                type: "citext",
                maxLength: 4,
                nullable: false,
                defaultValue: "216",
                collation: "francais");

            migrationBuilder.AddColumn<bool>(
                name: "WhatsAppActif",
                table: "ParametresSociete",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "WhatsAppDureeLienJours",
                table: "ParametresSociete",
                type: "integer",
                nullable: false,
                defaultValue: 30);

            migrationBuilder.AddColumn<bool>(
                name: "WhatsAppLienDocument",
                table: "ParametresSociete",
                type: "boolean",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IndicatifPays",
                table: "ParametresSociete");

            migrationBuilder.DropColumn(
                name: "WhatsAppActif",
                table: "ParametresSociete");

            migrationBuilder.DropColumn(
                name: "WhatsAppDureeLienJours",
                table: "ParametresSociete");

            migrationBuilder.DropColumn(
                name: "WhatsAppLienDocument",
                table: "ParametresSociete");
        }
    }
}
