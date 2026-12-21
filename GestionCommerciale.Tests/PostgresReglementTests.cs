using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;
using Xunit.Abstractions;

namespace GestionCommerciale.Tests;

/// <summary>
/// S11 sur un VRAI PostgreSQL (base jetable, supprimée ensuite ; seulement avec GC_TESTS_POSTGRES=1), porté des tests SQL Server
/// (lot 6) : suppression refusée d'une facture réglée, annulations et règlements simultanés (une seule gagne, jamais plus que le TTC).
/// Les trois tests des migrations SQL Server des règlements (montée et retour arrière) n'ont plus d'objet : historique archivé.
/// </summary>
[Trait("Category", "Postgres")]
public class PostgresReglementTests : IClassFixture<BasePostgresJetableFixture>
{
    private readonly BasePostgresJetableFixture _base;
    private readonly ITestOutputHelper _sortie;

    public PostgresReglementTests(BasePostgresJetableFixture baseJetable, ITestOutputHelper sortie) { _base = baseJetable; _sortie = sortie; }

    [PostgresFact]
    public async Task Supprimer_une_facture_qui_a_des_reglements_est_refuse_par_PostgreSQL_et_rien_n_est_perdu()
    {
        _base.AssurerBase();
        var id = await FactureAsync(100.000m);
        using (var db = _base.NouveauContexte())
            await new ReglementService(db).AjouterAsync(new Reglement { FactureId = id, Montant = 10.000m, Mode = ModeReglement.Virement });

        using (var db = _base.NouveauContexte())
        {
            var ex = await Assert.ThrowsAnyAsync<Exception>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM \"Factures\" WHERE \"Id\" = {0}", id));
            _sortie.WriteLine($"[rg-k] suppression refusée : {ex.GetBaseException().Message[..Math.Min(70, ex.GetBaseException().Message.Length)]}");
            Assert.Equal(Npgsql.PostgresErrorCodes.ForeignKeyViolation, (ex.GetBaseException() as Npgsql.PostgresException)?.SqlState);   // violation de clé étrangère
        }

        using var lecture = _base.NouveauContexte();
        Assert.Equal(1, await lecture.Factures.CountAsync(f => f.Id == id));
        Assert.Equal(1, await lecture.Reglements.CountAsync(r => r.FactureId == id));
    }

    [PostgresFact]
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

    [PostgresFact]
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
