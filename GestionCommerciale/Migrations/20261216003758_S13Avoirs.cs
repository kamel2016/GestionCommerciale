using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GestionCommerciale.Migrations
{
    /// <inheritdoc />
    public partial class S13Avoirs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "TotalAvoirs",
                table: "Factures",
                type: "decimal(18,3)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "Avoirs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Numero = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    Date = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FactureId = table.Column<int>(type: "int", nullable: false),
                    ClientId = table.Column<int>(type: "int", nullable: true),
                    Statut = table.Column<int>(type: "int", nullable: false),
                    Motif = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    RemiseGlobalePourcent = table.Column<decimal>(type: "decimal(5,2)", nullable: false),
                    TauxFodec = table.Column<decimal>(type: "decimal(5,2)", nullable: false),
                    BaseTvaInclutFodec = table.Column<bool>(type: "bit", nullable: false),
                    TotalHt = table.Column<decimal>(type: "decimal(18,3)", nullable: false),
                    MontantFodec = table.Column<decimal>(type: "decimal(18,3)", nullable: false),
                    TotalTva = table.Column<decimal>(type: "decimal(18,3)", nullable: false),
                    TotalTtc = table.Column<decimal>(type: "decimal(18,3)", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Avoirs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Avoirs_Clients_ClientId",
                        column: x => x.ClientId,
                        principalTable: "Clients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Avoirs_Factures_FactureId",
                        column: x => x.FactureId,
                        principalTable: "Factures",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LignesAvoir",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AvoirId = table.Column<int>(type: "int", nullable: false),
                    LigneFactureId = table.Column<int>(type: "int", nullable: false),
                    ArticleId = table.Column<int>(type: "int", nullable: false),
                    Designation = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    Quantite = table.Column<decimal>(type: "decimal(18,3)", nullable: false),
                    PrixUnitaireHt = table.Column<decimal>(type: "decimal(18,3)", nullable: false),
                    RemisePourcent = table.Column<decimal>(type: "decimal(5,2)", nullable: false),
                    TauxTva = table.Column<decimal>(type: "decimal(5,2)", nullable: false),
                    SoumiseFodec = table.Column<bool>(type: "bit", nullable: false),
                    TotalHt = table.Column<decimal>(type: "decimal(18,3)", nullable: false),
                    RetourStock = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LignesAvoir", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LignesAvoir_Articles_ArticleId",
                        column: x => x.ArticleId,
                        principalTable: "Articles",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LignesAvoir_Avoirs_AvoirId",
                        column: x => x.AvoirId,
                        principalTable: "Avoirs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LignesAvoir_LignesFacture_LigneFactureId",
                        column: x => x.LigneFactureId,
                        principalTable: "LignesFacture",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Avoirs_ClientId",
                table: "Avoirs",
                column: "ClientId");

            migrationBuilder.CreateIndex(
                name: "IX_Avoirs_FactureId",
                table: "Avoirs",
                column: "FactureId");

            migrationBuilder.CreateIndex(
                name: "IX_Avoirs_Numero",
                table: "Avoirs",
                column: "Numero",
                unique: true,
                filter: "[Numero] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_LignesAvoir_ArticleId",
                table: "LignesAvoir",
                column: "ArticleId");

            migrationBuilder.CreateIndex(
                name: "IX_LignesAvoir_AvoirId",
                table: "LignesAvoir",
                column: "AvoirId");

            migrationBuilder.CreateIndex(
                name: "IX_LignesAvoir_LigneFactureId",
                table: "LignesAvoir",
                column: "LigneFactureId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LignesAvoir");

            migrationBuilder.DropTable(
                name: "Avoirs");

            migrationBuilder.DropColumn(
                name: "TotalAvoirs",
                table: "Factures");
        }
    }
}
