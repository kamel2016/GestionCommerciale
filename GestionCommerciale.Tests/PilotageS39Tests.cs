using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>S39 : coût figé à la validation, marges (avoirs compris), commissions, produits dormants.</summary>
public sealed class PilotageS39Tests : ArticleTestBase
{
    private readonly PilotageService _pilotage;
    public PilotageS39Tests() => _pilotage = new PilotageService(Db);

    private async Task<(Client Client, Article Article, Commercial Commercial)> PreparerAsync()
    {
        Db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "Société test", MatriculeFiscale = "MF-TEST", Adresse = "Adresse", TimbreFiscal = 1.000m, RetenueActive = false });
        var commercial = new Commercial { Nom = "Karim", TauxCommission = 2.5m };
        Db.Commerciaux.Add(commercial);
        await Db.SaveChangesAsync();
        var client = new Client { Code = "CLI-P", Nom = "Client pilotage", ModeFacturation = ModeFacturation.Passager, CommercialId = commercial.Id };
        var article = new Article { Reference = "P-1", Libelle = "Article pilotage", Quantite = 50, PrixVenteHT = 10m, PrixAchatHT = 5m, CMUP = 6m, TauxTVA = 19m };
        Db.Clients.Add(client); Db.Articles.Add(article);
        await Db.SaveChangesAsync();
        return (client, article, commercial);
    }

    private async Task<Facture> FactureValideeAsync(int client, int article, int quantite)
    {
        var factures = new FactureService(Db, new NumerotationSqlite(Db));
        var f = await factures.CreerDirecteAsync(client, new[] { (article, quantite) });
        var (ok, erreur) = await factures.ValiderAsync(f.Id);
        Assert.True(ok, erreur);
        Db.ChangeTracker.Clear();
        return await Db.Factures.Include(x => x.Lignes).SingleAsync(x => x.Id == f.Id);
    }

    [Fact]
    public async Task La_validation_fige_le_cout_moyen_et_le_commercial_du_client()
    {
        var (client, article, commercial) = await PreparerAsync();
        var f = await FactureValideeAsync(client.Id, article.ID, 4);
        Assert.Equal(6m, f.Lignes.Single().CoutUnitaire);            // CMUP, pas le prix d'achat de la fiche
        Assert.Equal(commercial.Id, f.CommercialId);
    }

    [Fact]
    public async Task La_marge_deduit_le_cout_et_les_avoirs_avec_retour_en_stock()
    {
        var (client, article, _) = await PreparerAsync();
        var f = await FactureValideeAsync(client.Id, article.ID, 10);   // CA 100, coût 60
        var avoirs = new AvoirService(Db, new NumerotationSqlite(Db));
        var avoir = await avoirs.CreerAsync(f.Id, "Retour", new[] { (f.Lignes.Single().Id, 2, true) });   // CA -20, coût -12
        Assert.True((await avoirs.ValiderAsync(avoir.Id)).Succes);
        Db.ChangeTracker.Clear();
        // Le coût figé ne bouge pas si le CMUP change ensuite.
        var a = await Db.Articles.SingleAsync(x => x.ID == article.ID); a.CMUP = 9m; await Db.SaveChangesAsync();

        var ligne = Assert.Single(await _pilotage.MargesAsync(DateTime.Today.AddDays(-1), DateTime.Today, AxeMarge.Article));
        Assert.Equal((8m, 80m, 48m, 32m, 40.0m, false), (ligne.Quantite, ligne.ChiffreAffaires, ligne.Cout, ligne.Marge, ligne.Taux, ligne.CoutEstime));
        Assert.Equal("Karim", Assert.Single(await _pilotage.MargesAsync(DateTime.Today, DateTime.Today, AxeMarge.Commercial)).Libelle);
        Assert.Empty(await _pilotage.MargesAsync(DateTime.Today.AddDays(1), DateTime.Today.AddDays(2), AxeMarge.Client));
    }

    [Fact]
    public async Task Une_facture_d_avant_le_pilotage_utilise_le_cout_actuel_signale_estime()
    {
        var (client, article, _) = await PreparerAsync();
        var f = await FactureValideeAsync(client.Id, article.ID, 1);
        var l = await Db.LignesFacture.SingleAsync(x => x.FactureId == f.Id);
        l.CoutUnitaire = null;
        await Db.SaveChangesAsync();
        var ligne = Assert.Single(await _pilotage.MargesAsync(DateTime.Today, DateTime.Today, AxeMarge.Categorie));
        Assert.True(ligne.CoutEstime);
        Assert.Equal(6m, ligne.Cout);
    }

    [Fact]
    public async Task La_commission_porte_sur_le_facture_ou_sur_l_encaisse_selon_le_reglage()
    {
        var (client, article, _) = await PreparerAsync();
        var f = await FactureValideeAsync(client.Id, article.ID, 10);   // HT 100, TTC 120 (119 + timbre 1)
        var c = Assert.Single(await _pilotage.CommissionsAsync(DateTime.Today, DateTime.Today));
        Assert.Equal((100m, 100m, 2.5m), (c.Facture, c.Base, c.Commission));

        await new ReglementService(Db).AjouterAsync(new Reglement { FactureId = f.Id, Montant = 60m, Mode = ModeReglement.Especes, DateReglement = DateTime.Today });
        var p = await Db.ParametresSociete.SingleAsync(); p.CommissionSurEncaisse = true; await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        c = Assert.Single(await _pilotage.CommissionsAsync(DateTime.Today, DateTime.Today));
        Assert.Equal(CalculTotauxHT(60m, f), c.Encaisse);
        Assert.Equal(c.Encaisse, c.Base);
    }

    private static decimal CalculTotauxHT(decimal montant, Facture f) => Helpers.CalculTotaux.Arrondir(montant * f.TotalHt / f.TotalTtc);

    [Fact]
    public async Task Un_article_en_stock_sans_vente_depuis_le_delai_est_dormant()
    {
        var (client, article, _) = await PreparerAsync();
        var vieux = new Article { Reference = "P-OLD", Libelle = "Jamais vendu", Quantite = 4, CMUP = 2.5m, DateCreation = DateTime.Today.AddDays(-200) };
        var recent = new Article { Reference = "P-NEW", Libelle = "Nouveau", Quantite = 4, DateCreation = DateTime.Today.AddDays(-10) };
        Db.Articles.AddRange(vieux, recent);
        (await Db.Articles.SingleAsync(a => a.ID == article.ID)).DateCreation = DateTime.Today.AddDays(-300);
        await Db.SaveChangesAsync();
        await FactureValideeAsync(client.Id, article.ID, 1);              // vendu aujourd'hui : pas dormant

        var dormants = await _pilotage.DormantsAsync(DateTime.Today);
        var d = Assert.Single(dormants);
        Assert.Equal(("P-OLD", 10m, (DateTime?)null, 200), (d.Reference, d.Valeur, d.DerniereVente, d.Jours));
        Assert.Contains("50 %", await _pilotage.EnregistrerCommercialAsync(null, "X", null, 60m, null, true));
    }
}
