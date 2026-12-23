using System.Net;
using GestionCommerciale.Securite;

namespace GestionCommerciale.Tests;

/// <summary>S38 : les tournées sont organisées par l'administration, les ventes et le stock ; un livreur ne voit que sa page.</summary>
public sealed partial class SecuriteTests
{
    [Fact]
    public async Task S38_un_livreur_arrive_sur_ses_livraisons_et_ne_voit_rien_d_autre()
    {
        await CreerCompteAsync("livreur-s38@test.tn", Roles.Livreur);
        var c = Client();
        var r = await EnvoyerAsync(c, "/Compte/Connexion", new() { ["Email"] = "livreur-s38@test.tn", ["MotDePasse"] = MotDePasse });
        Assert.Equal("/Chauffeur", r.Headers.Location!.ToString());
        Assert.Contains("Mes livraisons", WebUtility.HtmlDecode(await c.GetStringAsync("/Chauffeur")));
        foreach (var url in new[] { "/Livraisons", "/Livraisons/Livreurs", "/Factures", "/Clients", "/Articles", "/Stock/Depots" })
            Assert.Contains("AccesRefuse", (await c.GetAsync(url)).Headers.Location!.ToString());
    }

    [Fact]
    public async Task S38_les_tournees_sont_ouvertes_aux_ventes_et_au_stock()
    {
        var vente = await ConnecteAsync("vente-s38@test.tn", Roles.Vente);
        Assert.Contains("Tournées de livraison", WebUtility.HtmlDecode(await vente.GetStringAsync("/Livraisons")));
        Assert.Contains("Nouveau livreur", WebUtility.HtmlDecode(await vente.GetStringAsync("/Livraisons/Livreurs")));
        Assert.Contains("AccesRefuse", (await vente.GetAsync("/Chauffeur")).Headers.Location!.ToString());

        var stock = await ConnecteAsync("stock-s38@test.tn", Roles.Stock);
        Assert.Contains("Tournées de livraison", WebUtility.HtmlDecode(await stock.GetStringAsync("/Livraisons")));
        Assert.Contains("Mes livraisons", WebUtility.HtmlDecode(await stock.GetStringAsync("/Chauffeur")));
    }
}
