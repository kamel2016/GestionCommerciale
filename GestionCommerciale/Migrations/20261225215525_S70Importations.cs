using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace GestionCommerciale.Migrations
{
    /// <inheritdoc />
    public partial class S70Importations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CleRepartitionImport",
                table: "ParametresSociete",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "DossierImportId",
                table: "LignesBonReception",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CodeNgp",
                table: "Articles",
                type: "citext",
                maxLength: 20,
                nullable: true,
                collation: "francais");

            migrationBuilder.AddColumn<decimal>(
                name: "PoidsUnitaireKg",
                table: "Articles",
                type: "numeric(18,3)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "VolumeUnitaireM3",
                table: "Articles",
                type: "numeric(18,6)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CodesNgp",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Code = table.Column<string>(type: "citext", maxLength: 20, nullable: false, collation: "francais"),
                    Libelle = table.Column<string>(type: "citext", maxLength: 200, nullable: true, collation: "francais"),
                    TauxDroits = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    Actif = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CodesNgp", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DossiersImport",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Numero = table.Column<string>(type: "citext", maxLength: 50, nullable: false, collation: "francais"),
                    Date = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    FournisseurId = table.Column<int>(type: "integer", nullable: true),
                    Provenance = table.Column<string>(type: "citext", maxLength: 100, nullable: true, collation: "francais"),
                    ModeChargement = table.Column<string>(type: "citext", maxLength: 50, nullable: true, collation: "francais"),
                    ReferenceDouane = table.Column<string>(type: "citext", maxLength: 50, nullable: true, collation: "francais"),
                    DeviseId = table.Column<int>(type: "integer", nullable: true),
                    TauxChange = table.Column<decimal>(type: "numeric(18,6)", nullable: false),
                    Commentaire = table.Column<string>(type: "citext", maxLength: 1000, nullable: true, collation: "francais"),
                    Statut = table.Column<int>(type: "integer", nullable: false),
                    DateCloture = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    CloturePar = table.Column<string>(type: "citext", maxLength: 256, nullable: true, collation: "francais"),
                    DateCreation = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    DateModification = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DossiersImport", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DossiersImport_Devises_DeviseId",
                        column: x => x.DeviseId,
                        principalTable: "Devises",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DossiersImport_Fournisseurs_FournisseurId",
                        column: x => x.FournisseurId,
                        principalTable: "Fournisseurs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TauxNgpProvenances",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CodeNgpId = table.Column<int>(type: "integer", nullable: false),
                    Provenance = table.Column<string>(type: "citext", maxLength: 100, nullable: false, collation: "francais"),
                    TauxDroits = table.Column<decimal>(type: "numeric(18,3)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TauxNgpProvenances", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TauxNgpProvenances_CodesNgp_CodeNgpId",
                        column: x => x.CodeNgpId,
                        principalTable: "CodesNgp",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ChargesDossierImport",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    DossierImportId = table.Column<int>(type: "integer", nullable: false),
                    Libelle = table.Column<string>(type: "citext", maxLength: 100, nullable: false, collation: "francais"),
                    Nature = table.Column<int>(type: "integer", nullable: false),
                    Cle = table.Column<int>(type: "integer", nullable: false),
                    Montant = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    EntreValeurDouane = table.Column<bool>(type: "boolean", nullable: false),
                    Ordre = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChargesDossierImport", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ChargesDossierImport_DossiersImport_DossierImportId",
                        column: x => x.DossierImportId,
                        principalTable: "DossiersImport",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "LignesDossierImport",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    DossierImportId = table.Column<int>(type: "integer", nullable: false),
                    ArticleId = table.Column<int>(type: "integer", nullable: false),
                    CommandeFournisseurId = table.Column<int>(type: "integer", nullable: true),
                    Quantite = table.Column<int>(type: "integer", nullable: false),
                    PrixUnitaireDevise = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    PoidsKg = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    VolumeM3 = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    CodeNgp = table.Column<string>(type: "citext", maxLength: 20, nullable: true, collation: "francais"),
                    TauxDroits = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    ValeurTnd = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    PartCharges = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    ValeurDouane = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    Droits = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    CoutRevientTotal = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    CoutRevientUnitaire = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    Coefficient = table.Column<decimal>(type: "numeric(18,4)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LignesDossierImport", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LignesDossierImport_Articles_ArticleId",
                        column: x => x.ArticleId,
                        principalTable: "Articles",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LignesDossierImport_CommandesFournisseur_CommandeFournisseu~",
                        column: x => x.CommandeFournisseurId,
                        principalTable: "CommandesFournisseur",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LignesDossierImport_DossiersImport_DossierImportId",
                        column: x => x.DossierImportId,
                        principalTable: "DossiersImport",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LignesBonReception_DossierImportId",
                table: "LignesBonReception",
                column: "DossierImportId");

            migrationBuilder.CreateIndex(
                name: "IX_ChargesDossierImport_DossierImportId",
                table: "ChargesDossierImport",
                column: "DossierImportId");

            migrationBuilder.CreateIndex(
                name: "IX_CodesNgp_Code",
                table: "CodesNgp",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DossiersImport_DeviseId",
                table: "DossiersImport",
                column: "DeviseId");

            migrationBuilder.CreateIndex(
                name: "IX_DossiersImport_FournisseurId",
                table: "DossiersImport",
                column: "FournisseurId");

            migrationBuilder.CreateIndex(
                name: "IX_DossiersImport_Numero",
                table: "DossiersImport",
                column: "Numero",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DossiersImport_Statut_Date",
                table: "DossiersImport",
                columns: new[] { "Statut", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_LignesDossierImport_ArticleId",
                table: "LignesDossierImport",
                column: "ArticleId");

            migrationBuilder.CreateIndex(
                name: "IX_LignesDossierImport_CommandeFournisseurId_ArticleId",
                table: "LignesDossierImport",
                columns: new[] { "CommandeFournisseurId", "ArticleId" });

            migrationBuilder.CreateIndex(
                name: "IX_LignesDossierImport_DossierImportId",
                table: "LignesDossierImport",
                column: "DossierImportId");

            migrationBuilder.CreateIndex(
                name: "IX_TauxNgpProvenances_CodeNgpId_Provenance",
                table: "TauxNgpProvenances",
                columns: new[] { "CodeNgpId", "Provenance" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ChargesDossierImport");

            migrationBuilder.DropTable(
                name: "LignesDossierImport");

            migrationBuilder.DropTable(
                name: "TauxNgpProvenances");

            migrationBuilder.DropTable(
                name: "DossiersImport");

            migrationBuilder.DropTable(
                name: "CodesNgp");

            migrationBuilder.DropIndex(
                name: "IX_LignesBonReception_DossierImportId",
                table: "LignesBonReception");

            migrationBuilder.DropColumn(
                name: "CleRepartitionImport",
                table: "ParametresSociete");

            migrationBuilder.DropColumn(
                name: "DossierImportId",
                table: "LignesBonReception");

            migrationBuilder.DropColumn(
                name: "CodeNgp",
                table: "Articles");

            migrationBuilder.DropColumn(
                name: "PoidsUnitaireKg",
                table: "Articles");

            migrationBuilder.DropColumn(
                name: "VolumeUnitaireM3",
                table: "Articles");
        }
    }
}
