using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Pages.Factures;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>S10d : la page « Facture directe » enregistre vraiment, n'offre que les clients passagers actifs et affiche les refus.</summary>
public class FactureDirectePageTests : ArticleTestBase
{
    private CreateDirecteModel Page() => new(Db, new FactureService(Db, new NumerotationSqlite(Db)));

    private async Task<(int Passager, int EnCompte, int Inactif, int Article)> PreparerAsync()
    {
        Db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "Société test", TauxFodec = 1m, TimbreFiscal = 1.000m, RetenueActive = false });
        var passager = new Client { Code = "CLI-P1", Nom = "Passager", ModeFacturation = ModeFacturation.Passager };
        var enCompte = new Client { Code = "CLI-C1", Nom = "En compte", ModeFacturation = ModeFacturation.EnCompte };
        var inactif = new Client { Code = "CLI-I1", Nom = "Inactif", ModeFacturation = ModeFacturation.Passager, EstActif = false };
        var article = new Article { Reference = "PG-1", Libelle = "Article page", Quantite = 10, PrixVenteHT = 4.000m, TauxTVA = 19m };
        Db.Clients.AddRange(passager, enCompte, inactif);
        Db.Articles.Add(article);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return (passager.Id, enCompte.Id, inactif.Id, article.ID);
    }

    [Fact]
    public async Task La_page_ne_propose_que_les_clients_passagers_actifs()
    {
        var (passager, _, _, _) = await PreparerAsync();
        var page = Page();

        await page.OnGetAsync();

        Assert.Equal(new[] { passager.ToString() }, page.Clients.Select(c => c.Value));
    }

    [Fact]
    public async Task Un_envoi_valide_enregistre_la_facture_et_redirige_vers_sa_fiche()
    {
        var (passager, _, _, article) = await PreparerAsync();
        var page = Page();
        page.ClientId = passager;
        page.Lignes = new() { new() { ArticleId = article, Quantite = 2 }, new() { ArticleId = null, Quantite = 1 } };   // la ligne vide est ignorée

        var resultat = await page.OnPostAsync();

        var redirection = Assert.IsType<RedirectToPageResult>(resultat);
        Assert.Equal("Details", redirection.PageName);
        using var lecture = AutreSession();
        var f = await lecture.Factures.Include(x => x.Lignes).AsNoTracking().SingleAsync();
        Assert.Equal((passager, StatutFacture.Brouillon, 1), (f.ClientId, f.Statut, f.Lignes.Count));
        Assert.Equal(f.Id, redirection.RouteValues!["id"]);
    }

    [Fact]
    public async Task Un_client_en_compte_est_refuse_avec_un_message_et_rien_n_est_enregistre()
    {
        var (_, enCompte, _, article) = await PreparerAsync();
        var page = Page();
        page.ClientId = enCompte;
        page.Lignes = new() { new() { ArticleId = article, Quantite = 1 } };

        var resultat = await page.OnPostAsync();

        Assert.IsType<PageResult>(resultat);
        Assert.Contains("passager", page.Erreur);
        Assert.Equal(0, await Db.Factures.CountAsync());
    }

    [Fact]
    public async Task Sans_client_choisi_la_page_demande_un_client()
    {
        var (_, _, _, article) = await PreparerAsync();
        var page = Page();
        page.Lignes = new() { new() { ArticleId = article, Quantite = 1 } };

        var resultat = await page.OnPostAsync();

        Assert.IsType<PageResult>(resultat);
        Assert.Contains("client", page.Erreur);
        Assert.Equal(0, await Db.Factures.CountAsync());
    }
}
