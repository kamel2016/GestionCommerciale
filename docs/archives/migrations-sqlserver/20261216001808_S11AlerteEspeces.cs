using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GestionCommerciale.Migrations
{
    /// <inheritdoc />
    public partial class S11AlerteEspeces : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "DepassementEspecesConfirme",
                table: "Reglements",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "SeuilAlerteEspeces",
                table: "ParametresSociete",
                type: "decimal(18,3)",
                nullable: false,
                defaultValue: 5000m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DepassementEspecesConfirme",
                table: "Reglements");

            migrationBuilder.DropColumn(
                name: "SeuilAlerteEspeces",
                table: "ParametresSociete");
        }
    }
}
