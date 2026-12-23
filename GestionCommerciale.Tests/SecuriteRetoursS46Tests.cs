using System.Net;
using GestionCommerciale.Securite;

namespace GestionCommerciale.Tests;

/// <summary>S46 : les retours clients sont réservés aux ventes (et à l'administration), comme les avoirs.</summary>
public sealed partial class SecuriteTests
{
    [Fact]
    public async Task S46_retours_reserves_aux_ventes()
    {
        var vente = await ConnecteAsync("vente-s46@test.tn", Roles.Vente);
        var page = WebUtility.HtmlDecode(await vente.GetStringAsync("/Retours"));
        Assert.Contains("Retours clients", page);
        Assert.Contains("Aucun retour sur la période", page);
        Assert.Equal(HttpStatusCode.NotFound, (await vente.GetAsync("/Retours/Create/999999")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await vente.GetAsync("/Retours/Details/999999")).StatusCode);

        var stock = await ConnecteAsync("stock-s46@test.tn", Roles.Stock);
        Assert.Contains("AccesRefuse", (await stock.GetAsync("/Retours")).Headers.Location!.ToString());
        var livreur = await ConnecteAsync("livreur-s46@test.tn", Roles.Livreur);
        Assert.Contains("AccesRefuse", (await livreur.GetAsync("/Retours/Details/1")).Headers.Location!.ToString());
    }
}
