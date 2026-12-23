using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>S40 : une commande prise à distance suit les mêmes règles qu'au bureau (prix du serveur, stock, plafond).</summary>
public sealed class TerrainPortailS40Tests : ArticleTestBase
{
    private CommandeDistanceService Service() => new(Db, new TarifService(Db), new NumerotationSqlite(Db), new Securite.Journal(Db, new HttpContextAccessor()));

    private async Task<(Client Client, Article Article)> PreparerAsync(decimal remise = 0, decimal plafond = 0, ControlePlafond controle = ControlePlafond.Alerte)
    {
        Db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "Société test", MatriculeFiscale = "MF-TEST", Adresse = "Adresse", ControlePlafondCredit = controle });
        var client = new Client { Code = "CLI-T", Nom = "Revendeur", RemiseDefaut = remise, PlafondCredit = plafond };
        var article = new Article { Reference = "T-1", Libelle = "Article terrain", Quantite = 10, StockMin = 3, PrixVenteHT = 10m, TauxTVA = 19m, PiecesParCarton = 6 };
        Db.Clients.Add(client); Db.Articles.Add(article);
        Db.Articles.Add(new Article { Reference = "T-0", Libelle = "Article épuisé", Quantite = 0, PrixVenteHT = 1m, TauxTVA = 19m });
        Db.Articles.Add(new Article { Reference = "T-X", Libelle = "Article inactif", Quantite = 5, PrixVenteHT = 1m, TauxTVA = 19m, EstActif = false });
        await Db.SaveChangesAsync();
        return (client, article);
    }

    [Fact]
    public async Task La_commande_est_au_prix_du_serveur_avec_la_remise_du_client_et_arrive_en_attente()
    {
        var (client, article) = await PreparerAsync(remise: 10m);
        var r = await Service().CreerAsync(client.Id, new[] { new LigneDistance(article.ID, 2), new LigneDistance(article.ID, 1), new LigneDistance(article.ID + 999, 0) }, " vite ", OrigineCommande.Portail);
        Assert.Null(r.Erreur);
        Db.ChangeTracker.Clear();
        var c = await Db.CommandesClient.Include(x => x.LignesCommande).SingleAsync();
        var l = Assert.Single(c.LignesCommande);                       // lignes du même article regroupées
        Assert.Equal((3, 10m, 10m), (l.Quantite, l.PrixUnitaire, c.TauxRemiseGlobale));
        Assert.Equal((StatutCommande.EnAttente, OrigineCommande.Portail, "Commande du portail client : vite"), (c.Statut, c.Origine, c.Commentaire));
        Assert.Equal(27m, c.MontantHT);
        Assert.Contains(await Db.Journal.Select(j => j.Action).ToListAsync(), a => a == "Commande portail");
    }

    [Fact]
    public async Task Stock_insuffisant_article_inactif_ou_panier_vide_sont_refuses()
    {
        var (client, article) = await PreparerAsync();
        var inactif = await Db.Articles.SingleAsync(a => a.Reference == "T-X");
        Assert.Contains("Quantité non disponible", (await Service().CreerAsync(client.Id, new[] { new LigneDistance(article.ID, 11) }, null, OrigineCommande.Terrain)).Erreur);
        Assert.Contains("plus proposé", (await Service().CreerAsync(client.Id, new[] { new LigneDistance(inactif.ID, 1) }, null, OrigineCommande.Terrain)).Erreur);
        Assert.Contains("au moins un article", (await Service().CreerAsync(client.Id, new[] { new LigneDistance(article.ID, 0) }, null, OrigineCommande.Terrain)).Erreur);
        Assert.Contains("positives", (await Service().CreerAsync(client.Id, new[] { new LigneDistance(article.ID, -2) }, null, OrigineCommande.Terrain)).Erreur);
        Assert.Equal(0, await Db.CommandesClient.CountAsync());
    }

    [Fact]
    public async Task Le_plafond_bloquant_refuse_la_commande_a_distance()
    {
        var (client, article) = await PreparerAsync(plafond: 20m, controle: ControlePlafond.Blocage);
        var r = await Service().CreerAsync(client.Id, new[] { new LigneDistance(article.ID, 5) }, null, OrigineCommande.Portail);
        Assert.Contains("plafond", r.Erreur);
        Assert.Equal(0, await Db.CommandesClient.CountAsync());
    }

    [Fact]
    public async Task Le_catalogue_ne_montre_que_les_articles_actifs_avec_une_disponibilite_indicative()
    {
        var (client, _) = await PreparerAsync();
        var cat = await Service().CatalogueAsync(client.Id);
        Assert.Equal(new[] { "T-0:Sur commande", "T-1:En stock" }, cat.Select(a => $"{a.Reference}:{a.Disponibilite}").OrderBy(s => s));
        Assert.Equal(6, cat.Single(a => a.Reference == "T-1").PiecesParCarton);
    }
}
