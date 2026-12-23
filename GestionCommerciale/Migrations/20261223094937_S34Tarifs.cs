using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace GestionCommerciale.Migrations
{
    /// <inheritdoc />
    public partial class S34Tarifs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // S34 : pour la société déjà paramétrée, la remise client s'applique et aucun plafond de remise ne bride les vendeurs (comportement des nouvelles installations).
            migrationBuilder.AddColumn<bool>(
                name: "GrillesTarifairesActives",
                table: "ParametresSociete",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "PrixDegressifsActifs",
                table: "ParametresSociete",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "RemiseClientAutomatique",
                table: "ParametresSociete",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<decimal>(
                name: "RemiseMaximaleVendeur",
                table: "ParametresSociete",
                type: "numeric(5,2)",
                nullable: false,
                defaultValue: 100m);

            migrationBuilder.AddColumn<int>(
                name: "GrilleTarifaireId",
                table: "Clients",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "GrillesTarifaires",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Nom = table.Column<string>(type: "citext", maxLength: 60, nullable: false, collation: "francais"),
                    RemisePourcent = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    EstActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GrillesTarifaires", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PrixDegressifs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ArticleId = table.Column<int>(type: "integer", nullable: false),
                    QuantiteMin = table.Column<int>(type: "integer", nullable: false),
                    PrixHT = table.Column<decimal>(type: "numeric(18,3)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PrixDegressifs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PrixDegressifs_Articles_ArticleId",
                        column: x => x.ArticleId,
                        principalTable: "Articles",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PrixGrilles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    GrilleTarifaireId = table.Column<int>(type: "integer", nullable: false),
                    ArticleId = table.Column<int>(type: "integer", nullable: false),
                    PrixHT = table.Column<decimal>(type: "numeric(18,3)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PrixGrilles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PrixGrilles_Articles_ArticleId",
                        column: x => x.ArticleId,
                        principalTable: "Articles",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PrixGrilles_GrillesTarifaires_GrilleTarifaireId",
                        column: x => x.GrilleTarifaireId,
                        principalTable: "GrillesTarifaires",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Clients_GrilleTarifaireId",
                table: "Clients",
                column: "GrilleTarifaireId");

            migrationBuilder.CreateIndex(
                name: "IX_GrillesTarifaires_Nom",
                table: "GrillesTarifaires",
                column: "Nom",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PrixDegressifs_ArticleId_QuantiteMin",
                table: "PrixDegressifs",
                columns: new[] { "ArticleId", "QuantiteMin" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PrixGrilles_ArticleId",
                table: "PrixGrilles",
                column: "ArticleId");

            migrationBuilder.CreateIndex(
                name: "IX_PrixGrilles_GrilleTarifaireId_ArticleId",
                table: "PrixGrilles",
                columns: new[] { "GrilleTarifaireId", "ArticleId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Clients_GrillesTarifaires_GrilleTarifaireId",
                table: "Clients",
                column: "GrilleTarifaireId",
                principalTable: "GrillesTarifaires",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Clients_GrillesTarifaires_GrilleTarifaireId",
                table: "Clients");

            migrationBuilder.DropTable(
                name: "PrixDegressifs");

            migrationBuilder.DropTable(
                name: "PrixGrilles");

            migrationBuilder.DropTable(
                name: "GrillesTarifaires");

            migrationBuilder.DropIndex(
                name: "IX_Clients_GrilleTarifaireId",
                table: "Clients");

            migrationBuilder.DropColumn(
                name: "GrillesTarifairesActives",
                table: "ParametresSociete");

            migrationBuilder.DropColumn(
                name: "PrixDegressifsActifs",
                table: "ParametresSociete");

            migrationBuilder.DropColumn(
                name: "RemiseClientAutomatique",
                table: "ParametresSociete");

            migrationBuilder.DropColumn(
                name: "RemiseMaximaleVendeur",
                table: "ParametresSociete");

            migrationBuilder.DropColumn(
                name: "GrilleTarifaireId",
                table: "Clients");
        }
    }
}
