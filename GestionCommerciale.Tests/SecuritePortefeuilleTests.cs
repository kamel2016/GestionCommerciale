using System.Net;
using GestionCommerciale.Securite;

namespace GestionCommerciale.Tests;

/// <summary>S35 : le portefeuille des chèques et traites relève de la vente.</summary>
public sealed partial class SecuriteTests
{
    [Fact]
    public async Task S35_le_portefeuille_est_ouvert_a_la_vente_pas_au_stock()
    {
        var vente = await ConnecteAsync("vente-portefeuille@test.tn", Roles.Vente);
        var page = WebUtility.HtmlDecode(await vente.GetStringAsync("/Factures/Portefeuille"));
        Assert.Contains("Chèques et traites", page);
        Assert.Contains("En portefeuille", page);

        var stock = await ConnecteAsync("stock-portefeuille@test.tn", Roles.Stock);
        var r = await stock.GetAsync("/Factures/Portefeuille");
        Assert.Contains("AccesRefuse", r.Headers.Location!.ToString());
    }
}
