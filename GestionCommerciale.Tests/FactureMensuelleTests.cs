using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>
/// S10d : facture MENSUELLE d'un client en compte, qui regroupe plusieurs bons de livraison validés et non facturés. Chaque BL garde
/// la remise de sa commande, le timbre est unique, l'échéance suit le délai du client, un BL n'est facturé qu'une fois (lien actif
/// unique), et la validation ne fait jamais sortir de stock (les BL l'ont déjà fait). Sous SQLite : ne prouve pas SQL Server.
/// </summary>
public class FactureMensuelleTests : ArticleTestBase
{
    private FactureService Service() => new(Db, new NumerotationSqlite(Db));

    private async Task ParametresAsync()
    {
        var p = await Db.ParametresSociete.FirstOrDefaultAsync();
        if (p == null) { p = new ParametresSociete { RaisonSociale = "Société test", MatriculeFiscale = "MF-TEST", Adresse = "Adresse de test" }; Db.ParametresSociete.Add(p); }
        p.TauxFodec = 1m; p.BaseTvaInclutFodec = false; p.TimbreFiscal = 1.000m; p.RetenueActive = false;
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
    }

    private async Task<int> ClientAsync(ModeFacturation mode = ModeFacturation.EnCompte, int delai = 45)
    {
        var client = new Client { Code = "CLI-" + Guid.NewGuid().ToString("N")[..8], Nom = "Client mensuel", ModeFacturation = mode, DelaiPaiement = delai };
        Db.Clients.Add(client);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return client.Id;
    }

    private async Task<int> ArticleAsync(string prix, decimal tva, int stock = 100)
    {
        var article = new Article
        {
            Reference = "FM-" + Guid.NewGuid().ToString("N")[..8], Libelle = "Article " + prix, Quantite = stock,
            PrixVenteHT = decimal.Parse(prix, System.Globalization.CultureInfo.InvariantCulture), TauxTVA = tva
        };
        Db.Articles.Add(article);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return article.ID;
    }

    /// <summary>Commande (remise globale donnée) puis BL livrant toute la commande, à la date et au statut donnés. Retourne l'identifiant du BL.</summary>
    private async Task<int> BlAsync(int clientId, int articleId, int quantite, string prix, decimal tva, decimal remise = 0m,
        DateTime? date = null, StatutBonLivraison statut = StatutBonLivraison.Valide)
    {
        var p = decimal.Parse(prix, System.Globalization.CultureInfo.InvariantCulture);
        var commande = new CommandeClient
        {
            NumeroCommande = "CC-FM-" + Guid.NewGuid().ToString("N")[..6], ClientId = clientId, Statut = StatutCommande.Confirmee, TauxRemiseGlobale = remise
        };
        commande.LignesCommande.Add(new LigneCommandeClient { ArticleId = articleId, Quantite = quantite, TauxTVA = tva, PrixUnitaire = p });
        commande.RecalculerTotaux();
        Db.CommandesClient.Add(commande);
        await Db.SaveChangesAsync();
        var bl = new BonLivraison
        {
            Numero = "BL-FM-" + Guid.NewGuid().ToString("N")[..6], ClientId = clientId, CommandeClientId = commande.Id, Statut = statut,
            Date = date ?? new DateTime(2026, 11, 10)
        };
        bl.Lignes.Add(new LigneBonLivraison { ArticleId = articleId, LigneCommandeClientId = commande.LignesCommande.Single().Id, Quantite = quantite, PrixUnitaire = p });
        Db.BonsLivraison.Add(bl);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return bl.ID;
    }

    private async Task<Facture> LireAsync(int factureId)
    {
        using var lecture = AutreSession();
        return await lecture.Factures.AsNoTracking().Include(f => f.Lignes).Include(f => f.BonsLivraison).SingleAsync(f => f.Id == factureId);
    }

    // ------------------------------------------------------------------ création

    [Fact]
    public async Task Une_facture_mensuelle_regroupe_les_bl_avec_un_seul_timbre_et_l_echeance_du_client()
    {
        await ParametresAsync();
        var client = await ClientAsync(delai: 45);
        var a = await ArticleAsync("10.000", 19m);
        var b = await ArticleAsync("20.000", 7m);
        var bl1 = await BlAsync(client, a, 2, "10.000", 19m);
        var bl2 = await BlAsync(client, b, 1, "20.000", 7m);

        var f = await LireAsync((await Service().CreerMensuelleAsync(client, new[] { bl1, bl2 })).Id);

        Assert.Equal((StatutFacture.Brouillon, (int?)null, (string?)null, 2), (f.Statut, f.BonLivraisonId, f.Numero, f.RegleCalcul));
        Assert.Equal(new[] { bl1, bl2 }.OrderBy(x => x), f.BonsLivraison.Select(l => l.BonLivraisonId).OrderBy(x => x));
        Assert.All(f.BonsLivraison, l => Assert.True(l.Actif));
        Assert.Equal(2, f.Lignes.Count);
        // HT 20 + 20 = 40 ; TVA 3,800 + 1,400 = 5,200 ; un seul timbre 1,000 ; TTC 46,200
        Assert.Equal((40.000m, 5.200m, 1.000m, 46.200m, 0m), (f.TotalHt, f.TotalTva, f.TimbreFiscal, f.TotalTtc, f.RemiseGlobalePourcent));
        Assert.Equal(DateTime.Today.AddDays(45), f.DateEcheance);              // délai du client (45 jours), pas 30
    }

    [Fact]
    public async Task Des_remises_differentes_restent_celles_de_chaque_commande_appliquees_a_ses_lignes()
    {
        await ParametresAsync();
        var client = await ClientAsync();
        var a = await ArticleAsync("10.000", 19m);
        var b = await ArticleAsync("20.000", 7m);
        var bl1 = await BlAsync(client, a, 2, "10.000", 19m, remise: 10m);    // 20,000 moins 10 % = 18,000
        var bl2 = await BlAsync(client, b, 1, "20.000", 7m, remise: 0m);      // 20,000

        var f = await LireAsync((await Service().CreerMensuelleAsync(client, new[] { bl1, bl2 })).Id);

        Assert.Equal(0m, f.RemiseGlobalePourcent);
        Assert.Equal((10m, 18.000m), (f.Lignes.Single(l => l.ArticleId == a).RemisePourcent, f.Lignes.Single(l => l.ArticleId == a).TotalHt));
        Assert.Equal((0m, 20.000m), (f.Lignes.Single(l => l.ArticleId == b).RemisePourcent, f.Lignes.Single(l => l.ArticleId == b).TotalHt));
        // HT 38 ; TVA 18 x 19 % = 3,420 + 20 x 7 % = 1,400 = 4,820 ; timbre 1 ; TTC 43,820
        Assert.Equal((38.000m, 4.820m, 43.820m), (f.TotalHt, f.TotalTva, f.TotalTtc));
    }

    [Fact]
    public async Task Une_remise_identique_sur_toutes_les_commandes_est_reprise_comme_remise_globale_de_la_facture()
    {
        await ParametresAsync();
        var client = await ClientAsync();
        var a = await ArticleAsync("10.000", 19m);
        var b = await ArticleAsync("20.000", 7m);
        var bl1 = await BlAsync(client, a, 2, "10.000", 19m, remise: 10m);
        var bl2 = await BlAsync(client, b, 1, "20.000", 7m, remise: 10m);

        var f = await LireAsync((await Service().CreerMensuelleAsync(client, new[] { bl1, bl2 })).Id);

        Assert.Equal(10m, f.RemiseGlobalePourcent);                            // même comportement qu'une facture d'un seul BL
        Assert.All(f.Lignes, l => Assert.Equal(0m, l.RemisePourcent));
        // lignes 20 + 20 = 40 ; moins 10 % = 36 ; TVA 18 x 19 % + 18 x 7 % = 3,420 + 1,260 = 4,680 ; timbre 1 ; TTC 41,680
        Assert.Equal((36.000m, 4.680m, 41.680m), (f.TotalHt, f.TotalTva, f.TotalTtc));
    }

    [Fact]
    public async Task Un_seul_bl_peut_aussi_etre_facture_par_la_facture_mensuelle()
    {
        await ParametresAsync();
        var client = await ClientAsync();
        var a = await ArticleAsync("10.000", 19m);
        var bl = await BlAsync(client, a, 1, "10.000", 19m);

        var f = await LireAsync((await Service().CreerMensuelleAsync(client, new[] { bl })).Id);

        Assert.Equal(11.900m + 1.000m, f.TotalTtc);
    }

    [Theory]
    [InlineData(45)]
    [InlineData(0)]
    [InlineData(90)]
    public async Task La_facture_d_un_seul_bl_prend_le_delai_de_paiement_du_client_comme_la_mensuelle(int delai)
    {
        await ParametresAsync();
        var client = await ClientAsync(delai: delai);
        var a = await ArticleAsync("10.000", 19m);
        var bl = await BlAsync(client, a, 1, "10.000", 19m);

        var f = await LireAsync((await Service().CreerDepuisBonLivraisonAsync(bl)).Id);

        Assert.Equal(DateTime.Today.AddDays(delai), f.DateEcheance);           // et non plus 30 jours fixes
    }

    // ------------------------------------------------------------------ refus

    [Fact]
    public async Task Les_cas_refuses_n_enregistrent_rien_et_disent_pourquoi()
    {
        await ParametresAsync();
        var client = await ClientAsync();
        var autre = await ClientAsync();
        var passager = await ClientAsync(ModeFacturation.Passager);
        var a = await ArticleAsync("10.000", 19m);
        var ok = await BlAsync(client, a, 1, "10.000", 19m);
        var brouillon = await BlAsync(client, a, 1, "10.000", 19m, statut: StatutBonLivraison.Brouillon);
        var annule = await BlAsync(client, a, 1, "10.000", 19m, statut: StatutBonLivraison.Annule);
        var dUnAutre = await BlAsync(autre, a, 1, "10.000", 19m);
        var dejaPris = await BlAsync(client, a, 1, "10.000", 19m);
        await Service().CreerMensuelleAsync(client, new[] { dejaPris });
        Db.ChangeTracker.Clear();
        var avant = await Db.Factures.CountAsync();

        async Task<string> Refus(int clientId, params int[] bls)
            => (await Assert.ThrowsAsync<InvalidOperationException>(() => Service().CreerMensuelleAsync(clientId, bls))).Message;

        Assert.Contains("passager", await Refus(passager, ok));                // un passager passe par la facture directe
        Assert.Contains("aucun", (await Refus(client)).ToLowerInvariant());
        Assert.Contains("introuvable", await Refus(client, ok, ok + 9999));
        Assert.Contains("validé", await Refus(client, ok, brouillon));
        Assert.Contains("validé", await Refus(client, ok, annule));
        Assert.Contains("client", await Refus(client, ok, dUnAutre));
        Assert.Contains("déjà facturé", await Refus(client, ok, dejaPris));
        Assert.Equal(avant, await Db.Factures.CountAsync());                   // aucun refus n'a laissé de facture à moitié créée
    }

    [Fact]
    public async Task Un_bl_deux_fois_dans_la_selection_n_est_facture_qu_une_fois()
    {
        await ParametresAsync();
        var client = await ClientAsync();
        var a = await ArticleAsync("10.000", 19m);
        var bl = await BlAsync(client, a, 3, "10.000", 19m);

        var f = await LireAsync((await Service().CreerMensuelleAsync(client, new[] { bl, bl })).Id);

        Assert.Single(f.BonsLivraison);
        Assert.Equal(30.000m, f.TotalHt);
    }

    // ------------------------------------------------------------------ un BL = une seule facture non annulée

    [Fact]
    public async Task Un_bl_facture_par_la_facture_classique_a_un_lien_actif_et_n_est_plus_facturable_en_mensuelle()
    {
        await ParametresAsync();
        var client = await ClientAsync();
        var a = await ArticleAsync("10.000", 19m);
        var bl = await BlAsync(client, a, 1, "10.000", 19m);
        var classique = await Service().CreerDepuisBonLivraisonAsync(bl);
        Db.ChangeTracker.Clear();

        using (var lecture = AutreSession())
            Assert.True((await lecture.FacturesBonsLivraison.AsNoTracking().SingleAsync(l => l.BonLivraisonId == bl)).Actif);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Service().CreerMensuelleAsync(client, new[] { bl }));
        Assert.Contains("déjà facturé", ex.Message);
    }

    [Fact]
    public async Task Annuler_la_facture_mensuelle_libere_ses_bl_pour_une_nouvelle_facture()
    {
        await ParametresAsync();
        var client = await ClientAsync();
        var a = await ArticleAsync("10.000", 19m);
        var bl1 = await BlAsync(client, a, 1, "10.000", 19m);
        var bl2 = await BlAsync(client, a, 1, "10.000", 19m);
        var service = Service();
        var f = await service.CreerMensuelleAsync(client, new[] { bl1, bl2 });
        Db.ChangeTracker.Clear();

        var (ok, erreur) = await service.AnnulerAsync(f.Id);

        Assert.True(ok, erreur);
        using (var lecture = AutreSession())
            Assert.All(await lecture.FacturesBonsLivraison.AsNoTracking().Where(l => l.FactureId == f.Id).ToListAsync(), l => Assert.False(l.Actif));
        var seconde = await LireAsync((await service.CreerMensuelleAsync(client, new[] { bl1, bl2 })).Id);   // de nouveau facturables
        Assert.Equal(2, seconde.BonsLivraison.Count(l => l.Actif));
    }

    [Fact]
    public async Task La_base_refuse_deux_liens_actifs_pour_le_meme_bl()
    {
        await ParametresAsync();
        var client = await ClientAsync();
        var a = await ArticleAsync("10.000", 19m);
        var bl = await BlAsync(client, a, 1, "10.000", 19m);
        var f1 = await Service().CreerMensuelleAsync(client, new[] { bl });
        var f2 = new Facture { ClientId = client, Statut = StatutFacture.Brouillon, RegleCalcul = 2 };
        Db.Factures.Add(f2);
        await Db.SaveChangesAsync();

        Db.FacturesBonsLivraison.Add(new FactureBonLivraison { FactureId = f2.Id, BonLivraisonId = bl, Actif = true });

        await Assert.ThrowsAsync<DbUpdateException>(() => Db.SaveChangesAsync());
    }

    [Fact]
    public async Task Un_bl_d_une_facture_mensuelle_ne_peut_pas_etre_annule_tant_que_la_facture_n_est_pas_annulee()
    {
        await ParametresAsync();
        var client = await ClientAsync();
        var a = await ArticleAsync("10.000", 19m, stock: 50);
        var bl = await BlAsync(client, a, 2, "10.000", 19m);
        var service = Service();
        var f = await service.CreerMensuelleAsync(client, new[] { bl });
        Db.ChangeTracker.Clear();
        var bons = new BonLivraisonService(Db, new StockService(Db));

        var (ok, erreur) = await bons.AnnulerAsync(bl);
        Assert.False(ok);
        Assert.Contains("facture non annulée", erreur);

        await service.AnnulerAsync(f.Id);
        Db.ChangeTracker.Clear();
        var (ok2, erreur2) = await bons.AnnulerAsync(bl);
        Assert.True(ok2, erreur2);                                             // facture annulée : le BL peut de nouveau être annulé
    }

    // ------------------------------------------------------------------ sélection du mois

    [Fact]
    public async Task La_selection_du_mois_ne_propose_que_les_bl_valides_non_factures_du_client_dans_ce_mois()
    {
        await ParametresAsync();
        var client = await ClientAsync();
        var autre = await ClientAsync();
        var a = await ArticleAsync("10.000", 19m);
        var premier = await BlAsync(client, a, 1, "10.000", 19m, date: new DateTime(2026, 11, 1));
        var dernier = await BlAsync(client, a, 1, "10.000", 19m, date: new DateTime(2026, 11, 30, 23, 59, 0));
        await BlAsync(client, a, 1, "10.000", 19m, date: new DateTime(2026, 10, 31, 23, 59, 0));      // mois précédent
        await BlAsync(client, a, 1, "10.000", 19m, date: new DateTime(2026, 12, 1));                    // mois suivant
        await BlAsync(client, a, 1, "10.000", 19m, date: new DateTime(2026, 11, 15), statut: StatutBonLivraison.Brouillon);
        await BlAsync(autre, a, 1, "10.000", 19m, date: new DateTime(2026, 11, 15));
        var facture = await BlAsync(client, a, 1, "10.000", 19m, date: new DateTime(2026, 11, 20));
        await Service().CreerMensuelleAsync(client, new[] { facture });
        Db.ChangeTracker.Clear();

        var liste = await Service().BonsAFacturerAsync(client, 2026, 11);

        Assert.Equal(new[] { premier, dernier }.OrderBy(x => x), liste.Select(b => b.ID).OrderBy(x => x));
    }

    // ------------------------------------------------------------------ la page

    private GestionCommerciale.Pages.Factures.CreateMensuelleModel Page() => new(Db, Service());

    [Fact]
    public async Task La_page_ne_propose_que_les_clients_en_compte_et_liste_les_bl_du_mois_choisi()
    {
        await ParametresAsync();
        var enCompte = await ClientAsync();
        var passager = await ClientAsync(ModeFacturation.Passager);
        var a = await ArticleAsync("10.000", 19m);
        var bl = await BlAsync(enCompte, a, 1, "10.000", 19m, date: new DateTime(2026, 11, 12));
        await BlAsync(enCompte, a, 1, "10.000", 19m, date: new DateTime(2026, 10, 12));
        var page = Page();
        page.ClientId = enCompte;
        page.Mois = "2026-11";

        await page.OnGetAsync();

        Assert.Equal(new[] { enCompte.ToString() }, page.Clients.Select(c => c.Value));
        Assert.True(page.Recherche);
        Assert.Equal(new[] { bl }, page.Bons.Select(b => b.ID));
    }

    [Fact]
    public async Task Un_envoi_valide_cree_la_facture_et_redirige_vers_sa_fiche_un_envoi_sans_bl_coche_est_refuse()
    {
        await ParametresAsync();
        var client = await ClientAsync();
        var a = await ArticleAsync("10.000", 19m);
        var bl = await BlAsync(client, a, 1, "10.000", 19m);

        var vide = Page();
        vide.ClientId = client;
        Assert.IsType<Microsoft.AspNetCore.Mvc.RazorPages.PageResult>(await vide.OnPostAsync());
        Assert.Contains("Cochez", vide.Erreur);
        Assert.Equal(0, await Db.Factures.CountAsync());

        var page = Page();
        page.ClientId = client;
        page.BlIds = new List<int> { bl };
        var resultat = await page.OnPostAsync();

        var redirection = Assert.IsType<Microsoft.AspNetCore.Mvc.RedirectToPageResult>(resultat);
        Assert.Equal("Details", redirection.PageName);
        Assert.Equal(1, await Db.Factures.CountAsync());
    }

    // ------------------------------------------------------------------ validation : aucune sortie de stock

    [Fact]
    public async Task La_validation_d_une_facture_mensuelle_ne_fait_sortir_aucun_stock()
    {
        await ParametresAsync();
        var client = await ClientAsync();
        var a = await ArticleAsync("10.000", 19m, stock: 50);
        var bl = await BlAsync(client, a, 5, "10.000", 19m);
        var service = Service();
        var f = await service.CreerMensuelleAsync(client, new[] { bl });
        Db.ChangeTracker.Clear();

        var (ok, erreur) = await service.ValiderAsync(f.Id);

        Assert.True(ok, erreur);
        using var lecture = AutreSession();
        Assert.Equal(50, (await lecture.Articles.AsNoTracking().SingleAsync(x => x.ID == a)).Quantite);   // le BL a déjà fait sortir le stock
        Assert.Empty(await lecture.MouvementsStock.AsNoTracking().Where(m => m.ArticleId == a).ToListAsync());
        Assert.StartsWith("FAC-", (await lecture.Factures.AsNoTracking().SingleAsync(x => x.Id == f.Id)).Numero);
    }
}
