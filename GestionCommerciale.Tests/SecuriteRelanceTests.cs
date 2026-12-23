using System.Net;
using GestionCommerciale.Securite;

namespace GestionCommerciale.Tests;

public sealed partial class SecuriteTests
{
    [Fact]
    public async Task S29_les_relances_sont_reservees_aux_profils_Admin_et_Vente()
    {
        var vente = await ConnecteAsync("vente-relance@test.tn", Roles.Vente);
        var page = WebUtility.HtmlDecode(await vente.GetStringAsync("/Factures/Relances"));
        Assert.Contains("Aucune facture en retard", page);
        Assert.Contains("href=\"/Factures/Relances\"", page);                 // lien du menu

        var stock = await ConnecteAsync("stock-relance@test.tn", Roles.Stock);
        var r = await stock.GetAsync("/Factures/Relances");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Contains("AccesRefuse", r.Headers.Location!.ToString());
    }
}
