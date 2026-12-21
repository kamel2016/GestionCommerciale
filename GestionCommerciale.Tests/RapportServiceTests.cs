using ClosedXML.Excel;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>S17 : ventes et TVA à la date du document (avoirs déduits), balance âgée par échéance, retenues reçues, stock au prix d'achat.</summary>
public class RapportServiceTests : ArticleTestBase
{
    private RapportService Rapports() => new(Db);
    private FactureService Factures() => new(Db, new NumerotationSqlite(Db));

    private static readonly DateTime Debut = DateTime.Today.AddDays(-1), Fin = DateTime.Today.AddDays(1);

    /// <summary>Une facture validée (2 x 100 à 19 % avec FODEC + 3 x 10 à 7 %, timbre 1 => TTC 273,100), un avoir d'une unité, un brouillon.</summary>
    private async Task<int> DonneesAsync()
    {
        Db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "S", MatriculeFiscale = "1", Adresse = "A", TauxFodec = 1m, TimbreFiscal = 1m });
        var client = new Client { Code = "CLI-R", Nom = "Rapport", Adresse = "Tunis", MatriculeFiscale = "999/R", ModeFacturation = Enums.ModeFacturation.Passager };
        var a = new Article { Reference = "R-1", Libelle = "Écran", Quantite = 50, PrixAchatHT = 60m, PrixVenteHT = 100m, TauxTVA = 19m, Fodec = true };
        var b = new Article { Reference = "R-2", Libelle = "Câble", Quantite = 50, PrixAchatHT = 0m, PrixVenteHT = 10m, TauxTVA = 7m };
        Db.Clients.Add(client); Db.Articles.AddRange(a, b);
        await Db.SaveChangesAsync();

        var f = await Factures().CreerDirecteAsync(client.Id, new[] { (a.ID, 2), (b.ID, 3) });
        await Factures().CreerDirecteAsync(client.Id, new[] { (a.ID, 10) });      // reste brouillon
        Db.ChangeTracker.Clear();
        var (ok, e) = await Factures().ValiderAsync(f.Id); Assert.True(ok, e);
        Db.ChangeTracker.Clear();

        var ligne = await Db.LignesFacture.AsNoTracking().Where(l => l.FactureId == f.Id).OrderBy(l => l.Id).FirstAsync();
        var avoirs = new AvoirService(Db, new NumerotationSqlite(Db));
        var avoir = await avoirs.CreerAsync(f.Id, "Retour", new[] { (ligne.Id, 1, true) });
        Db.ChangeTracker.Clear();
        await avoirs.ValiderAsync(avoir.Id);
        Db.ChangeTracker.Clear();
        return f.Id;
    }

    private static decimal N(object? v) => Convert.ToDecimal(v);

    [Fact]
    public async Task Les_ventes_deduisent_les_avoirs_et_ignorent_les_brouillons()
    {
        await DonneesAsync();

        var r = await Rapports().VentesAsync(Debut, Fin);

        var avoir = await Db.Avoirs.AsNoTracking().SingleAsync();
        var parClient = r.Tableaux.Single(t => t.Titre == "Par client");
        var ligne = Assert.Single(parClient.Lignes);
        Assert.Equal("Rapport", ligne[0]);
        Assert.Equal(230m - avoir.TotalHt, N(ligne[1]));
        Assert.Equal(273.100m - avoir.TotalTtc, N(ligne[^1]));
        var parArticle = r.Tableaux.Single(t => t.Titre == "Par article").Lignes;
        Assert.Equal(1m, N(parArticle.Single(l => (string)l[0]! == "Écran")[1]));
    }

    [Fact]
    public async Task La_tva_est_ventilee_par_taux_et_retombe_sur_les_totaux()
    {
        await DonneesAsync();

        var r = await Rapports().TvaAsync(Debut, Fin);

        var avoir = await Db.Avoirs.AsNoTracking().SingleAsync();
        var t = r.Tableaux.Single(x => x.Titre == "TVA collectée par taux");
        Assert.Equal(new[] { "7 %", "19 %" }, t.Lignes.Select(l => (string)l[0]!));
        Assert.Equal(40.100m - avoir.TotalTva, N(t.Totaux![2]));
    }

    [Fact]
    public async Task Hors_periode_les_rapports_sont_vides()
    {
        await DonneesAsync();

        var r = await Rapports().VentesAsync(DateTime.Today.AddDays(-30), DateTime.Today.AddDays(-20));

        Assert.All(r.Tableaux, t => Assert.Empty(t.Lignes));
    }

    [Theory]
    [InlineData(-5, 1)]     // non échu
    [InlineData(1, 2)]
    [InlineData(30, 2)]
    [InlineData(31, 3)]
    [InlineData(61, 4)]
    [InlineData(91, 5)]
    public async Task La_balance_agee_classe_le_reste_du_selon_le_retard_sur_l_echeance(int retard, int colonne)
    {
        var id = await DonneesAsync();
        var f = await Db.Factures.SingleAsync(x => x.Id == id);
        f.DateEcheance = DateTime.Today.AddDays(-retard);
        await Db.SaveChangesAsync();

        var r = await Rapports().BalanceAgeeAsync(DateTime.Today);

        var ligne = Assert.Single(Assert.Single(r.Tableaux).Lignes);
        Assert.Equal(f.ResteAPayer, N(ligne[colonne]));
        Assert.Equal(f.ResteAPayer, N(ligne[^1]));
    }

    [Fact]
    public async Task Les_retenues_viennent_des_reglements_non_annules()
    {
        var id = await DonneesAsync();
        var service = new ReglementService(Db);
        await service.AjouterAsync(new Reglement { FactureId = id, Montant = 10m, MontantRetenueSource = 3m, Mode = ModeReglement.Virement });
        var annule = new Reglement { FactureId = id, Montant = 5m, MontantRetenueSource = 2m, Mode = ModeReglement.Virement };
        await service.AjouterAsync(annule);
        await service.AnnulerAsync(annule.Id, "Erreur");
        Db.ChangeTracker.Clear();

        var t = Assert.Single((await Rapports().RetenuesAsync(Debut, Fin)).Tableaux);

        var ligne = Assert.Single(t.Lignes);
        Assert.Equal(("999/R", "Manquant", 3m), ((string)ligne[2]!, (string)ligne[4]!, N(ligne[5])));
    }

    [Fact]
    public async Task Le_stock_est_valorise_au_prix_d_achat_et_signale_les_prix_absents()
    {
        await DonneesAsync();

        var r = await Rapports().StockAsync();

        var t = Assert.Single(r.Tableaux);
        var quantite = await Db.Articles.AsNoTracking().Where(a => a.Reference == "R-1").Select(a => a.Quantite).SingleAsync();
        Assert.Equal(quantite * 60m, N(t.Totaux![^1]));
        Assert.Contains("1 article(s) sans prix d'achat", r.Note);
    }

    [Fact]
    public async Task L_export_excel_reprend_les_titres_et_les_montants_en_nombres()
    {
        await DonneesAsync();
        var r = await Rapports().VentesAsync(Debut, Fin);

        using var classeur = new XLWorkbook(new MemoryStream(RapportService.Excel(r)));

        var feuille = classeur.Worksheet("Par client");
        Assert.Equal("Client", feuille.Cell(1, 1).GetString());
        Assert.True(feuille.Cell(2, 2).Value.IsNumber);
    }
}
