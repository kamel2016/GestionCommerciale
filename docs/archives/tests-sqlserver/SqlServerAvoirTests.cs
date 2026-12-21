using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit.Abstractions;

namespace GestionCommerciale.Tests;

/// <summary>
/// S13 sur un VRAI SQL Server (bases LocalDB jetables, supprimées ensuite ; seulement avec GC_TESTS_SQLSERVER=1) : migration des avoirs
/// (tables créées, factures existantes intactes, retour arrière), numéros AV distincts sous concurrence, et deux avoirs qui se disputent
/// le même reste dû (un seul passe, jamais plus que le reste).
/// </summary>
[Trait("Category", "SqlServer")]
public class SqlServerAvoirTests : IClassFixture<BaseJetableFixture>
{
    private readonly BaseJetableFixture _base;
    private readonly ITestOutputHelper _sortie;

    public SqlServerAvoirTests(BaseJetableFixture baseJetable, ITestOutputHelper sortie) { _base = baseJetable; _sortie = sortie; }

    private const string MigrationPrecedente = "20261216003033_S11ReglementSansCascade";

    [SqlServerFact]
    public async Task La_migration_cree_les_tables_d_avoir_sans_toucher_aux_factures_et_son_retour_arriere_est_propre()
    {
        using var fx = new BaseJetableFixture();
        BaseJetableFixture.ControlerCible(fx.ChaineConnexion);
        try
        {
            using (var db = fx.NouveauContexte())
            {
                await db.GetService<IMigrator>().MigrateAsync(MigrationPrecedente);
                await db.Database.ExecuteSqlRawAsync(
                    "INSERT INTO Factures (Date, Statut, RemiseGlobalePourcent, TotalHt, MontantFodec, TotalTva, TimbreFiscal, TotalTtc, RetenueSourceApplicable, MontantRetenueSource, NetAPayer, MontantRegle, StatutPaiement, TauxRetenueSource, RegleCalcul, RetenueRecue) " +
                    "VALUES ('2026-12-01', 1, 0, 100, 0, 19, 1, 120, 0, 0, 120, 50, 1, 0, 2, 0)");
            }

            using (var db = fx.NouveauContexte()) await db.Database.MigrateAsync();

            using (var db = fx.NouveauContexte())
            {
                var f = await db.Factures.AsNoTracking().SingleAsync();
                _sortie.WriteLine($"[av-m] facture existante : TTC {f.TotalTtc}, avoirs {f.TotalAvoirs}, reste {f.ResteAPayer}");
                Assert.Equal((120.000m, 0m, 70.000m), (f.TotalTtc, f.TotalAvoirs, f.ResteAPayer));
                Assert.Equal(0, await db.Avoirs.CountAsync());
                // L'index unique sur le numéro refuse un doublon (les brouillons sans numéro sont libres).
                db.Avoirs.AddRange(new Avoir { FactureId = f.Id, Motif = "a", Numero = "AV-2026-00001" }, new Avoir { FactureId = f.Id, Motif = "b", Numero = null }, new Avoir { FactureId = f.Id, Motif = "c", Numero = null });
                await db.SaveChangesAsync();
                db.Avoirs.Add(new Avoir { FactureId = f.Id, Motif = "d", Numero = "AV-2026-00001" });
                var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
                Assert.True(BaseJetableFixture.ExtraireSqlException(ex)?.Number is 2601 or 2627);
            }

            using (var db = fx.NouveauContexte())
            {
                await db.Database.ExecuteSqlRawAsync("DELETE FROM Avoirs");
                await db.GetService<IMigrator>().MigrateAsync(MigrationPrecedente);
                var objets = await db.Database.SqlQuery<int>(
                    $"SELECT COUNT(*) AS Value FROM sys.tables WHERE name IN ('Avoirs','LignesAvoir') ").SingleAsync()
                    + await db.Database.SqlQuery<int>($"SELECT COUNT(*) AS Value FROM sys.columns WHERE object_id = OBJECT_ID('Factures') AND name = 'TotalAvoirs'").SingleAsync();
                Assert.Equal(0, objets);
                Assert.Equal(1, await db.Database.SqlQuery<int>($"SELECT COUNT(*) AS Value FROM Factures").SingleAsync());
            }
        }
        finally
        {
            Microsoft.Data.SqlClient.SqlConnection.ClearAllPools();
            using var db = fx.NouveauContexte();
            await db.Database.EnsureDeletedAsync();
        }
    }

    private async Task PreparerParametresAsync()
    {
        _base.AssurerBase();
        using var db = _base.NouveauContexte();
        if (!await db.ParametresSociete.AnyAsync())
        {
            db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "Société test", TauxFodec = 1m, TimbreFiscal = 1.000m, RetenueActive = false });
            await db.SaveChangesAsync();
        }
    }

    /// <summary>Facture directe validée de 10 articles à 100 DT HT (TTC 1191) ; retourne (facture, ligne de facture).</summary>
    private async Task<(int Facture, int Ligne)> FactureAsync()
    {
        using var db = _base.NouveauContexte();
        var client = new Client { Code = "CLI-" + Guid.NewGuid().ToString("N")[..8], Nom = "Client avoir SQL", ModeFacturation = ModeFacturation.Passager };
        var article = new Article { Reference = "AVS-" + Guid.NewGuid().ToString("N")[..8], Libelle = "Article avoir", Quantite = 100, PrixVenteHT = 100m, TauxTVA = 19m };
        db.Clients.Add(client); db.Articles.Add(article);
        await db.SaveChangesAsync();
        var service = new FactureService(db, new NumerotationService(db));
        var f = await service.CreerDirecteAsync(client.Id, new[] { (article.ID, 10) });
        var (ok, erreur) = await service.ValiderAsync(f.Id);
        Assert.True(ok, erreur);
        return (f.Id, (await db.LignesFacture.AsNoTracking().SingleAsync(l => l.FactureId == f.Id)).Id);
    }

    private async Task<int> BrouillonAsync(int facture, int ligne, int quantite, bool retour = false)
    {
        using var db = _base.NouveauContexte();
        return (await new AvoirService(db, new NumerotationService(db)).CreerAsync(facture, "Retour", new[] { (ligne, quantite, retour) })).Id;
    }

    [SqlServerFact]
    public async Task Des_validations_simultanees_d_avoirs_sur_des_factures_differentes_donnent_des_numeros_AV_distincts_sans_trou()
    {
        await PreparerParametresAsync();
        for (int tour = 0; tour < 4; tour++)
        {
            var ids = new List<int>();
            for (int i = 0; i < 4; i++)
            {
                var (f, l) = await FactureAsync();
                ids.Add(await BrouillonAsync(f, l, 1));
            }
            var depart = new TaskCompletionSource();
            var taches = ids.Select(id => Task.Run(async () =>
            {
                await depart.Task;
                using var db = _base.NouveauContexte();
                return await new AvoirService(db, new NumerotationService(db)).ValiderAsync(id);
            })).ToList();
            depart.SetResult();
            var resultats = await Task.WhenAll(taches);

            using var lecture = _base.NouveauContexte();
            var numeros = (await lecture.Avoirs.AsNoTracking().Where(a => ids.Contains(a.Id) && a.Numero != null).Select(a => a.Numero!).ToListAsync()).OrderBy(n => n).ToList();
            _sortie.WriteLine($"[av-n] tour {tour} : {resultats.Count(r => r.Succes)} validés, numéros {string.Join(", ", numeros)}");
            Assert.All(resultats, r => Assert.True(r.Succes, r.Erreur));
            Assert.Equal(numeros.Distinct().Count(), numeros.Count);
            var suites = numeros.Select(n => int.Parse(n[^5..])).OrderBy(x => x).ToList();
            Assert.Equal(suites.Select((x, i) => suites[0] + i), suites);             // consécutifs
        }
    }

    [SqlServerFact]
    public async Task Deux_avoirs_qui_se_disputent_le_meme_reste_du_un_seul_passe_et_le_total_ne_depasse_jamais_le_ttc()
    {
        await PreparerParametresAsync();
        for (int tour = 0; tour < 8; tour++)
        {
            var (f, l) = await FactureAsync();                           // TTC 1191, reste 1191 ; 10 articles
            var a = await BrouillonAsync(f, l, 6);                       // 714 TTC
            var b = await BrouillonAsync(f, l, 4);                       // 476 TTC : 714 + 476 = 1190 <= 1191 : les deux passeraient SANS course
            // Un règlement vient réduire le reste à 800 : un seul des deux avoirs peut encore passer.
            using (var db = _base.NouveauContexte())
                await new ReglementService(db).AjouterAsync(new Reglement { FactureId = f, Montant = 391.000m, Mode = Models.Enums.ModeReglement.Virement });
            var depart = new TaskCompletionSource();
            Task<(bool Succes, string? Erreur)> Valider(int id) => Task.Run(async () =>
            {
                await depart.Task;
                using var db = _base.NouveauContexte();
                return await new AvoirService(db, new NumerotationService(db)).ValiderAsync(id);
            });
            var t1 = Valider(a); var t2 = Valider(b);
            depart.SetResult();
            var resultats = await Task.WhenAll(t1, t2);

            _sortie.WriteLine($"[av-c] tour {tour} : {string.Join(" | ", resultats.Select(r => r.Succes ? "validé" : r.Erreur![..Math.Min(45, r.Erreur.Length)]))}");
            Assert.Equal(1, resultats.Count(r => r.Succes));
            using var lecture = _base.NouveauContexte();
            var facture = await lecture.Factures.AsNoTracking().SingleAsync(x => x.Id == f);
            Assert.True(facture.ResteAPayer >= 0 && facture.TotalAvoirs + facture.MontantRegle <= facture.TotalTtc);
            Assert.Equal(await lecture.Avoirs.Where(x => x.FactureId == f && x.Statut == StatutAvoir.Valide).SumAsync(x => x.TotalTtc), facture.TotalAvoirs);
        }
    }
}
