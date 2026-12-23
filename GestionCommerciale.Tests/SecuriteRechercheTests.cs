using System.Net;
using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Securite;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S32 : recherche globale limitée à ce que le profil peut ouvrir ; un résultat exact ouvre la fiche ; liste de saisie rapide.</summary>
public sealed partial class SecuriteTests
{
    private async Task<(int Client, int Article)> DonneesRechercheAsync()
    {
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var c = new Client { Code = "CLI-RCH", Nom = "Zéphyr Distribution", MatriculeFiscale = "7654321/B/A/M/000", ModeFacturation = ModeFacturation.Passager };
        var a = new Article { Reference = "RCH-0042", Libelle = "Zéphyr câble", CodeBarre = "6191234567890", Quantite = 3, PrixVenteHT = 1m, TauxTVA = 19m };
        var inactif = new Article { Reference = "RCH-0043", Libelle = "Zéphyr ancien", Quantite = 0, PrixVenteHT = 1m, TauxTVA = 19m, EstActif = false };
        db.AddRange(c, a, inactif);
        await db.SaveChangesAsync();
        return (c.Id, a.ID);
    }

    [Fact]
    public async Task S32_la_recherche_ne_montre_que_ce_que_le_profil_peut_ouvrir()
    {
        var (client, article) = await DonneesRechercheAsync();

        var vente = await ConnecteAsync("vente-recherche@test.tn", Roles.Vente);
        var page = WebUtility.HtmlDecode(await vente.GetStringAsync("/Recherche?q=zéphyr"));
        Assert.Contains("Zéphyr Distribution", page);
        Assert.DoesNotContain("RCH-0042", page);
        Assert.Contains("id=\"recherche-globale\"", page);

        var stock = await ConnecteAsync("stock-recherche@test.tn", Roles.Stock);
        page = WebUtility.HtmlDecode(await stock.GetStringAsync("/Recherche?q=zéphyr"));
        Assert.Contains("RCH-0042", page);
        Assert.DoesNotContain("Zéphyr Distribution", page);
    }

    [Fact]
    public async Task S32_un_code_barres_ou_un_code_client_exact_ouvre_directement_la_fiche()
    {
        var (client, article) = await DonneesRechercheAsync();
        var admin = await ConnecteAsync("admin-recherche@test.tn", Roles.Admin);

        var r = await admin.GetAsync("/Recherche?q=6191234567890");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal($"/Articles/Details/{article}", r.Headers.Location!.ToString());

        r = await admin.GetAsync("/Recherche?q=cli-rch");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal($"/clients/details/{client}", r.Headers.Location!.ToString());

        Assert.Contains("Aucun résultat", WebUtility.HtmlDecode(await admin.GetStringAsync("/Recherche?q=introuvable-xyz")));
    }

    [Fact]
    public async Task S32_la_liste_de_saisie_rapide_ne_contient_que_les_articles_actifs()
    {
        await DonneesRechercheAsync();
        var vente = await ConnecteAsync("vente-rapide@test.tn", Roles.Vente);
        var json = await vente.GetStringAsync("/Recherche?handler=Articles");
        Assert.Contains("\"r\":\"RCH-0042\"", json);
        Assert.Contains("\"c\":\"6191234567890\"", json);
        Assert.DoesNotContain("RCH-0043", json);

        var anonyme = _app.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.Redirect, (await anonyme.GetAsync("/Recherche?handler=Articles")).StatusCode);
    }
}
