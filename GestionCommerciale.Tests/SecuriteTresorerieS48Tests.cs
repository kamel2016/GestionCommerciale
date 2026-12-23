using System.Net;
using GestionCommerciale.Securite;

namespace GestionCommerciale.Tests;

/// <summary>S48 : la trésorerie prévisionnelle est réservée à l'administrateur (dossier Pilotage).</summary>
public sealed partial class SecuriteTests
{
    [Fact]
    public async Task S48_tresorerie_reservee_a_l_admin_et_solde_saisi_a_la_francaise()
    {
        var admin = await ConnecteAsync("admin-s48@test.tn", Roles.Admin);
        var page = WebUtility.HtmlDecode(await admin.GetStringAsync("/Pilotage/Tresorerie?Solde=1%20500,250&Semaines=4"));
        Assert.Contains("Trésorerie prévisionnelle", page);
        Assert.Contains("1 500,250", page.Replace('\u202f', ' ').Replace('\u00a0', ' '));
        Assert.Contains("Solde dans 4 semaines", page);

        var vente = await ConnecteAsync("vente-s48@test.tn", Roles.Vente);
        Assert.Contains("AccesRefuse", (await vente.GetAsync("/Pilotage/Tresorerie")).Headers.Location!.ToString());
        var stock = await ConnecteAsync("stock-s48@test.tn", Roles.Stock);
        Assert.Contains("AccesRefuse", (await stock.GetAsync("/Pilotage/Tresorerie")).Headers.Location!.ToString());
    }
}
