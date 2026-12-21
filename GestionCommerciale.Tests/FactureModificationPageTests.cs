using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Pages.Factures;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>S10d : la page « Modifier le brouillon » enregistre vraiment, n'autorise les lignes que pour une facture directe et affiche les refus.</summary>
public class FactureModificationPageTests : ArticleTestBase
{
    private sealed class FauxTempData : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    private EditModel Page(int id)
    {
        var httpContext = new DefaultHttpContext();
        var actionContext = new ActionContext(httpContext, new RouteData(), new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor());
        return new EditModel(Db, new FactureService(Db, new NumerotationSqlite(Db)))
        {
            Id = id,
            PageContext = new PageContext(actionContext),
            TempData = new TempDataDictionary(httpContext, new FauxTempData())
        };
    }

    private async Task<(int Facture, int ArticleA, int ArticleB)> DirecteAsync()
    {
        Db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "Société test", MatriculeFiscale = "MF-TEST", Adresse = "Adresse de test", TauxFodec = 1m, TimbreFiscal = 1.000m, RetenueActive = false });
        var client = new Client { Code = "CLI-EP", Nom = "Passager page", ModeFacturation = ModeFacturation.Passager };
        var a = new Article { Reference = "EP-A", Libelle = "Article A", Quantite = 50, PrixVenteHT = 10m, TauxTVA = 19m };
        var b = new Article { Reference = "EP-B", Libelle = "Article B", Quantite = 50, PrixVenteHT = 5m, TauxTVA = 19m };
        Db.Clients.Add(client); Db.Articles.AddRange(a, b);
        await Db.SaveChangesAsync();
        var f = await new FactureService(Db, new NumerotationSqlite(Db)).CreerDirecteAsync(client.Id, new[] { (a.ID, 2) });
        Db.ChangeTracker.Clear();
        return (f.Id, a.ID, b.ID);
    }

    [Fact]
    public async Task L_ouverture_prefille_les_lignes_et_l_echeance_d_une_facture_directe()
    {
        var (f, a, _) = await DirecteAsync();
        var page = Page(f);

        var resultat = await page.OnGetAsync(f);

        Assert.IsType<PageResult>(resultat);
        Assert.True(page.LignesModifiables);
        Assert.Equal((a, 2), (page.Lignes.Single().ArticleId!.Value, page.Lignes.Single().Quantite!.Value));
        Assert.Equal(DateTime.Today, page.Echeance);
    }

    [Fact]
    public async Task Un_envoi_valide_enregistre_les_lignes_et_l_echeance_puis_redirige_vers_la_fiche()
    {
        var (f, a, b) = await DirecteAsync();
        var page = Page(f);
        page.Echeance = DateTime.Today.AddDays(20);
        page.Lignes = new() { new() { ArticleId = a, Quantite = 4 }, new() { ArticleId = b, Quantite = 1 }, new() { ArticleId = null, Quantite = 1 } };   // la ligne vide est ignorée

        var resultat = await page.OnPostAsync(f);

        var redirection = Assert.IsType<RedirectToPageResult>(resultat);
        Assert.Equal("Details", redirection.PageName);
        using var lecture = AutreSession();
        var lue = await lecture.Factures.AsNoTracking().Include(x => x.Lignes).SingleAsync(x => x.Id == f);
        Assert.Equal(new[] { (a, 4m), (b, 1m) }.OrderBy(x => x.Item1), lue.Lignes.Select(l => (l.ArticleId, l.Quantite)).OrderBy(x => x.ArticleId));
        Assert.Equal(DateTime.Today.AddDays(20), lue.DateEcheance);
    }

    [Fact]
    public async Task Une_echeance_passee_ou_une_liste_vide_est_refusee_avec_un_message_et_rien_n_est_enregistre()
    {
        var (f, a, _) = await DirecteAsync();

        var passee = Page(f);
        passee.Echeance = DateTime.Today.AddDays(-2);
        passee.Lignes = new() { new() { ArticleId = a, Quantite = 9 } };
        Assert.IsType<PageResult>(await passee.OnPostAsync(f));
        Assert.Contains("antérieure", passee.Erreur);

        var vide = Page(f);
        vide.Echeance = DateTime.Today;
        vide.Lignes = new() { new() { ArticleId = null, Quantite = 1 } };
        Assert.IsType<PageResult>(await vide.OnPostAsync(f));
        Assert.Contains("aucune ligne", vide.Erreur);

        using var lecture = AutreSession();
        Assert.Equal(2m, (await lecture.LignesFacture.AsNoTracking().SingleAsync(l => l.FactureId == f)).Quantite);
    }

    [Fact]
    public async Task Une_facture_validee_renvoie_vers_sa_fiche_sans_formulaire()
    {
        var (f, _, _) = await DirecteAsync();
        await new FactureService(Db, new NumerotationSqlite(Db)).ValiderAsync(f);
        Db.ChangeTracker.Clear();

        var resultat = await Page(f).OnGetAsync(f);

        Assert.Equal("Details", Assert.IsType<RedirectToPageResult>(resultat).PageName);
    }
}
