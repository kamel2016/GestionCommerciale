using System.Net;
using System.Text.RegularExpressions;
using GestionCommerciale.Securite;

namespace GestionCommerciale.Tests;

/// <summary>S28 : page d'envoi par e-mail, par l'application réelle (aucun serveur d'envoi configuré dans les tests).</summary>
public sealed partial class SecuriteTests
{
    [Fact]
    public async Task S28_sans_reglages_la_page_d_envoi_explique_quoi_faire_et_ne_peut_pas_envoyer()
    {
        var (client, article) = await DonneesDevisAsync();
        var c = await ConnecteAsync("vente-courriel@test.tn", Roles.Vente);
        var r = await EnvoyerAsync(c, "/Devis/Create", new()
        {
            ["Saisie.EstProspect"] = "false", ["Saisie.ClientId"] = client.ToString(),
            ["Saisie.DateDevis"] = DateTime.Today.ToString("yyyy-MM-dd"), ["Saisie.DateValidite"] = DateTime.Today.AddDays(30).ToString("yyyy-MM-dd"),
            ["Saisie.Lignes[0].ArticleId"] = article.ToString(), ["Saisie.Lignes[0].Quantite"] = "1", ["Saisie.Lignes[0].PrixUnitaireHT"] = "20", ["Saisie.Lignes[0].TauxRemise"] = "0",
        });
        var id = Regex.Match(r.Headers.Location!.ToString(), @"/Devis/Details/(\d+)").Groups[1].Value;

        var fiche = await c.GetStringAsync($"/Devis/Details/{id}");
        Assert.Contains($"href=\"/Courriel/Envoyer/Devis/{id}\"", fiche);

        var page = WebUtility.HtmlDecode(await c.GetStringAsync($"/Courriel/Envoyer/Devis/{id}"));
        Assert.Contains("pas encore configuré", page);
        Assert.Contains($"Devis-DEV-{DateTime.Today.Year}-00001.pdf", page);

        r = await EnvoyerAsync(c, $"/Courriel/Envoyer/Devis/{id}", new() { ["A"] = "client@exemple.tn", ["Objet"] = "Devis", ["Texte"] = "Bonjour" });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("pas configuré", WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task S28_le_profil_Stock_n_ouvre_pas_la_page_d_envoi()
    {
        var c = await ConnecteAsync("stock-courriel@test.tn", Roles.Stock);
        var r = await c.GetAsync("/Courriel/Envoyer/Facture/1");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Contains("AccesRefuse", r.Headers.Location!.ToString());
    }
}
