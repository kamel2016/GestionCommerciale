using System.Net;
using GestionCommerciale.Securite;

namespace GestionCommerciale.Tests;

/// <summary>S37 : les dépôts relèvent du stock.</summary>
public sealed partial class SecuriteTests
{
    [Fact]
    public async Task S37_les_depots_sont_ouverts_au_stock_pas_a_la_vente()
    {
        var stock = await ConnecteAsync("stock-depots@test.tn", Roles.Stock);
        var page = WebUtility.HtmlDecode(await stock.GetStringAsync("/Stock/Depots"));
        Assert.Contains("Dépôt principal", page);
        Assert.Contains("Nouveau dépôt", page);

        var vente = await ConnecteAsync("vente-depots@test.tn", Roles.Vente);
        var r = await vente.GetAsync("/Stock/Depots");
        Assert.Contains("AccesRefuse", r.Headers.Location!.ToString());
    }
}
