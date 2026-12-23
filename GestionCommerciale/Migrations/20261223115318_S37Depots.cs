using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace GestionCommerciale.Migrations
{
    /// <inheritdoc />
    public partial class S37Depots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "MultiDepotsActif",
                table: "ParametresSociete",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "VenteAuCartonActive",
                table: "ParametresSociete",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "DepotId",
                table: "MouvementsStock",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DepotId",
                table: "BonsReception",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DepotId",
                table: "BonsLivraison",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PiecesParCarton",
                table: "Articles",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Depots",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:IdentitySequenceOptions", "'100', '1', '', '', 'False', '1'")
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Code = table.Column<string>(type: "citext", maxLength: 10, nullable: false, collation: "francais"),
                    Nom = table.Column<string>(type: "citext", maxLength: 60, nullable: false, collation: "francais"),
                    Adresse = table.Column<string>(type: "citext", maxLength: 200, nullable: true, collation: "francais"),
                    EstPrincipal = table.Column<bool>(type: "boolean", nullable: false),
                    EstActif = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Depots", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "StocksDepot",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ArticleId = table.Column<int>(type: "integer", nullable: false),
                    DepotId = table.Column<int>(type: "integer", nullable: false),
                    Quantite = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StocksDepot", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StocksDepot_Articles_ArticleId",
                        column: x => x.ArticleId,
                        principalTable: "Articles",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_StocksDepot_Depots_DepotId",
                        column: x => x.DepotId,
                        principalTable: "Depots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TransfertsStock",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Numero = table.Column<string>(type: "citext", maxLength: 20, nullable: false, collation: "francais"),
                    Date = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    DepotSourceId = table.Column<int>(type: "integer", nullable: false),
                    DepotDestinationId = table.Column<int>(type: "integer", nullable: false),
                    Commentaire = table.Column<string>(type: "citext", maxLength: 250, nullable: true, collation: "francais"),
                    Utilisateur = table.Column<string>(type: "citext", maxLength: 256, nullable: true, collation: "francais")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TransfertsStock", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TransfertsStock_Depots_DepotDestinationId",
                        column: x => x.DepotDestinationId,
                        principalTable: "Depots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TransfertsStock_Depots_DepotSourceId",
                        column: x => x.DepotSourceId,
                        principalTable: "Depots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LignesTransfert",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TransfertStockId = table.Column<int>(type: "integer", nullable: false),
                    ArticleId = table.Column<int>(type: "integer", nullable: false),
                    Quantite = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LignesTransfert", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LignesTransfert_Articles_ArticleId",
                        column: x => x.ArticleId,
                        principalTable: "Articles",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LignesTransfert_TransfertsStock_TransfertStockId",
                        column: x => x.TransfertStockId,
                        principalTable: "TransfertsStock",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "Depots",
                columns: new[] { "Id", "Adresse", "Code", "EstActif", "EstPrincipal", "Nom" },
                values: new object[] { 1, null, "PRINC", true, true, "Dépôt principal" });

            migrationBuilder.CreateIndex(
                name: "IX_MouvementsStock_DepotId",
                table: "MouvementsStock",
                column: "DepotId");

            migrationBuilder.CreateIndex(
                name: "IX_Depots_Code",
                table: "Depots",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LignesTransfert_ArticleId",
                table: "LignesTransfert",
                column: "ArticleId");

            migrationBuilder.CreateIndex(
                name: "IX_LignesTransfert_TransfertStockId",
                table: "LignesTransfert",
                column: "TransfertStockId");

            migrationBuilder.CreateIndex(
                name: "IX_StocksDepot_ArticleId_DepotId",
                table: "StocksDepot",
                columns: new[] { "ArticleId", "DepotId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StocksDepot_DepotId",
                table: "StocksDepot",
                column: "DepotId");

            migrationBuilder.CreateIndex(
                name: "IX_TransfertsStock_DepotDestinationId",
                table: "TransfertsStock",
                column: "DepotDestinationId");

            migrationBuilder.CreateIndex(
                name: "IX_TransfertsStock_DepotSourceId",
                table: "TransfertsStock",
                column: "DepotSourceId");

            migrationBuilder.CreateIndex(
                name: "IX_TransfertsStock_Numero",
                table: "TransfertsStock",
                column: "Numero",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_MouvementsStock_Depots_DepotId",
                table: "MouvementsStock",
                column: "DepotId",
                principalTable: "Depots",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_MouvementsStock_Depots_DepotId",
                table: "MouvementsStock");

            migrationBuilder.DropTable(
                name: "LignesTransfert");

            migrationBuilder.DropTable(
                name: "StocksDepot");

            migrationBuilder.DropTable(
                name: "TransfertsStock");

            migrationBuilder.DropTable(
                name: "Depots");

            migrationBuilder.DropIndex(
                name: "IX_MouvementsStock_DepotId",
                table: "MouvementsStock");

            migrationBuilder.DropColumn(
                name: "MultiDepotsActif",
                table: "ParametresSociete");

            migrationBuilder.DropColumn(
                name: "VenteAuCartonActive",
                table: "ParametresSociete");

            migrationBuilder.DropColumn(
                name: "DepotId",
                table: "MouvementsStock");

            migrationBuilder.DropColumn(
                name: "DepotId",
                table: "BonsReception");

            migrationBuilder.DropColumn(
                name: "DepotId",
                table: "BonsLivraison");

            migrationBuilder.DropColumn(
                name: "PiecesParCarton",
                table: "Articles");
        }
    }
}
