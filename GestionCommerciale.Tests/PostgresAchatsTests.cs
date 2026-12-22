using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>
/// S20 : cycle d'achat sur PostgreSQL réel (le verrou de ligne FOR UPDATE du service n'existe que là).
/// Deux validations simultanées du même bon de réception ne doivent faire entrer le stock qu'une fois.
/// </summary>
[Trait("Category", "Postgres")]
public class PostgresAchatsTests : IClassFixture<BasePostgresJetableFixture>
{
    private readonly BasePostgresJetableFixture _base;
    public PostgresAchatsTests(BasePostgresJetableFixture b) => _base = b;

    private AchatService Service(GestionCommerciale.Data.ApplicationDbContext db)
        => new(db, new StockService(db), new NumerotationService(db), new RetenueSourceService(db));

    [PostgresFact]
    public async Task Le_cycle_complet_et_deux_validations_simultanees_ne_font_entrer_le_stock_qu_une_fois()
    {
        _base.AssurerBase();
        int fournisseurId, articleId;
        using (var db = _base.NouveauContexte())
        {
            var f = new Fournisseur { Nom = "Fournisseur PG " + Guid.NewGuid().ToString("N")[..5], EstActif = true };
            var a = new Article { Reference = "PGA-" + Guid.NewGuid().ToString("N")[..8], Libelle = "Achat PG", TauxTVA = 19m, EstActif = true };
            db.AddRange(f, a); await db.SaveChangesAsync();
            fournisseurId = f.Id; articleId = a.ID;
        }

        int commandeId, ligneId, bonId;
        using (var db = _base.NouveauContexte())
        {
            var (commande, erreur) = await Service(db).CreerCommandeAsync(fournisseurId, null, null,
                new[] { new AchatService.LigneCommandeSaisie(articleId, 10, 1.234m) });
            Assert.Null(erreur);
            commandeId = commande!.Id; ligneId = commande.LignesCommande.Single().Id;
            Assert.Equal(12.340m, commande.MontantHT);
            Assert.True((await Service(db).ConfirmerCommandeAsync(commandeId)).Succes);
        }
        using (var db = _base.NouveauContexte())
        {
            var (bon, erreur) = await Service(db).CreerReceptionAsync(commandeId, DateTime.Today, "BL-PG", null,
                new[] { new AchatService.LigneReceptionSaisie(ligneId, 10) }, "test");
            Assert.Null(erreur);
            bonId = bon!.Id;
            Assert.StartsWith($"BR-{DateTime.Today.Year}-", bon.NumeroInterne);
        }

        // Deux sessions valident le même bon au même moment : le verrou fait attendre la seconde, qui voit alors le bon déjà validé.
        using var db1 = _base.NouveauContexte();
        using var db2 = _base.NouveauContexte();
        var resultats = await Task.WhenAll(Service(db1).ValiderReceptionAsync(bonId), Service(db2).ValiderReceptionAsync(bonId));

        Assert.Single(resultats, r => r.Succes);                                        // une seule réussit
        Assert.Single(resultats, r => !r.Succes && !string.IsNullOrEmpty(r.Erreur));     // l'autre reçoit un message
        using var lecture = _base.NouveauContexte();
        Assert.Equal(10, (await lecture.Articles.AsNoTracking().SingleAsync(a => a.ID == articleId)).Quantite);
        Assert.Equal(1, await lecture.MouvementsStock.CountAsync(m => m.SourceType == "BonReception" && m.SourceId == bonId));
        var cmd = await lecture.CommandesFournisseur.AsNoTracking().Include(c => c.LignesCommande).SingleAsync(c => c.Id == commandeId);
        Assert.Equal(StatutCommande.Livree, cmd.Statut);
        Assert.Equal(10, cmd.LignesCommande.Single().QuantiteRecue);
        Assert.Equal(19m, cmd.LignesCommande.Single().TauxTVA);
    }
}
