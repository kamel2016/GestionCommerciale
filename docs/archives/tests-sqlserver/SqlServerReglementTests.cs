using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit.Abstractions;

namespace GestionCommerciale.Tests;

/// <summary>
/// S11 sur un VRAI SQL Server (bases LocalDB jetables, supprimées ensuite ; seulement avec GC_TESTS_SQLSERVER=1) : la migration des
/// règlements (colonnes ajoutées, données existantes intactes, retour arrière), puis deux règlements simultanés qui se disputent le même
/// reste dû (une seule gagne, jamais plus que le TTC).
/// </summary>
[Trait("Category", "SqlServer")]
public class SqlServerReglementTests : IClassFixture<BaseJetableFixture>
{
    private readonly BaseJetableFixture _base;
    private readonly ITestOutputHelper _sortie;

    public SqlServerReglementTests(BaseJetableFixture baseJetable, ITestOutputHelper sortie) { _base = baseJetable; _sortie = sortie; }

    private const string MigrationPrecedente = "20261215223843_S10dFactureMensuelle";

    [SqlServerFact]
    public async Task La_migration_ajoute_les_colonnes_sans_toucher_aux_donnees_existantes_et_son_retour_arriere_est_propre()
    {
        using var fx = new BaseJetableFixture();
        BaseJetableFixture.ControlerCible(fx.ChaineConnexion);
        try
        {
            using (var db = fx.NouveauContexte())
            {
                await db.GetService<IMigrator>().MigrateAsync(MigrationPrecedente);
                // Schéma d'AVANT : insertion en SQL direct (le modèle actuel a des colonnes qui n'existent pas encore).
                await db.Database.ExecuteSqlRawAsync(
                    "INSERT INTO Factures (Date, Statut, RemiseGlobalePourcent, TotalHt, MontantFodec, TotalTva, TimbreFiscal, TotalTtc, RetenueSourceApplicable, MontantRetenueSource, NetAPayer, MontantRegle, StatutPaiement, TauxRetenueSource, RegleCalcul) " +
                    "VALUES ('2026-12-01', 1, 0, 100, 0, 19, 1, 120, 0, 0, 120, 50, 1, 0, 2)");
                await db.Database.ExecuteSqlRawAsync(
                    "INSERT INTO Reglements (FactureId, DateReglement, Montant, Mode, DateCreation) SELECT TOP 1 Id, '2026-12-02', 50, 3, '2026-12-02' FROM Factures");
            }

            using (var db = fx.NouveauContexte()) await db.Database.MigrateAsync();

            using (var db = fx.NouveauContexte())
            {
                var r = await db.Reglements.AsNoTracking().SingleAsync();
                var f = await db.Factures.AsNoTracking().SingleAsync();
                _sortie.WriteLine($"[rg-m] règlement : montant {r.Montant}, retenue {r.MontantRetenueSource}, certificat {r.ReferenceCertificat ?? "(aucun)"} ; facture : réglé {f.MontantRegle}, retenue reçue {f.RetenueRecue}");
                Assert.Equal((50.000m, 0m, (string?)null), (r.Montant, r.MontantRetenueSource, r.ReferenceCertificat));
                Assert.Equal((120.000m, 50.000m, 0m, StatutPaiement.PartiellementPayee), (f.TotalTtc, f.MontantRegle, f.RetenueRecue, f.StatutPaiement));
                Assert.Equal(70.000m, f.ResteAPayer);                                                          // 120 - 50 : la même réponse qu'avant
            }

            using (var db = fx.NouveauContexte())                                                              // retour arrière
            {
                await db.GetService<IMigrator>().MigrateAsync(MigrationPrecedente);
                var colonnes = await db.Database.SqlQuery<int>(
                    $"SELECT COUNT(*) AS Value FROM sys.columns WHERE (object_id = OBJECT_ID('Reglements') AND name IN ('MontantRetenueSource','ReferenceCertificat')) OR (object_id = OBJECT_ID('Factures') AND name = 'RetenueRecue')").SingleAsync();
                Assert.Equal(0, colonnes);
                Assert.Equal(1, await db.Database.SqlQuery<int>($"SELECT COUNT(*) AS Value FROM Reglements").SingleAsync());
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

    [SqlServerFact]
    public async Task La_migration_d_annulation_ajoute_ses_colonnes_en_gardant_les_reglements_non_annules_et_son_retour_arriere_est_propre()
    {
        using var fx = new BaseJetableFixture();
        BaseJetableFixture.ControlerCible(fx.ChaineConnexion);
        try
        {
            using (var db = fx.NouveauContexte())
            {
                await db.GetService<IMigrator>().MigrateAsync("20261215233305_S11Reglements");
                await db.Database.ExecuteSqlRawAsync(
                    "INSERT INTO Factures (Date, Statut, RemiseGlobalePourcent, TotalHt, MontantFodec, TotalTva, TimbreFiscal, TotalTtc, RetenueSourceApplicable, MontantRetenueSource, NetAPayer, MontantRegle, StatutPaiement, TauxRetenueSource, RegleCalcul, RetenueRecue) " +
                    "VALUES ('2026-12-01', 1, 0, 100, 0, 19, 1, 120, 0, 0, 120, 50, 1, 0, 2, 0)");
                await db.Database.ExecuteSqlRawAsync(
                    "INSERT INTO Reglements (FactureId, DateReglement, Montant, Mode, DateCreation, MontantRetenueSource) SELECT TOP 1 Id, '2026-12-02', 50, 3, '2026-12-02', 0 FROM Factures");
            }

            using (var db = fx.NouveauContexte()) await db.Database.MigrateAsync();

            using (var db = fx.NouveauContexte())
            {
                var r = await db.Reglements.AsNoTracking().SingleAsync();
                _sortie.WriteLine($"[rg-a] règlement existant : annulé {r.Annule}, motif {r.MotifAnnulation ?? "(aucun)"}, date {r.DateAnnulation?.ToString() ?? "(aucune)"}");
                Assert.Equal((false, (string?)null, (DateTime?)null, 50.000m), (r.Annule, r.MotifAnnulation, r.DateAnnulation, r.Montant));
            }

            using (var db = fx.NouveauContexte())
            {
                await db.GetService<IMigrator>().MigrateAsync("20261215233305_S11Reglements");
                var colonnes = await db.Database.SqlQuery<int>(
                    $"SELECT COUNT(*) AS Value FROM sys.columns WHERE object_id = OBJECT_ID('Reglements') AND name IN ('Annule','MotifAnnulation','DateAnnulation')").SingleAsync();
                Assert.Equal(0, colonnes);
                Assert.Equal(1, await db.Database.SqlQuery<int>($"SELECT COUNT(*) AS Value FROM Reglements").SingleAsync());
            }
        }
        finally
        {
            Microsoft.Data.SqlClient.SqlConnection.ClearAllPools();
            using var db = fx.NouveauContexte();
            await db.Database.EnsureDeletedAsync();
        }
    }

    [SqlServerFact]
    public async Task La_migration_de_l_alerte_especes_donne_5000_aux_parametres_existants_et_son_retour_arriere_est_propre()
    {
        using var fx = new BaseJetableFixture();
        BaseJetableFixture.ControlerCible(fx.ChaineConnexion);
        try
        {
            using (var db = fx.NouveauContexte())
            {
                await db.GetService<IMigrator>().MigrateAsync("20261216001013_S11ReglementAnnulation");
                await db.Database.ExecuteSqlRawAsync(
                    "INSERT INTO ParametresSociete (RaisonSociale, TauxTVADefaut, FodecDefaut, BaseTvaInclutFodec, TauxFodec, TauxRetenueSource, TimbreFiscal, RetenueActive) VALUES ('Société test', 19, 0, 0, 1, 1, 1, 0)");
            }

            using (var db = fx.NouveauContexte()) await db.Database.MigrateAsync();

            using (var db = fx.NouveauContexte())
            {
                var p = await db.ParametresSociete.AsNoTracking().SingleAsync();
                _sortie.WriteLine($"[rg-e] seuil des paramètres existants : {p.SeuilAlerteEspeces}");
                Assert.Equal(5000.000m, p.SeuilAlerteEspeces);
            }

            using (var db = fx.NouveauContexte())
            {
                await db.GetService<IMigrator>().MigrateAsync("20261216001013_S11ReglementAnnulation");
                var colonnes = await db.Database.SqlQuery<int>(
                    $"SELECT COUNT(*) AS Value FROM sys.columns WHERE (object_id = OBJECT_ID('Reglements') AND name = 'DepassementEspecesConfirme') OR (object_id = OBJECT_ID('ParametresSociete') AND name = 'SeuilAlerteEspeces')").SingleAsync();
                Assert.Equal(0, colonnes);
            }
        }
        finally
        {
            Microsoft.Data.SqlClient.SqlConnection.ClearAllPools();
            using var db = fx.NouveauContexte();
            await db.Database.EnsureDeletedAsync();
        }
    }

    [SqlServerFact]
    public async Task Supprimer_une_facture_qui_a_des_reglements_est_refuse_par_SQL_Server_et_rien_n_est_perdu()
    {
        _base.AssurerBase();
        var id = await FactureAsync(100.000m);
        using (var db = _base.NouveauContexte())
            await new ReglementService(db).AjouterAsync(new Reglement { FactureId = id, Montant = 10.000m, Mode = ModeReglement.Virement });

        using (var db = _base.NouveauContexte())
        {
            var ex = await Assert.ThrowsAnyAsync<Exception>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM Factures WHERE Id = {0}", id));
            _sortie.WriteLine($"[rg-k] suppression refusée : {ex.GetBaseException().Message[..Math.Min(70, ex.GetBaseException().Message.Length)]}");
            Assert.Equal(547, (ex.GetBaseException() as Microsoft.Data.SqlClient.SqlException)?.Number);       // violation de clé étrangère
        }

        using var lecture = _base.NouveauContexte();
        Assert.Equal(1, await lecture.Factures.CountAsync(f => f.Id == id));
        Assert.Equal(1, await lecture.Reglements.CountAsync(r => r.FactureId == id));
    }

    [SqlServerFact]
    public async Task Deux_annulations_simultanees_du_meme_reglement_une_seule_passe()
    {
        _base.AssurerBase();
        for (int tour = 0; tour < 8; tour++)
        {
            var id = await FactureAsync(100.000m);
            int reglementId;
            using (var db = _base.NouveauContexte())
                reglementId = (await new ReglementService(db).AjouterAsync(new Reglement { FactureId = id, Montant = 100.000m, Mode = ModeReglement.Virement })).Id;
            var depart = new TaskCompletionSource();
            Task<string?> Annuler() => Task.Run(async () =>
            {
                await depart.Task;
                using var db = _base.NouveauContexte();
                try { await new ReglementService(db).AnnulerAsync(reglementId, "Erreur"); return null; }
                catch (InvalidOperationException e) { return e.Message; }
            });
            var a = Annuler(); var b = Annuler();
            depart.SetResult();
            var refus = await Task.WhenAll(a, b);

            _sortie.WriteLine($"[rg-x] tour {tour} : {string.Join(" | ", refus.Select(r => r == null ? "annulé" : r[..Math.Min(40, r.Length)]))}");
            Assert.Equal(1, refus.Count(r => r == null));
            using var lecture = _base.NouveauContexte();
            var f = await lecture.Factures.AsNoTracking().SingleAsync(x => x.Id == id);
            Assert.Equal((0m, StatutPaiement.Impayee), (f.MontantRegle, f.StatutPaiement));
        }
    }

    private async Task<int> FactureAsync(decimal ttc)
    {
        using var db = _base.NouveauContexte();
        var client = new Client { Code = "CLI-" + Guid.NewGuid().ToString("N")[..8], Nom = "Client règlement SQL" };
        db.Clients.Add(client);
        await db.SaveChangesAsync();
        var f = new Facture
        {
            ClientId = client.Id, Statut = StatutFacture.Validee, Numero = "FAC-RG-" + Guid.NewGuid().ToString("N")[..6], RegleCalcul = 2,
            TotalHt = ttc, TotalTtc = ttc, NetAPayer = ttc
        };
        db.Factures.Add(f);
        await db.SaveChangesAsync();
        return f.Id;
    }

    [SqlServerFact]
    public async Task Deux_reglements_simultanes_pour_tout_le_reste_une_seule_gagne_et_le_total_ne_depasse_jamais_le_ttc()
    {
        _base.AssurerBase();
        for (int tour = 0; tour < 10; tour++)
        {
            var id = await FactureAsync(100.000m);
            var depart = new TaskCompletionSource();
            Task<string?> Regler(decimal montant, decimal retenue) => Task.Run(async () =>
            {
                await depart.Task;
                using var db = _base.NouveauContexte();
                try
                {
                    await new ReglementService(db).AjouterAsync(new Reglement { FactureId = id, Montant = montant, MontantRetenueSource = retenue, Mode = ModeReglement.Virement });
                    return null;
                }
                catch (InvalidOperationException e) { return e.Message; }
            });
            var a = Regler(100.000m, 0m);
            var b = Regler(90.000m, 10.000m);                       // même total (100) réparti autrement
            depart.SetResult();
            var refus = await Task.WhenAll(a, b);

            _sortie.WriteLine($"[rg-c] tour {tour} : {string.Join(" | ", refus.Select(r => r == null ? "enregistré" : r[..Math.Min(60, r.Length)]))}");
            Assert.Equal(1, refus.Count(r => r == null));
            using var lecture = _base.NouveauContexte();
            var f = await lecture.Factures.AsNoTracking().SingleAsync(x => x.Id == id);
            Assert.Equal(100.000m, f.MontantRegle + f.RetenueRecue);                                           // exactement le TTC, jamais plus
            Assert.Equal(StatutPaiement.Payee, f.StatutPaiement);
            Assert.Equal(1, await lecture.Reglements.CountAsync(r => r.FactureId == id));
            Assert.Equal(f.MontantRegle + f.RetenueRecue, await lecture.Reglements.Where(r => r.FactureId == id).SumAsync(r => r.Montant + r.MontantRetenueSource));
        }
    }
}
