using System.Net;
using ClosedXML.Excel;
using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Securite;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S33 : exports Excel des listes, avec les filtres de l'écran et les droits du profil.</summary>
public sealed partial class SecuriteTests
{
    private static async Task<IXLWorksheet> FeuilleAsync(HttpResponseMessage r)
    {
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", r.Content.Headers.ContentType!.MediaType);
        return new XLWorkbook(new MemoryStream(await r.Content.ReadAsByteArrayAsync())).Worksheet(1);
    }

    [Fact]
    public async Task S33_l_export_des_articles_suit_les_filtres_de_la_liste_et_garde_le_texte_tel_quel()
    {
        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Articles.AddRange(
                new Article { Reference = "EXP-1", Libelle = "=1+1 formule piège", Quantite = 0, StockMin = 2, PrixVenteHT = 1.5m, PrixAchatHT = 1m, TauxTVA = 19m },
                new Article { Reference = "EXP-2", Libelle = "En stock", Quantite = 50, StockMin = 2, PrixVenteHT = 1m, TauxTVA = 19m });
            await db.SaveChangesAsync();
        }
        var c = await ConnecteAsync("stock-export@test.tn", Roles.Stock);
        Assert.Contains("handler=Excel", await c.GetStringAsync("/Articles?stockFilter=out"));

        var f = await FeuilleAsync(await c.GetAsync("/Articles?handler=Excel&stockFilter=out&SearchTerm=EXP"));
        Assert.Equal("Référence", f.Cell(1, 1).GetString());
        Assert.Equal("EXP-1", f.Cell(2, 1).GetString());
        Assert.True(f.Cell(3, 1).IsEmpty());                       // EXP-2 (en stock) exclu par le filtre
        Assert.Equal("=1+1 formule piège", f.Cell(2, 3).GetString());
        Assert.False(f.Cell(2, 3).HasFormula);
        Assert.Equal(1.5, f.Cell(2, 8).GetDouble());
    }

    [Fact]
    public async Task S33_export_des_clients_et_des_factures_pour_la_vente_mais_pas_pour_le_stock()
    {
        var (client, article) = await DonneesRechercheAsync();
        var vente = await ConnecteAsync("vente-export@test.tn", Roles.Vente);
        var f = await FeuilleAsync(await vente.GetAsync("/Clients?handler=Excel&SearchTerm=Zéphyr"));
        Assert.Equal("CLI-RCH", f.Cell(2, 1).GetString());
        Assert.Equal("7654321/B/A/M/000", f.Cell(2, 4).GetString());

        f = await FeuilleAsync(await vente.GetAsync("/Factures?handler=Excel&Statut=Validee"));
        Assert.Equal("Numéro", f.Cell(1, 1).GetString());

        var stock = await ConnecteAsync("stock-export2@test.tn", Roles.Stock);
        var r = await stock.GetAsync("/Factures?handler=Excel");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Contains("AccesRefuse", r.Headers.Location!.ToString());
    }
}
