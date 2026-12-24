using System.Net;
using System.Text.Json;
using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Pages;
using GestionCommerciale.Securite;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S59 : cloche des notifications (commandes portail/terrain, livraisons en échec), selon le rôle.</summary>
public sealed partial class SecuriteTests
{
    private async Task PreparerNotificationsAsync()
    {
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var client = new Client { Code = "C59", Nom = "Épicerie S59" };
        db.Add(client);
        await db.SaveChangesAsync();
        db.CommandesClient.AddRange(
            new CommandeClient { NumeroCommande = "CC-59-PORTAIL", ClientId = client.Id, Origine = OrigineCommande.Portail, DateCreation = DateTime.Now.AddMinutes(-5), MontantTTC = 120m },
            new CommandeClient { NumeroCommande = "CC-59-TERRAIN", ClientId = client.Id, Origine = OrigineCommande.Terrain, DateCreation = DateTime.Now.AddHours(-30), MontantTTC = 80m },
            new CommandeClient { NumeroCommande = "CC-59-BUREAU", ClientId = client.Id, Origine = OrigineCommande.Bureau, DateCreation = DateTime.Now },
            new CommandeClient { NumeroCommande = "CC-59-ANCIENNE", ClientId = client.Id, Origine = OrigineCommande.Portail, DateCreation = DateTime.Now.AddDays(-10) });
        db.BonsLivraison.Add(new BonLivraison { Numero = "BL-59-ECHEC", ClientId = client.Id, StatutLivraison = StatutLivraison.Echec, DateLivraisonEffective = DateTime.Now.AddHours(-1), MotifEchec = "Magasin fermé" });
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task S59_la_cloche_signale_portail_terrain_et_echecs_selon_le_role()
    {
        await PreparerNotificationsAsync();

        var vente = await ConnecteAsync("vente-s59@test.tn", Roles.Vente);
        using var json = JsonDocument.Parse(await vente.GetStringAsync("/Notifications?handler=Json"));
        var titres = json.RootElement.GetProperty("elements").EnumerateArray().Select(e => e.GetProperty("titre").GetString()).ToList();
        Assert.Equal(new[] { "Commande du portail CC-59-PORTAIL", "Livraison en échec BL-59-ECHEC", "Commande d'un commercial CC-59-TERRAIN" }, titres);
        Assert.Contains("Magasin fermé", json.RootElement.GetProperty("elements")[1].GetProperty("detail").GetString());
        Assert.Contains("data-cloche", await vente.GetStringAsync("/"));

        // Le stock ne voit que les livraisons en échec, avec un lien vers les livraisons (pas vers le BL, réservé aux ventes).
        var stock = await ConnecteAsync("stock-s59@test.tn", Roles.Stock);
        using var jsonStock = JsonDocument.Parse(await stock.GetStringAsync("/Notifications?handler=Json"));
        var e = Assert.Single(jsonStock.RootElement.GetProperty("elements").EnumerateArray());
        Assert.Equal("/Livraisons", e.GetProperty("lien").GetString());
        Assert.Contains("BL-59-ECHEC", WebUtility.HtmlDecode(await stock.GetStringAsync("/Notifications")));

        // Portail et commerciaux : ni page ni cloche.
        var portail = await ConnecteAsync("client-s59@test.tn", Roles.Client);
        var refus = await portail.GetAsync("/Notifications?handler=Json");
        Assert.NotEqual(HttpStatusCode.OK, refus.StatusCode);
    }

    [Theory]
    [InlineData(0, "à l'instant")]
    [InlineData(12, "il y a 12 min")]
    [InlineData(180, "il y a 3 h")]
    public void S59_libelle_de_date(int minutes, string attendu)
        => Assert.Equal(attendu, NotificationsModel.Quand(new DateTime(2026, 12, 24, 18, 0, 0).AddMinutes(-minutes), new DateTime(2026, 12, 24, 18, 0, 0)));

    [Fact]
    public void S59_libelle_de_date_hier_et_avant()
    {
        var maintenant = new DateTime(2026, 12, 24, 9, 0, 0);
        Assert.Equal("hier 14:05", NotificationsModel.Quand(new DateTime(2026, 12, 23, 14, 5, 0), maintenant));
        Assert.Equal("20/12 08:30", NotificationsModel.Quand(new DateTime(2026, 12, 20, 8, 30, 0), maintenant));
    }
}
