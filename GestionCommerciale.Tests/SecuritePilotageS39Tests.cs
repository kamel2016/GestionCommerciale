using System.Net;
using GestionCommerciale.Securite;

namespace GestionCommerciale.Tests;

/// <summary>S39 : marges et commissions réservées à l'administrateur ; produits dormants ouverts au stock.</summary>
public sealed partial class SecuriteTests
{
    [Fact]
    public async Task S39_marges_et_commissions_reservees_a_l_admin_dormants_au_stock()
    {
        var admin = await ConnecteAsync("admin-s39@test.tn", Roles.Admin);
        Assert.Contains("Taux de marge", WebUtility.HtmlDecode(await admin.GetStringAsync("/Pilotage/Marges")));
        Assert.Contains("Commerciaux et commissions", WebUtility.HtmlDecode(await admin.GetStringAsync("/Pilotage/Commissions")));
        var excel = await admin.GetAsync("/Pilotage/Marges?handler=Excel");
        Assert.Equal(HttpStatusCode.OK, excel.StatusCode);
        Assert.Equal((byte)'P', (await excel.Content.ReadAsByteArrayAsync())[0]);   // classeur .xlsx (zip)

        var vente = await ConnecteAsync("vente-s39@test.tn", Roles.Vente);
        Assert.Contains("AccesRefuse", (await vente.GetAsync("/Pilotage/Marges")).Headers.Location!.ToString());
        Assert.Contains("AccesRefuse", (await vente.GetAsync("/Stock/Dormants")).Headers.Location!.ToString());

        var stock = await ConnecteAsync("stock-s39@test.tn", Roles.Stock);
        Assert.Contains("Produits dormants", WebUtility.HtmlDecode(await stock.GetStringAsync("/Stock/Dormants")));
        Assert.Contains("AccesRefuse", (await stock.GetAsync("/Pilotage/Commissions")).Headers.Location!.ToString());
    }
}
