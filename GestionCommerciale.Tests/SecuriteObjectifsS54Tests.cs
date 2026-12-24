using System.Net;
using GestionCommerciale.Data;
using GestionCommerciale.Securite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S54 : l'administrateur fixe les objectifs ; le commercial voit le sien sur l'espace terrain, sans accès au pilotage.</summary>
public sealed partial class SecuriteTests
{
    [Fact]
    public async Task S54_objectif_fixe_par_l_admin_et_vu_par_le_commercial()
    {
        await CreerCompteAsync("commercial-s54@test.tn", Roles.Commercial);
        await PreparerTerrainAsync("commercial-s54@test.tn", null);
        int id;
        using (var scope = _app.Services.CreateScope())
            id = (await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Commerciaux.SingleAsync(c => c.Nom == "Karim")).Id;

        var admin = await ConnecteAsync("admin-s54@test.tn", Roles.Admin);
        var mois = DateTime.Today.ToString("yyyy-MM");
        var r = await EnvoyerAsync(admin, $"/Pilotage/Objectifs?Mois={mois}", new() { [$"Montants[{id}]"] = "12 500" }, $"/Pilotage/Objectifs?Mois={mois}");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        using (var scope = _app.Services.CreateScope())
            Assert.Equal(12_500m, (await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().ObjectifsCommerciaux.SingleAsync(o => o.CommercialId == id)).MontantHt);

        var c = Client();
        await EnvoyerAsync(c, "/Compte/Connexion", new() { ["Email"] = "commercial-s54@test.tn", ["MotDePasse"] = MotDePasse });
        var page = WebUtility.HtmlDecode(await c.GetStringAsync("/Terrain")).Replace('\u202f', ' ').Replace('\u00a0', ' ');
        Assert.Contains("Mon objectif du mois", page);
        Assert.Contains("12 500,000", page);
        Assert.Contains("AccesRefuse", (await c.GetAsync("/Pilotage/Objectifs")).Headers.Location!.ToString());
    }
}
