using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit.Abstractions;

namespace GestionCommerciale.Tests;

/// <summary>
/// S10d sur un VRAI SQL Server (bases LocalDB jetables, supprimées ensuite ; seulement avec GC_TESTS_SQLSERVER=1) : la migration
/// (table de liens, index unique filtré, reprise des factures existantes, retour arrière), puis la garde « un BL = une seule facture
/// non annulée » sous concurrence, et la facture mensuelle de bout en bout avec le vrai service de numérotation.
/// </summary>
[Trait("Category", "SqlServer")]
public class SqlServerFactureMensuelleTests : IClassFixture<BaseJetableFixture>
{
    private readonly BaseJetableFixture _base;
    private readonly ITestOutputHelper _sortie;

    public SqlServerFactureMensuelleTests(BaseJetableFixture baseJetable, ITestOutputHelper sortie) { _base = baseJetable; _sortie = sortie; }

    private static FactureService Service(ApplicationDbContext db) => new(db, new NumerotationService(db));

    private static async Task<int> InsererBlAsync(ApplicationDbContext db, int clientId, int articleId, int quantite, DateTime date)
    {
        var commande = new CommandeClient
        {
            NumeroCommande = "CC-SM-" + Guid.NewGuid().ToString("N")[..8], ClientId = clientId, Statut = StatutCommande.Confirmee, TauxRemiseGlobale = 0m
        };
        commande.LignesCommande.Add(new LigneCommandeClient { ArticleId = articleId, Quantite = quantite, TauxTVA = 19m, PrixUnitaire = 10m });
        commande.RecalculerTotaux();
        db.CommandesClient.Add(commande);
        await db.SaveChangesAsync();
        var bl = new BonLivraison
        {
            Numero = "BL-SM-" + Guid.NewGuid().ToString("N")[..8], ClientId = clientId, CommandeClientId = commande.Id,
            Statut = StatutBonLivraison.Valide, Date = date
        };
        bl.Lignes.Add(new LigneBonLivraison { ArticleId = articleId, LigneCommandeClientId = commande.LignesCommande.Single().Id, Quantite = quantite, PrixUnitaire = 10m });
        db.BonsLivraison.Add(bl);
        await db.SaveChangesAsync();
        return bl.ID;
    }

    private async Task<(int Client, int Article)> PreparerAsync(int stock = 100, int delai = 30)
    {
        using var db = _base.NouveauContexte();
        if (!await db.ParametresSociete.AnyAsync())
        {
            db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "Société test", TimbreFiscal = 1.000m, TauxFodec = 1m, RetenueActive = false });
            await db.SaveChangesAsync();
        }
        var client = new Client { Code = "CLI-" + Guid.NewGuid().ToString("N")[..8], Nom = "Client SQL", ModeFacturation = ModeFacturation.EnCompte, DelaiPaiement = delai };
        var article = new Article { Reference = "FMS-" + Guid.NewGuid().ToString("N")[..8], Libelle = "Article SQL", Quantite = stock, PrixVenteHT = 10m, TauxTVA = 19m };
        db.Clients.Add(client);
        db.Articles.Add(article);
        await db.SaveChangesAsync();
        return (client.Id, article.ID);
    }

    // ------------------------------------------------------------------ la migration

    private const string MigrationPrecedente = "20261215215820_Lot2NumerotationDocuments";

    [SqlServerFact]
    public async Task La_migration_cree_la_table_reprend_les_liens_des_factures_existantes_et_son_retour_arriere_est_propre()
    {
        using var fx = new BaseJetableFixture();
        BaseJetableFixture.ControlerCible(fx.ChaineConnexion);
        try
        {
            int f1, f2, f3, f4;
            using (var db = fx.NouveauContexte())
            {
                await db.GetService<IMigrator>().MigrateAsync(MigrationPrecedente);
                var client = new Client { Code = "CLI-MIG", Nom = "Client migration" };
                var article = new Article { Reference = "MIG-1", Libelle = "Article migration", Quantite = 10, PrixVenteHT = 10m, TauxTVA = 19m };
                db.Clients.Add(client); db.Articles.Add(article);
                await db.SaveChangesAsync();
                var bl1 = await InsererBlAsync(db, client.Id, article.ID, 1, new DateTime(2026, 11, 5));
                var bl2 = await InsererBlAsync(db, client.Id, article.ID, 1, new DateTime(2026, 11, 6));
                // SQL direct : à ce stade du schéma, le modèle actuel a des colonnes (ex. RetenueRecue) qui n'existent pas encore.
                async Task<int> Nouvelle(int? bl, StatutFacture statut) => (await db.Database.SqlQuery<int>(
                    $"INSERT INTO Factures (ClientId, BonLivraisonId, Date, Statut, RemiseGlobalePourcent, TotalHt, MontantFodec, TotalTva, TimbreFiscal, TotalTtc, RetenueSourceApplicable, MontantRetenueSource, NetAPayer, MontantRegle, StatutPaiement, TauxRetenueSource, RegleCalcul) OUTPUT INSERTED.Id AS Value VALUES ({client.Id}, {bl}, '2026-11-10', {(int)statut}, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2)").ToListAsync()).Single();
                f1 = await Nouvelle(bl1, StatutFacture.Validee);
                f2 = await Nouvelle(bl2, StatutFacture.Annulee);
                f3 = await Nouvelle(bl2, StatutFacture.Brouillon);
                f4 = await Nouvelle(null, StatutFacture.Brouillon);
            }

            using (var db = fx.NouveauContexte()) await db.Database.MigrateAsync();

            using (var db = fx.NouveauContexte())
            {
                var liens = await db.FacturesBonsLivraison.AsNoTracking().OrderBy(l => l.FactureId).ToListAsync();
                _sortie.WriteLine($"[fm-m] liens : {string.Join(", ", liens.Select(l => $"F{l.FactureId}->BL{l.BonLivraisonId}:{(l.Actif ? "actif" : "inactif")}"))}");
                Assert.Equal(new[] { f1, f2, f3 }, liens.Select(l => l.FactureId));                       // la facture sans BL n'a pas de lien
                Assert.Equal(new[] { true, false, true }, liens.Select(l => l.Actif));                   // actif sauf la facture annulée
                Assert.DoesNotContain(liens, l => l.FactureId == f4);
                Assert.Equal(4, await db.Factures.CountAsync());                                         // aucune facture touchée
            }

            using (var db = fx.NouveauContexte())                                                         // l'index unique filtré est bien là
            {
                var f5 = new Facture { Statut = StatutFacture.Brouillon, RegleCalcul = 2 };
                db.Factures.Add(f5);
                await db.SaveChangesAsync();
                var blActif = (await db.FacturesBonsLivraison.AsNoTracking().FirstAsync(l => l.Actif)).BonLivraisonId;
                db.FacturesBonsLivraison.Add(new FactureBonLivraison { FactureId = f5.Id, BonLivraisonId = blActif, Actif = true });
                var exception = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
                Assert.True(BaseJetableFixture.ExtraireSqlException(exception)?.Number is 2601 or 2627);
            }

            using (var db = fx.NouveauContexte())                                                         // retour arrière
            {
                await db.GetService<IMigrator>().MigrateAsync(MigrationPrecedente);
                var table = await db.Database.SqlQuery<int>($"SELECT COUNT(*) AS Value FROM sys.tables WHERE name = 'FacturesBonsLivraison'").SingleAsync();
                Assert.Equal(0, table);
                Assert.Equal(5, await db.Database.SqlQuery<int>($"SELECT COUNT(*) AS Value FROM Factures").SingleAsync());   // les 4 factures de départ + celle du test d'index : aucune perdue
            }
        }
        finally
        {
            Microsoft.Data.SqlClient.SqlConnection.ClearAllPools();
            using var db = fx.NouveauContexte();
            await db.Database.EnsureDeletedAsync();
        }
    }

    // ------------------------------------------------------------------ concurrence

    [SqlServerFact]
    public async Task Deux_factures_simultanees_pour_le_meme_bl_une_seule_est_creee()
    {
        _base.AssurerBase();
        for (int tour = 0; tour < 6; tour++)
        {
            var (client, article) = await PreparerAsync();
            int bl;
            using (var db = _base.NouveauContexte()) bl = await InsererBlAsync(db, client, article, 1, new DateTime(2026, 11, 10));

            var depart = new TaskCompletionSource();
            // tours pairs : mensuelle contre mensuelle ; tours impairs : classique (un seul BL) contre mensuelle
            Task<string?> Facturer(bool mensuelle) => Task.Run(async () =>
            {
                await depart.Task;
                using var db = _base.NouveauContexte();
                try
                {
                    if (mensuelle) await Service(db).CreerMensuelleAsync(client, new[] { bl });
                    else await Service(db).CreerDepuisBonLivraisonAsync(bl);
                    return null;
                }
                catch (InvalidOperationException e) { return e.Message; }
            });
            var t1 = Facturer(tour % 2 == 1 ? false : true);
            var t2 = Facturer(true);
            depart.SetResult();
            var refus = await Task.WhenAll(t1, t2);

            _sortie.WriteLine($"[fm-c] tour {tour} : {string.Join(" | ", refus.Select(r => r ?? "créée"))}");
            Assert.Equal(1, refus.Count(r => r == null));                                                  // une seule gagne
            Assert.Contains("déjà facturé", refus.Single(r => r != null)!.Replace("vient d'être facturé", "déjà facturé"));
            using var lecture = _base.NouveauContexte();
            Assert.Equal(1, await lecture.FacturesBonsLivraison.CountAsync(l => l.BonLivraisonId == bl && l.Actif));
        }
    }

    // ------------------------------------------------------------------ de bout en bout

    [SqlServerFact]
    public async Task Une_facture_mensuelle_se_cree_et_se_valide_avec_le_vrai_numero_sans_toucher_au_stock()
    {
        _base.AssurerBase();
        var (client, article) = await PreparerAsync(stock: 40, delai: 60);
        int bl1, bl2;
        using (var db = _base.NouveauContexte())
        {
            bl1 = await InsererBlAsync(db, client, article, 2, new DateTime(2026, 11, 3));
            bl2 = await InsererBlAsync(db, client, article, 3, new DateTime(2026, 11, 20));
        }

        int id;
        using (var db = _base.NouveauContexte())
        {
            var proposes = await Service(db).BonsAFacturerAsync(client, 2026, 11);
            Assert.Equal(new[] { bl1, bl2 }.OrderBy(x => x), proposes.Select(b => b.ID).OrderBy(x => x));
            id = (await Service(db).CreerMensuelleAsync(client, proposes.Select(b => b.ID))).Id;
        }
        using (var db = _base.NouveauContexte())
        {
            var (ok, erreur) = await new FactureService(db, new NumerotationService(db), new FixeHorloge(new DateTime(2175, 3, 1))).ValiderAsync(id);
            Assert.True(ok, erreur);
        }

        using var lecture = _base.NouveauContexte();
        var f = await lecture.Factures.AsNoTracking().SingleAsync(x => x.Id == id);
        Assert.Equal(("FAC-2175-00001", StatutFacture.Validee, new DateTime(2175, 3, 1).AddDays(60)), (f.Numero, f.Statut, f.DateEcheance));
        Assert.Equal(50.000m + 9.500m + 1.000m, f.TotalHt + f.TotalTva + f.TimbreFiscal);                  // HT 50 + TVA 9,5 + timbre 1
        Assert.Equal(40, (await lecture.Articles.AsNoTracking().SingleAsync(a => a.ID == article)).Quantite);
        Assert.Empty(await lecture.MouvementsStock.AsNoTracking().Where(m => m.ArticleId == article).ToListAsync());
        Assert.Empty(await Service(lecture).BonsAFacturerAsync(client, 2026, 11));                          // plus rien à facturer ce mois
    }

    private sealed class FixeHorloge : TimeProvider
    {
        private readonly DateTimeOffset _maintenant;
        public FixeHorloge(DateTime date) => _maintenant = new DateTimeOffset(DateTime.SpecifyKind(date, DateTimeKind.Utc));
        public override DateTimeOffset GetUtcNow() => _maintenant;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
