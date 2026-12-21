using System.Text.Json;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using GestionCommerciale.Services.Interface;
using GestionCommerciale.ViewModel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using CreerCc = GestionCommerciale.Pages.Commande_Client.CreateModel;
using CreerCf = GestionCommerciale.Pages.Commande_Fournisseur.CreateModel;
using CreerBr = GestionCommerciale.Pages.GoodsReceipt.CreateModel;

namespace GestionCommerciale.Tests;

/// <summary>
/// Plan a), lot 2 : les commandes client, les commandes fournisseur et les bons de réception se numérotent par le service unique
/// (INumerotationService), à l'ENREGISTREMENT seulement (jamais à l'ouverture du formulaire), dans une transaction (annulée avec elle :
/// aucun numéro consommé si l'enregistrement échoue), au format TYPE-AAAA-NNNNN. Le numéro posté par le navigateur est ignoré.
/// Sous SQLite : un service de test incrémente une VRAIE ligne de SequencesDocument dans la transaction courante (par SQL direct, sans
/// SaveChanges) ; le vrai service (INSERT … ON CONFLICT) est prouvé sur PostgreSQL dans PostgresNumerotationDocumentsTests.
/// </summary>
public class NumerotationDocumentsTests : ArticleTestBase
{
    private sealed class FauxTempData : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }


    private static (PageContext Contexte, TempDataDictionary Temp) Contexte()
    {
        var http = new DefaultHttpContext();
        var action = new ActionContext(http, new RouteData(), new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor());
        return (new PageContext(action), new TempDataDictionary(http, new FauxTempData()));
    }

    private async Task<int?> CompteurAsync(string type, int exercice)
    {
        Db.ChangeTracker.Clear();
        return (await Db.SequencesDocument.AsNoTracking().FirstOrDefaultAsync(s => s.TypeDocument == type && s.Exercice == exercice))?.DernierNumero;
    }

    private static int Annee => DateTime.Today.Year;

    // ------------------------------------------------------------------ commande client

    private async Task<(int ClientId, int ArticleId)> ClientEtArticleAsync()
    {
        var client = new Client { Code = "CLI-" + Guid.NewGuid().ToString("N")[..8], Nom = "Client test" };
        Db.Clients.Add(client);
        await Db.SaveChangesAsync();
        var article = await InsererAsync("NUM-" + Guid.NewGuid().ToString("N")[..8], stock: 50);
        Db.ChangeTracker.Clear();
        return (client.Id, article.ID);
    }

    private CreerCc PageCc(int clientId, int articleId, NumerotationSqlite numerotation, string numeroPoste = "")
    {
        var (contexte, temp) = Contexte();
        return new CreerCc(Db, NullLogger<CreerCc>.Instance, numerotation)
        {
            PageContext = contexte, TempData = temp,
            LignesJson = JsonSerializer.Serialize(new[] { new { articleId, quantite = 2, prixUnitaire = 1m } }),
            CommandeClient = new CommandeClient { ClientId = clientId, DateCommande = DateTime.Today, NumeroCommande = numeroPoste }
        };
    }

    [Fact]
    public async Task Une_commande_client_prend_son_numero_du_service_a_l_enregistrement_au_format_CC_AAAA_NNNNN()
    {
        var (client, article) = await ClientEtArticleAsync();
        var numerotation = new NumerotationSqlite(Db);

        Assert.IsType<RedirectToPageResult>(await PageCc(client, article, numerotation).OnPostAsync());
        Assert.IsType<RedirectToPageResult>(await PageCc(client, article, numerotation).OnPostAsync());

        Db.ChangeTracker.Clear();
        var numeros = await Db.CommandesClient.AsNoTracking().OrderBy(c => c.Id).Select(c => c.NumeroCommande).ToListAsync();
        Assert.Equal(new[] { $"CC-{Annee}-00001", $"CC-{Annee}-00002" }, numeros);
        Assert.Equal(2, await CompteurAsync("CC", Annee));
        Assert.All(numerotation.Appels, a => Assert.Equal(("CC", DateTime.Today), a));
    }

    [Fact]
    public async Task Le_numero_poste_par_le_navigateur_pour_une_commande_client_est_ignore()
    {
        var (client, article) = await ClientEtArticleAsync();

        var page = PageCc(client, article, new NumerotationSqlite(Db), numeroPoste: "CC-FORGE-99999");
        Assert.IsType<RedirectToPageResult>(await page.OnPostAsync());

        Db.ChangeTracker.Clear();
        Assert.Equal($"CC-{Annee}-00001", (await Db.CommandesClient.AsNoTracking().SingleAsync()).NumeroCommande);
    }

    [Fact]
    public async Task L_ouverture_du_formulaire_de_commande_client_ne_consomme_aucun_numero()
    {
        var numerotation = new NumerotationSqlite(Db);
        var (contexte, temp) = Contexte();
        var page = new CreerCc(Db, NullLogger<CreerCc>.Instance, numerotation) { PageContext = contexte, TempData = temp };

        await page.OnGetAsync();

        Assert.Empty(numerotation.Appels);
        Assert.Null(await CompteurAsync("CC", Annee));
        Assert.True(string.IsNullOrEmpty(page.CommandeClient.NumeroCommande));          // « attribué à l'enregistrement »
    }

    [Fact]
    public async Task Un_refus_de_validation_de_commande_client_ne_consomme_aucun_numero()
    {
        var (client, article) = await ClientEtArticleAsync();
        var numerotation = new NumerotationSqlite(Db);
        var page = PageCc(client, article, numerotation);
        page.LignesJson = "[]";                                                          // aucune ligne : refusée

        Assert.IsType<PageResult>(await page.OnPostAsync());

        Assert.Empty(numerotation.Appels);
        Assert.Null(await CompteurAsync("CC", Annee));
    }

    [Fact]
    public async Task Un_echec_d_enregistrement_de_commande_client_ne_consomme_aucun_numero()
    {
        var (client, article) = await ClientEtArticleAsync();
        var numerotation = new NumerotationSqlite(Db);
        Interception.Action = () => throw new InvalidOperationException("panne simulée à l'enregistrement");

        var resultat = await PageCc(client, article, numerotation).OnPostAsync();

        Interception.Action = null;
        Assert.IsType<PageResult>(resultat);                                             // erreur affichée, pas de redirection
        Assert.Single(numerotation.Appels);                                              // le numéro a bien été demandé...
        Assert.Null(await CompteurAsync("CC", Annee));                                   // ...mais annulé avec la transaction : pas de trou
        Assert.Equal(0, await Db.CommandesClient.CountAsync());
    }

    // ------------------------------------------------------------------ commande fournisseur

    private async Task<(int FournisseurId, int ArticleId)> FournisseurEtArticleAsync()
    {
        var fournisseur = new Fournisseur { Nom = "Fournisseur " + Guid.NewGuid().ToString("N")[..5] };
        Db.Fournisseurs.Add(fournisseur);
        await Db.SaveChangesAsync();
        var article = await InsererAsync("CF-" + Guid.NewGuid().ToString("N")[..8], stock: 5);
        Db.ChangeTracker.Clear();
        return (fournisseur.Id, article.ID);
    }

    private CreerCf PageCf(int fournisseurId, int articleId, NumerotationSqlite numerotation, string numeroPoste = "")
    {
        var (contexte, temp) = Contexte();
        return new CreerCf(Db, numerotation)
        {
            PageContext = contexte, TempData = temp,
            CommandeFournisseur = new CommandeFournisseur { FournisseurId = fournisseurId, DateCommande = DateTime.Today, NumeroCommande = numeroPoste },
            LignesCommande = new List<LigneCommandeFournisseurViewModel>
            {
                new() { ArticleId = articleId, NomArticle = "Article", Quantite = 3, PrixUnitaire = 2m, MontantLigne = 6m }
            }
        };
    }

    [Fact]
    public async Task Une_commande_fournisseur_prend_son_numero_du_service_a_l_enregistrement_au_format_CF_AAAA_NNNNN()
    {
        var (fournisseur, article) = await FournisseurEtArticleAsync();
        var numerotation = new NumerotationSqlite(Db);

        Assert.IsType<RedirectToPageResult>(await PageCf(fournisseur, article, numerotation).OnPostAsync());
        Assert.IsType<RedirectToPageResult>(await PageCf(fournisseur, article, numerotation, numeroPoste: "CF-FORGE").OnPostAsync());

        Db.ChangeTracker.Clear();
        var numeros = await Db.CommandesFournisseur.AsNoTracking().OrderBy(c => c.Id).Select(c => c.NumeroCommande).ToListAsync();
        Assert.Equal(new[] { $"CF-{Annee}-00001", $"CF-{Annee}-00002" }, numeros);       // le numéro posté est ignoré ; plus de numéro fondé sur l'Id
        Assert.Equal(2, await CompteurAsync("CF", Annee));
    }

    [Fact]
    public async Task L_ouverture_du_formulaire_de_commande_fournisseur_ne_consomme_aucun_numero()
    {
        var numerotation = new NumerotationSqlite(Db);
        var (contexte, temp) = Contexte();
        var page = new CreerCf(Db, numerotation) { PageContext = contexte, TempData = temp };

        await page.OnGetAsync();

        Assert.Empty(numerotation.Appels);
        Assert.Null(await CompteurAsync("CF", Annee));
        Assert.True(string.IsNullOrEmpty(page.CommandeFournisseur.NumeroCommande));
    }

    [Fact]
    public async Task Un_echec_d_enregistrement_de_commande_fournisseur_ne_consomme_aucun_numero()
    {
        var (fournisseur, article) = await FournisseurEtArticleAsync();
        var numerotation = new NumerotationSqlite(Db);
        Interception.Action = () => throw new InvalidOperationException("panne simulée à l'enregistrement");

        await Assert.ThrowsAsync<InvalidOperationException>(() => PageCf(fournisseur, article, numerotation).OnPostAsync());

        Interception.Action = null;
        Assert.Null(await CompteurAsync("CF", Annee));                                   // transaction annulée avec le numéro
        Assert.Equal(0, await Db.CommandesFournisseur.CountAsync());
    }

    // ------------------------------------------------------------------ bon de réception

    private async Task<(int FournisseurId, int CommandeId, int ArticleId)> CommandeFournisseurExistanteAsync()
    {
        var (fournisseur, article) = await FournisseurEtArticleAsync();
        var commande = new CommandeFournisseur { NumeroCommande = "CF-TEST-" + Guid.NewGuid().ToString("N")[..5], FournisseurId = fournisseur, Statut = StatutCommande.Confirmee };
        commande.LignesCommande.Add(new LigneCommandeFournisseur { ArticleId = article, Quantite = 10, PrixUnitaire = 2m, MontantLigne = 20m });
        Db.CommandesFournisseur.Add(commande);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return (fournisseur, commande.Id, article);
    }

    private CreerBr PageBr(int fournisseurId, int commandeId, int articleId, NumerotationSqlite numerotation)
    {
        var (contexte, temp) = Contexte();
        return new CreerBr(Db, NullLogger<CreerBr>.Instance, new RetenueSourceService(Db), numerotation)
        {
            PageContext = contexte, TempData = temp,
            Input = new CreerBr.InputModel
            {
                FournisseurId = fournisseurId, CommandeFournisseurId = commandeId, DateReception = DateTime.Today,
                LignesJson = JsonSerializer.Serialize(new[] { new { articleId, quantite = 4, prixUnitaire = 2m, tauxTVA = 19m } })
            }
        };
    }

    [Fact]
    public async Task Un_bon_de_reception_prend_son_numero_du_service_a_l_enregistrement_au_format_BR_AAAA_NNNNN()
    {
        var (fournisseur, commande, article) = await CommandeFournisseurExistanteAsync();
        var numerotation = new NumerotationSqlite(Db);

        var resultat = await PageBr(fournisseur, commande, article, numerotation).OnPostAsync("save");

        Assert.IsType<RedirectToPageResult>(resultat);
        Db.ChangeTracker.Clear();
        Assert.Equal($"BR-{Annee}-00001", (await Db.BonsReception.AsNoTracking().SingleAsync()).NumeroInterne);
        Assert.Equal(1, await CompteurAsync("BR", Annee));
    }

    [Fact]
    public async Task Un_echec_d_enregistrement_de_bon_de_reception_ne_consomme_aucun_numero()
    {
        var (fournisseur, commande, article) = await CommandeFournisseurExistanteAsync();
        var numerotation = new NumerotationSqlite(Db);
        Interception.Action = () => throw new DbUpdateException("panne simulée à l'enregistrement");

        var resultat = await PageBr(fournisseur, commande, article, numerotation).OnPostAsync("save");

        Interception.Action = null;
        Assert.IsType<PageResult>(resultat);
        Assert.Single(numerotation.Appels);
        Assert.Null(await CompteurAsync("BR", Annee));
        Assert.Equal(0, await Db.BonsReception.CountAsync());
    }

    [Fact]
    public void La_page_de_bon_de_reception_ne_depend_que_de_services_enregistres_dans_Program_cs()
    {
        // Constaté le 2026-12-15 (HTTP 500) : la page demandait la classe concrète RetenueSourceService alors que seule l'interface
        // IRetenueSourceService est enregistrée : « Unable to resolve service for type ... CreateModel ». Chaque paramètre du
        // constructeur doit être une interface (ou un type enregistré) : ici on vérifie que le type concret n'est plus demandé.
        var parametres = typeof(CreerBr).GetConstructors().Single().GetParameters().Select(p => p.ParameterType).ToArray();

        Assert.DoesNotContain(typeof(RetenueSourceService), parametres);
        Assert.Contains(typeof(IRetenueSourceService), parametres);
        Assert.Contains(typeof(INumerotationService), parametres);
    }

    // ------------------------------------------------------------------ vues : « attribué à l'enregistrement »

    private static string Vue(string chemin)
    {
        var dossier = AppContext.BaseDirectory;
        while (dossier != null && !File.Exists(Path.Combine(dossier, "GestionCommerciale.sln"))) dossier = Path.GetDirectoryName(dossier);
        return File.ReadAllText(Path.Combine(dossier!, "GestionCommerciale", "Pages", chemin));
    }

    [Theory]
    [InlineData("Commande_Client/Create.cshtml", "CommandeClient.NumeroCommande")]
    [InlineData("Commande_Fournisseur/Create.cshtml", "CommandeFournisseur.NumeroCommande")]
    public void Les_formulaires_n_affichent_plus_de_numero_provisoire_mais_une_mention_claire(string vue, string champ)
    {
        var html = Vue(vue);

        Assert.DoesNotContain($"asp-for=\"{champ}\" class=\"form-control\" readonly", html);   // plus de champ lié au numéro
        Assert.Contains("Attribué à l'enregistrement", html);
    }
}
