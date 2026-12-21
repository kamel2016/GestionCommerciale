using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>
/// S10d : modification d'un BROUILLON. Facture directe : lignes (articles et quantités) ; les lignes déjà présentes gardent leur prix,
/// TVA et FODEC figés, les lignes ajoutées prennent ceux de l'article du jour. Facture issue de bons de livraison : lignes intactes.
/// Échéance : modifiable sur tout brouillon, jamais avant aujourd'hui. Une facture validée ou annulée ne se modifie plus.
/// Sous SQLite : ne prouve pas SQL Server.
/// </summary>
public class FactureModificationTests : ArticleTestBase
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

    private async Task<int> ClientAsync(ModeFacturation mode = ModeFacturation.Passager)
    {
        var client = new Client { Code = "CLI-" + Guid.NewGuid().ToString("N")[..8], Nom = "Client modif", ModeFacturation = mode };
        Db.Clients.Add(client);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return client.Id;
    }

    private async Task<int> ArticleAsync(string prix, decimal tva, int stock = 100, bool actif = true)
    {
        var article = new Article
        {
            Reference = "FMO-" + Guid.NewGuid().ToString("N")[..8], Libelle = "Article " + prix, Quantite = stock,
            PrixVenteHT = decimal.Parse(prix, System.Globalization.CultureInfo.InvariantCulture), TauxTVA = tva, EstActif = actif
        };
        Db.Articles.Add(article);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return article.ID;
    }

    private async Task ChangerPrixAsync(int articleId, string prix, decimal tva)
    {
        var a = await Db.Articles.SingleAsync(x => x.ID == articleId);
        a.PrixVenteHT = decimal.Parse(prix, System.Globalization.CultureInfo.InvariantCulture);
        a.TauxTVA = tva;
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
    }

    private async Task<Facture> DirecteAsync(int client, params (int Article, int Quantite)[] lignes)
    {
        var f = await Service().CreerDirecteAsync(client, lignes);
        Db.ChangeTracker.Clear();
        return f;
    }

    private async Task<Facture> LireAsync(int id)
    {
        using var lecture = AutreSession();
        return await lecture.Factures.AsNoTracking().Include(f => f.Lignes).SingleAsync(f => f.Id == id);
    }

    // ------------------------------------------------------------------ lignes d'une facture directe

    [Fact]
    public async Task Changer_une_quantite_garde_le_prix_fige_et_recalcule_les_totaux()
    {
        await ParametresAsync();
        var client = await ClientAsync();
        var a = await ArticleAsync("10.000", 19m);
        var f = await DirecteAsync(client, (a, 2));
        await ChangerPrixAsync(a, "99.000", 7m);                               // l'article change APRÈS la création

        await Service().ModifierDirecteAsync(f.Id, new[] { (a, 5) });

        var lue = await LireAsync(f.Id);
        var l = Assert.Single(lue.Lignes);
        Assert.Equal((5m, 10.000m, 19m, 50.000m), (l.Quantite, l.PrixUnitaireHt, l.TauxTva, l.TotalHt));   // prix et TVA d'origine
        Assert.Equal((50.000m, 9.500m, 1.000m, 60.500m), (lue.TotalHt, lue.TotalTva, lue.TimbreFiscal, lue.TotalTtc));
    }

    [Fact]
    public async Task Une_ligne_ajoutee_prend_le_prix_du_jour_et_une_ligne_absente_est_retiree()
    {
        await ParametresAsync();
        var client = await ClientAsync();
        var a = await ArticleAsync("10.000", 19m);
        var b = await ArticleAsync("4.000", 7m);
        var c = await ArticleAsync("1.000", 19m);
        var f = await DirecteAsync(client, (a, 2), (b, 1));
        await ChangerPrixAsync(c, "2.000", 19m);                               // prix du jour de c

        await Service().ModifierDirecteAsync(f.Id, new[] { (a, 2), (c, 3) });   // b retiré, c ajouté

        var lue = await LireAsync(f.Id);
        Assert.Equal(new[] { a, c }.OrderBy(x => x), lue.Lignes.Select(l => l.ArticleId).OrderBy(x => x));
        Assert.Equal((3m, 2.000m, 6.000m), (lue.Lignes.Single(l => l.ArticleId == c).Quantite, lue.Lignes.Single(l => l.ArticleId == c).PrixUnitaireHt, lue.Lignes.Single(l => l.ArticleId == c).TotalHt));
        // HT 20 + 6 = 26 ; TVA 3,800 + 1,140 = 4,940 ; timbre 1 ; TTC 31,940
        Assert.Equal((26.000m, 4.940m, 31.940m), (lue.TotalHt, lue.TotalTva, lue.TotalTtc));
    }

    [Fact]
    public async Task Un_meme_article_saisi_deux_fois_donne_une_ligne_aux_quantites_additionnees()
    {
        await ParametresAsync();
        var client = await ClientAsync();
        var a = await ArticleAsync("2.000", 19m);
        var f = await DirecteAsync(client, (a, 1));

        await Service().ModifierDirecteAsync(f.Id, new[] { (a, 2), (a, 3) });

        var l = Assert.Single((await LireAsync(f.Id)).Lignes);
        Assert.Equal(5m, l.Quantite);
    }

    [Fact]
    public async Task La_modification_ne_touche_ni_au_stock_ni_aux_mouvements_et_la_validation_sort_les_nouvelles_quantites()
    {
        await ParametresAsync();
        var client = await ClientAsync();
        var a = await ArticleAsync("10.000", 19m, stock: 50);
        var service = Service();
        var f = await DirecteAsync(client, (a, 2));

        await service.ModifierDirecteAsync(f.Id, new[] { (a, 7) });
        using (var lecture = AutreSession())
        {
            Assert.Equal(50, (await lecture.Articles.AsNoTracking().SingleAsync(x => x.ID == a)).Quantite);
            Assert.Empty(await lecture.MouvementsStock.AsNoTracking().ToListAsync());
        }
        Db.ChangeTracker.Clear();
        var (ok, erreur) = await service.ValiderAsync(f.Id);

        Assert.True(ok, erreur);
        using var apres = AutreSession();
        Assert.Equal(43, (await apres.Articles.AsNoTracking().SingleAsync(x => x.ID == a)).Quantite);
        Assert.Equal(7, (await apres.MouvementsStock.AsNoTracking().SingleAsync()).Quantite);
    }

    [Theory]
    [InlineData("aucune_ligne")]
    [InlineData("quantite_zero")]
    [InlineData("quantite_negative")]
    [InlineData("article_inconnu")]
    [InlineData("article_inactif")]
    public async Task Les_saisies_invalides_sont_refusees_et_la_facture_reste_inchangee(string cas)
    {
        await ParametresAsync();
        var client = await ClientAsync();
        var a = await ArticleAsync("10.000", 19m);
        var inactif = await ArticleAsync("3.000", 19m, actif: false);
        var f = await DirecteAsync(client, (a, 2));

        var lignes = cas switch
        {
            "aucune_ligne" => Array.Empty<(int, int)>(),
            "quantite_zero" => new[] { (a, 0) },
            "quantite_negative" => new[] { (a, -1) },
            "article_inconnu" => new[] { (a, 2), (a + 999, 1) },
            _ => new[] { (a, 2), (inactif, 1) }
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() => Service().ModifierDirecteAsync(f.Id, lignes));

        Db.ChangeTracker.Clear();
        var lue = await LireAsync(f.Id);
        Assert.Equal((a, 2m, 20.000m), (lue.Lignes.Single().ArticleId, lue.Lignes.Single().Quantite, lue.TotalHt));
    }

    [Fact]
    public async Task Une_facture_validee_ou_annulee_ne_se_modifie_plus()
    {
        await ParametresAsync();
        var client = await ClientAsync();
        var a = await ArticleAsync("10.000", 19m);
        var service = Service();
        var validee = await DirecteAsync(client, (a, 2));
        await service.ValiderAsync(validee.Id);
        var annulee = await DirecteAsync(client, (a, 2));
        await service.AnnulerAsync(annulee.Id);
        Db.ChangeTracker.Clear();

        var e1 = await Assert.ThrowsAsync<InvalidOperationException>(() => service.ModifierDirecteAsync(validee.Id, new[] { (a, 9) }));
        var e2 = await Assert.ThrowsAsync<InvalidOperationException>(() => service.ModifierDirecteAsync(annulee.Id, new[] { (a, 9) }));
        var e3 = await Assert.ThrowsAsync<InvalidOperationException>(() => service.ModifierEcheanceAsync(validee.Id, DateTime.Today.AddDays(5)));

        Assert.Contains("brouillon", e1.Message);
        Assert.Contains("brouillon", e2.Message);
        Assert.Contains("brouillon", e3.Message);
        Assert.Equal(20.000m, (await LireAsync(validee.Id)).TotalHt);
    }

    // ------------------------------------------------------------------ facture issue de BL : lignes intactes

    private async Task<Facture> MensuelleAsync(int client, int article)
    {
        var commande = new CommandeClient { NumeroCommande = "CC-MO-" + Guid.NewGuid().ToString("N")[..6], ClientId = client, Statut = StatutCommande.Confirmee };
        commande.LignesCommande.Add(new LigneCommandeClient { ArticleId = article, Quantite = 2, TauxTVA = 19m, PrixUnitaire = 10m });
        commande.RecalculerTotaux();
        Db.CommandesClient.Add(commande);
        await Db.SaveChangesAsync();
        var bl = new BonLivraison { Numero = "BL-MO-" + Guid.NewGuid().ToString("N")[..6], ClientId = client, CommandeClientId = commande.Id, Statut = StatutBonLivraison.Valide, Date = DateTime.Today };
        bl.Lignes.Add(new LigneBonLivraison { ArticleId = article, LigneCommandeClientId = commande.LignesCommande.Single().Id, Quantite = 2, PrixUnitaire = 10m });
        Db.BonsLivraison.Add(bl);
        await Db.SaveChangesAsync();
        var f = await Service().CreerMensuelleAsync(client, new[] { bl.ID });
        Db.ChangeTracker.Clear();
        return f;
    }

    [Fact]
    public async Task Les_lignes_d_une_facture_issue_de_bons_de_livraison_ne_se_modifient_pas()
    {
        await ParametresAsync();
        var client = await ClientAsync(ModeFacturation.EnCompte);
        var a = await ArticleAsync("10.000", 19m);
        var f = await MensuelleAsync(client, a);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Service().ModifierDirecteAsync(f.Id, new[] { (a, 9) }));

        Assert.Contains("bons de livraison", ex.Message);
        Assert.Equal(2m, (await LireAsync(f.Id)).Lignes.Single().Quantite);
    }

    // ------------------------------------------------------------------ échéance

    [Fact]
    public async Task L_echeance_d_un_brouillon_se_modifie_y_compris_issu_de_bons_de_livraison_et_la_validation_garde_ce_delai()
    {
        await ParametresAsync();
        var directClient = await ClientAsync();
        var compteClient = await ClientAsync(ModeFacturation.EnCompte);
        var a = await ArticleAsync("10.000", 19m);
        var direct = await DirecteAsync(directClient, (a, 1));
        var mensuelle = await MensuelleAsync(compteClient, a);
        var service = Service();

        await service.ModifierEcheanceAsync(direct.Id, DateTime.Today.AddDays(15));
        await service.ModifierEcheanceAsync(mensuelle.Id, DateTime.Today.AddDays(40));
        Db.ChangeTracker.Clear();

        Assert.Equal(DateTime.Today.AddDays(15), (await LireAsync(direct.Id)).DateEcheance);
        Assert.Equal(DateTime.Today.AddDays(40), (await LireAsync(mensuelle.Id)).DateEcheance);
        var (ok, erreur) = await service.ValiderAsync(direct.Id);               // validée le jour même : même délai de 15 jours
        Assert.True(ok, erreur);
        Assert.Equal(DateTime.Today.AddDays(15), (await LireAsync(direct.Id)).DateEcheance);
    }

    [Fact]
    public async Task Une_echeance_dans_le_passe_est_refusee()
    {
        await ParametresAsync();
        var client = await ClientAsync();
        var a = await ArticleAsync("10.000", 19m);
        var f = await DirecteAsync(client, (a, 1));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Service().ModifierEcheanceAsync(f.Id, DateTime.Today.AddDays(-1)));

        Assert.Contains("antérieure", ex.Message);
        Assert.Equal(DateTime.Today, (await LireAsync(f.Id)).DateEcheance);
    }

    [Fact]
    public async Task Une_facture_introuvable_est_signalee()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Service().ModifierEcheanceAsync(9999, DateTime.Today));
        Assert.Contains("introuvable", ex.Message);
    }
}
