using System.Net;
using GestionCommerciale.Securite;

namespace GestionCommerciale.Tests;

/// <summary>S36 : les factures fournisseurs relèvent du stock et des achats, pas de la vente.</summary>
public sealed partial class SecuriteTests
{
    [Fact]
    public async Task S36_les_factures_fournisseurs_sont_ouvertes_au_stock_pas_a_la_vente()
    {
        var stock = await ConnecteAsync("stock-achats@test.tn", Roles.Stock);
        Assert.Contains("Factures fournisseurs", WebUtility.HtmlDecode(await stock.GetStringAsync("/Achats")));
        Assert.Contains("Enregistrer une facture fournisseur", WebUtility.HtmlDecode(await stock.GetStringAsync("/Achats/Nouvelle")));
        Assert.Contains("À réapprovisionner", WebUtility.HtmlDecode(await stock.GetStringAsync("/Stock/Reapprovisionnement")));

        var vente = await ConnecteAsync("vente-achats@test.tn", Roles.Vente);
        var r = await vente.GetAsync("/Achats");
        Assert.Contains("AccesRefuse", r.Headers.Location!.ToString());
    }
}
