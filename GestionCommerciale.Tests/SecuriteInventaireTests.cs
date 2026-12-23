using System.Net;
using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Securite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

public sealed partial class SecuriteTests
{
    [Fact]
    public async Task S30_le_profil_Stock_valide_un_inventaire_et_le_profil_Vente_n_y_a_pas_acces()
    {
        int id;
        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var a = new Article { Reference = "INV-HTTP", Libelle = "Article inventaire", Quantite = 8, PrixVenteHT = 5m, PrixAchatHT = 2m, TauxTVA = 19m };
            db.Articles.Add(a);
            await db.SaveChangesAsync();
            id = a.ID;
        }

        var stock = await ConnecteAsync("stock-inventaire@test.tn", Roles.Stock);
        var page = await stock.GetStringAsync("/Stock/Inventaire");
        Assert.Contains($"data-article=\"{id}\"", page);
        Assert.Contains("href=\"/Stock/Inventaire\"", page);

        var r = await EnvoyerAsync(stock, "/Stock/Inventaire", new() { ["Comptes"] = $"[{{\"a\":{id},\"t\":8,\"c\":6}}]", ["Commentaire"] = "test" });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Contains("/Stock/Inventaires?numero=INV-", r.Headers.Location!.ToString());
        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(6, (await db.Articles.SingleAsync(a => a.ID == id)).Quantite);
        }
        var detail = WebUtility.HtmlDecode(await stock.GetStringAsync(r.Headers.Location!.ToString()));
        Assert.Contains("INV-HTTP", detail);

        var feuille = await stock.GetAsync("/Stock/Inventaire?handler=Feuille&theorique=true");
        Assert.Equal("application/pdf", feuille.Content.Headers.ContentType!.MediaType);

        var vente = await ConnecteAsync("vente-inventaire@test.tn", Roles.Vente);
        var refus = await vente.GetAsync("/Stock/Inventaire");
        Assert.Equal(HttpStatusCode.Redirect, refus.StatusCode);
        Assert.Contains("AccesRefuse", refus.Headers.Location!.ToString());
    }
}
