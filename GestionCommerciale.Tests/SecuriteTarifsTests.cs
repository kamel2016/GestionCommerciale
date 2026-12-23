using System.Net;
using System.Text.Json;
using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Securite;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S34 : écran des tarifs réservé à l'administrateur ; tarif d'un client lisible par la vente pour préremplir les lignes.</summary>
public sealed partial class SecuriteTests
{
    [Fact]
    public async Task S34_les_tarifs_se_gerent_en_administrateur_et_le_tarif_client_sert_a_la_vente()
    {
        int clientId;
        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var c = new Client { Code = "CLI-S34", Nom = "Grossiste test S34", RemiseDefaut = 4m };
            db.Clients.Add(c);
            await db.SaveChangesAsync();
            clientId = c.Id;
        }

        var vente = await ConnecteAsync("vente-tarifs@test.tn", Roles.Vente);
        var r = await vente.GetAsync("/Tarifs");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Contains("AccesRefuse", r.Headers.Location!.ToString());

        var json = JsonDocument.Parse(await vente.GetStringAsync($"/Clients/Tarif/{clientId}")).RootElement;
        Assert.True(json.TryGetProperty("articles", out _));
        Assert.True(json.TryGetProperty("remise", out var remise));
        Assert.True(remise.GetDecimal() is 4m or 0m);                // 0 si un autre test a coupé la remise automatique

        var stock = await ConnecteAsync("stock-tarifs@test.tn", Roles.Stock);
        r = await stock.GetAsync($"/Clients/Tarif/{clientId}");
        Assert.Contains("AccesRefuse", r.Headers.Location!.ToString());

        var admin = await ConnecteAsync("admin-tarifs@test.tn", Roles.Admin);
        var page = WebUtility.HtmlDecode(await admin.GetStringAsync("/Tarifs"));
        Assert.Contains("Grilles tarifaires", page);
        r = await EnvoyerAsync(admin, "/Tarifs?handler=Grille", new Dictionary<string, string> { ["NomGrille"] = "Demi-gros S34", ["RemiseGrille"] = "7,5" }, "/Tarifs");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Contains("/Tarifs/Grille/", r.Headers.Location!.ToString());
        page = WebUtility.HtmlDecode(await admin.GetStringAsync(r.Headers.Location!.ToString()));
        Assert.Contains("Grille « Demi-gros S34 »", page);
        Assert.Contains("prix de vente moins 7,5 %", page);
    }
}
