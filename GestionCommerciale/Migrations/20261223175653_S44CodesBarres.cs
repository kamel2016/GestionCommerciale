using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GestionCommerciale.Migrations
{
    /// <inheritdoc />
    public partial class S44CodesBarres : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CodeBarreCarton",
                table: "Articles",
                type: "citext",
                maxLength: 50,
                nullable: true,
                collation: "francais");

            migrationBuilder.CreateIndex(
                name: "IX_Articles_CodeBarreCarton",
                table: "Articles",
                column: "CodeBarreCarton",
                unique: true,
                filter: "\"CodeBarreCarton\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Articles_CodeBarreCarton",
                table: "Articles");

            migrationBuilder.DropColumn(
                name: "CodeBarreCarton",
                table: "Articles");
        }
    }
}
