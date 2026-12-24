using System.Net;
using GestionCommerciale.Data;
using GestionCommerciale.Securite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S53 : paliers et ristournes réservés à l'administrateur.</summary>
public sealed partial class SecuriteTests
{
    [Fact]
    public async Task S53_paliers_de_ristourne_par_l_admin_seulement()
    {
        var admin = await ConnecteAsync("admin-s53@test.tn", Roles.Admin);
        var r = await EnvoyerAsync(admin, "/Pilotage/Ristournes?handler=Palier", new() { ["Seuil"] = "123 456,5", ["Pourcent"] = "1,5" }, "/Pilotage/Ristournes");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        using (var scope = _app.Services.CreateScope())
            Assert.Equal(1.5m, (await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().PaliersRistourne.SingleAsync(p => p.Seuil == 123456.5m)).Pourcent);
        var refus = await EnvoyerAsync(admin, "/Pilotage/Ristournes?handler=Palier", new() { ["Seuil"] = "0", ["Pourcent"] = "100" }, "/Pilotage/Ristournes");
        var html = WebUtility.HtmlDecode(await refus.Content.ReadAsStringAsync());
        Assert.Contains("Saisissez un chiffre d'affaires annuel HT supérieur à zéro.", html);
        Assert.Contains("La ristourne doit être comprise entre 0 et 100 % (exclus).", html);
        Assert.Contains("123 456,500", WebUtility.HtmlDecode(await admin.GetStringAsync("/Pilotage/Ristournes")).Replace('\u202f', ' ').Replace('\u00a0', ' '));

        var vente = await ConnecteAsync("vente-s53@test.tn", Roles.Vente);
        Assert.Contains("AccesRefuse", (await vente.GetAsync("/Pilotage/Ristournes")).Headers.Location!.ToString());
    }
}
