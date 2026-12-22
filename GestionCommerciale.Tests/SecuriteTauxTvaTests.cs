using System.Net;
using GestionCommerciale.Data;
using GestionCommerciale.Securite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S20 : page des taux de TVA (application réelle) : réservée à l'administrateur, ajout avec virgule, désactivation.</summary>
public sealed partial class SecuriteTests
{
    [Fact]
    public async Task La_page_des_taux_de_TVA_liste_les_taux_tunisiens_et_est_reservee_a_l_administrateur()
    {
        var admin = await ConnecteAsync("admin@test.tn", Roles.Admin);
        var html = await admin.GetStringAsync("/Parametres/TauxTva");
        foreach (var t in new[] { "0 %", "7 %", "13 %", "19 %" }) Assert.Contains(t, html);

        var stock = await ConnecteAsync("stock@test.tn", Roles.Stock);
        var r = await stock.GetAsync("/Parametres/TauxTva");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Contains("AccesRefuse", r.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Un_administrateur_ajoute_un_taux_avec_une_virgule_et_le_desactive()
    {
        var c = await ConnecteAsync("admin@test.tn", Roles.Admin);

        var r = await EnvoyerAsync(c, "/Parametres/TauxTva?handler=Ajouter", new() { ["NouveauTaux"] = "5,5" }, pageDuJeton: "/Parametres/TauxTva");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Contains("5,5 %", await c.GetStringAsync("/Parametres/TauxTva"));

        int id;
        using (var scope = _app.Services.CreateScope())
            id = (await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().TauxTva.SingleAsync(t => t.Taux == 5.5m)).ID;
        await EnvoyerAsync(c, $"/Parametres/TauxTva?handler=Basculer&id={id}", new(), pageDuJeton: "/Parametres/TauxTva");
        using (var scope = _app.Services.CreateScope())
            Assert.False((await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().TauxTva.SingleAsync(t => t.ID == id)).Actif);

        var doublon = await EnvoyerAsync(c, "/Parametres/TauxTva?handler=Ajouter", new() { ["NouveauTaux"] = "19" }, pageDuJeton: "/Parametres/TauxTva");
        Assert.Contains("existe déjà", WebUtility.HtmlDecode(await doublon.Content.ReadAsStringAsync()));
    }
}
