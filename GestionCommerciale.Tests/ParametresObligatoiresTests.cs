using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>
/// S18c, décision de l'utilisateur du 2026-12-21 : le matricule fiscal et l'adresse de la société sont obligatoires (en plus de la
/// raison sociale, déjà obligatoire). La page Paramètres refuse de les enregistrer vides, et des paramètres incomplets bloquent la
/// facturation comme des paramètres absents (cas d'une base qui contient déjà une ligne incomplète).
/// Le format du matricule fiscal est contrôlé à part : voir MatriculeFiscalFormatTests.
/// </summary>
public class ParametresObligatoiresTests : ArticleTestBase
{
    private GestionCommerciale.Pages.Parametres.IndexModel PageParametres(string? matricule, string? adresse) => new(Db, null!)
    {
        Parametres = new ParametresSociete { RaisonSociale = "Société Essai SARL", MatriculeFiscale = matricule, Adresse = adresse }
    };

    private FactureService Factures() => new(Db, new NumerotationSqlite(Db));

    private async Task<(int Client, int Article)> ClientEtArticleAsync()
    {
        var client = new Client { Code = "CLI-" + Guid.NewGuid().ToString("N")[..8], Nom = "Client", ModeFacturation = ModeFacturation.Passager };
        var article = new Article { Reference = "POB-" + Guid.NewGuid().ToString("N")[..8], Libelle = "Article", Quantite = 100, PrixVenteHT = 10m, TauxTVA = 19m };
        Db.Clients.Add(client); Db.Articles.Add(article);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return (client.Id, article.ID);
    }

    private async Task ParametresAsync(string? matricule, string? adresse)
    {
        var p = await Db.ParametresSociete.FirstOrDefaultAsync();
        if (p == null) { p = new ParametresSociete { RaisonSociale = "Société" }; Db.ParametresSociete.Add(p); }
        p.MatriculeFiscale = matricule; p.Adresse = adresse;
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
    }

    // ------------------------------------------------------------------ page Paramètres

    [Theory]
    [InlineData(null, "Parametres.MatriculeFiscale")]
    [InlineData("   ", "Parametres.MatriculeFiscale")]
    public async Task La_page_refuse_d_enregistrer_sans_matricule_fiscal(string? matricule, string champ)
    {
        var page = PageParametres(matricule, "5 rue de la Liberté, Tunis");

        var resultat = await page.OnPostAsync();

        Assert.IsType<PageResult>(resultat);
        Assert.Equal("Le matricule fiscal est obligatoire.", Assert.Single(page.ModelState[champ]!.Errors).ErrorMessage);
        Assert.Equal(0, await Db.ParametresSociete.CountAsync());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task La_page_refuse_d_enregistrer_sans_adresse(string? adresse)
    {
        var page = PageParametres("1234567A/A/M/000", adresse);

        var resultat = await page.OnPostAsync();

        Assert.IsType<PageResult>(resultat);
        Assert.Equal("L'adresse est obligatoire.", Assert.Single(page.ModelState["Parametres.Adresse"]!.Errors).ErrorMessage);
        Assert.Equal(0, await Db.ParametresSociete.CountAsync());
    }

    [Fact]
    public async Task La_page_enregistre_quand_matricule_et_adresse_sont_renseignes()
    {
        var page = PageParametres("1234567A/A/M/000", "5 rue de la Liberté, Tunis");

        var resultat = await page.OnPostAsync();

        Assert.IsNotType<PageResult>(resultat);
        var p = await Db.ParametresSociete.AsNoTracking().SingleAsync();
        Assert.Equal(("1234567A/A/M/000", "5 rue de la Liberté, Tunis"), (p.MatriculeFiscale, p.Adresse));
    }

    // ------------------------------------------------------------------ facturation bloquée par des paramètres incomplets

    [Fact]
    public async Task Sans_matricule_fiscal_la_creation_d_une_facture_est_refusee()
    {
        var (client, article) = await ClientEtArticleAsync();
        await ParametresAsync(null, "Tunis");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Factures().CreerDirecteAsync(client, new[] { (article, 1) }));

        Assert.Equal(FactureService.MessageParametresNonRenseignes, ex.Message);
    }

    [Fact]
    public async Task Sans_adresse_la_validation_d_une_facture_est_refusee()
    {
        var (client, article) = await ClientEtArticleAsync();
        await ParametresAsync("1234567A/A/M/000", "Tunis");
        var facture = await Factures().CreerDirecteAsync(client, new[] { (article, 1) });
        Db.ChangeTracker.Clear();
        await ParametresAsync("1234567A/A/M/000", " ");

        var (ok, erreur) = await Factures().ValiderAsync(facture.Id);

        Assert.False(ok);
        Assert.Equal(FactureService.MessageParametresNonRenseignes, erreur);
    }

    [Fact]
    public async Task Sans_matricule_fiscal_la_creation_d_un_avoir_est_refusee()
    {
        var (client, article) = await ClientEtArticleAsync();
        await ParametresAsync("1234567A/A/M/000", "Tunis");
        var facture = await Factures().CreerDirecteAsync(client, new[] { (article, 2) });
        var (ok, erreur) = await Factures().ValiderAsync(facture.Id);
        Assert.True(ok, erreur);
        Db.ChangeTracker.Clear();
        var ligne = (await Db.LignesFacture.AsNoTracking().SingleAsync(l => l.FactureId == facture.Id)).Id;
        await ParametresAsync("", "Tunis");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new AvoirService(Db, new NumerotationSqlite(Db)).CreerAsync(facture.Id, "Retour", new[] { (ligne, 1, false) }));

        Assert.Equal(FactureService.MessageParametresNonRenseignes, ex.Message);
    }

    [Fact]
    public async Task L_accueil_signale_des_parametres_incomplets()
    {
        await ParametresAsync("1234567A/A/M/000", null);
        var page = new GestionCommerciale.Pages.IndexModel(Db);
        await page.OnGetAsync();
        Assert.True(page.ParametresNonRenseignes);

        await ParametresAsync("1234567A/A/M/000", "Tunis");
        page = new GestionCommerciale.Pages.IndexModel(Db);
        await page.OnGetAsync();
        Assert.False(page.ParametresNonRenseignes);
    }
}
