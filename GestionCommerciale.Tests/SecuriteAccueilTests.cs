using System.Net;
using GestionCommerciale.Securite;

namespace GestionCommerciale.Tests;

public sealed partial class SecuriteTests
{
    [Theory]
    [InlineData(Roles.Vente, new[] { "/Commande_Client", "/BonsLivraison", "/Factures" }, new[] { "/Fournisseurs", "/GoodsReceipt", "/Commande_Fournisseur" })]
    [InlineData(Roles.Stock, new[] { "/Fournisseurs", "/GoodsReceipt", "/Commande_Fournisseur" }, new[] { "/Commande_Client", "/BonsLivraison", "/Factures" })]
    public async Task S24_l_accueil_ne_propose_que_les_modules_autorises(string role, string[] visibles, string[] caches)
    {
        // Constaté au parcours final : un vendeur voyait les tuiles Fournisseurs et Réceptions et tombait sur « Accès refusé ».
        var client = await ConnecteAsync($"accueil-{role.ToLowerInvariant()}@test.tn", role);
        var html = await client.GetStringAsync("/");
        var accueil = html[html.IndexOf("home-stats", StringComparison.Ordinal)..];
        foreach (var v in visibles) Assert.Contains($"href=\"{v}\"", accueil);
        foreach (var c in caches) Assert.DoesNotContain($"href=\"{c}\"", accueil);
        foreach (var v in visibles) Assert.NotEqual(HttpStatusCode.Redirect, (await client.GetAsync(v)).StatusCode);
    }

    [Fact]
    public async Task S24_la_tuile_commandes_d_achat_mene_aux_commandes_fournisseur()
    {
        var client = await ConnecteAsync("accueil-admin@test.tn", Roles.Admin);
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/"));
        var tuile = html.IndexOf("Créer et suivre les commandes d'achat", StringComparison.Ordinal);
        Assert.True(tuile > 0);
        var debut = html.LastIndexOf("<a ", tuile, StringComparison.Ordinal);
        Assert.Contains("href=\"/Commande_Fournisseur\"", html[debut..tuile]);
    }
    [Theory]
    [InlineData(Roles.Vente, new[] { "/Devis", "/Commande_Client", "/BonsLivraison", "/Factures", "/Clients" }, new[] { "/Fournisseurs", "/Articles", "/Utilisateurs", "/Parametres" })]
    [InlineData(Roles.Stock, new[] { "/Fournisseurs", "/Articles", "/GoodsReceipt", "/Stock/Reapprovisionnement" }, new[] { "/Devis", "/Commande_Client", "/Factures", "/Utilisateurs" })]
    [InlineData(Roles.Admin, new[] { "/Commande_Client", "/Fournisseurs", "/Utilisateurs", "/Journal", "/Import" }, new string[0])]
    public async Task S26_le_menu_lateral_ne_propose_que_les_pages_autorisees(string role, string[] visibles, string[] caches)
    {
        var client = await ConnecteAsync($"menu-{role.ToLowerInvariant()}@test.tn", role);
        var html = await client.GetStringAsync("/Rapports");
        var menu = html[html.IndexOf("app-sidebar", StringComparison.Ordinal)..html.IndexOf("app-compte", StringComparison.Ordinal)];
        foreach (var v in visibles) Assert.Contains($"href=\"{v}\"", menu);
        foreach (var c in caches) Assert.DoesNotContain($"href=\"{c}\"", menu);
        Assert.Contains("aria-current=\"page\"", menu);                       // la page courante (Rapports) est signalée
    }
}
