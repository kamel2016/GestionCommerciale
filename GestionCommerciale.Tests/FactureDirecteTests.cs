using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>
/// S10d : facture DIRECTE pour un client passager (sans commande ni bon de livraison). Prix, TVA et FODEC copiés de l'article à la
/// création puis figés ; la sortie de stock se fait à la VALIDATION de la facture (décision du 2026-12-15), jamais à la création, et
/// jamais pour une facture issue d'un BL (le BL a déjà fait sortir le stock). Sous SQLite : ne prouve pas le comportement de SQL Server.
/// </summary>
public class FactureDirecteTests : ArticleTestBase
{
    private NumerotationSqlite? _numerotation;

    private FactureService Service()
    {
        _numerotation = new NumerotationSqlite(Db);
        return new FactureService(Db, _numerotation);
    }

    private async Task ParametresAsync(decimal tauxFodec = 1m, decimal timbre = 1.000m)
    {
        var p = await Db.ParametresSociete.FirstOrDefaultAsync();
        if (p == null) { p = new ParametresSociete { RaisonSociale = "Société test", MatriculeFiscale = "MF-TEST", Adresse = "Adresse de test" }; Db.ParametresSociete.Add(p); }
        p.TauxFodec = tauxFodec; p.BaseTvaInclutFodec = false; p.TimbreFiscal = timbre; p.RetenueActive = false;
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
    }

    private async Task<int> ClientAsync(ModeFacturation mode = ModeFacturation.Passager, bool actif = true)
    {
        var client = new Client { Code = "CLI-" + Guid.NewGuid().ToString("N")[..8], Nom = "Client direct", ModeFacturation = mode, EstActif = actif };
        Db.Clients.Add(client);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return client.Id;
    }

    private async Task<int> ArticleAsync(string prix, decimal tva, int stock = 100, bool fodec = false, bool actif = true)
    {
        var article = new Article
        {
            Reference = "FDI-" + Guid.NewGuid().ToString("N")[..8], Libelle = "Article " + prix, Quantite = stock,
            PrixVenteHT = decimal.Parse(prix, System.Globalization.CultureInfo.InvariantCulture), TauxTVA = tva, Fodec = fodec, EstActif = actif
        };
        Db.Articles.Add(article);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return article.ID;
    }

    private async Task<int> StockAsync(int articleId)
    {
        using var autre = AutreSession();
        return (await autre.Articles.AsNoTracking().SingleAsync(a => a.ID == articleId)).Quantite;
    }

    private async Task<List<MouvementStock>> MouvementsAsync(int articleId)
    {
        using var autre = AutreSession();
        return await autre.MouvementsStock.AsNoTracking().Where(m => m.ArticleId == articleId).OrderBy(m => m.ID).ToListAsync();
    }

    // ------------------------------------------------------------------ création

    [Fact]
    public async Task Une_facture_directe_est_un_brouillon_sans_bon_de_livraison_avec_prix_tva_et_fodec_de_l_article()
    {
        await ParametresAsync(tauxFodec: 1m, timbre: 1.000m);
        var client = await ClientAsync();
        var a = await ArticleAsync("10.000", 19m, fodec: true);
        var b = await ArticleAsync("5.500", 7m);

        var f = await Service().CreerDirecteAsync(client, new[] { (a, 2), (b, 3) });

        using var lecture = AutreSession();
        var lue = await lecture.Factures.Include(x => x.Lignes).AsNoTracking().SingleAsync(x => x.Id == f.Id);
        Assert.Equal(StatutFacture.Brouillon, lue.Statut);
        Assert.Null(lue.BonLivraisonId);
        Assert.Null(lue.Numero);
        Assert.Equal(client, lue.ClientId);
        Assert.Equal(2, lue.RegleCalcul);
        Assert.Equal(DateTime.Today, lue.DateEcheance);                       // client passager : paiement comptant
        var la = lue.Lignes.Single(l => l.ArticleId == a);
        Assert.Equal((2m, 10.000m, 19m, true, 20.000m), (la.Quantite, la.PrixUnitaireHt, la.TauxTva, la.SoumiseFodec, la.TotalHt));
        var lb = lue.Lignes.Single(l => l.ArticleId == b);
        Assert.Equal((3m, 5.500m, 7m, false, 16.500m), (lb.Quantite, lb.PrixUnitaireHt, lb.TauxTva, lb.SoumiseFodec, lb.TotalHt));
        // HT 36,500 ; FODEC 1 % de 20,000 = 0,200 ; TVA = 20,000 x 19 % + 16,500 x 7 % = 3,800 + 1,155 = 4,955 ; timbre 1,000
        Assert.Equal((36.500m, 0.200m, 4.955m, 1.000m, 42.655m), (lue.TotalHt, lue.MontantFodec, lue.TotalTva, lue.TimbreFiscal, lue.TotalTtc));
    }

    [Fact]
    public async Task La_creation_ne_touche_ni_au_stock_ni_aux_mouvements()
    {
        await ParametresAsync();
        var client = await ClientAsync();
        var a = await ArticleAsync("10.000", 19m, stock: 50);

        await Service().CreerDirecteAsync(client, new[] { (a, 5) });

        Assert.Equal(50, await StockAsync(a));
        Assert.Empty(await MouvementsAsync(a));
    }

    [Fact]
    public async Task Le_prix_est_fige_a_la_creation_meme_si_l_article_change_ensuite()
    {
        await ParametresAsync();
        var client = await ClientAsync();
        var a = await ArticleAsync("10.000", 19m);
        var f = await Service().CreerDirecteAsync(client, new[] { (a, 1) });

        using (var autre = AutreSession())
        {
            var article = await autre.Articles.SingleAsync(x => x.ID == a);
            article.PrixVenteHT = 99.000m; article.TauxTVA = 7m;
            await autre.SaveChangesAsync();
        }

        using var lecture = AutreSession();
        var ligne = await lecture.LignesFacture.AsNoTracking().SingleAsync(l => l.FactureId == f.Id);
        Assert.Equal((10.000m, 19m), (ligne.PrixUnitaireHt, ligne.TauxTva));
    }

    [Fact]
    public async Task Un_meme_article_saisi_deux_fois_donne_une_seule_ligne_aux_quantites_additionnees()
    {
        await ParametresAsync();
        var client = await ClientAsync();
        var a = await ArticleAsync("2.000", 19m);

        var f = await Service().CreerDirecteAsync(client, new[] { (a, 2), (a, 3) });

        using var lecture = AutreSession();
        var ligne = await lecture.LignesFacture.AsNoTracking().SingleAsync(l => l.FactureId == f.Id);
        Assert.Equal((5m, 10.000m), (ligne.Quantite, ligne.TotalHt));
    }

    [Fact]
    public async Task Un_client_en_compte_est_refuse_car_il_passe_par_les_bons_de_livraison()
    {
        await ParametresAsync();
        var client = await ClientAsync(ModeFacturation.EnCompte);
        var a = await ArticleAsync("10.000", 19m);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Service().CreerDirecteAsync(client, new[] { (a, 1) }));

        Assert.Contains("passager", ex.Message);
        Assert.Equal(0, await Db.Factures.CountAsync());
    }

    [Theory]
    [InlineData("client_inconnu")]
    [InlineData("client_inactif")]
    [InlineData("aucune_ligne")]
    [InlineData("quantite_zero")]
    [InlineData("quantite_negative")]
    [InlineData("article_inconnu")]
    [InlineData("article_inactif")]
    public async Task Les_saisies_invalides_sont_refusees_sans_rien_enregistrer(string cas)
    {
        await ParametresAsync();
        var client = await ClientAsync(actif: cas != "client_inactif");
        var a = await ArticleAsync("10.000", 19m, actif: cas != "article_inactif");

        var lignes = cas switch
        {
            "aucune_ligne" => Array.Empty<(int, int)>(),
            "quantite_zero" => new[] { (a, 0) },
            "quantite_negative" => new[] { (a, -2) },
            "article_inconnu" => new[] { (a + 999, 1) },
            _ => new[] { (a, 1) }
        };
        var clientId = cas == "client_inconnu" ? client + 999 : client;

        await Assert.ThrowsAsync<InvalidOperationException>(() => Service().CreerDirecteAsync(clientId, lignes));

        Assert.Equal(0, await Db.Factures.CountAsync());
    }

    // ------------------------------------------------------------------ validation : la sortie de stock

    [Fact]
    public async Task La_validation_numerote_et_fait_sortir_le_stock_avec_un_mouvement_de_sortie_facture()
    {
        await ParametresAsync();
        var client = await ClientAsync();
        var a = await ArticleAsync("10.000", 19m, stock: 50);
        var b = await ArticleAsync("5.000", 19m, stock: 4);
        var service = Service();
        var f = await service.CreerDirecteAsync(client, new[] { (a, 5), (b, 4) });
        Db.ChangeTracker.Clear();

        var (ok, erreur) = await service.ValiderAsync(f.Id);

        Assert.True(ok, erreur);
        using var lecture = AutreSession();
        var lue = await lecture.Factures.AsNoTracking().SingleAsync(x => x.Id == f.Id);
        Assert.Equal(StatutFacture.Validee, lue.Statut);
        Assert.StartsWith("FAC-", lue.Numero);
        Assert.Equal(45, await StockAsync(a));
        Assert.Equal(0, await StockAsync(b));                                  // le stock peut être vidé, jamais rendu négatif
        var m = Assert.Single(await MouvementsAsync(a));
        Assert.Equal((TypeMouvementStock.SortieFacture, 5, 50, 45), (m.Type, m.Quantite, m.QuantiteAvant, m.QuantiteApres));   // quantité positive, sens porté par le type
        Assert.Equal(lue.Numero, m.Reference);
        Assert.Equal(("Facture", f.Id), (m.SourceType, m.SourceId));
    }

    [Fact]
    public async Task Un_stock_insuffisant_refuse_la_validation_sans_numero_sans_mouvement_et_sans_sortie()
    {
        await ParametresAsync();
        var client = await ClientAsync();
        var a = await ArticleAsync("10.000", 19m, stock: 10);
        var b = await ArticleAsync("5.000", 19m, stock: 2);
        var service = Service();
        var f = await service.CreerDirecteAsync(client, new[] { (a, 3), (b, 3) });   // b : 3 demandés, 2 disponibles
        Db.ChangeTracker.Clear();
        _numerotation!.Appels.Clear();

        var (ok, erreur) = await service.ValiderAsync(f.Id);

        Assert.False(ok);
        Assert.Contains("Stock insuffisant", erreur);
        Assert.Contains("disponible : 2", erreur);
        Assert.Empty(_numerotation.Appels);                                    // aucun numéro consommé
        using var lecture = AutreSession();
        var lue = await lecture.Factures.AsNoTracking().SingleAsync(x => x.Id == f.Id);
        Assert.Equal((StatutFacture.Brouillon, (string?)null), (lue.Statut, lue.Numero));
        Assert.Equal((10, 2), (await StockAsync(a), await StockAsync(b)));     // rien n'est sorti, même pas la première ligne
        Assert.Empty(await MouvementsAsync(a));
    }

    [Fact]
    public async Task Une_facture_issue_d_un_bon_de_livraison_ne_fait_sortir_aucun_stock_a_la_validation()
    {
        await ParametresAsync();
        var client = await ClientAsync(ModeFacturation.EnCompte);
        var a = await ArticleAsync("10.000", 19m, stock: 50);
        var f = new Facture
        {
            ClientId = client, BonLivraisonId = null, Statut = StatutFacture.Brouillon, RegleCalcul = 2, Date = DateTime.Today, DateEcheance = DateTime.Today.AddDays(30)
        };
        var bl = new BonLivraison { Numero = "BL-TEST-" + Guid.NewGuid().ToString("N")[..6], ClientId = client, Statut = StatutBonLivraison.Valide };
        Db.BonsLivraison.Add(bl);
        await Db.SaveChangesAsync();
        f.BonLivraisonId = bl.ID;
        f.Lignes.Add(new LigneFacture { ArticleId = a, Designation = "x", Quantite = 5, PrixUnitaireHt = 10m, TauxTva = 19m, TotalHt = 50m });
        Db.Factures.Add(f);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();

        var (ok, erreur) = await Service().ValiderAsync(f.Id);

        Assert.True(ok, erreur);
        Assert.Equal(50, await StockAsync(a));                                 // le BL a déjà fait sortir le stock
        Assert.Empty(await MouvementsAsync(a));
    }

    [Fact]
    public async Task Annuler_un_brouillon_direct_ne_touche_pas_au_stock()
    {
        await ParametresAsync();
        var client = await ClientAsync();
        var a = await ArticleAsync("10.000", 19m, stock: 50);
        var service = Service();
        var f = await service.CreerDirecteAsync(client, new[] { (a, 5) });
        Db.ChangeTracker.Clear();

        var (ok, _) = await service.AnnulerAsync(f.Id);

        Assert.True(ok);
        Assert.Equal(50, await StockAsync(a));
        Assert.Empty(await MouvementsAsync(a));
    }
}
