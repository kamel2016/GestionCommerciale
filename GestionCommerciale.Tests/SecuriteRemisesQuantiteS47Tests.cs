using System.Net;
using GestionCommerciale.Data;
using GestionCommerciale.Securite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S47 : seul l'administrateur crée ou supprime une remise par quantité ; une même règle est remplacée, pas doublée.</summary>
public sealed partial class SecuriteTests
{
    [Fact]
    public async Task S47_remise_par_quantite_creee_remplacee_et_supprimee_par_l_admin()
    {
        var admin = await ConnecteAsync("admin-s47@test.tn", Roles.Admin);
        var r = await EnvoyerAsync(admin, "/Tarifs?handler=RemiseQuantite", new() { ["RqCategorieId"] = "0", ["RqSeuil"] = "777", ["RqEnCartons"] = "false", ["RqRemise"] = "2,5" }, "/Tarifs");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        r = await EnvoyerAsync(admin, "/Tarifs?handler=RemiseQuantite", new() { ["RqCategorieId"] = "0", ["RqSeuil"] = "777", ["RqEnCartons"] = "false", ["RqRemise"] = "4" }, "/Tarifs");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        int id;
        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var regle = await db.RemisesQuantite.SingleAsync(x => x.Seuil == 777);
            Assert.Equal(4m, regle.RemisePourcent);
            Assert.Null(regle.CategoryId);
            id = regle.Id;
        }
        var page = WebUtility.HtmlDecode(await admin.GetStringAsync("/Tarifs"));
        Assert.Contains("777 pièces", page);
        Assert.Contains("−4 %", page);

        var refus = await EnvoyerAsync(admin, "/Tarifs?handler=RemiseQuantite", new() { ["RqCategorieId"] = "0", ["RqSeuil"] = "1", ["RqEnCartons"] = "false", ["RqRemise"] = "120" }, "/Tarifs");
        var html = WebUtility.HtmlDecode(await refus.Content.ReadAsStringAsync());
        Assert.Contains("Le seuil commence à 2 pièces au moins.", html);
        Assert.Contains("La remise doit être comprise entre 0 et 100 % (exclus).", html);

        var vente = await ConnecteAsync("vente-s47@test.tn", Roles.Vente);
        Assert.Contains("AccesRefuse", (await vente.GetAsync("/Tarifs")).Headers.Location!.ToString());

        r = await EnvoyerAsync(admin, $"/Tarifs?handler=SupprimerRemiseQuantite&id={id}", new(), "/Tarifs");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        using (var scope = _app.Services.CreateScope())
            Assert.False(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().RemisesQuantite.AnyAsync(x => x.Id == id));
    }
}
