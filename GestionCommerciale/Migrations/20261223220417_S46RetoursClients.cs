using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace GestionCommerciale.Migrations
{
    /// <inheritdoc />
    public partial class S46RetoursClients : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "RetourAvoirAutoValide",
                table: "ParametresSociete",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.CreateTable(
                name: "RetoursClients",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Numero = table.Column<string>(type: "citext", maxLength: 30, nullable: true, collation: "francais"),
                    Date = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    FactureId = table.Column<int>(type: "integer", nullable: false),
                    ClientId = table.Column<int>(type: "integer", nullable: true),
                    Statut = table.Column<int>(type: "integer", nullable: false),
                    Commentaire = table.Column<string>(type: "citext", maxLength: 250, nullable: true, collation: "francais"),
                    AvoirId = table.Column<int>(type: "integer", nullable: true),
                    Utilisateur = table.Column<string>(type: "citext", maxLength: 256, nullable: false, collation: "francais")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RetoursClients", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RetoursClients_Avoirs_AvoirId",
                        column: x => x.AvoirId,
                        principalTable: "Avoirs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RetoursClients_Clients_ClientId",
                        column: x => x.ClientId,
                        principalTable: "Clients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RetoursClients_Factures_FactureId",
                        column: x => x.FactureId,
                        principalTable: "Factures",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LignesRetourClient",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    RetourClientId = table.Column<int>(type: "integer", nullable: false),
                    LigneFactureId = table.Column<int>(type: "integer", nullable: false),
                    ArticleId = table.Column<int>(type: "integer", nullable: false),
                    Designation = table.Column<string>(type: "citext", maxLength: 200, nullable: false, collation: "francais"),
                    Quantite = table.Column<int>(type: "integer", nullable: false),
                    Motif = table.Column<int>(type: "integer", nullable: false),
                    Destination = table.Column<int>(type: "integer", nullable: false),
                    ValeurHt = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LignesRetourClient", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LignesRetourClient_Articles_ArticleId",
                        column: x => x.ArticleId,
                        principalTable: "Articles",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LignesRetourClient_LignesFacture_LigneFactureId",
                        column: x => x.LigneFactureId,
                        principalTable: "LignesFacture",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LignesRetourClient_RetoursClients_RetourClientId",
                        column: x => x.RetourClientId,
                        principalTable: "RetoursClients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LignesRetourClient_ArticleId",
                table: "LignesRetourClient",
                column: "ArticleId");

            migrationBuilder.CreateIndex(
                name: "IX_LignesRetourClient_LigneFactureId",
                table: "LignesRetourClient",
                column: "LigneFactureId");

            migrationBuilder.CreateIndex(
                name: "IX_LignesRetourClient_RetourClientId",
                table: "LignesRetourClient",
                column: "RetourClientId");

            migrationBuilder.CreateIndex(
                name: "IX_RetoursClients_AvoirId",
                table: "RetoursClients",
                column: "AvoirId");

            migrationBuilder.CreateIndex(
                name: "IX_RetoursClients_ClientId",
                table: "RetoursClients",
                column: "ClientId");

            migrationBuilder.CreateIndex(
                name: "IX_RetoursClients_FactureId",
                table: "RetoursClients",
                column: "FactureId");

            migrationBuilder.CreateIndex(
                name: "IX_RetoursClients_Numero",
                table: "RetoursClients",
                column: "Numero",
                unique: true,
                filter: "\"Numero\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LignesRetourClient");

            migrationBuilder.DropTable(
                name: "RetoursClients");

            migrationBuilder.DropColumn(
                name: "RetourAvoirAutoValide",
                table: "ParametresSociete");
        }
    }
}
