using System.Net;
using System.Text.RegularExpressions;
using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Securite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S27 : pages des devis, par l'application réelle (SQLite en mémoire).</summary>
public sealed partial class SecuriteTests
{
    private async Task<(int Client, int Article)> DonneesDevisAsync()
    {
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        if (!await db.ParametresSociete.AnyAsync())
            db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "Société test", MatriculeFiscale = "1234567/A/B/M/000", Adresse = "Tunis" });
        var client = new Client { Code = "CLI-DEV", Nom = "Client devis", ModeFacturation = ModeFacturation.EnCompte };
        var article = new Article { Reference = "ART-DEV", Libelle = "Article devis", Quantite = 5, PrixVenteHT = 20m, TauxTVA = 19m };
        db.Clients.Add(client); db.Articles.Add(article);
        await db.SaveChangesAsync();
        return (client.Id, article.ID);
    }

    [Fact]
    public async Task S27_le_profil_Stock_n_ouvre_pas_les_devis()
    {
        var c = await ConnecteAsync("stock-devis@test.tn", Roles.Stock);
        var r = await c.GetAsync("/Devis");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Contains("AccesRefuse", r.Headers.Location!.ToString());
    }

    [Fact]
    public async Task S27_un_vendeur_cree_envoie_fait_accepter_et_transforme_un_devis_en_commande()
    {
        var (client, article) = await DonneesDevisAsync();
        var c = await ConnecteAsync("vente-devis@test.tn", Roles.Vente);

        var r = await EnvoyerAsync(c, "/Devis/Create", new()
        {
            ["Saisie.EstProspect"] = "false",
            ["Saisie.ClientId"] = client.ToString(),
            ["Saisie.DateDevis"] = DateTime.Today.ToString("yyyy-MM-dd"),
            ["Saisie.DateValidite"] = DateTime.Today.AddDays(30).ToString("yyyy-MM-dd"),
            ["Saisie.Lignes[0].ArticleId"] = article.ToString(),
            ["Saisie.Lignes[0].Quantite"] = "10",                  // plus que le stock (5) : un devis ne vérifie pas le stock
            ["Saisie.Lignes[0].PrixUnitaireHT"] = "18,500",        // prix négocié, saisi à la française
            ["Saisie.Lignes[0].TauxRemise"] = "0",
        });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var fiche = r.Headers.Location!.ToString();
        var id = int.Parse(Regex.Match(fiche, @"/Devis/Details/(\d+)").Groups[1].Value);

        var html = WebUtility.HtmlDecode(await c.GetStringAsync(fiche));
        Assert.Contains($"DEV-{DateTime.Today.Year}-00001", html);
        Assert.Contains("220,150", html);                          // 185,000 HT + 35,150 TVA (19 % de l'article, pas du navigateur)

        foreach (var action in new[] { "Envoyer", "Accepter" })
            Assert.Equal(HttpStatusCode.Redirect, (await EnvoyerAsync(c, $"/Devis/Details/{id}?handler={action}", new(), fiche)).StatusCode);

        r = await EnvoyerAsync(c, $"/Devis/Details/{id}?handler=Transformer", new(), fiche);
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Contains("/Commande_Client/Details", r.Headers.Location!.ToString());
        var commande = WebUtility.HtmlDecode(await c.GetStringAsync(r.Headers.Location!.ToString()));
        Assert.Contains($"DEV-{DateTime.Today.Year}-00001", commande);     // lien vers le devis d'origine
        Assert.Contains("220,150", commande);

        var pdf = await c.GetAsync($"/Devis/Pdf/{id}");
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
    }

    [Fact]
    public async Task S27_un_devis_sans_destinataire_ou_sans_article_est_refuse_avec_un_message()
    {
        await DonneesDevisAsync();
        var c = await ConnecteAsync("vente-devis2@test.tn", Roles.Vente);

        var r = await EnvoyerAsync(c, "/Devis/Create", new()
        {
            ["Saisie.EstProspect"] = "true",
            ["Saisie.DateDevis"] = DateTime.Today.ToString("yyyy-MM-dd"),
            ["Saisie.DateValidite"] = DateTime.Today.AddDays(30).ToString("yyyy-MM-dd"),
        });

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var html = WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());
        Assert.Contains("Saisissez le nom du prospect.", html);
        Assert.Contains("Ajoutez au moins un article.", html);
    }
}
