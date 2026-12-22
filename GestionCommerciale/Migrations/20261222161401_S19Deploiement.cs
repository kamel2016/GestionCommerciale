using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GestionCommerciale.Migrations
{
    /// <inheritdoc />
    public partial class S19Deploiement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte[]>(
                name: "LogoContenu",
                table: "ParametresSociete",
                type: "bytea",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LogoTypeMime",
                table: "ParametresSociete",
                type: "citext",
                maxLength: 50,
                nullable: true,
                collation: "francais");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LogoContenu",
                table: "ParametresSociete");

            migrationBuilder.DropColumn(
                name: "LogoTypeMime",
                table: "ParametresSociete");
        }
    }
}
