using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace GestionCommerciale.Migrations
{
    /// <inheritdoc />
    public partial class PostgreSqlInitiale : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:CollationDefinition:francais", "fr-TN,fr-TN,icu,True")
                .Annotation("Npgsql:PostgresExtension:citext", ",,");

            migrationBuilder.CreateTable(
                name: "AspNetRoles",
                columns: table => new
                {
                    Id = table.Column<string>(type: "citext", nullable: false, collation: "francais"),
                    Name = table.Column<string>(type: "citext", maxLength: 256, nullable: true, collation: "francais"),
                    NormalizedName = table.Column<string>(type: "citext", maxLength: 256, nullable: true, collation: "francais"),
                    ConcurrencyStamp = table.Column<string>(type: "citext", nullable: true, collation: "francais")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetRoles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUsers",
                columns: table => new
                {
                    Id = table.Column<string>(type: "citext", nullable: false, collation: "francais"),
                    UserName = table.Column<string>(type: "citext", maxLength: 256, nullable: true, collation: "francais"),
                    NormalizedUserName = table.Column<string>(type: "citext", maxLength: 256, nullable: true, collation: "francais"),
                    Email = table.Column<string>(type: "citext", maxLength: 256, nullable: true, collation: "francais"),
                    NormalizedEmail = table.Column<string>(type: "citext", maxLength: 256, nullable: true, collation: "francais"),
                    EmailConfirmed = table.Column<bool>(type: "boolean", nullable: false),
                    PasswordHash = table.Column<string>(type: "citext", nullable: true, collation: "francais"),
                    SecurityStamp = table.Column<string>(type: "citext", nullable: true, collation: "francais"),
                    ConcurrencyStamp = table.Column<string>(type: "citext", nullable: true, collation: "francais"),
                    PhoneNumber = table.Column<string>(type: "citext", nullable: true, collation: "francais"),
                    PhoneNumberConfirmed = table.Column<bool>(type: "boolean", nullable: false),
                    TwoFactorEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    LockoutEnd = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LockoutEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    AccessFailedCount = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUsers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Categories",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Code = table.Column<string>(type: "citext", maxLength: 20, nullable: false, collation: "francais"),
                    Name = table.Column<string>(type: "citext", maxLength: 100, nullable: false, collation: "francais"),
                    Description = table.Column<string>(type: "citext", maxLength: 500, nullable: true, collation: "francais"),
                    ParentCategoryId = table.Column<int>(type: "integer", nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    DisplayOrder = table.Column<int>(type: "integer", nullable: false),
                    Icon = table.Column<string>(type: "citext", maxLength: 50, nullable: true, collation: "francais"),
                    Color = table.Column<string>(type: "citext", maxLength: 50, nullable: true, collation: "francais"),
                    CreatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    CreatedBy = table.Column<string>(type: "citext", maxLength: 100, nullable: true, collation: "francais"),
                    UpdatedBy = table.Column<string>(type: "citext", maxLength: 100, nullable: true, collation: "francais")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Categories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Categories_Categories_ParentCategoryId",
                        column: x => x.ParentCategoryId,
                        principalTable: "Categories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Clients",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Code = table.Column<string>(type: "citext", maxLength: 20, nullable: false, collation: "francais"),
                    ModeFacturation = table.Column<int>(type: "integer", nullable: false),
                    TypeClient = table.Column<int>(type: "integer", nullable: false),
                    Nom = table.Column<string>(type: "citext", maxLength: 100, nullable: false, collation: "francais"),
                    Prenom = table.Column<string>(type: "citext", maxLength: 100, nullable: true, collation: "francais"),
                    MatriculeFiscale = table.Column<string>(type: "citext", maxLength: 20, nullable: true, collation: "francais"),
                    Email = table.Column<string>(type: "citext", maxLength: 255, nullable: true, collation: "francais"),
                    Telephone = table.Column<string>(type: "citext", maxLength: 20, nullable: true, collation: "francais"),
                    Mobile = table.Column<string>(type: "citext", maxLength: 20, nullable: true, collation: "francais"),
                    Adresse = table.Column<string>(type: "citext", maxLength: 500, nullable: true, collation: "francais"),
                    Ville = table.Column<string>(type: "citext", maxLength: 100, nullable: true, collation: "francais"),
                    CodePostal = table.Column<string>(type: "citext", maxLength: 10, nullable: true, collation: "francais"),
                    Gouvernorat = table.Column<string>(type: "citext", maxLength: 50, nullable: true, collation: "francais"),
                    PlafondCredit = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    DelaiPaiement = table.Column<int>(type: "integer", nullable: false),
                    RemiseDefaut = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    EstActif = table.Column<bool>(type: "boolean", nullable: false),
                    DateCreation = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    DateModification = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    SoumisRetenueSource = table.Column<bool>(type: "boolean", nullable: false),
                    TauxRetenueSource = table.Column<decimal>(type: "numeric(5,2)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Clients", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Devises",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:IdentitySequenceOptions", "'100', '1', '', '', 'False', '1'")
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Code = table.Column<string>(type: "citext", maxLength: 3, nullable: false, collation: "francais"),
                    Libelle = table.Column<string>(type: "citext", maxLength: 100, nullable: false, collation: "francais"),
                    Symbole = table.Column<string>(type: "citext", maxLength: 5, nullable: true, collation: "francais"),
                    EstDevisePrincipale = table.Column<bool>(type: "boolean", nullable: false),
                    Actif = table.Column<bool>(type: "boolean", nullable: false),
                    DateCreation = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    DateModification = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Devises", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Fournisseurs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Nom = table.Column<string>(type: "citext", maxLength: 100, nullable: false, collation: "francais"),
                    MatriculeFiscale = table.Column<string>(type: "citext", maxLength: 20, nullable: true, collation: "francais"),
                    Email = table.Column<string>(type: "citext", maxLength: 255, nullable: true, collation: "francais"),
                    Telephone = table.Column<string>(type: "citext", maxLength: 20, nullable: true, collation: "francais"),
                    Fax = table.Column<string>(type: "citext", maxLength: 20, nullable: true, collation: "francais"),
                    PersonneContact = table.Column<string>(type: "citext", maxLength: 100, nullable: true, collation: "francais"),
                    Adresse = table.Column<string>(type: "citext", maxLength: 500, nullable: true, collation: "francais"),
                    Ville = table.Column<string>(type: "citext", maxLength: 100, nullable: true, collation: "francais"),
                    CodePostal = table.Column<string>(type: "citext", maxLength: 10, nullable: true, collation: "francais"),
                    Gouvernorat = table.Column<string>(type: "citext", maxLength: 50, nullable: true, collation: "francais"),
                    DelaiLivraison = table.Column<int>(type: "integer", nullable: false),
                    DelaiPaiement = table.Column<int>(type: "integer", nullable: false),
                    RemiseAccordee = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    EstActif = table.Column<bool>(type: "boolean", nullable: false),
                    DateCreation = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    DateModification = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    SoumisRetenueSource = table.Column<bool>(type: "boolean", nullable: false),
                    TauxRetenueSource = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Fournisseurs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Journal",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Date = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    Utilisateur = table.Column<string>(type: "citext", maxLength: 256, nullable: false, collation: "francais"),
                    Action = table.Column<string>(type: "citext", maxLength: 50, nullable: false, collation: "francais"),
                    Detail = table.Column<string>(type: "citext", maxLength: 1000, nullable: false, collation: "francais"),
                    AdresseIp = table.Column<string>(type: "citext", maxLength: 45, nullable: true, collation: "francais")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Journal", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ParametresSociete",
                columns: table => new
                {
                    ID = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    RaisonSociale = table.Column<string>(type: "citext", maxLength: 150, nullable: false, collation: "francais"),
                    MatriculeFiscale = table.Column<string>(type: "citext", maxLength: 50, nullable: true, collation: "francais"),
                    RegistreCommerce = table.Column<string>(type: "citext", maxLength: 50, nullable: true, collation: "francais"),
                    Adresse = table.Column<string>(type: "citext", maxLength: 250, nullable: true, collation: "francais"),
                    Telephone = table.Column<string>(type: "citext", maxLength: 20, nullable: true, collation: "francais"),
                    Email = table.Column<string>(type: "citext", maxLength: 100, nullable: true, collation: "francais"),
                    LogoPath = table.Column<string>(type: "citext", maxLength: 250, nullable: true, collation: "francais"),
                    TauxTVADefaut = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    FodecDefaut = table.Column<bool>(type: "boolean", nullable: false),
                    BaseTvaInclutFodec = table.Column<bool>(type: "boolean", nullable: false),
                    TauxFodec = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    TauxRetenueSource = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    TimbreFiscal = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    RetenueActive = table.Column<bool>(type: "boolean", nullable: false),
                    SeuilAlerteEspeces = table.Column<decimal>(type: "numeric(18,3)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ParametresSociete", x => x.ID);
                });

            migrationBuilder.CreateTable(
                name: "SequencesDocument",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TypeDocument = table.Column<string>(type: "citext", maxLength: 10, nullable: false, collation: "francais"),
                    Exercice = table.Column<int>(type: "integer", nullable: false),
                    DernierNumero = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SequencesDocument", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TauxTva",
                columns: table => new
                {
                    ID = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:IdentitySequenceOptions", "'100', '1', '', '', 'False', '1'")
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Libelle = table.Column<string>(type: "citext", maxLength: 50, nullable: false, collation: "francais"),
                    Taux = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Actif = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TauxTva", x => x.ID);
                });

            migrationBuilder.CreateTable(
                name: "AspNetRoleClaims",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    RoleId = table.Column<string>(type: "citext", nullable: false, collation: "francais"),
                    ClaimType = table.Column<string>(type: "citext", nullable: true, collation: "francais"),
                    ClaimValue = table.Column<string>(type: "citext", nullable: true, collation: "francais")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetRoleClaims", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AspNetRoleClaims_AspNetRoles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "AspNetRoles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUserClaims",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<string>(type: "citext", nullable: false, collation: "francais"),
                    ClaimType = table.Column<string>(type: "citext", nullable: true, collation: "francais"),
                    ClaimValue = table.Column<string>(type: "citext", nullable: true, collation: "francais")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUserClaims", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AspNetUserClaims_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUserLogins",
                columns: table => new
                {
                    LoginProvider = table.Column<string>(type: "citext", nullable: false, collation: "francais"),
                    ProviderKey = table.Column<string>(type: "citext", nullable: false, collation: "francais"),
                    ProviderDisplayName = table.Column<string>(type: "citext", nullable: true, collation: "francais"),
                    UserId = table.Column<string>(type: "citext", nullable: false, collation: "francais")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUserLogins", x => new { x.LoginProvider, x.ProviderKey });
                    table.ForeignKey(
                        name: "FK_AspNetUserLogins_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUserRoles",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "citext", nullable: false, collation: "francais"),
                    RoleId = table.Column<string>(type: "citext", nullable: false, collation: "francais")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUserRoles", x => new { x.UserId, x.RoleId });
                    table.ForeignKey(
                        name: "FK_AspNetUserRoles_AspNetRoles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "AspNetRoles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AspNetUserRoles_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUserTokens",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "citext", nullable: false, collation: "francais"),
                    LoginProvider = table.Column<string>(type: "citext", nullable: false, collation: "francais"),
                    Name = table.Column<string>(type: "citext", nullable: false, collation: "francais"),
                    Value = table.Column<string>(type: "citext", nullable: true, collation: "francais")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUserTokens", x => new { x.UserId, x.LoginProvider, x.Name });
                    table.ForeignKey(
                        name: "FK_AspNetUserTokens_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CommandesClient",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    NumeroCommande = table.Column<string>(type: "citext", maxLength: 20, nullable: false, collation: "francais"),
                    DateCommande = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    DateLivraison = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    ClientId = table.Column<int>(type: "integer", nullable: false),
                    Statut = table.Column<int>(type: "integer", nullable: false),
                    MontantHTBrut = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    TauxRemiseGlobale = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    MontantRemiseGlobale = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    MontantHT = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    MontantTVA = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    MontantTTC = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    Commentaire = table.Column<string>(type: "citext", maxLength: 1000, nullable: true, collation: "francais"),
                    DateCreation = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    DateModification = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CommandesClient", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CommandesClient_Clients_ClientId",
                        column: x => x.ClientId,
                        principalTable: "Clients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Factures",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Numero = table.Column<string>(type: "citext", nullable: true, collation: "francais"),
                    Date = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    DateEcheance = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    ClientId = table.Column<int>(type: "integer", nullable: true),
                    BonLivraisonId = table.Column<int>(type: "integer", nullable: true),
                    Statut = table.Column<int>(type: "integer", nullable: false),
                    RegleCalcul = table.Column<int>(type: "integer", nullable: false),
                    RemiseGlobalePourcent = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    TotalHt = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    MontantFodec = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    TotalTva = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    TimbreFiscal = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    TotalTtc = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    RetenueSourceApplicable = table.Column<bool>(type: "boolean", nullable: false),
                    MontantRetenueSource = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    NetAPayer = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    TauxRetenueSource = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    TotalAvoirs = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    TauxFodec = table.Column<decimal>(type: "numeric(5,2)", nullable: true),
                    BaseTvaInclutFodec = table.Column<bool>(type: "boolean", nullable: true),
                    MontantRegle = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    RetenueRecue = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    StatutPaiement = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Factures", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Factures_Clients_ClientId",
                        column: x => x.ClientId,
                        principalTable: "Clients",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "TauxChanges",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    DeviseId = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    Taux = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    Source = table.Column<string>(type: "citext", maxLength: 50, nullable: true, collation: "francais"),
                    DateCreation = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    DateModification = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TauxChanges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TauxChanges_Devises_DeviseId",
                        column: x => x.DeviseId,
                        principalTable: "Devises",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Articles",
                columns: table => new
                {
                    ID = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Reference = table.Column<string>(type: "citext", maxLength: 50, nullable: false, collation: "francais"),
                    Libelle = table.Column<string>(type: "citext", maxLength: 200, nullable: false, collation: "francais"),
                    CodeBarre = table.Column<string>(type: "citext", maxLength: 50, nullable: true, collation: "francais"),
                    CategoryId = table.Column<int>(type: "integer", nullable: true),
                    FournisseurId = table.Column<int>(type: "integer", nullable: true),
                    PrixAchatHT = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    PrixVenteHT = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    PrixVenteTTC = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    TauxTVA = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    Fodec = table.Column<bool>(type: "boolean", nullable: false),
                    DeviseAchatId = table.Column<int>(type: "integer", nullable: true),
                    PrixAchatDevise = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: true),
                    Quantite = table.Column<int>(type: "integer", nullable: false),
                    StockMin = table.Column<int>(type: "integer", nullable: false),
                    StockMax = table.Column<int>(type: "integer", nullable: true),
                    Unite = table.Column<string>(type: "citext", maxLength: 20, nullable: false, collation: "francais"),
                    CMUP = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    GereNumeroSerie = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    EstActif = table.Column<bool>(type: "boolean", nullable: false),
                    DateCreation = table.Column<DateTime>(type: "timestamp without time zone", nullable: false, defaultValueSql: "timezone('utc', now())"),
                    DateModification = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    Description = table.Column<string>(type: "citext", nullable: true, collation: "francais"),
                    Marque = table.Column<string>(type: "citext", maxLength: 100, nullable: true, collation: "francais"),
                    Modele = table.Column<string>(type: "citext", maxLength: 100, nullable: true, collation: "francais"),
                    Couleur = table.Column<string>(type: "citext", maxLength: 50, nullable: true, collation: "francais"),
                    Taille = table.Column<string>(type: "citext", maxLength: 50, nullable: true, collation: "francais"),
                    Poids = table.Column<decimal>(type: "numeric(10,3)", precision: 10, scale: 3, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Articles", x => x.ID);
                    table.ForeignKey(
                        name: "FK_Articles_Categories_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "Categories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_Articles_Devises_DeviseAchatId",
                        column: x => x.DeviseAchatId,
                        principalTable: "Devises",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_Articles_Fournisseurs_FournisseurId",
                        column: x => x.FournisseurId,
                        principalTable: "Fournisseurs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "CommandesFournisseur",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    NumeroCommande = table.Column<string>(type: "citext", maxLength: 30, nullable: false, collation: "francais"),
                    DateCommande = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    DateLivraisonPrevue = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    DateLivraisonReelle = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    FournisseurId = table.Column<int>(type: "integer", nullable: false),
                    Statut = table.Column<int>(type: "integer", nullable: false),
                    MontantHT = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    MontantTTC = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    MontantTVA = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    Commentaire = table.Column<string>(type: "citext", maxLength: 1000, nullable: false, collation: "francais"),
                    DateCreation = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    DateModification = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CommandesFournisseur", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CommandesFournisseur_Fournisseurs_FournisseurId",
                        column: x => x.FournisseurId,
                        principalTable: "Fournisseurs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "BonsLivraison",
                columns: table => new
                {
                    ID = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Numero = table.Column<string>(type: "citext", nullable: false, collation: "francais"),
                    Date = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    ClientId = table.Column<int>(type: "integer", nullable: true),
                    CommandeClientId = table.Column<int>(type: "integer", nullable: true),
                    Statut = table.Column<int>(type: "integer", nullable: false),
                    Commentaire = table.Column<string>(type: "citext", nullable: true, collation: "francais")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BonsLivraison", x => x.ID);
                    table.ForeignKey(
                        name: "FK_BonsLivraison_Clients_ClientId",
                        column: x => x.ClientId,
                        principalTable: "Clients",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_BonsLivraison_CommandesClient_CommandeClientId",
                        column: x => x.CommandeClientId,
                        principalTable: "CommandesClient",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Devis",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Numero = table.Column<string>(type: "citext", maxLength: 30, nullable: false, collation: "francais"),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    DevisParentId = table.Column<int>(type: "integer", nullable: true),
                    DateDevis = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    DateValidite = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    ClientId = table.Column<int>(type: "integer", nullable: true),
                    NomProspect = table.Column<string>(type: "citext", maxLength: 150, nullable: true, collation: "francais"),
                    TelephoneProspect = table.Column<string>(type: "citext", maxLength: 30, nullable: true, collation: "francais"),
                    EmailProspect = table.Column<string>(type: "citext", maxLength: 150, nullable: true, collation: "francais"),
                    AdresseProspect = table.Column<string>(type: "citext", maxLength: 300, nullable: true, collation: "francais"),
                    MatriculeFiscalProspect = table.Column<string>(type: "citext", maxLength: 30, nullable: true, collation: "francais"),
                    Statut = table.Column<int>(type: "integer", nullable: false),
                    Conditions = table.Column<string>(type: "citext", maxLength: 1000, nullable: true, collation: "francais"),
                    Notes = table.Column<string>(type: "citext", maxLength: 1000, nullable: true, collation: "francais"),
                    MontantBrutHT = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    MontantRemise = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    MontantHT = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    MontantTVA = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    MontantTTC = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    CommandeClientId = table.Column<int>(type: "integer", nullable: true),
                    CreatedBy = table.Column<string>(type: "citext", maxLength: 100, nullable: false, collation: "francais"),
                    DateCreation = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    DateModification = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Devis", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Devis_Clients_ClientId",
                        column: x => x.ClientId,
                        principalTable: "Clients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Devis_CommandesClient_CommandeClientId",
                        column: x => x.CommandeClientId,
                        principalTable: "CommandesClient",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Devis_Devis_DevisParentId",
                        column: x => x.DevisParentId,
                        principalTable: "Devis",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Avoirs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Numero = table.Column<string>(type: "citext", maxLength: 30, nullable: true, collation: "francais"),
                    Date = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    FactureId = table.Column<int>(type: "integer", nullable: false),
                    ClientId = table.Column<int>(type: "integer", nullable: true),
                    Statut = table.Column<int>(type: "integer", nullable: false),
                    Motif = table.Column<string>(type: "citext", maxLength: 250, nullable: false, collation: "francais"),
                    RemiseGlobalePourcent = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    TauxFodec = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    BaseTvaInclutFodec = table.Column<bool>(type: "boolean", nullable: false),
                    TotalHt = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    MontantFodec = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    TotalTva = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    TotalTtc = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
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
                name: "Reglements",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    FactureId = table.Column<int>(type: "integer", nullable: false),
                    DateReglement = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    Montant = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    MontantRetenueSource = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    ReferenceCertificat = table.Column<string>(type: "citext", maxLength: 50, nullable: true, collation: "francais"),
                    Mode = table.Column<int>(type: "integer", nullable: false),
                    Reference = table.Column<string>(type: "citext", maxLength: 50, nullable: true, collation: "francais"),
                    Banque = table.Column<string>(type: "citext", maxLength: 100, nullable: true, collation: "francais"),
                    Note = table.Column<string>(type: "citext", maxLength: 250, nullable: true, collation: "francais"),
                    DepassementEspecesConfirme = table.Column<bool>(type: "boolean", nullable: false),
                    Annule = table.Column<bool>(type: "boolean", nullable: false),
                    MotifAnnulation = table.Column<string>(type: "citext", maxLength: 250, nullable: true, collation: "francais"),
                    DateAnnulation = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    Impaye = table.Column<bool>(type: "boolean", nullable: false),
                    DateCreation = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Reglements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Reglements_Factures_FactureId",
                        column: x => x.FactureId,
                        principalTable: "Factures",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ArticleFournisseurs",
                columns: table => new
                {
                    ID = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ArticleId = table.Column<int>(type: "integer", nullable: false),
                    FournisseurId = table.Column<int>(type: "integer", nullable: false),
                    PrixGrosHT = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    PrixDetailHT = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    PrixPromoHT = table.Column<decimal>(type: "numeric(18,3)", nullable: true),
                    RemiseMax = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    DernierAchat = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ArticleFournisseurs", x => x.ID);
                    table.ForeignKey(
                        name: "FK_ArticleFournisseurs_Articles_ArticleId",
                        column: x => x.ArticleId,
                        principalTable: "Articles",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ArticleFournisseurs_Fournisseurs_FournisseurId",
                        column: x => x.FournisseurId,
                        principalTable: "Fournisseurs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LignesCommandeClient",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CommandeClientId = table.Column<int>(type: "integer", nullable: false),
                    ArticleId = table.Column<int>(type: "integer", nullable: false),
                    Quantite = table.Column<int>(type: "integer", nullable: false),
                    PrixUnitaire = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    TauxTVA = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    MontantLigne = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    QuantiteLivree = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LignesCommandeClient", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LignesCommandeClient_Articles_ArticleId",
                        column: x => x.ArticleId,
                        principalTable: "Articles",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LignesCommandeClient_CommandesClient_CommandeClientId",
                        column: x => x.CommandeClientId,
                        principalTable: "CommandesClient",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "LignesFacture",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    FactureId = table.Column<int>(type: "integer", nullable: false),
                    ArticleId = table.Column<int>(type: "integer", nullable: false),
                    Designation = table.Column<string>(type: "citext", nullable: false, collation: "francais"),
                    Quantite = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    PrixUnitaireHt = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    RemisePourcent = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    TauxTva = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    SoumiseFodec = table.Column<bool>(type: "boolean", nullable: false),
                    TotalHt = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LignesFacture", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LignesFacture_Articles_ArticleId",
                        column: x => x.ArticleId,
                        principalTable: "Articles",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_LignesFacture_Factures_FactureId",
                        column: x => x.FactureId,
                        principalTable: "Factures",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MouvementsStock",
                columns: table => new
                {
                    ID = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ArticleId = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    Type = table.Column<int>(type: "integer", nullable: false),
                    Quantite = table.Column<int>(type: "integer", nullable: false),
                    QuantiteAvant = table.Column<int>(type: "integer", nullable: false),
                    QuantiteApres = table.Column<int>(type: "integer", nullable: false),
                    CoutUnitaire = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    SourceType = table.Column<string>(type: "citext", maxLength: 50, nullable: true, collation: "francais"),
                    SourceId = table.Column<int>(type: "integer", nullable: true),
                    Commentaire = table.Column<string>(type: "citext", maxLength: 250, nullable: true, collation: "francais"),
                    Reference = table.Column<string>(type: "citext", maxLength: 50, nullable: true, collation: "francais"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MouvementsStock", x => x.ID);
                    table.ForeignKey(
                        name: "FK_MouvementsStock_Articles_ArticleId",
                        column: x => x.ArticleId,
                        principalTable: "Articles",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "BonsReception",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    NumeroInterne = table.Column<string>(type: "citext", maxLength: 30, nullable: false, collation: "francais"),
                    FournisseurId = table.Column<int>(type: "integer", nullable: false),
                    ReferenceFournisseur = table.Column<string>(type: "citext", maxLength: 50, nullable: true, collation: "francais"),
                    DateReception = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    HeureReception = table.Column<TimeSpan>(type: "time", nullable: false),
                    MontantHT = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    MontantTVA = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    MontantTTC = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    Statut = table.Column<int>(type: "integer", nullable: false),
                    Commentaire = table.Column<string>(type: "citext", maxLength: 1000, nullable: true, collation: "francais"),
                    CreatedBy = table.Column<string>(type: "citext", maxLength: 100, nullable: false, collation: "francais"),
                    CommandeFournisseurId = table.Column<int>(type: "integer", nullable: false),
                    DateCreation = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    DateModification = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    TauxRetenueSource = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    MontantRetenueSource = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BonsReception", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BonsReception_CommandesFournisseur_CommandeFournisseurId",
                        column: x => x.CommandeFournisseurId,
                        principalTable: "CommandesFournisseur",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BonsReception_Fournisseurs_FournisseurId",
                        column: x => x.FournisseurId,
                        principalTable: "Fournisseurs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "LignesCommandeFournisseur",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CommandeFournisseurId = table.Column<int>(type: "integer", nullable: false),
                    ArticleId = table.Column<int>(type: "integer", nullable: false),
                    Quantite = table.Column<int>(type: "integer", nullable: false),
                    PrixUnitaire = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    MontantLigne = table.Column<decimal>(type: "numeric(18,3)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LignesCommandeFournisseur", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LignesCommandeFournisseur_Articles_ArticleId",
                        column: x => x.ArticleId,
                        principalTable: "Articles",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_LignesCommandeFournisseur_CommandesFournisseur_CommandeFour~",
                        column: x => x.CommandeFournisseurId,
                        principalTable: "CommandesFournisseur",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "FacturesBonsLivraison",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    FactureId = table.Column<int>(type: "integer", nullable: false),
                    BonLivraisonId = table.Column<int>(type: "integer", nullable: false),
                    Actif = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FacturesBonsLivraison", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FacturesBonsLivraison_BonsLivraison_BonLivraisonId",
                        column: x => x.BonLivraisonId,
                        principalTable: "BonsLivraison",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FacturesBonsLivraison_Factures_FactureId",
                        column: x => x.FactureId,
                        principalTable: "Factures",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LigneDevis",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    DevisId = table.Column<int>(type: "integer", nullable: false),
                    ArticleId = table.Column<int>(type: "integer", nullable: false),
                    Designation = table.Column<string>(type: "citext", maxLength: 200, nullable: false, collation: "francais"),
                    Quantite = table.Column<int>(type: "integer", nullable: false),
                    PrixUnitaireHT = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    TauxRemise = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    TauxTVA = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    MontantBrutHT = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    MontantRemise = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    MontantHT = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    MontantTVA = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    MontantTTC = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    Ordre = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LigneDevis", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LigneDevis_Articles_ArticleId",
                        column: x => x.ArticleId,
                        principalTable: "Articles",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LigneDevis_Devis_DevisId",
                        column: x => x.DevisId,
                        principalTable: "Devis",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "LignesBonLivraison",
                columns: table => new
                {
                    ID = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BonLivraisonId = table.Column<int>(type: "integer", nullable: false),
                    ArticleId = table.Column<int>(type: "integer", nullable: false),
                    LigneCommandeClientId = table.Column<int>(type: "integer", nullable: true),
                    Quantite = table.Column<int>(type: "integer", nullable: false),
                    PrixUnitaire = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LignesBonLivraison", x => x.ID);
                    table.ForeignKey(
                        name: "FK_LignesBonLivraison_Articles_ArticleId",
                        column: x => x.ArticleId,
                        principalTable: "Articles",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_LignesBonLivraison_BonsLivraison_BonLivraisonId",
                        column: x => x.BonLivraisonId,
                        principalTable: "BonsLivraison",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_LignesBonLivraison_LignesCommandeClient_LigneCommandeClient~",
                        column: x => x.LigneCommandeClientId,
                        principalTable: "LignesCommandeClient",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LignesAvoir",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AvoirId = table.Column<int>(type: "integer", nullable: false),
                    LigneFactureId = table.Column<int>(type: "integer", nullable: false),
                    ArticleId = table.Column<int>(type: "integer", nullable: false),
                    Designation = table.Column<string>(type: "citext", maxLength: 250, nullable: false, collation: "francais"),
                    Quantite = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    PrixUnitaireHt = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    RemisePourcent = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    TauxTva = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    SoumiseFodec = table.Column<bool>(type: "boolean", nullable: false),
                    TotalHt = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    RetourStock = table.Column<bool>(type: "boolean", nullable: false)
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

            migrationBuilder.CreateTable(
                name: "LignesBonReception",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BonReceptionId = table.Column<int>(type: "integer", nullable: false),
                    ArticleId = table.Column<int>(type: "integer", nullable: false),
                    Quantite = table.Column<int>(type: "integer", nullable: false),
                    PrixUnitaireHT = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    TauxTVA = table.Column<decimal>(type: "numeric(5,2)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LignesBonReception", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LignesBonReception_Articles_ArticleId",
                        column: x => x.ArticleId,
                        principalTable: "Articles",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_LignesBonReception_BonsReception_BonReceptionId",
                        column: x => x.BonReceptionId,
                        principalTable: "BonsReception",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "Devises",
                columns: new[] { "Id", "Actif", "Code", "DateCreation", "DateModification", "EstDevisePrincipale", "Libelle", "Symbole" },
                values: new object[,]
                {
                    { 1, true, "TND", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), null, true, "Dinar tunisien", "د.ت" },
                    { 2, true, "EUR", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), null, false, "Euro", "€" },
                    { 3, true, "USD", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), null, false, "Dollar américain", "$" }
                });

            migrationBuilder.InsertData(
                table: "TauxTva",
                columns: new[] { "ID", "Actif", "Libelle", "Taux" },
                values: new object[,]
                {
                    { 1, true, "Exonéré (0 %)", 0m },
                    { 2, true, "TVA 7 %", 7m },
                    { 3, true, "TVA 13 %", 13m },
                    { 4, true, "TVA 19 %", 19m }
                });

            migrationBuilder.CreateIndex(
                name: "IX_ArticleFournisseurs_ArticleId_FournisseurId",
                table: "ArticleFournisseurs",
                columns: new[] { "ArticleId", "FournisseurId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ArticleFournisseurs_FournisseurId",
                table: "ArticleFournisseurs",
                column: "FournisseurId");

            migrationBuilder.CreateIndex(
                name: "IX_Articles_CategoryId",
                table: "Articles",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_Articles_CodeBarre",
                table: "Articles",
                column: "CodeBarre",
                unique: true,
                filter: "\"CodeBarre\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Articles_DeviseAchatId",
                table: "Articles",
                column: "DeviseAchatId");

            migrationBuilder.CreateIndex(
                name: "IX_Articles_EstActif",
                table: "Articles",
                column: "EstActif");

            migrationBuilder.CreateIndex(
                name: "IX_Articles_FournisseurId",
                table: "Articles",
                column: "FournisseurId");

            migrationBuilder.CreateIndex(
                name: "IX_Articles_Reference",
                table: "Articles",
                column: "Reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AspNetRoleClaims_RoleId",
                table: "AspNetRoleClaims",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "RoleNameIndex",
                table: "AspNetRoles",
                column: "NormalizedName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUserClaims_UserId",
                table: "AspNetUserClaims",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUserLogins_UserId",
                table: "AspNetUserLogins",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUserRoles_RoleId",
                table: "AspNetUserRoles",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "EmailIndex",
                table: "AspNetUsers",
                column: "NormalizedEmail");

            migrationBuilder.CreateIndex(
                name: "UserNameIndex",
                table: "AspNetUsers",
                column: "NormalizedUserName",
                unique: true);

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
                filter: "\"Numero\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_BonsLivraison_ClientId",
                table: "BonsLivraison",
                column: "ClientId");

            migrationBuilder.CreateIndex(
                name: "IX_BonsLivraison_CommandeClientId",
                table: "BonsLivraison",
                column: "CommandeClientId");

            migrationBuilder.CreateIndex(
                name: "IX_BonsLivraison_Numero",
                table: "BonsLivraison",
                column: "Numero",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BonsReception_CommandeFournisseurId",
                table: "BonsReception",
                column: "CommandeFournisseurId");

            migrationBuilder.CreateIndex(
                name: "IX_BonsReception_FournisseurId",
                table: "BonsReception",
                column: "FournisseurId");

            migrationBuilder.CreateIndex(
                name: "IX_BonsReception_NumeroInterne",
                table: "BonsReception",
                column: "NumeroInterne",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Categories_Code",
                table: "Categories",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Categories_ParentCategoryId",
                table: "Categories",
                column: "ParentCategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_Clients_Code",
                table: "Clients",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CommandesClient_ClientId",
                table: "CommandesClient",
                column: "ClientId");

            migrationBuilder.CreateIndex(
                name: "IX_CommandesClient_NumeroCommande",
                table: "CommandesClient",
                column: "NumeroCommande",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CommandesFournisseur_FournisseurId",
                table: "CommandesFournisseur",
                column: "FournisseurId");

            migrationBuilder.CreateIndex(
                name: "IX_CommandesFournisseur_NumeroCommande",
                table: "CommandesFournisseur",
                column: "NumeroCommande",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Devis_ClientId",
                table: "Devis",
                column: "ClientId");

            migrationBuilder.CreateIndex(
                name: "IX_Devis_CommandeClientId",
                table: "Devis",
                column: "CommandeClientId");

            migrationBuilder.CreateIndex(
                name: "IX_Devis_DevisParentId",
                table: "Devis",
                column: "DevisParentId");

            migrationBuilder.CreateIndex(
                name: "IX_Devis_Numero_Version",
                table: "Devis",
                columns: new[] { "Numero", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Devises_Code",
                table: "Devises",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Devises_EstDevisePrincipale",
                table: "Devises",
                column: "EstDevisePrincipale",
                unique: true,
                filter: "\"EstDevisePrincipale\" = true");

            migrationBuilder.CreateIndex(
                name: "IX_Factures_BonLivraisonId",
                table: "Factures",
                column: "BonLivraisonId",
                unique: true,
                filter: "\"BonLivraisonId\" IS NOT NULL AND \"Statut\" <> 2");

            migrationBuilder.CreateIndex(
                name: "IX_Factures_ClientId",
                table: "Factures",
                column: "ClientId");

            migrationBuilder.CreateIndex(
                name: "IX_Factures_Numero",
                table: "Factures",
                column: "Numero",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FacturesBonsLivraison_BonLivraisonId",
                table: "FacturesBonsLivraison",
                column: "BonLivraisonId",
                unique: true,
                filter: "\"Actif\" = true");

            migrationBuilder.CreateIndex(
                name: "IX_FacturesBonsLivraison_FactureId",
                table: "FacturesBonsLivraison",
                column: "FactureId");

            migrationBuilder.CreateIndex(
                name: "IX_LigneDevis_ArticleId",
                table: "LigneDevis",
                column: "ArticleId");

            migrationBuilder.CreateIndex(
                name: "IX_LigneDevis_DevisId",
                table: "LigneDevis",
                column: "DevisId");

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

            migrationBuilder.CreateIndex(
                name: "IX_LignesBonLivraison_ArticleId",
                table: "LignesBonLivraison",
                column: "ArticleId");

            migrationBuilder.CreateIndex(
                name: "IX_LignesBonLivraison_BonLivraisonId",
                table: "LignesBonLivraison",
                column: "BonLivraisonId");

            migrationBuilder.CreateIndex(
                name: "IX_LignesBonLivraison_LigneCommandeClientId",
                table: "LignesBonLivraison",
                column: "LigneCommandeClientId");

            migrationBuilder.CreateIndex(
                name: "IX_LignesBonReception_ArticleId",
                table: "LignesBonReception",
                column: "ArticleId");

            migrationBuilder.CreateIndex(
                name: "IX_LignesBonReception_BonReceptionId",
                table: "LignesBonReception",
                column: "BonReceptionId");

            migrationBuilder.CreateIndex(
                name: "IX_LignesCommandeClient_ArticleId",
                table: "LignesCommandeClient",
                column: "ArticleId");

            migrationBuilder.CreateIndex(
                name: "IX_LignesCommandeClient_CommandeClientId_ArticleId",
                table: "LignesCommandeClient",
                columns: new[] { "CommandeClientId", "ArticleId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LignesCommandeFournisseur_ArticleId",
                table: "LignesCommandeFournisseur",
                column: "ArticleId");

            migrationBuilder.CreateIndex(
                name: "IX_LignesCommandeFournisseur_CommandeFournisseurId",
                table: "LignesCommandeFournisseur",
                column: "CommandeFournisseurId");

            migrationBuilder.CreateIndex(
                name: "IX_LignesFacture_ArticleId",
                table: "LignesFacture",
                column: "ArticleId");

            migrationBuilder.CreateIndex(
                name: "IX_LignesFacture_FactureId",
                table: "LignesFacture",
                column: "FactureId");

            migrationBuilder.CreateIndex(
                name: "IX_MouvementsStock_ArticleId_Date",
                table: "MouvementsStock",
                columns: new[] { "ArticleId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_Reglements_FactureId",
                table: "Reglements",
                column: "FactureId");

            migrationBuilder.CreateIndex(
                name: "IX_SequencesDocument_TypeDocument_Exercice",
                table: "SequencesDocument",
                columns: new[] { "TypeDocument", "Exercice" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TauxChanges_DeviseId_Date",
                table: "TauxChanges",
                columns: new[] { "DeviseId", "Date" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ArticleFournisseurs");

            migrationBuilder.DropTable(
                name: "AspNetRoleClaims");

            migrationBuilder.DropTable(
                name: "AspNetUserClaims");

            migrationBuilder.DropTable(
                name: "AspNetUserLogins");

            migrationBuilder.DropTable(
                name: "AspNetUserRoles");

            migrationBuilder.DropTable(
                name: "AspNetUserTokens");

            migrationBuilder.DropTable(
                name: "FacturesBonsLivraison");

            migrationBuilder.DropTable(
                name: "Journal");

            migrationBuilder.DropTable(
                name: "LigneDevis");

            migrationBuilder.DropTable(
                name: "LignesAvoir");

            migrationBuilder.DropTable(
                name: "LignesBonLivraison");

            migrationBuilder.DropTable(
                name: "LignesBonReception");

            migrationBuilder.DropTable(
                name: "LignesCommandeFournisseur");

            migrationBuilder.DropTable(
                name: "MouvementsStock");

            migrationBuilder.DropTable(
                name: "ParametresSociete");

            migrationBuilder.DropTable(
                name: "Reglements");

            migrationBuilder.DropTable(
                name: "SequencesDocument");

            migrationBuilder.DropTable(
                name: "TauxChanges");

            migrationBuilder.DropTable(
                name: "TauxTva");

            migrationBuilder.DropTable(
                name: "AspNetRoles");

            migrationBuilder.DropTable(
                name: "AspNetUsers");

            migrationBuilder.DropTable(
                name: "Devis");

            migrationBuilder.DropTable(
                name: "Avoirs");

            migrationBuilder.DropTable(
                name: "LignesFacture");

            migrationBuilder.DropTable(
                name: "BonsLivraison");

            migrationBuilder.DropTable(
                name: "LignesCommandeClient");

            migrationBuilder.DropTable(
                name: "BonsReception");

            migrationBuilder.DropTable(
                name: "Factures");

            migrationBuilder.DropTable(
                name: "Articles");

            migrationBuilder.DropTable(
                name: "CommandesClient");

            migrationBuilder.DropTable(
                name: "CommandesFournisseur");

            migrationBuilder.DropTable(
                name: "Categories");

            migrationBuilder.DropTable(
                name: "Devises");

            migrationBuilder.DropTable(
                name: "Clients");

            migrationBuilder.DropTable(
                name: "Fournisseurs");
        }
    }
}
