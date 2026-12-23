using System.Security.Claims;
using System.Text.Json;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using CreerCommande = GestionCommerciale.Pages.Commande_Client.CreateModel;

namespace GestionCommerciale.Tests;

/// <summary>S34 : prix proposé (grille, prix dégressifs), remise du client, remise maximale d'un vendeur.</summary>
public class TarifServiceTests : ArticleTestBase
{
    private sealed class FauxTempData : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    private async Task<ParametresSociete> ParametresAsync(bool grilles = false, bool degressifs = false, bool remiseClient = true, decimal remiseMax = 100m)
    {
        var p = await Db.ParametresSociete.FirstOrDefaultAsync();
        if (p == null)
        {
            p = new ParametresSociete { RaisonSociale = "Test", MatriculeFiscale = "1234567/A/B/M/000", Adresse = "Tunis" };
            Db.ParametresSociete.Add(p);
        }
        p.GrillesTarifairesActives = grilles; p.PrixDegressifsActifs = degressifs; p.RemiseClientAutomatique = remiseClient; p.RemiseMaximaleVendeur = remiseMax;
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return p;
    }

    private async Task<(int Client, int A, int B, int Grille)> DonneesAsync(ModeFacturation mode = ModeFacturation.EnCompte)
    {
        var grille = new GrilleTarifaire { Nom = "Revendeurs", RemisePourcent = 10m };
        var a = new Article { Reference = "TAR-A", Libelle = "Article A", Quantite = 500, PrixVenteHT = 10m, TauxTVA = 19m };
        var b = new Article { Reference = "TAR-B", Libelle = "Article B", Quantite = 500, PrixVenteHT = 20m, TauxTVA = 7m };
        Db.AddRange(grille, a, b);
        await Db.SaveChangesAsync();
        var c = new Client { Code = "CLI-TAR", Nom = "Revendeur Sfax", ModeFacturation = mode, RemiseDefaut = 5m, GrilleTarifaireId = grille.Id };
        Db.Clients.Add(c);
        Db.PrixGrilles.Add(new PrixGrille { GrilleTarifaireId = grille.Id, ArticleId = a.ID, PrixHT = 8.5m });
        Db.PrixDegressifs.AddRange(
            new PrixDegressif { ArticleId = a.ID, QuantiteMin = 10, PrixHT = 9m },     // au-dessus du prix de grille (8,500) : sans effet pour ce client
            new PrixDegressif { ArticleId = a.ID, QuantiteMin = 50, PrixHT = 8m },
            new PrixDegressif { ArticleId = b.ID, QuantiteMin = 10, PrixHT = 17m });
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return (c.Id, a.ID, b.ID, grille.Id);
    }

    [Fact]
    public async Task Sans_reglage_le_prix_est_le_prix_de_vente_et_la_remise_du_client_est_proposee()
    {
        await ParametresAsync();
        var (client, a, b, _) = await DonneesAsync();
        var t = await new TarifService(Db).TarifAsync(client);
        Assert.Equal(5m, t.Remise);
        Assert.Equal(10m, TarifService.Prix(t, a, 100).PrixHT);
        Assert.Equal("Prix de vente", TarifService.Prix(t, b, 1).Origine);
    }

    [Fact]
    public async Task La_grille_donne_son_prix_propre_sinon_sa_remise()
    {
        await ParametresAsync(grilles: true);
        var (client, a, b, _) = await DonneesAsync();
        var t = await new TarifService(Db).TarifAsync(client);
        Assert.Equal(8.5m, TarifService.Prix(t, a, 1).PrixHT);
        var pb = TarifService.Prix(t, b, 1);
        Assert.Equal(18m, pb.PrixHT);                               // 20 − 10 %
        Assert.Equal("Grille « Revendeurs » (−10 %)", pb.Origine);
    }

    [Fact]
    public async Task Une_grille_desactivee_ou_un_prospect_paient_le_prix_de_vente()
    {
        await ParametresAsync(grilles: true);
        var (client, a, _, grille) = await DonneesAsync();
        Assert.Equal(10m, TarifService.Prix(await new TarifService(Db).TarifAsync(null), a, 1).PrixHT);
        var g = await Db.GrillesTarifaires.SingleAsync(x => x.Id == grille);
        g.EstActive = false;
        await Db.SaveChangesAsync();
        Assert.Equal(10m, TarifService.Prix(await new TarifService(Db).TarifAsync(client), a, 1).PrixHT);
    }

    [Fact]
    public async Task Le_palier_atteint_s_applique_seulement_s_il_est_plus_bas()
    {
        await ParametresAsync(grilles: true, degressifs: true);
        var (client, a, b, _) = await DonneesAsync();
        var t = await new TarifService(Db).TarifAsync(client);
        Assert.Equal(8.5m, TarifService.Prix(t, a, 10).PrixHT);     // palier 9,000 > prix de grille 8,500
        var p = TarifService.Prix(t, a, 60);
        Assert.Equal(8m, p.PrixHT);
        Assert.Equal("Prix dégressif dès 50 pièces", p.Origine);
        Assert.Equal(18m, TarifService.Prix(t, b, 9).PrixHT);
        Assert.Equal(17m, TarifService.Prix(t, b, 10).PrixHT);

        var sansClient = await new TarifService(Db).TarifAsync(null);
        Assert.Equal(9m, TarifService.Prix(sansClient, a, 10).PrixHT);
    }

    [Fact]
    public async Task Reglages_coupes_ni_grille_ni_palier_ni_remise_client()
    {
        await ParametresAsync(grilles: false, degressifs: false, remiseClient: false);
        var (client, a, _, _) = await DonneesAsync();
        var t = await new TarifService(Db).TarifAsync(client);
        Assert.Equal(0m, t.Remise);
        Assert.Equal(10m, TarifService.Prix(t, a, 100).PrixHT);
    }

    [Fact]
    public void La_remise_d_un_vendeur_est_plafonnee_pas_celle_d_un_administrateur()
    {
        var p = new ParametresSociete { RemiseMaximaleVendeur = 7.5m };
        Assert.Null(TarifService.ControlerRemise(7.5m, false, p));
        Assert.Equal("La remise de 8 % dépasse la remise maximale autorisée (7,5 %). Demandez à un administrateur.", TarifService.ControlerRemise(8m, false, p));
        Assert.Null(TarifService.ControlerRemise(30m, true, p));
        Assert.NotNull(TarifService.ControlerRemise(101m, true, p));
    }

    [Fact]
    public async Task La_facture_directe_reprend_le_tarif_et_la_remise_du_client()
    {
        await ParametresAsync(grilles: true, degressifs: true);
        var (client, a, b, _) = await DonneesAsync(ModeFacturation.Passager);
        var f = await new FactureService(Db, new NumerotationSqlite(Db)).CreerDirecteAsync(client, new[] { (a, 60), (b, 2) });
        Assert.Equal(5m, f.RemiseGlobalePourcent);
        Assert.Equal(8m, f.Lignes.Single(l => l.ArticleId == a).PrixUnitaireHt);
        Assert.Equal(18m, f.Lignes.Single(l => l.ArticleId == b).PrixUnitaireHt);
    }

    private CreerCommande Page(int client, decimal? remise, bool admin, params (int ArticleId, int Quantite)[] lignes)
    {
        var http = new DefaultHttpContext();
        if (admin) http.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.Role, Securite.Roles.Admin) }, "test"));
        var action = new ActionContext(http, new RouteData(), new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor());
        return new CreerCommande(Db, NullLogger<CreerCommande>.Instance, new NumerotationSqlite(Db), new TarifService(Db))
        {
            PageContext = new PageContext(action), TempData = new TempDataDictionary(http, new FauxTempData()),
            LignesJson = JsonSerializer.Serialize(lignes.Select(l => new { articleId = l.ArticleId, quantite = l.Quantite, prixUnitaire = 999m })),
            CommandeClient = new CommandeClient { ClientId = client, DateCommande = DateTime.Today },
            Remise = remise
        };
    }

    [Fact]
    public async Task La_commande_prend_le_tarif_du_client_et_sa_remise_quand_rien_n_est_saisi()
    {
        await ParametresAsync(grilles: true, degressifs: true);
        var (client, a, b, _) = await DonneesAsync();
        Assert.IsType<RedirectToPageResult>(await Page(client, null, false, (a, 60), (b, 1)).OnPostAsync());
        var c = await Db.CommandesClient.Include(x => x.LignesCommande).SingleAsync();
        Assert.Equal(5m, c.TauxRemiseGlobale);
        Assert.Equal(8m, c.LignesCommande.Single(l => l.ArticleId == a).PrixUnitaire);   // le prix posté (999) est ignoré
        Assert.Equal(18m, c.LignesCommande.Single(l => l.ArticleId == b).PrixUnitaire);
        Assert.Equal(498m, c.MontantHTBrut);                                              // 60 × 8 + 18
        Assert.Equal(24.9m, c.MontantRemiseGlobale);
    }

    [Fact]
    public async Task Un_vendeur_ne_depasse_pas_la_remise_maximale_mais_garde_celle_du_client()
    {
        await ParametresAsync(remiseMax: 3m);
        var (client, a, _, _) = await DonneesAsync();

        var refusee = Page(client, 10m, false, (a, 1));
        Assert.IsType<PageResult>(await refusee.OnPostAsync());
        Assert.Contains("dépasse la remise maximale", refusee.ModelState["Remise"]!.Errors[0].ErrorMessage);

        Assert.IsType<RedirectToPageResult>(await Page(client, 5m, false, (a, 1)).OnPostAsync());   // remise accordée au client (5 %) : acceptée
        Assert.IsType<RedirectToPageResult>(await Page(client, 10m, true, (a, 1)).OnPostAsync());   // administrateur
        Assert.Equal(2, await Db.CommandesClient.CountAsync());
    }
}
