using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Pages.Avoirs;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>S13 : les pages des avoirs enregistrent vraiment, proposent le reste créditable par ligne et affichent les refus.</summary>
public class AvoirPageTests : ArticleTestBase
{
    private AvoirService Avoirs() => new(Db, new NumerotationSqlite(Db));
    private CreateModel Creation() => new(Db, Avoirs());
    private DetailsModel Detail() => new(Db, Avoirs());

    private async Task<(int Facture, int Ligne, int Article)> PreparerAsync()
    {
        Db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "Société test", MatriculeFiscale = "MF-TEST", Adresse = "Adresse de test", TauxFodec = 1m, TimbreFiscal = 1.000m, RetenueActive = false });
        var client = new Client { Code = "CLI-AP", Nom = "Client page avoir", ModeFacturation = ModeFacturation.Passager };
        var article = new Article { Reference = "AP-1", Libelle = "Article page avoir", Quantite = 20, PrixVenteHT = 10m, TauxTVA = 19m };
        Db.Clients.Add(client); Db.Articles.Add(article);
        await Db.SaveChangesAsync();
        var factures = new FactureService(Db, new NumerotationSqlite(Db));
        var f = await factures.CreerDirecteAsync(client.Id, new[] { (article.ID, 5) });
        var (ok, erreur) = await factures.ValiderAsync(f.Id);
        Assert.True(ok, erreur);
        Db.ChangeTracker.Clear();
        using var s = AutreSession();
        return (f.Id, (await s.LignesFacture.AsNoTracking().SingleAsync()).Id, article.ID);
    }

    [Fact]
    public async Task La_page_de_creation_propose_les_lignes_avec_le_reste_creditable()
    {
        var (facture, ligne, _) = await PreparerAsync();
        await Avoirs().CreerAsync(facture, "Premier", new[] { (ligne, 2, false) });
        Db.ChangeTracker.Clear();
        var page = Creation();

        Assert.IsType<PageResult>(await page.OnGetAsync(facture));

        var l = Assert.Single(page.Lignes);
        Assert.Equal((ligne, 5m, 2m, 3m), (l.LigneFactureId, l.Facturee, l.DejaCreditee, l.Restante));
    }

    [Fact]
    public async Task Un_envoi_enregistre_le_brouillon_et_redirige_vers_sa_fiche_en_ignorant_les_lignes_vides()
    {
        var (facture, ligne, _) = await PreparerAsync();
        var page = Creation();
        page.Motif = "Retour";
        page.Saisies = new() { new() { LigneFactureId = ligne, Quantite = 2, RetourStock = true }, new() { LigneFactureId = ligne + 999, Quantite = null } };

        var resultat = await page.OnPostAsync(facture);

        var r = Assert.IsType<RedirectToPageResult>(resultat);
        using var s = AutreSession();
        var avoir = await s.Avoirs.Include(a => a.Lignes).AsNoTracking().SingleAsync();
        Assert.Equal((avoir.Id, StatutAvoir.Brouillon, 1), ((int)r.RouteValues!["id"]!, avoir.Statut, avoir.Lignes.Count));
    }

    [Fact]
    public async Task Un_refus_reaffiche_la_page_avec_le_message_et_rien_n_est_enregistre()
    {
        var (facture, ligne, _) = await PreparerAsync();
        var page = Creation();
        page.Motif = "Retour";
        page.Saisies = new() { new() { LigneFactureId = ligne, Quantite = 9 } };

        Assert.IsType<PageResult>(await page.OnPostAsync(facture));

        Assert.Contains("à créditer", page.Erreur);
        Assert.Single(page.Lignes);
        using var s = AutreSession();
        Assert.Equal(0, await s.Avoirs.CountAsync());
    }

    [Fact]
    public async Task La_fiche_valide_puis_annuler_un_avoir_valide_est_refuse()
    {
        var (facture, ligne, article) = await PreparerAsync();
        var avoir = await Avoirs().CreerAsync(facture, "Retour", new[] { (ligne, 2, true) });
        Db.ChangeTracker.Clear();

        var valider = Detail();
        await valider.OnPostValiderAsync(avoir.Id);
        Db.ChangeTracker.Clear();
        var annuler = Detail();
        await annuler.OnPostAnnulerAsync(avoir.Id);

        Assert.Null(valider.Erreur);
        Assert.Contains("brouillon", annuler.Erreur);
        using var s = AutreSession();
        Assert.Equal(StatutAvoir.Valide, (await s.Avoirs.AsNoTracking().SingleAsync()).Statut);
        Assert.Equal(17, (await s.Articles.AsNoTracking().SingleAsync(a => a.ID == article)).Quantite);   // 20 - 5 + 2
    }

    [Fact]
    public async Task La_liste_montre_les_avoirs_avec_leur_facture_et_leur_client()
    {
        var (facture, ligne, _) = await PreparerAsync();
        await Avoirs().CreerAsync(facture, "x", new[] { (ligne, 1, false) });
        Db.ChangeTracker.Clear();
        var page = new GestionCommerciale.Pages.Avoirs.IndexModel(Db);

        await page.OnGetAsync();

        var a = Assert.Single(page.Avoirs);
        Assert.Equal((facture, "Client page avoir"), (a.Facture.Id, a.Client!.Nom));
    }
}
