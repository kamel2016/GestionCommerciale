using System.Net;
using GestionCommerciale.Data;
using GestionCommerciale.Securite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S52 : seul l'administrateur crée ou arrête une promotion ; les saisies incohérentes sont refusées.</summary>
public sealed partial class SecuriteTests
{
    [Fact]
    public async Task S52_promotion_creee_refusee_et_arretee_par_l_admin()
    {
        var admin = await ConnecteAsync("admin-s52@test.tn", Roles.Admin);
        var debut = DateTime.Today.ToString("yyyy-MM-dd");
        var fin = DateTime.Today.AddDays(3).ToString("yyyy-MM-dd");
        var r = await EnvoyerAsync(admin, "/Tarifs/Promotions", new() { ["Nom"] = "Promo S52", ["DateDebut"] = debut, ["DateFin"] = fin, ["Cible"] = "tous", ["Type"] = "remise", ["Valeur"] = "7,5" }, "/Tarifs/Promotions");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        int id;
        using (var scope = _app.Services.CreateScope())
        {
            var promo = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Promotions.SingleAsync(x => x.Nom == "Promo S52");
            Assert.Equal(7.5m, promo.RemisePourcent);
            Assert.Null(promo.ArticleId);
            id = promo.Id;
        }
        Assert.Contains("Promo S52", WebUtility.HtmlDecode(await admin.GetStringAsync("/Tarifs/Promotions")));

        var refus = await EnvoyerAsync(admin, "/Tarifs/Promotions", new() { ["Nom"] = "", ["DateDebut"] = fin, ["DateFin"] = debut, ["Cible"] = "tous", ["Type"] = "prix", ["Valeur"] = "5" }, "/Tarifs/Promotions");
        var html = WebUtility.HtmlDecode(await refus.Content.ReadAsStringAsync());
        Assert.Contains("Donnez un nom à la promotion.", html);
        Assert.Contains("La date de fin est avant la date de début.", html);
        Assert.Contains("Un prix fixe ne s'applique qu'à un article", html);

        var vente = await ConnecteAsync("vente-s52@test.tn", Roles.Vente);
        Assert.Contains("AccesRefuse", (await vente.GetAsync("/Tarifs/Promotions")).Headers.Location!.ToString());

        r = await EnvoyerAsync(admin, $"/Tarifs/Promotions?handler=Arreter&id={id}", new(), "/Tarifs/Promotions");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        using (var scope = _app.Services.CreateScope())
            Assert.True((await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Promotions.SingleAsync(x => x.Id == id)).EstArretee);
    }
}
