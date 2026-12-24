using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GestionCommerciale.Migrations
{
    /// <inheritdoc />
    public partial class S51ReapproVentes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ReapproArrondiCarton",
                table: "ParametresSociete",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "ReapproJoursCouverture",
                table: "ParametresSociete",
                type: "integer",
                nullable: false,
                defaultValue: 30);

            migrationBuilder.AddColumn<int>(
                name: "ReapproJoursHistorique",
                table: "ParametresSociete",
                type: "integer",
                nullable: false,
                defaultValue: 60);

            migrationBuilder.AddColumn<int>(
                name: "ReapproJoursSecurite",
                table: "ParametresSociete",
                type: "integer",
                nullable: false,
                defaultValue: 7);

            migrationBuilder.AddColumn<bool>(
                name: "ReapproSelonVentes",
                table: "ParametresSociete",
                type: "boolean",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ReapproArrondiCarton",
                table: "ParametresSociete");

            migrationBuilder.DropColumn(
                name: "ReapproJoursCouverture",
                table: "ParametresSociete");

            migrationBuilder.DropColumn(
                name: "ReapproJoursHistorique",
                table: "ParametresSociete");

            migrationBuilder.DropColumn(
                name: "ReapproJoursSecurite",
                table: "ParametresSociete");

            migrationBuilder.DropColumn(
                name: "ReapproSelonVentes",
                table: "ParametresSociete");
        }
    }
}
